"""Offline stereo spell mixes. Game builds use the baked OGGs and never run this.
Usage: python Unity/ci/spell_audio.py /path/to/unpacked-packs [cue ...]
Requires numpy, scipy, ffmpeg with libvorbis. Supply these unmodified packs under
the indicated subdirectories (nested folders are fine). Attribution and license
links are also in the game's developer screen. All clips are edited and layered.

jc   JC Sounds, Fantasy SFX Pack Vol 1 (CC BY 4.0)
     https://opengameart.org/content/jc-sounds-fantasy-sfx-pack-vol-1
gq   Gregor Quendel, Free Cinematic Sound Effects (CC BY 4.0)
     https://opengameart.org/content/free-cinematic-sound-effects
sp   SpritePilot, Magic WAV set (CC0)
     https://spritepilot.com/free-game-assets/sound-effects/magic
spl  ezwa, edited by qubodup, 6 Short water splashes (CC0)
     https://opengameart.org/content/6-short-water-splashes
https://creativecommons.org/licenses/by/4.0/
https://creativecommons.org/publicdomain/zero/1.0/
"""
from pathlib import Path
from functools import lru_cache
import sys
import subprocess
import uuid
import numpy as np
from scipy import signal

SR = 44100
OUT = Path(__file__).resolve().parents[1] / 'Assets/Resources/Sounds'

# Fragments are unique within each pack. No mixing or filtering on the phone.
assets = {
    'jc': dict(fire='Fireball Launch_01', burst='Fireball Impact_02', flame='Fireball_Hold',
               ignite='Fireball_Buildup', flare='Fireball Launch_03', blaze='Fireball Impact_01',
               voltage='Electric Spell_Buildup', arc='Electric Spell_Launch_02',
               bolt='Electric Spell_Hit_01', spark='Electric Spell_Hit_03',
               drain='Mana Drain_Start', leech='Mana Drain_End', chant='Dark Necromancy',
               chimeheal='Healing Chime_01', sacred='Healing Chime_02', shield='Shield_Activation_01',
               armour='Shield_Activation_02', inward='Teleport_In', outward='Teleport_Out',
               frost='Ice Spell_Buildup', shard='Projectile_Impact_01', shatter='Projectile_Impact_03',
               ice='Projectile_Launch_01', spear='Projectile_Launch_03',
               clang='Heavy Sword_Hit_Metal_02', draw='Bow_Arrow_Draw_02', snap='Bow_Arrow_Shoot_01',
               slash='Dagger_Swing_03', frostbed='Ice Spell_Hold', fizz='Electric Spell_Hold',
               feast='Mana Drain_Mid', nova='Fireball Impact_03', shard2='Projectile_Impact_02'),
    'gq': dict(boom='Impacts - Complex', airy='Burst Evolving', sizzle='Short - Swoosh',
               gale='Winds - Swoosh', ripple='Glitch Ripples', crystal='Ice - Sequences 01',
               crack='Ice - Sequences 02', crush='Ice - Sequences 15', strike='Elements - Impact',
               lock='Elements - Mechanism', gears='Sequences - Mechanisms', wood='Creaking',
               leaf='Plastic - Elements - Sfx', rip='Ripping', splash='Liquid',
               gravel='Rocks - Sequences 02', boulder='Rocks - Sequences 24', grind='Rocks - Elements',
               chime='AlienChime', ripple2='Aquapur', aura='Bowl_Cybin',
               whip='Chaoswhip', bells='PrettyScape', ghost='Noids',
               fall='Gourd_Scramble', pop='Science_07', polar='Harmonic - 018', choir='Harmonic - 008',
               blizzard='Wind - 001', abyss='Subcycle', swell='SolarWind', wraith='Summon_01'),
    'sp': {k:k+'.wav' for k in ('spell-cast','wind-spell','curse','buff','debuff','heal',
                                'lightning','portal','magic-shield','earth-spell','potion',
                                'poison','summon','fireball','teleport')},
    'spl': {f'drop{i}':f'splash-0{i}' for i in [1,3,4,6]}
}


