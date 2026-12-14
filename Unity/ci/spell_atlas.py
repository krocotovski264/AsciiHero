"""Rebuild SpellInk.png with Python 3, Pillow and numpy. Run with the source
directory as first argument. Filenames are URL basenames, with %20 for spaces.
Sources from OpenGameArt.org, all CC0 1.0, processed into animated density maps.
"""
import io, re, sys, hashlib
from pathlib import Path
from zipfile import ZipFile
from PIL import Image
import numpy as np

sources = {
    # Soluna Software
    'lots-of-game-effects': ('Effect51.png','Effect36.png','Explosion25.png'),
    # para
    'animated-particle-effects-1': ('para_CC0_particlefx-1.zip',),
    'animated-particle-effects-2': ('para_CC0_particlefx-2.zip',),
    # mikodrak
    '2d-spell-effects': ('FX.zip',),
    # Cethiel
    'nature-magic-effect': ('Nature%20Magic%20Effect.zip',),
    'cosmic-time-magic-effect': ('Cosmic%20Time%20-%20Magic%20Effect.zip',),
    'light-magic-effect': ('LightEffects.zip',),
    'fire-wrath-magic-effect': ('Fire%20Wrath%20-%20Magic%20Effect.zip',),
    'earth-impact-magic-effect': ('Earth%20Impact%20-%20Magic%20Effect.zip',),
}
root = Path(sys.argv[1])
# Reproducible inputs, see https://opengameart.org/content/<slug> above.
checks = {'Cosmic%20Time%20-%20Magic%20Effect.zip': 'fcab45aa464adb3cd23306004c126f804cce0bf51ff0dd194baf4ce1fd8938c5',
 'Earth%20Impact%20-%20Magic%20Effect.zip': '242fe462db1a0f74c08f8bb6c52202aa846017b2d73059adbf2cb3d3e701a1b6',
 'Effect36.png': '8aaddae998483f632e0bed3e508af97b44a4f9a11253fbdeb8b6526cafab7311',
 'Effect51.png': '9849e371cf78c28d6c1c297e6eeece230cecefefe2a139233bed0c1e2cfc5f4c',
 'Explosion25.png': '3f4eee14a10a9083b8cf39fcea131cf939dd3149d434ab2125c46eb712a54034',
 'FX.zip': '8d0c09487ab0337867e90333e9c26e455760b31414bf503bedcde94b0cddbc30',
 'Fire%20Wrath%20-%20Magic%20Effect.zip': 'd21ddd244ba1d0b5f2fa50d74d1427dd20695481b24a40dbdd517b8f96ceaf07',
 'LightEffects.zip': '8b8cda8bcbd8b143bea75c5bf9107547204fb05b2fc4d28b9ce9823eea6d5c4b',
 'Nature%20Magic%20Effect.zip': '46f44a30d38b65d55ed1101ce8dc8907e31043958abaf9e2b1894508438815f8',
 'para_CC0_particlefx-1.zip': '5c0be385e907d3c0db99b82be0fae43174b3cfe3a8b45d7734585c685dd1187f',
 'para_CC0_particlefx-2.zip': '469676f3fc08509e4ec824147d179a51a9a71c380a3d0fd142cf8e30355f50f8'}
for slug, files in sources.items():
    for name in files:
        assert hashlib.sha256((root/name).read_bytes()).hexdigest() == checks[name], name

def sheet(name, side=8):
    if name.startswith(('Effect','Explosion')):
        im = Image.open(root/(name+'.png'))
    else:
        group = 1 if name.startswith('particlefx') else 2
        with ZipFile(root/f'para_CC0_particlefx-{group}.zip') as z:
            im = Image.open(io.BytesIO(z.read(name+'.png')))
    w, h = im.width//side, im.height//side
    return [im.crop((x*w,y*h,x*w+w,y*h+h)) for y in range(side) for x in range(side)]

def group(slug, prefix=''):
    with ZipFile(root/sources[slug][0]) as z:
        names = [s for s in z.namelist() if s.endswith('.png') and s.startswith(prefix)
                 and re.search(r'\d+\.png$',s) and 'Preview' not in s]
        names.sort(key=lambda s: int(re.findall(r'\d+',s)[-1]))
        return [Image.open(io.BytesIO(z.read(n))) for n in names]

def fx(i):
    return group('2d-spell-effects',f'fx{i}_')

fire,cosmic,light,earth = [group(n+'-magic-effect') for n in ('fire-wrath','cosmic-time','light','earth-impact')]
nature = [group('nature-magic-effect',f'{i}-') for i in range(4)]
clips = [
    sheet('fire_01c')[:32], sheet('Explosion25',4)[2:], sheet('particlefx_06'),
    sheet('particlefx_02'), sheet('particlefx_14')[6:], sheet('air_bubbles_01'),
    sheet('teleporter_hit'), sheet('teleporter_01'), sheet('Effect51',4)[1:],
    sheet('Effect36',4), fx(1),fx(2),fx(6),fx(7),fx(8),fx(10),
    fire[:5],fire[5:10],fire[10:15],cosmic[5:10],cosmic[20:25],light[5:10],
    light[10:15],light[15:20],earth[:5],earth[10:15],earth[15:20],
    nature[1],nature[2],nature[3],sheet('particlefx_10')[:32],sheet('particlefx_01')
]
# Each channel holds 16 sequences of 16 frames. Keep one exposure and crop
# per sequence, so wisps fade naturally and the centre of motion stays put.
atlas = np.zeros((1024,1024,3),np.uint8)
for idx,frames in enumerate(clips):
    masks = []
    for frame in frames:
        p = np.asarray(frame.convert('RGBA'),dtype=np.float32)/255
        rgb = p[:,:,:3]
        mask = p[:,:,3]*(.26+.38*rgb.max(2)+.36*rgb.mean(2))
        masks.append(mask)
    height,width = np.max([m.shape for m in masks],axis=0)
    for i,m in enumerate(masks):
        h,w = m.shape
        masks[i] = np.pad(m,((height-h,0),((width-w)//2,(width-w+1)//2)))
    masks = np.stack(masks)
    masks /= max(.02,np.percentile(masks[masks>.005],99.7))
    y,x = np.where(masks.max(0)>.045)
    masks = masks[:,y.min():y.max()+1,x.min():x.max()+1]
    row = idx%16
    for j,f in enumerate(np.linspace(0,len(masks)-1,16)):
        lo,hi = int(f),int(np.ceil(f))
        m = masks[lo]+(masks[hi]-masks[lo])*(f-lo)
        m = np.asarray(Image.fromarray(m).resize((60,60),Image.Resampling.LANCZOS))
        v = (np.clip(m,0,1)**.71*255).round().astype(np.uint8)
        atlas[64*row+2:64*row+62,64*j+2:64*j+62,idx//16] = v
out = Path(__file__).resolve().parents[1]/'Assets/Resources/SpellInk.png'
Image.fromarray(atlas).save(out,optimize=True)
