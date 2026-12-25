"""Offline-only benchmark input. Nothing from this script goes into Assets.
Use the normal walk, walk-left, walk-right, walk-back and run BVHs from
https://github.com/BandaiNamcoResearchInc/Bandai-Namco-Research-Motiondataset
(dataset 1, © Bandai Namco Research Inc., CC BY-NC 4.0, Kobayashi et al.,
arXiv:2306.08861). Supply local files under the applicable license.
python bvh_contacts.py path/to/*.bvh > /tmp/contacts.txt
ASCII_CONTACTS=/tmp/contacts.txt dotnet run --project Checks.csproj
Requires numpy and scipy. Output contains measurements from the input; keep local.
"""
import sys
from pathlib import Path
import numpy as np
from scipy.spatial.transform import Rotation


def decode(text):
    header, data = text.split('MOTION')
    frames, interval, values = data.strip().split('\n', 2)
    dt = float(interval.split(':')[1])
    stack, joints = [], []
    for line in header.splitlines():
        words = line.split()
        if not words:
            continue
        if words[0] in ('ROOT', 'JOINT'):
            joints.append((words[1], stack[-1] if stack else None))
            stack.append(words[1])
        elif words[0] == 'End':
            stack.append(None)
        elif words[0] == '}':
            stack.pop()
        elif words[0] == 'CHANNELS':
            if words[1:] != '6 Xposition Yposition Zposition Zrotation Xrotation Yrotation'.split():
                raise ValueError('Expected Bandai Namco six-channel ZXY BVH')
    samples = np.fromstring(values, sep=' ').reshape(int(frames.split(':')[1]), len(joints), 6)
    pos, rot = {}, {}
    for i, (name, parent) in enumerate(joints):
        # The six-channel tracks already include joint translations in cm.
        offset = samples[:, i, :3] * .01
        local = Rotation.from_euler('ZXY', samples[:, i, 3:], degrees=True)
        pos[name] = offset if not parent else pos[parent] + rot[parent].apply(offset)
        rot[name] = local if not parent else rot[parent] * local
    return dt, pos


def tracks(file):
    dt, pos = decode(file.read_text())
    for side in ('_L', '_R'):
        foot, knee, hip = [pos[key + side] for key in ('Foot', 'LowerLeg', 'UpperLeg')]
        length = np.median(np.linalg.norm(foot-knee, axis=1) + np.linalg.norm(hip-knee, axis=1))
        height = foot[:, 1] - np.percentile(foot[:, 1], 3)
        speed = np.linalg.norm(np.gradient(foot[:, [0, 2]], dt, axis=0), axis=1)
        support = (height < .065*length) & (speed < .55*length)
        # Simulate a 12% shorter leg with the original root trajectory.
        target = hip + .88*(foot-hip)
        for j, point in enumerate(target):
            print(file.stem + side, dt, int(support[j]), height[j], length*.88, point[0], point[2])


if __name__ == '__main__':
    for arg in sys.argv[1:]:
        tracks(Path(arg))