def index_files(root):
    paths = {}
    for folder, table in assets.items():
        files = [p for p in (root/folder).rglob('*') if p.suffix in ('.wav','.flac','.mp3') and not p.name.startswith('.')]
        for key, fragment in table.items():
            found = [p for p in files if (p.name==fragment if folder=='sp' else fragment in p.name)]
            if len(found)!=1:
                raise ValueError((folder, fragment, found))
            if key in paths:
                raise ValueError(key)
            paths[key]=found[0]
    return paths


# Entries: source, delay, relative dB, speed, source offset, duration, pan.
# Negative speed reverses only the selected excerpt.
# Bass accents: delay, final pitch, level, length. Times match CastSurface.
cues = {
 'Gravity': ([
    ('outward',0,-2,1.81,.06,.22), ('bolt',.184,-5,1.46,0,.26),
    ('wraith',.175,-6,-1.4,.15,.52), ('inward',.185,-3,-1.04,0,.508),
    ('swell',.246,-5,1.12,.35,.42), ('abyss',.23,-4,1.14,1,.45),
    ('strike',.773,0,.74), ('nova',.782,-2,.68), ('crack',.823,-5,.81,0,.82,.39),
    ('boulder',.878,-7,.67,.33,1.34,-.36), ('polar',.94,-14,1.4,.2,1.7)],
    [(.188,75,.38,.28),(.78,43,.93,1.33),(.89,62,.45,.6)]),
 'Fire': ([
    ('fire',0,0,1.18,.16,.4), ('flame',.05,-6,-.88,.18,.27),
    ('nova',.287,-1,.91), ('boom',.299,0,.77), ('airy',.32,-5,.85,.21,1.49),
    ('flame',.46,-5,1.32,.19,1.83,.21), ('sizzle',.63,-9,.76,.08,1.4,-.23)],
    [(.032,86,.33,.31),(.292,48,.85,1.3)]),
 'Water': ([
    ('drop1',0,-1,.55), ('splash',.04,-3,.72), ('drop4',.16,-5,.73,0,.55,-.4),
    ('shard',.37,-2,.87), ('frostbed',.41,-5,1.23,.13,.68), ('blizzard',.42,-7,1.42,.3,.76),
    ('crystal',.482,-4,1.12,.03,.64,.4), ('shard2',.957,0,.79),
    ('shatter',1.045,-1,1.17,0,1.46,-.39), ('crack',1.14,-4,.82,.01,1.08,.41),
    ('drop6',1.54,-8,1.33), ('polar',1.15,-15,2.1,1.34,1.49)],
    [(.071,86,.32,.38),(.39,63,.51,.55),(.966,49,.73,.92)]),
 'Wind': ([
    ('spell-cast',0,-2,1.67,.17,.74,-.45), ('wind-spell',.077,0,1.46,.08,.91,.46),
    ('gale',.11,-6,1.8,.18,.84), ('whip',.097,-9,1.13,.14,.59)],
    [(.14,77,.49,.43)]),
 'Tempest': ([
    ('wind-spell',0,0,.85,0,1.64,-.14), ('lightning',.636,0,.76,0,1.84),
    ('gale',.04,-4,.84,.76,1.41,.4), ('spell-cast',.43,-3,.92,0,1.21,-.5),
    ('spark',.643,-2,.76), ('bolt',.901,-3,.97), ('blizzard',0,-3,.92,1,1.97), ('airy',.75,-6,1.41,.12,1.03)],
    [(.145,63,.43,.47),(.65,46,.86,1.17),(.9,58,.38,.6)]),
 'Star': ([
    ('spear',0,-3,1.53), ('boom',.132,-1,1.21), ('strike',.20,-3,1.43),
    ('crush',.26,-3,1.11,0,1.17), ('bells',.183,-10,1.14,0,1.24),
    ('gravel',.26,-7,1.04,.52,.86,.33)],
    [(.14,52,.73,.77),(.271,69,.5,.75)]),
 'Shock': ([
    ('arc',0,-1,1.58,.1), ('bolt',.04,-3,.97,0,.51,-.47),
    ('spark',.184,-2,1.2,0,.63,.46), ('lightning',.179,-1,1.04),
    ('voltage',.056,-5,1.61,.12,.58), ('ripple2',.27,-8,1.43,.2,.46)],
    [(.064,81,.5,.39),(.208,49,.7,.98)]),
 'Stone': ([
    ('boulder',0,-2,1.2,.11,1.96), ('earth-spell',.052,0,.8), ('gravel',.125,-1,.73,0,1.54),
    ('crush',.11,-3,.69,0,.81), ('strike',.254,-2,.62), ('boom',.261,-4,.76), ('grind',.31,-7,.88,.53,1.2)],
    [(.074,76,.41,.29),(.26,46,.83,1.42)]),
 'Ward': ([
    ('inward',0,-3,1.52,0,.44), ('drop4',.012,-4,.72), ('armour',.27,-1,1.05),
    ('magic-shield',.32,-5,.69), ('drop6',.345,-3,.49), ('choir',.5,-8,1.28,.8,1.11),
    ('shield',1.17,-6,-1.7,.1,.56), ('drop3',1.434,-5,.86)],
    [(.049,76,.5,.28),(.313,52,.73,.93),(1.44,78,.4,.46)]),
 'Harvest': ([
    ('chant',0,-2,1.12,.34,1.45), ('curse',0,-2,1.25,0,1.25),
    ('drain',.326,-2,1.26), ('leech',.63,-3,.79), ('ghost',.54,-8,-1.1,0,.74),
    ('portal',.33,-5,1.33,.4,1.46)],[(.65,46,.71,1.03)]),
 'Life': ([
    ('heal',0,-3,1), ('chimeheal',0,0,1.82,.74,2.1), ('drop3',.137,-10,1.24),
    ('bells',.19,-9,.76,0,1.54), ('buff',.22,-9,.7)],[(.173,82,.35,.77)]),
 'Time': ([
    ('gears',0,-3,1.6,.01,1.04), ('inward',.85,-5,.95), ('fall',.932,-1,1.35),
    ('teleport',.121,-4,-1.22,.21,.79), ('chime',.88,-9,.7,0,1.38)]
    + [('lock',.93*(1-(1-i/11)**1.6),-1-i*.47,1.21+i*.095,.022,.091,(-1)**i*.52) for i in range(11)],
    [(.934,55,.74,.87)]),
 'Vines': ([
    ('wood',0,0,.97,0,1.4), ('rip',.127,-5,1.53,.1,.58,-.34),
    ('grind',.13,-1,1.31,.23,1.33), ('leaf',.258,-2,.85), ('earth-spell',.08,-7,.82)],
    [(.117,78,.52,.75)]),
 'Dread': ([
    ('chant',0,0,.81,2.09,1.77), ('curse',0,-2,.84,.1,1.54),
    ('ghost',.07,-5,.83), ('slash',0,-2,.69), ('feast',.247,-2,.63,.1,1.43), ('wraith',.64,-9,.79,.43,1.2), ('aura',.012,-8,.77,.71,1.46)],[(.129,42,.69,1.27)]),
 'Iron': ([
    ('armour',0,0,1.27,.063), ('strike',.167,-1,1.14), ('gears',.232,-5,1.56,0,.6),
    ('magic-shield',.137,-9,.55)],[(.178,68,.71,.83)]),
 'Bash': ([
    ('airy',0,-4,2.09,.49,.67), ('strike',.095,0,1.05), ('wood',.146,-6,1.48),
    ('boulder',.094,-4,1.16,.65,.82)],[(.102,59,.84,.72)]),
 'Focus': ([
    ('summon',0,0,1.6,.43), ('buff',.005,-5,1.12), ('shield',.045,-5,1.54,.18),
    ('heal',.209,-8,1.21,.18,1.2)],[(.14,98,.32,.51)]),
 'Haste': ([
    ('spell-cast',0,0,1.56,.12,.72,-.29), ('teleport',.03,-4,1.73,.26,.81,.39),
    ('buff',.144,-4,.91), ('outward',.173,-9,1.29)],[(.091,96,.37,.47)]),
 'Judgement': ([
    ('sacred',0,-2,1.84,1.21), ('lightning',.027,-3,1.25), ('armour',.017,-2,1.32,.19),
    ('boom',.117,-2,1.51), ('heal',.14,-8,1.03)],[(.068,53,.71,1.03)]),
 'Frenzy': ([
    ('bolt',0,-4,.61), ('chant',0,-4,1.51,1.2,1.16), ('rip',.076,-3,1.29,.3,.81),
    ('blaze',.072,0,1.28), ('ripple',.145,-6,1.49,.53,.86)],
    [(.08,71,.66,.68),(.385,62,.44,.55)]),
 'Prayer': ([
    ('heal',0,0,.8), ('summon',0,-4,1.22,.24), ('sacred',.036,-3,1.19,1.32),
    ('aura',.15,-12,.89,.34,1.68)],[(.19,66,.37,1.01)]),
 'Veil': ([
    ('ghost',0,-2,1.17), ('debuff',0,-1,.82), ('wind-spell',.055,-4,-.79,.09,1.29),
    ('portal',.25,-6,1.8,1.02,1.33)],[(.076,72,.4,.73)]),
 'Snare': ([
    ('lock',0,-4,.8,0,.34), ('grind',.021,-1,1.48,.65,1.06),
    ('wood',.112,0,1.34,.14,1.35), ('leaf',.23,-5,1.12), ('rip',.146,-8,.91,0,.72)],
    [(.16,69,.58,.79)]),
 'Ambush': ([
    ('outward',0,-2,.78), ('whip',.004,0,.78,0,1.2), ('ghost',.08,-5,1.29),
    ('spell-cast',.029,-4,1.46,.2)],[(.084,59,.58,.64)]),
 'Roar': ([
    ('chant',0,0,.55,1.08,1.41), ('aura',0,-3,.68,.26,1.18), ('boulder',.07,-1,.72,.5,1.52),
    ('gale',0,-7,.85,.82,1.28), ('grind',.04,-4,.67,0,1.01)],
    [(.078,48,.72,1.15),(.282,58,.38,.69)]),
 'Thorns': ([
    ('crush',.065,-2,1.18,0,.83), ('wood',.128,-2,1.44,.35,1.24),
    ('leaf',.015,0,.98), ('spear',.075,-7,1.23), ('gravel',.12,-6,1.27,.29,1.14)],
    [(.095,62,.56,.83)]),
 'Fury': ([
    ('ignite',0,0,1.45,.19), ('blaze',.161,-2,1.21), ('chant',.07,-5,.87,3.8,1.34),
    ('sizzle',.018,-2,1.26,.14), ('flame',.27,-8,.68,.61,1.07)],[(.2,61,.64,.91)]),
 'Hunt': ([
    ('wind-spell',0,-1,1.67,.17), ('leaf',.053,-3,.76), ('buff',.12,-6,.79),
    ('heal',.13,-7,1.5), ('summon',.025,-3,1.36,.41)],[(.158,86,.49,.76)]),
 'Bone': ([
    ('crush',.021,0,.85,0,1.09), ('wood',.117,-1,1.28,.01,.68),
    ('shard',.174,-4,.58), ('chant',.023,-6,1.22,.5,1.44), ('gravel',.29,-6,.82,.24,.89)],
    [(.09,54,.71,.95)]),
 'Drain': ([
    ('drain',0,-1,1.53,.21), ('portal',0,-3,1.32,.35,1.55),
    ('leech',.48,0,1.26), ('drop6',.475,-6,.72), ('curse',.112,-4,1.06,0,1.19)],
    [(.516,58,.69,.92)]),
 'Torrent': ([
    ('flare',0,0,1.48,.15), ('airy',.016,-2,1.45,.1,1.37), ('burst',.164,-2,.79),
    ('gale',.02,-4,1.13,1.28,1.26), ('boom',.278,-1,1.36), ('flame',.38,-8,.94,0,1.09)],
    [(.163,55,.66,.71),(.337,45,.55,.92)]),
 'Steam': ([
    ('frost',0,-3,1.4,.16), ('gale',.05,-2,1.43,.2,1.46), ('sizzle',.015,0,1.35,.07),
    ('drop6',.153,-5,.99), ('debuff',.132,-7,.88)],[(.13,77,.49,.65)]),
 'Mud': ([
    ('earth-spell',0,0,.94), ('drop1',.04,-2,.52), ('poison',.146,-5,.65),
    ('gravel',.193,-3,.72,.33,1.44), ('splash',.27,-4,.7)],[(.146,48,.64,.96)]),
 'Ember': ([('flare',0,-2,1.54,.26),('sizzle',.019,0,1.51,.19),('flame',.23,-4,.86,0,1.04)],[(.107,65,.48,.57)]),
 'Wisp': ([('drop3',0,-4,.84),('splash',0,-1,1.24),('heal',.14,-6,1.23),('spell-cast',0,-2,1.15,.095)],[(.117,72,.38,.52)]),
 'Charge': ([('summon',0,0,1.58,.26,.74),('heal',.02,-10,1.26,.01,.71)],[]),
 'ChargeFire': ([('ignite',0,0,1.42,.125,.74),('airy',0,-2,1.61,.15,.74)],[]),
 'ChargeWater': ([('frost',0,-2,1.51,.071,.74),('drop4',0,-5,1.42,.05,.74),('summon',0,-4,1.61,.36,.74)],[]),
 'ChargeWind': ([('wind-spell',0,0,-1.45,.26,.74),('spell-cast',0,-4,1.52,.04,.74)],[]),
 'ChargeEarth': ([('grind',0,-3,.98,.22,.74),('earth-spell',0,0,-1.42,.15,.74)],[]),
 'ChargeDark': ([('curse',0,-3,.92,.19,.74),('chant',0,0,-1.23,1.18,.74),('portal',0,-3,1.45,.07,.74)],[]),
 'ChargeArc': ([('voltage',0,-2,1.85,.024,.74),('teleport',0,0,1.49,.18,.74)],[])
}


