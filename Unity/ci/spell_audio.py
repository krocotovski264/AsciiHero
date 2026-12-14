"""Rebuild original AsciiHero spell cues with Python 3, numpy, scipy and ffmpeg.
No input samples. Timings in seconds from CastSurface, before pitch jitter.
"""
from pathlib import Path
import re
import subprocess
import uuid
import numpy as np
from scipy import signal

RATE = 32000
TAU = np.pi * 2
ROOT = Path(__file__).resolve().parents[1] / 'Assets'
OUT = ROOT / 'Resources' / 'Sounds'
OUT.mkdir(exist_ok=True)
bank = (ROOT / 'Scripts/ArmourBook.cs').read_text().split('enum Spell {')[1].split('}')[0]
names = re.findall(r'\w+', bank)[1:] + ['Steam', 'Torrent', 'Mud', 'Wisp', 'Ember', 'Charge']


def noise(t, low, high):
    sos = signal.butter(2, [low, high], btype='bandpass', fs=RATE, output='sos')
    n = signal.sosfilt(sos, rng.normal(size=t.size))
    return n / max(.0001, n.std())


def unit(d):
    return np.arange(round(d * RATE)) / RATE


def layer(at, y, pan=0):
    i = round(at * RATE)
    n = min(len(y), len(bus)-i)
    if n <= 0:
        return
    y[:min(32, n)] *= np.linspace(0, 1, min(32, n))
    y[n-min(140, n):n] *= np.linspace(1, 0, min(140, n))
    bus[i:i+n] += y[:n, None] * np.sqrt([1-pan, 1+pan])


def tone(at, d, f, end, vol, decay=4, pan=0, slide=4, attack=.002, grit=0):
    t = unit(d)
    x = t/d
    pitch = end+(f-end)*np.exp(-slide*x)
    phase = TAU/RATE*np.cumsum(pitch)
    y = np.sin(phase + grit*np.sin(phase*1.407)*np.exp(-4*x))
    layer(at, y * vol * np.exp(-x*decay) * np.minimum(1, t/attack), pan)


def wash(at, d, lo, hi, vol, peak=.12, pan=0, rough=0):
    t = unit(d)
    x = t/d
    env = np.where(x < peak, x/peak, (1-x)/(1-peak))
    y = noise(t, lo, hi)*env**2
    if rough:
        y *= .62 + .38 * noise(t, 6, rough)
    layer(at, y*vol, pan)


def rush(at, d, amp, up=False, pan=0):
    # Overlapping moving resonances, with faster high-frequency transients.
    for j in range(7):
        u = j/6
        f = 75 * 1.86**(j if up else 6-j)
        wash(at+d*u*.53, d*(.47+.2*u), f, f*2.15, amp*(.30+.7*np.sin(np.pi*u)),
             .63 if up else .24, pan+(u-.5)*.64, 46)
    wash(at, d*1.12, 72, 350, amp*1.6, .54 if up else .36, pan, 37)


def impact(at, f, power, d=.8):
    # Fundamental and parallel upper partials to retain weight on small speakers.
    for ratio, gain, dur in [(1, 1, 1), (2, .44, .7), (3.02, .32, .56), (4.11, .13, .31)]:
        tone(at, d*dur, f*ratio*3.1, f*ratio, power*gain, 5, slide=29*dur, grit=.47)
    wash(at, d*.98, 36, 212, power*.42, .065, rough=36)
    wash(at, d*.39, 160, 1850, power*.19, .035)
    wash(at, .065, 2200, 8200, power*.084, .05)


def grit(at, d, count, freq, gain, length=.041):
    for _ in range(count):
        v = rng.random()
        f = freq*rng.uniform(.36, 1.4)
        l = length*rng.uniform(.29, 1.42)
        start = at+v*d
        p = rng.uniform(-.86, .86)
        a = gain*rng.uniform(.16, .75)*(1-v*.83)
        wash(start, l, f*.4, f*2.5, a, .041, p)
        tone(start, l*1.33, f*1.8, f*.71, a*.8, 6, p, 9, grit=2.1)


