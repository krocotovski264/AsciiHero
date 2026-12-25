"""python bake_expression.py <Bandai-Namco-Research-Motiondataset-master.zip>
Noncommercial motion adaptations, © 2022 Bandai Namco Research Inc.
https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset
https://creativecommons.org/licenses/by-nc/4.0/ · Kobayashi et al. arXiv:2306.08861
Source BVHs -> scale-free actor-space directions, posture and support tracks.
"""
from pathlib import Path
import struct, sys, zipfile
import numpy as np
from scipy.ndimage import gaussian_filter1d
from bvh_contacts import decode

# Half-open, left touchdown to next left touchdown. Turn clips are expressed
# relative to the moving pelvis so they do not steer the controller twice.
walk = dict(Tired=('1_walk_tired',57,95), Heavy=('1_walk_masculinity',48,79),
    Old=('1_walk_old',43,78), Child=('1_walk_childish',61,92),
    Proud=('1_walk_proud',80,128), Giant=('1_walk_giant',51,91),
    Light=('1_walk_feminine',48,86), Alert=('1_walk_active',42,75),
    Angry=('1_walk_angry',45,69), Shy=('1_walk_not-confident',81,124),
    Swagger=('1_walk_chimpira',37,67), Joy=('1_walk_happy',40,71),
    Exhausted=('2_walk_exhausted',59,94), Winded=('2_run_exhausted',45,70),
    TurnL=('2_walk-turn-left_normal',27,59),TurnR=('2_walk-turn-right_normal',26,59))
actions = dict(Bow=('bow',3,126), Guide=('guide',3,74), Reply=('respond',3,98),
    Wave=('byebye',3,111), Call=('call',47,132), DanceA=('dance-short',955,1210),
    DanceB=('dance-long',3760,4045), Slash=('slash',180,241), Sweep=('slash',46,105),
    Punch=('punch',140,176), Dash=('dash',0,20),
    RaiseR=('raise-up-right-hand',1,32), RaiseL=('raise-up-left-hand',1,30),
    RaiseBoth=('raise-up-both-hands',1,27), WaveBoth=('wave-both-hands',0,None))

def unit(a):
    return a/np.maximum(np.linalg.norm(a,axis=1,keepdims=True),1e-6)

def sample(z,key,a,b,cycle):
    filename='dataset-'+key+'_001.bvh'
    file,=[f for f in z.infolist() if f.filename.endswith('/data/'+filename)]
    assert file.file_size < 10000000
    dt,raw=decode(z.read(file).decode())
    p={k:v*[ -1,1,1 ] for k,v in raw.items()}
    across=p['UpperLeg_R']-p['UpperLeg_L']
    across[:,1]=0
    right=unit(across)
    forward=np.cross(right,[0,1,0])
    def local(v):
        return np.stack(((right*v).sum(1),v[:,1],(forward*v).sum(1)),axis=1)
    def delta(j,k):return local(p[j]-p[k])
    values=[]
    for side in ['_L','_R']:
        foot=p['Foot'+side]
        leg=delta('Foot'+side,'UpperLeg'+side)
        length=sum(np.median(np.linalg.norm(delta(u+side,v+side),axis=1)) for u,v in
            [('Foot','LowerLeg'),('LowerLeg','UpperLeg')])
        h=np.maximum(0,(foot[:,1]-np.percentile(foot[:,1],3))/length)
        speed=np.linalg.norm(np.gradient(foot[:,[0,2]],dt,axis=0),axis=1)
        values.extend([leg[:,0]/length,leg[:,2]/length,h,
                       np.clip((.85-speed)/.48,0,1)*np.clip((.085-h)/.045,0,1)])
    span=delta('UpperArm_R','UpperArm_L')
    torso=delta('Neck','Hips')
    neck=delta('Head','Neck')
    values.extend([np.arctan2(-span[:,2],span[:,0]),np.arctan2(torso[:,2],torso[:,1]),
                   np.arctan2(-torso[:,0],torso[:,1]),np.arctan2(neck[:,2],neck[:,1])])
    for chain in [('UpperArm','LowerArm','Hand'),('UpperLeg','LowerLeg','Foot')]:
        for side in ['_L','_R']:
            for u,v in zip(chain,chain[1:]):
                values.extend(unit(delta(v+side,u+side)).T)
    hips=p['Hips']
    sway=local(hips-gaussian_filter1d(hips,6,axis=0))
    values.extend([(hips[:,1]-.93)/length,sway[:,0]/length])
    take=np.array(values)[:,a:b]
    assert take.shape[0]==38 and (not b or take.shape[1]==b-a)
    n=take.shape[1]
    # Minimize correction energy across frames with a second-difference
    # penalty. Cyclic normal equations connect the last sample to the first.
    D=np.diff(np.eye(n+2 if cycle else n),n=2,axis=0)
    if cycle:
        D[:,:2]+=D[:,n:]
        D=D[:,:n]
    fit=np.linalg.solve(np.eye(n)+.32*D.T@D,take.T).T
    fit[[3,7]]=np.clip(fit[[3,7]],0,1)
    if cycle:
        fit=np.array([np.interp(np.arange(32)*n/32,np.arange(n),v,period=n) for v in fit])
    assert np.isfinite(fit).all()
    return fit.T

def bake(path):
    out=bytearray(b'EXP1')
    with zipfile.ZipFile(path) as z:
        for name,(key,a,b) in {**walk,**actions}.items():
            cycle=name in walk
            if not cycle:
                key=('2_' if key.startswith(('wave-','raise-')) else '1_')+key+'_normal'
            data=sample(z,key,a,b,cycle)
            out+=struct.pack('<B',len(name))+name.encode()+struct.pack('<H',len(data))
            out+=np.rint(np.clip(data,-2,2)*16000).astype('<i2').tobytes()
            print(name,len(data),np.round(data[:,8:12].mean(0),2))
    (Path(__file__).resolve().parents[2]/'Assets/Resources/Expression.bytes').write_bytes(out)

if __name__=='__main__': bake(sys.argv[1])