@lru_cache(None)
def decode(path):
    data = subprocess.check_output(['ffmpeg','-loglevel','error','-i',str(path),'-t','8',
                                    '-ac','2','-ar',str(SR),'-f','f32le','-'])
    return np.frombuffer(data,'<f4').reshape(-1,2)


def band(x, lo, hi):
    return signal.sosfilt(signal.butter(2,[lo,hi],fs=SR,btype='bandpass',output='sos'),x,axis=0)


def peak_rms(x):
    # 100 ms window keeps isolated transients from overpowering sustained beds.
    hop = SR//20
    a = np.pad(x,((0,hop-len(x)%hop),(0,0))).reshape(-1,hop,2)
    return np.sqrt(np.convolve(np.mean(a*a,axis=(1,2)),[.5,.5]).max())


def mix_layer(bus, key, at, db, speed=1, offset=0, duration=2.4, pan=0):
    source = decode(files[key])
    ix = round(at*SR)
    start = round(offset*SR)
    chunk = source[start:start+round(duration*abs(speed)*SR)]
    if speed<0:
        chunk=chunk[::-1]
    y = signal.resample_poly(chunk,100,round(100*abs(speed)),axis=0)[:len(bus)-ix]
    y = band(y,43,15700)
    t = np.arange(len(y))/SR
    y *= np.clip(np.minimum(t/.002,(t[-1]-t)/min(duration*.19,.21)),0,1)[:,None]
    level = peak_rms(y)
    if level<1e-6:
        raise ValueError(key)
    y *= .16 * 10**(db/20)/level
    bus[ix:ix+len(y)] += np.sqrt([1-pan,1+pan])*y


