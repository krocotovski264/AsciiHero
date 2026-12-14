"""Typeset the ASCII skills in Spell order. Python 3, Pillow, DejaVu Sans Mono Bold."""
import re
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

# Each cell is an 11 by 7 character terminal. Only printable ASCII.
art = r"""
Dread
  .-===-.
 /::###::\
|#( ) ( )#|
 \#  ^  #/
  |##W##|
  :|V V|:
   '   '

Focus
     |
   .-+-.
 ./  |  \.
<+--(@)--+>
 '\  |  /'
   '-+-'
     |

Shock
  .-/##/
 / /##/  \
( /##/__  )
 |===##/ |
(   /#/   )
 \ /#/  /
   /'

Fire
      )
   . /(
   )/# ) .
  (###/( )
 (##/^###)
  \#( *#/
   '---'

Wind
     .--.
  .-=/  @
=====' .-.
  ----/  @
 ======-.
    .  #)
     '-'

Iron
   /\ /\
 /#V#V#V#\
 |#/^\^/#|
 \V###V#V/
  \#V#V#/
   \#V#/
    'V'

Prayer
  \  |  /
    |#|
  __|#|__
 |###+###|
    |#|
  . |#| .
     V

Gravity
   \ | /
 .-- v --.
( .-===-. )
 >--(@)--<
( '-===-' )
 '-- ^ --'
   / | \

Judgement
     *
  \ |#| /
    |#|
 +==|#|==+
  \ |#| /
    \#/
     V

Life
  .  +  .
   \ | /
.__  *  __.
\##\ | /##/
 '--\|/--'
     |
    / \

Water
      .-.
   .-/#@ )
  /###.-'
 /##/   ~
(##(   .~/
 \##===#/
  '~~~~'

Haste
   \   \
  -#\ -#\
 ==##\ ##\
----#>--##>
 ==##/ ##/
  -#/ -#/
   /   /

Veil
   .  ( .
 (  )  )
  )  .(  )
 /::---::\
(  >   <  )
 '~-. .-~'
    ) (

Snare
  .----.
 /  /\  \
| \/  \/ |
| ><  >< |
 \  \/  /
  '=XX='
   /  \

Ambush
     /\
    /##\
  ./####\.
 /#>   <#\
(#(  v  )#)
 '#\   /#'
   '---'

Roar
 \ .---. /
  /#V#V#\
((|     |))
<<| (@) |>>
((|     |))
  \#^#^#/
 / '---' \

Stone
    \  .
   --\ /
  .  /  .
_/\/#\_/\/_
##/  /: \##
 '  /##\ '
    \  '

Fury
 \   |   /
  \# V #/
   >###<
 <## * ##>
  /#####\
  V \#/ V
     V

Hunt
   () ()
() ## ## ()
##  /\   ##
  ./##\.
 (######)
  \#/\#/
   '  '

Frenzy
   /  /  /
  /# /# /#
 /# /# /#
 #/ #/ #/
#/ #/ #/
' /' /'
  '  '

Bash
     \  |
  ___ \ |
 /###| \*
|####|==#>>
 \###| /*
  --- / |
     /  |

Ward
    .+.
 .-='#'=-.
|# /^^^\ #|
|#|  +  |#|
 \#\___/#/
  \#####/
    'V'

Vines
 \ | # | /
  \| # |/
   \###/
    |#|
  .-/#\-.
 /#/ | \#\
/ /  |  \ \

Thorns
  ^  ^  ^
 /#\/#\/#\
<##\ | /##>
  >--*--<
<##/ | \##>
 \#/\#/\#/
  V  V  V

Harvest
   .----.
 .######*\
/##/  /  '
#/   /
'   /  .
   /  +
  /

Drain
     ^
    /#\
  ./###\.
 >###*###<
  \#####/
   '-#-'
     v

Bone
   .---.
 ./#####\.
(#( )^( )#)
  \#www#/
 >-.   .-<
    >X<
 >-'   '-<

Time
 ========
  \####/
   \::/
    ><
   /  \
  /:##:\
 ========

Star
     ^
  . /#\ .
 __/###\__
<### @ ###>
 --\###/--
  ' \#/ '
     V

Tempest
  .-----.
 /  -==#@)
(##====-'
 '-=###=.
   (##=-'
    '#)
    /'
"""

root = Path(__file__).resolve().parents[1] / 'Assets'
book = (root/'Scripts/ArmourBook.cs').read_text()
spells = re.search(r'enum Spell\s*{([^}]+)}',book)[1].replace(' ','').replace('\n','').split(',')[1:]
colors = re.findall(r'0x([a-f0-9]{6})',(root/'Scripts/GameMagicView.cs').read_text().split('spellColors={')[1].split('};')[0])[1:]
cells = [block.splitlines() for block in art.strip().split('\n\n')]
assert [c[0] for c in cells] == spells and len(cells) == len(colors) == 30
assert len({tuple(c[1:]) for c in cells})==30
size = 192
font = ImageFont.truetype('DejaVuSansMono-Bold.ttf', 27)
atlas = Image.new('RGBA',(size*6,size*5))
draw = ImageDraw.Draw(atlas)
for i, (name,*lines) in enumerate(cells):
    assert len(lines)==7 and all(len(row)<=11 and row.isascii() for row in lines),name
    tint = bytes.fromhex(colors[i])
    left = i%6*size + size//2 - 5*16
    top = i//6*size + size//2 - 3*24
    for r,line in enumerate(lines):
        for c,ch in enumerate(line):
            if ch==' ': continue
            shine = .86 if ch in '@*+' else .56 if ch in '#XW' else .23 if ch not in ".:'-" else .04
            rgb = tuple(round(v+(255-v)*shine) for v in tint)
            # Centre the ink rather than the baseline, so punctuation is visible on mobile.
            x0,y0,x1,y1=font.getbbox(ch)
            x,y=left+c*16-(x0+x1)//2,top+r*24-(y0+y1)//2
            draw.text((x,y),ch,font=font,fill=rgb)
atlas.save(root/'Resources/Armour/SkillIcons.png',optimize=True)
