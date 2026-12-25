"""python bake_gait.py Bandai-Namco-Research-Motiondataset-master.zip
Adapted locomotion from Bandai Namco Research Motiondataset 1 & 2.
© 2022 Bandai Namco Research Inc. CC BY-NC 4.0
https://creativecommons.org/licenses/by-nc/4.0/
https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset
Kobayashi et al. (2023), arXiv:2306.08861. Noncommercial builds only.
"""
import sys
import zipfile
from pathlib import Path
import numpy as np
from scipy.ndimage import gaussian_filter1d
from bvh_contacts import decode

# Consecutive left foot strikes in the normal_001 takes. The backwards
# take contains exactly one loop with its first strike at frame 23.
takes = [('2_walk', [49,82,115,148,182,214,247]),
         ('2_run', [21,44,65]), ('1_walk-back', [23,54]),
         ('1_walk-left', [9,43,77]), ('1_walk-right', [10,44,79,112])]


def bake(archive, take, strikes):
    name = 'dataset-' + take + '_normal_001.bvh'
    entry, = [e for e in archive.infolist() if e.filename.endswith('/data/'+name)]
    assert entry.file_size < 2000000
    dt, pos = decode(archive.read(entry).decode())
    channels = []
    for side in ['_L','_R']:
        foot,knee,hip = [pos[k+side] for k in ('Foot','LowerLeg','UpperLeg')]
        length = np.median(np.linalg.norm(foot-knee,axis=1)+np.linalg.norm(hip-knee,axis=1))
        lift = np.maximum(0,foot[:,1]-np.percentile(foot[:,1],3))/length
        speed = np.linalg.norm(np.gradient(foot[:,[0,2]],dt,axis=0),axis=1)
        contact = np.clip((.85-speed)/.48,0,1)*np.clip((.085-lift)/.045,0,1)
        # +X in these BVHs is left. Remove global translation and body scale.
        channels.extend([(hip[:,0]-foot[:,0])/length,(foot[:,2]-hip[:,2])/length,lift,contact])
    def yaw(joint):
        span = pos[joint+'_R']-pos[joint+'_L']
        return np.unwrap(np.arctan2(-span[:,2],-span[:,0]))
    channels.append(yaw('UpperArm')-yaw('UpperLeg'))
    cycles=[]
    for a,b in zip(strikes,strikes[1:]):
        values=np.array(channels)[:,np.arange(a,b)%len(foot)]
        cycles.append([np.interp(np.arange(32)/32,np.arange(b-a)/(b-a),v,period=1) for v in values])
    gait=gaussian_filter1d(np.mean(cycles,axis=0),.78,axis=1,mode='wrap')
    gait[8]-=gait[8].mean()
    assert np.isfinite(gait).all() and np.abs(gait).max()<=1.001
    for ci in [3,7]:
        assert gait[ci].max()>.65 and gait[ci].min()<.15
    print(name, 'range',np.round(gait.min(axis=1),2),np.round(gait.max(axis=1),2))
    return np.rint(gait.T*16000).astype('<i2').tobytes()


if __name__=='__main__':
    with zipfile.ZipFile(sys.argv[1]) as archive:
        data=b'BNG1'+b''.join(bake(archive,*take) for take in takes)
    (Path(__file__).resolve().parents[2]/'Assets/Resources/ResearchGait.bytes').write_bytes(data)