# Follow-up transients and gestures. The delays line up with the second
# front, closure of the trap, receding wind, return of the souls, etc.
scenes = {
 'Wind': [('slash',.05,-2,.83,0,.32,-.51), ('snap',.28,-4,.71,0,.58,.54), ('blizzard',.32,-8,1.36,1.2,.96)],
 'Star': [('polar',.02,-7,1.22,.13,1.95), ('shard2',.78,-3,1.08), ('crystal',.89,-4,1.24,.19,.84,.42)],
 'Shock': [('fizz',.02,-5,1.5,.4,.61), ('spark',.496,-2,.82,.03,.81), ('bolt',.565,-6,1.53,0,.43,-.5)],
 'Stone': [('gravel',.76,-4,1.09,.54,1.45,.38), ('boulder',.985,-5,1.49,.6,1.03,-.52)],
 'Harvest': [('slash',.033,-2,.58), ('feast',.15,-5,-.83,.52,.67), ('leech',1.013,-2,1.42), ('ghost',1.05,-8,.64,.02,1.5)],
 'Life': [('choir',.07,-5,1.38,.73,2.02), ('drop6',.57,-6,1.68), ('sacred',.68,-4,1.77,.68,1.95)],
 'Time': [('swell',.37,-6,1.83,.04,.57), ('lock',.93,-1,.68,.01,.46), ('polar',.967,-7,.83,1.5,1.39)],
 'Vines': [('draw',.084,-6,.86), ('wood',.524,-3,.75,.42,1.11), ('leaf',.92,-4,1.26,.04,.89,.41)],
 'Iron': [('clang',.205,0,.87), ('lock',.47,-3,.77,.04,.49,.21), ('clang',.65,-7,1.24,.12,.43,-.27)],
 'Bash': [('slash',0,-2,.62), ('strike',.269,-2,.82), ('gravel',.48,-6,1.48,.3,.85,.33)],
 'Focus': [('inward',0,-3,-1.67,.04,.52), ('chimeheal',.54,-3,1.29,.7,1.83), ('polar',.61,-7,.89,1.68,1.42)],
 'Haste': [('whip',.067,-4,1.34,.1,.52,-.65), ('slash',.324,-3,.98,0,.76,.59), ('gale',.46,-9,1.21,.43,.73)],
 'Judgement': [('polar',0,-6,1.79,1,2.39), ('strike',.12,-4,.82), ('sacred',.646,-4,1.46,.74,2.11)],
 'Frenzy': [('snap',.35,-4,.77), ('bolt',.572,-3,.98), ('chant',.42,-7,1.24,2.1,1.66)],
 'Prayer': [('choir',.02,-4,.88,2,2.68), ('chimeheal',.49,-4,1.53,.1,1.98)],
 'Veil': [('feast',.07,-6,.77,.3,1.27), ('blizzard',.33,-5,-1.31,2,1.01), ('inward',1.04,-4,1.54)],
 'Snare': [('draw',.014,-3,1.48), ('snap',.567,-1,.72), ('lock',.612,-3,.93,0,.45), ('leaf',.86,-7,1.61)],
 'Ambush': [('draw',0,-5,1.57), ('snap',.382,-2,.84), ('slash',.464,-3,.61,.05,.79,.54)],
 'Roar': [('feast',0,-4,.51,.24,1.54), ('wraith',.16,-6,.57,.53,1.27), ('boom',.426,-5,.68)],
 'Thorns': [('snap',.086,-3,1.31,0,.51,-.47), ('rip',.349,-3,.83,0,.62,.56), ('wood',.78,-7,.76,.16,.94)],
 'Fury': [('nova',.205,-4,1.24), ('flare',.628,-3,.79,.1,.76), ('flame',.61,-6,.71,1.71,1.68)],
 'Hunt': [('draw',0,-3,1.22), ('snap',.433,-3,1.29), ('leaf',.6,-7,.87,.23,1.09)],
 'Bone': [('shard2',.23,-3,.74), ('grind',.68,-5,1.25,.25,1.3), ('chant',.641,-7,.76,1.19,1.67)],
 'Drain': [('feast',.12,-2,1.23,.62,.91), ('drop4',.86,-4,.65), ('leech',1.016,-3,.71)],
 'Torrent': [('gale',.28,-4,.73,.1,1.61), ('nova',.64,-3,.82), ('sizzle',.84,-5,.96,.08,1.43)],
 'Steam': [('drop1',.038,-3,.67), ('frostbed',.273,-5,1.63,.37,.87), ('sizzle',.56,-4,.86,.27,1.24)],
 'Mud': [('drop6',.32,-3,.47), ('grind',.426,-4,.73,.59,1.52), ('drop3',.821,-3,.61,.1,.86,.41)],
 'Ember': [('burst',.164,-3,1.62), ('flame',.44,-6,1.34,.32,.87)],
 'Wisp': [('ice',.04,-3,1.74), ('drop4',.41,-4,1.19), ('polar',.314,-9,1.81,.6,1.01)],
 'Charge': [('choir',0,-3,1.12,.48,.74)],
 'ChargeFire': [('flame',0,-3,-1.2,1.13,.72)],
 'ChargeWater': [('frostbed',0,-3,1.35,.9,.74)],
 'ChargeWind': [('blizzard',0,-3,-1.21,.29,.74)],
 'ChargeEarth': [('gravel',0,-3,-.88,1.21,.73)],
 'ChargeDark': [('feast',0,-3,-1.47,.56,.74)],
 'ChargeArc': [('swell',0,-4,1.62,.24,.71)]
}