def glass(at, f, a, length, pan):
    for k, gain in [(1, 1), (2.007, .54), (2.73, .25), (4.06, .13)]:
        tone(at, length/k**.56, f*k*1.024, f*k, gain*a, 5, pan, 21, .004, .33)
    wash(at, .039, 3600, 11000, a*.8, .072, pan)


def bubbles(at, d, n, gain, f=480):
    for _ in range(n):
        u = rng.random()
        pitch = f*2**rng.uniform(-1.3, 1.9)
        tone(at+d*u, rng.uniform(.024, .128), pitch*.52, pitch*1.53, gain*(1-.5*u),
             4, rng.uniform(-.88, .88), 2.4, .005, .21)


def cue(name):
    if name == 'Gravity':
        rush(0, .224, .23, True)
        impact(.19, 62, .83, .4)
        tone(.203, .13, 2200, 390, .16, 3, slide=3, grit=2.8)
        bubbles(.23, .42, 73, .161, 319)
        rush(.36, .44, .119, True)
        for i in range(9):
            u = i/9
            glass(.31+.446*(1-(1-u)**1.68), 420*2**(u*1.83), .16+.1*u, .18, (-1)**i*.5)
        tone(.29, .5, 194, 1460, .16, .7, .31, 1.13, .32, 1.64)
        tone(.784, .89, 332, 45, .36, 4, -.16, 5, .004, 2.2)
        for k in range(7):
            glass(.84+.061*k, 1580-143*k, .109, .41, (-1)**k*.6)
        impact(.78, 45, 1.34, 1.15)
        wash(.78, .87, 130, 1100, .24, .04, rough=54)
        grit(.783, .65, 39, 3580, .135)
        bubbles(1.31, .22, 10, .129, 183)
    elif name in ['Fire','Fury','Torrent','Ember']:
        burst = dict(Fire=.09, Fury=.025, Torrent=.17, Ember=.055)[name]
        rush(0, .24, .15, True)
        impact(burst, 51 if name=='Fire' else 64, .89, .78)
        wash(burst, 1.33, 54, 340, .397, .21, rough=22)
        wash(burst, 1.05, 380, 2600, .12, .19, rough=64)
        grit(burst, 1.32, 73, 2470, .255)
        tone(burst, 1.06, 135, 57, .41, 3, 0, 4, .042, 2.01)
        if name=='Torrent':
            rush(.31, .67, .27)
            impact(.47, 42, .66)
        if name=='Fury':
            tone(.03, 1.2, 79, 156, .38, 2.8, slide=2, grit=5)
        if name=='Ember':
            grit(.12, .48, 23, 410, .4)
    elif name in ['Water','Steam','Wisp']:
        rush(0, .46, .139, True)
        wash(.04, .94, 180, 1180, .26, .29, rough=39)
        wash(.12, 1.18, 1800, 11200, .084, .24, rough=59)
        bubbles(.02, .93, 196, .169)
        if name=='Water':
            impact(.38, 58, .69)
            grit(.37, .82, 54, 3460, .195, .066)
            for i in range(12):
                glass(.38+i*.038, rng.choice([652, 823, 990, 1320, 1650]), .205-i*.009, .51, rng.uniform(-.9, .9))
        if name=='Steam':
            wash(0, 1.42, 2900, 11500, .25, .088, rough=103)
            impact(.07, 72, .66)
        if name=='Wisp':
            glass(.12, 586, .21, .98, -.27)
            glass(.39, 876, .16, .64, .43)
    elif name in ['Tempest','Wind','Haste','Veil','Ambush']:
        duration = dict(Tempest=1.48, Wind=.78, Haste=.54, Veil=1.24, Ambush=.43)[name]
        for j in range(4):
            u = j/4
            p = (-1)**j*.47
            rush(duration*u*.68, duration*.61, .095, j%2==0, p)
            wash(duration*u*.69, duration*.58, 600+j*147, 730+j*147, .064, .32, p)
            tone(duration*u*.54, .62*duration, 680-101*j, 120+31*j, .095, 2.67, p, 2.9, .083, .79)
        impact(duration*.19, 45 if name=='Tempest' else 76, .36, duration*.7)
        if name=='Tempest':
            wash(.08, 1.32, 46, 217, .36, .36, rough=23)
            grit(.24, .77, 42, 3160, .18)
        if name=='Ambush':
            grit(.07, .36, 25, 980, .33)
        if name=='Veil':
            bubbles(.22, .71, 34, .08, 298)
    elif name in ['Star','Judgement','Shock']:
        for i in range(5 if name=='Shock' else 3):
            start = i*.066
            if name=='Star':
                rush(start, .142, .15, True)
                start += .14
            if name!='Shock' or i==0:
                impact(start, 53+i*8, .61-i*.07, .73)
            grit(start, .35, 9, 3164, .225, .038)
            if name=='Shock':
                tone(start, .144, 2620, 218, .35, 3, (-1)**i*.5, 6, grit=6.9)
                wash(start, .11, 420, 7700, .116, .04)
            else:
                glass(start, (660 if name=='Star' else 418)*[1, 1.5, 2][i], .235, 1.41, i*.68-.68)
        wash(.19, 1.48, 35, 187, .51, .12, rough=38)
        if name=='Shock':
            t = unit(.61)
            arc = np.sin(TAU*(761*t+19*np.sin(39*t)+.23*np.sin(2300*t)))
            layer(.024, .158*arc*(1-t/.61)*(1+.54*noise(t, 110, 340)))
            for j in range(3):
                tone(j*.086, .34, 2210, 94, .23, 3.7, (j-1)*.52, 5, .002, 2.7)
                for k in range(11):
                    tone(.31+j*.082+k*.012, .032, 3350-126*k, 469, .13*(1-.056*k), 3, rng.uniform(-.7,.7), 3, grit=1.86)
        if name=='Star':
            grit(.21, 1, 57, 984, .204)
        if name=='Judgement':
            rush(.04, .57, .22)
    elif name in ['Vines','Hunt','Thorns','Snare','Stone','Bone','Mud']:
        rock = name in ('Stone','Bone','Mud')
        d = dict(Vines=1.03, Hunt=.52, Thorns=.55, Snare=.96, Stone=.85, Bone=.57, Mud=1.08)[name]
        rush(0, .23, .16)
        wash(.02, d*1.4, 45, 243, .54, .23, rough=35)
        for i in range(7):
            u = i/7
            t = .068+d*u**1.67
            if rock or i%3==0:
                impact(t, rng.uniform(38, 68) if rock else 92, (.69 if rock else .32)*(1-.69*u), .55)
            grit(t, .245, 14, 630 if rock else 2690, .24*(1-.42*u), .097 if rock else .043)
            tone(t, .16, 122 if rock else 471, 71 if rock else 214, .18, 5, (-1)**i*.6, 4, grit=4)
        if name=='Mud':
            bubbles(.16, 1, 130, .176, 230)
        if not rock:
            for i in range(17):
                t = .092+i*d*.054
                f = 126 + 16*i
                tone(t, .235, f, f*1.72, .152, 4, rng.uniform(-.75,.75), 2.6, .021, 1.17)
            wash(.1, 1.1, 2000, 9400, .092, .4, rough=72)
        if name=='Hunt':
            glass(.16, 672, .224, .81, .21)
    elif name in ['Dread','Harvest','Drain','Roar','Frenzy']:
        base = dict(Dread=63, Harvest=98, Drain=125, Roar=54, Frenzy=78)[name]
        for i in range(4):
            u = i/4
            p = .48*(-1)**i
            f = base*(1+u*.14)
            tone(.043*i, 1.35, f*2.8, f*.71, .18, 2.93, p, 3, .11, 4 if name=='Roar' else 1.7)
            wash(.036*i, 1.15, f*5, f*5.4, .125, .24, p, 27)
        if name in ['Harvest','Drain']:
            rush(.05, .73, .133, True)
            impact(.644, 48, .85)
            bubbles(.52, .45, 76, .119, 236)
        else:
            impact(.048, base, .76)
            rush(0, .89, .268)
            grit(.1, .71, 43, 428, .33)
    elif name in ['Iron','Bash','Ward']:
        pitch = dict(Iron=296, Bash=184, Ward=452)[name]
        rush(0, .2, .2, True)
        impact(.112, 52, .94)
        for i, k in enumerate([1, 1.41, 2.077, 3.17]):
            glass(.115+.013*i, pitch*k, .22/(1+i*.36), 1.3 if name!='Bash' else .45, (-1)**i*.4)
        grit(.105, .52, 48, 1220, .29)
        if name=='Bash':
            impact(.186, 84, .89)
    elif name=='Time':
        rush(0, .81, .13, True)
        for i in range(11):
            u = i/11
            start = .93*(1-(1-u)**1.6)
            glass(start, 865 if i%2 else 1153, .27, .12, .56*np.sin(TAU*u))
            tone(start, .093, 548, 139, .41, 6, grit=1.31)
        impact(.93, 58, .69)
        glass(.932, 432, .25, 1.21, 0)
        bubbles(1.08, .36, 17, .082, 710)
    elif name in ['Life','Prayer','Focus','Charge']:
        f = dict(Life=330, Prayer=262, Focus=392, Charge=196)[name]
        if name=='Charge':
            rush(0, .41, .15, True)
            tone(0, .63, 91, 233, .29, .72, 0, 1.6, .16, .32)
            tone(.11, .48, 335, 589, .074, 1, .3, 1, .11)
        else:
            rush(0, .51, .084, True)
            impact(.127, f/5, .41)
            for i, k in enumerate([1, 1.5, 2, 2.5, 3, 4]):
                t = .075+i*(.083 if name=='Life' else .053)
                glass(t, f*k, .175/(1+.21*i), 1.28, .58*(-1)**i)
                tone(t, 1.72, f*k*.985, f*k, .115, 2.9, .48*(-1)**(i+1), 5, .19)
            wash(.14, 1.19, 2800, 9100, .062, .37, rough=41)
    else:
        raise ValueError(name)


