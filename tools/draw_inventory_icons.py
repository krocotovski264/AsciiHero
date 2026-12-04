"""Generate the inventory sprite sheet from original coloured silhouettes."""
from pathlib import Path
from PIL import Image, ImageDraw, ImageFont

SIZE = 144
ATLAS = Image.new("RGBA", (4 * SIZE, 4 * SIZE))
FONT = ImageFont.truetype("DejaVuSansMono-Bold.ttf", 10)


def icon(index, paint):
    shape = Image.new("RGBA", (SIZE, SIZE))
    paint(ImageDraw.Draw(shape))
    # Sample colour and coverage per character cell. Deposit marks onto
    # transparent pixels, retaining the silhouette's colour and tone.
    samples = shape.convert("RGBa").resize((18, 16), Image.Resampling.BOX).convert("RGBA")
    tile = Image.new("RGBA", shape.size)
    out = ImageDraw.Draw(tile)
    ramp = ".:+*=ox%#@"
    for y in range(16):
        for x in range(18):
            r, g, b, coverage = samples.getpixel((x, y))
            if coverage < 42:
                continue
            luma = (r * .213 + g * .715 + b * .072) / 255
            digit = min(len(ramp) - 1, int((.22 + .78*luma)*coverage/255 * len(ramp)))
            out.text((x * 8 + 4, y * 9 + 4), ramp[digit], font=FONT, anchor="mm",
                     fill=(min(255, r+54), min(255, g+54), min(255, b+54), min(255, coverage+42)))
    ATLAS.paste(tile, ((index % 4) * SIZE, (index // 4) * SIZE))


def journal(d):
    d.rounded_rectangle((24, 20, 118, 124), radius=12, fill="#392f62", outline="#e3b089", width=5)
    d.polygon([(34, 24), (109, 29), (109, 113), (34, 117)], fill="#bf9568")
    d.line([(52, 27), (51, 114)], fill="#835b46", width=8)
    for y in (47, 62, 77, 92):
        d.line([(63,y), (96,y+3)], fill="#593f4f", width=5)


def note(d):
    d.polygon([(35, 18), (111, 28), (103,111), (69,125), (29,111)], fill="#e1bd82", outline="#fff0a6", width=5)
    d.polygon([(69,125),(70,107),(103,111)], fill="#80534e")
    for x, y, length in ((44,47,44),(42,64,46),(42,82,32)):
        d.line([(x,y),(x+length,y+5)], fill="#644549", width=5)


def letter(d):
    d.rounded_rectangle((18,37,127,109), radius=8, fill="#bb9aa4", outline="#efd6bd", width=5)
    d.polygon([(22,42),(72,80),(123,42)], fill="#edc6a9")
    d.line([(21,104),(51,77)], fill="#724c65", width=4)
    d.line([(123,104),(91,77)], fill="#724c65", width=4)
    d.ellipse((60,65,84,89), fill="#a83756", outline="#f27f86", width=3)


def helmet(d):
    d.polygon([(25,56),(38,34),(68,22),(99,32),(118,54),(114,98),(86,118),(60,110),(30,99)], fill="#7694b0", outline="#d1dce5", width=5)
    d.polygon([(69,27),(105,44),(112,65),(77,60),(38,66),(40,47)], fill="#bbc6d9")
    d.polygon([(35,69),(68,72),(102,65),(108,86),(86,107),(53,101),(35,90)], fill="#28354d")
    d.line([(84,74),(87,100)], fill="#dae4ea", width=9)


def jewels(d):
    d.polygon([(27,64),(56,40),(84,57),(113,40),(128,58),(112,94),(76,111),(54,99)], fill="#b28b4d", outline="#f1d275", width=5)
    for x,y,c in ((54,62,"#e06283"),(103,64,"#779cf3"),(76,88,"#37bcac")):
        d.polygon([(x,y-16),(x+15,y),(x,y+17),(x-15,y)], fill=c, outline="#fff0ca", width=3)


def bottle(d):
    d.rounded_rectangle((55,19,90,42), radius=5, fill="#d3a070")
    d.polygon([(56,40),(90,40),(90,56),(108,78),(105,115),(43,122),(35,105),(39,78),(56,55)], fill="#8f5446", outline="#e6ab8b", width=5)
    d.polygon([(42,85),(64,74),(98,87),(96,110),(46,115)], fill="#f3a156")
    d.line([(51,75),(46,95)], fill="#ecddbf", width=7)


def trinket(d):
    d.ellipse((54,18,89,53), outline="#d49670", width=8)
    d.polygon([(70,39),(111,64),(106,99),(72,124),(37,101),(35,64)], fill="#c08070", outline="#eed399", width=5)
    d.polygon([(72,58),(95,75),(85,102),(59,102),(49,75)], fill="#535c79", outline="#fcedb7", width=5)
    d.ellipse((65,72,80,87), fill="#dab799")


def skull(d):
    d.ellipse((29,21,115,98), fill="#c3b9ab", outline="#f4eee3", width=5)
    d.rounded_rectangle((47,78,97,124), radius=9, fill="#d6c5a9")
    for r in ((42,54,67,80),(79,54,104,80)):
        d.ellipse(r, fill="#39344b")
    d.polygon([(72,72),(80,94),(63,94)], fill="#655969")
    for x in (58,72,86):
        d.line([(x,101),(x,119)], fill="#716574", width=4)


def fish(d, back, belly, length, depth, fin, marks):
    x, y = 41, 72
    d.polygon([(x+3,y-8),(15,y-30),(18,y),(15,y+30),(x+3,y+8)], fill=fin)
    d.polygon([(53,y-10),(74,y-depth-11),(89,y-depth+2),(99,y-8)], fill=fin)
    d.ellipse((x-6,y-depth,x+length,y+depth), fill=back, outline=belly, width=4)
    d.arc((x-8,y-depth,x+length,y+depth), 0, 170, fill=belly, width=8)
    d.polygon([(67,78),(82,84),(66,101),(56,86)], fill=fin)
    for i in range(marks):
        cx=56+i*11
        d.line([(cx,y-depth+6),(cx+4,y+2)], fill=belly if marks == 3 else fin, width=4)
    d.ellipse((x+length-18,62,x+length-7,71),fill="#232839",outline="#f0ebc1",width=2)


for i, fn in enumerate((journal, note, letter, helmet, jewels, bottle, trinket, skull)):
    icon(i, fn)
for i, args in enumerate((
        ("#91b5c5","#f3dfc5",69,20,"#c14e66",0),
        ("#829d53","#d8d78e",69,25,"#b57145",4),
        ("#879665","#d8b27f",74,25,"#667857",2),
        ("#83a47a","#edf0bb",89,14,"#788d43",3),
        ("#df9f45","#fff09c",80,27,"#cf6c37",4))):
    icon(8+i, lambda d: fish(d, *args))
icon(13, lambda d: d.rounded_rectangle((36,36,108,108), radius=15, outline="#ada6b9", width=9))
ATLAS.save(Path(__file__).resolve().parents[1] / "Unity/Assets/Resources/Inventory/icons.png", optimize=True)