def detail(bus, name, charge):
    rng = np.random.default_rng(128+list(cues).index(name))
    t = np.arange(len(bus))/SR
    if charge:
        # Gather into the centre as the grip tightens.
        sweep = np.clip(t/.59,0,1)
        bus *= (.29+.93*sweep[:,None]) * np.sqrt(1+np.outer(.62*np.sin(t*11)*(1-sweep),[1,-1]))
        f = [174,97,255,353,74,68,146][list(cues).index(name)-35]
        phase=2*np.pi*f*(t+.52*t*t)
        bus += (.062*sweep*(np.sin(phase)+.47*np.sin(phase*2.013)))[:,None]
        return
    # A pitch-bending bank of breath formants, layered with the recorded choir.
    dark = {'Harvest':.25,'Dread':.16,'Roar':.07,'Drain':.31,'Bone':.57,'Ambush':.09}
    if name in dark:
        x=t-dark[name]
        f=62 if name=='Roar' else 104 if name=='Ambush' else 82
        phase=2*np.pi*f*(x-.112*x*x+.003*np.sin(x*27))
        breath=rng.normal(size=len(x))
        throat=breath*.36+np.tanh(3*np.sin(phase))*np.cos(phase*.5)
        for k, vowel in enumerate(((620,1260,2540),(330,890,2180),(460,1580,3240))):
            a=np.exp(-((x-.14-k*.377)/.212)**2)
            v=sum(band(throat,.9*b,1.1*b) for b in vowel)
            v+=.32*band(breath,2700,6100)
            bus+=np.outer(a*v*(.071/(.01+np.std(v))),[1.21-.25*k,.71+.25*k])
    # Irregular ballistic debris, pitched droplets and cooling embers.
    for family, group, at, n in [
        ('ash','Fire Fury Torrent Ember Frenzy',.37,63),
        ('glass','Water Star Shock Time Iron Ward',.95 if name in ['Water','Time','Ward'] else .5,26),
        ('water','Water Ward Mud Steam Wisp Drain',.46,25),
        ('rock','Stone Mud Snare Vines Bone Thorns Bash',.47,44)]:
        if name not in group.split():
            continue
        for _ in range(n):
            age=rng.uniform(0,1.39)
            i=int((at+age)*SR)
            u=t[:min(len(t)-i,SR//3)]
            f=rng.uniform(.68,1.67)
            if family=='glass':
                w=2*np.pi*1740*f*u
                y=(np.sin(w)+.31*np.sin(2.71*w))*np.exp(-u*35)
            elif family=='water':
                y=np.sin(2*np.pi*490*f*u*(1+12*u))*np.exp(-u*52)
            else:
                y=band(rng.normal(size=len(u)),190*f,1460*f)
                y*=np.exp(-u*(260 if family=='ash' else 61))*4.1
            g=rng.uniform(-.91,.91)
            v=(.034 if family=='glass' else .073)*rng.uniform(.28,1)*np.exp(-age*.91)
            bus[i:i+len(u)] += np.outer(y*np.minimum(1,u*1900)*v,np.sqrt([1-g,1+g]))
    # Very short late harmonies answer the flash instead of a continuous pad.
    for key,notes in {'Life':[523,784,1046], 'Prayer':[293,440,587], 'Focus':[392,784],
                      'Hunt':[440,659], 'Judgement':[220,440,660], 'Star':[784,1175]}.items():
        if name!=key:
            continue
        for j,f in enumerate(notes):
            u=np.maximum(0,t-.27-j*.183)
            phase=2*np.pi*f*u
            voice=(np.sin(phase)+.33*np.sin(phase*2.009)+.13*np.sin(phase*4.11))
            bus+=np.outer(.068*voice*np.minimum(1,63*u)*np.exp(-u*2.75),[1.24-.24*j,.76+.24*j])


def bounce(name):
    layers, beats = cues[name]
    charge = name.startswith('Charge')
    bus = np.zeros((round((.74 if charge else 2.85)*SR),2))
    for layer in layers:
        mix_layer(bus,*layer)
    # Keep the attack and the settling material separate. Late detail has
    # its own panorama, leaving the listener a gap before a second impact.
    scene = scenes.get(name)
    if scene:
        bus *= .72
        for layer in scene:
            mix_layer(bus,*layer)
    detail(bus, name, charge)
    # Early reflections with a short, dark stereo tail. Leave the low accents dry.
    mono = band(bus.mean(axis=1),230,6100)
    rng = np.random.default_rng(411)
    t = np.arange(round((.68 if charge else 1.36)*SR))/SR
    for ch in range(2):
        ir = rng.normal(size=t.size)*np.exp((-8 if charge else -4.8)*t)*np.minimum(1,t/.051)
        ir[t<.026]=0
        ir *= .32/np.linalg.norm(ir)
        ir[int(SR*(.04+ch*.017))]+=.121
        ir[int(SR*(.126-ch*.016))]+=.072
        bus[:,ch] += signal.fftconvolve(mono,ir)[:len(bus)]
    for at,f,level,d in beats:
        t = np.arange(round(d*SR))/SR
        phase=2*np.pi*f*(t+.034*(1-np.exp(-55*t)))
        sub=np.sin(phase)+.36*np.sin(phase*2)+.21*np.sin(phase*3)
        sub*=level*np.minimum(1,t/.005)*np.exp(-5*t/d)*np.minimum(1,(d-t)/.032)
        i=round(at*SR)
        bus[i:i+len(t)] += sub[:,None]
    if name=='Gravity':
        # Negative space before the implosion, including the reverb return.
        t=np.arange(len(bus))/SR
        bus*=(1-.975*np.clip(np.minimum((t-.615)/.055,(.778-t)/.011),0,1))[:,None]
    bus=band(bus,31,15800)
    # Fold in a saturated mid-bass layer so the impact survives phone playback.
    mono=band(bus.mean(axis=1),38,117)
    bus+=.14*band(np.tanh(mono*5),115,450)[:,None]
    # Smooth excessive glass and hiss peaks, preserve midrange on phone speakers.
    bus-=.22*band(bus,4900,15000)
    t=np.arange(len(bus))/SR
    bus*=np.clip(np.minimum(t/.003,(t[-1]-t)/(.12 if charge else .27)),0,1)[:,None]
    mid=band(bus,155,10000)
    level=peak_rms(bus*.65+mid*.48)
    bus*= (.192 if charge else .264)/level
    out=.87*np.tanh(bus/.87)
    assert np.isfinite(out).all()
    return out.astype('<f4')


if __name__ == '__main__':
    files=index_files(Path(sys.argv[1]))
    for name in sys.argv[2:] or cues:
        path=OUT/('spell'+name+'.ogg')
        subprocess.run(['ffmpeg','-loglevel','error','-y','-f','f32le','-ar',str(SR),'-ac','2','-i','-',
                        '-c:a','libvorbis','-q:a','6','-fflags','+bitexact',str(path)],
                       input=bounce(name).tobytes(),check=True)
        meta=path.with_suffix('.ogg.meta')
        if not meta.exists():
            template=(OUT/'spellCharge.ogg.meta').read_text().splitlines()
            template[1]='guid: '+uuid.uuid4().hex
            meta.write_text('\n'.join(template)+'\n')
        print(name,flush=True)