def finish(y):
    # Decorrelated reflections and short diffuse tail, with a mono-compatible dry centre.
    t = unit(.98)
    mono = y.mean(axis=1)
    for ch in range(2):
        ir = noise(t, 150, 7300)*np.exp(-5.42*t)*np.minimum(1, t/.062)
        ir[t<.023] = 0
        ir *= .56/np.linalg.norm(ir)
        for j, at in enumerate([.043, .085, .135, .215]):
            ir[int((at+.013*ch)*RATE)] += .14*.78**j
        y[:, ch] += signal.fftconvolve(mono, ir)[:len(y)]
    y = signal.sosfilt(signal.butter(2, 32, 'highpass', fs=RATE, output='sos'), y, axis=0)
    y *= .168 / np.sqrt(np.mean(y[:RATE]**2))
    y = .86 * np.tanh(y)
    y[-int(.135*RATE):] *= np.linspace(1, 0, int(.135*RATE))[:, None]
    return y.astype('<f4')


if __name__ == '__main__':
    for name in names:
        rng = np.random.default_rng(sum((j+1)*ord(c) for j, c in enumerate(name)))
        bus = np.zeros((int(RATE*(.71 if name=='Charge' else 2.16)), 2))
        cue(name)
        path = OUT / ('spell'+name+'.ogg')
        subprocess.run(['ffmpeg', '-loglevel', 'error', '-y', '-f', 'f32le', '-ar', str(RATE),
                        '-ac', '2', '-i', '-', '-c:a', 'libvorbis', '-q:a', '5', '-fflags', '+bitexact',
                        str(path)], input=finish(bus).tobytes(), check=True)
        meta = path.with_suffix('.ogg.meta')
        if not meta.exists():
            meta.write_text('fileFormatVersion: 2\nguid: '+uuid.uuid4().hex+'''
AudioImporter:
  externalObjects: {}
  serializedVersion: 8
  defaultSettings:
    serializedVersion: 2
    loadType: 1
    sampleRateSetting: 0
    sampleRateOverride: 32000
    compressionFormat: 1
    quality: 0.8
    conversionMode: 0
    preloadAudioData: 1
  platformSettingOverrides: {}
  forceToMono: 0
  normalize: 0
  loadInBackground: 0
  ambisonic: 0
  3D: 0
  userData:
  assetBundleName:
  assetBundleVariant:
''')
