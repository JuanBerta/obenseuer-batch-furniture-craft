# Builds the 1300x372 Nexus header for Batch Furniture Craft (same look as the ATM Deposit and Pour headers).
# Usage: python make_header.py   (writes header.png next to this script; needs Pillow and the DejaVu fonts)
import os
from PIL import Image, ImageDraw, ImageFont

W, H = 1300, 372
CREAM, ACC, TAN, DARK, RED, GREY = (244, 234, 212), (214, 140, 20), (212, 190, 150), (48, 34, 22), (140, 38, 24), (150, 136, 112)

def font(name, size):
    for d in ("/usr/share/fonts/truetype/dejavu", os.path.join(os.environ.get("WINDIR", "C:/Windows"), "Fonts")):
        p = os.path.join(d, name)
        if os.path.exists(p):
            return ImageFont.truetype(p, size)
    raise SystemExit("Font not found: " + name)

mono = lambda s: font("DejaVuSansMono-Bold.ttf", s)
bold = lambda s: font("DejaVuSans-Bold.ttf", s)

img = Image.new("RGB", (W, H))
d = ImageDraw.Draw(img)
for y in range(H):   # dark background, a little lighter in the middle
    k = 1 - abs(y - H / 2) / (H / 2)
    d.line((0, y, W, y), fill=(int(8 + 21 * k), int(6 + 17 * k), int(4 + 14 * k)))

d.text((46, 58), "O B E N S E U E R", font=mono(21), fill=ACC)
d.text((42, 88), "BATCH FURNITURE", font=mono(50), fill=CREAM)
d.text((42, 142), "CRAFT", font=mono(50), fill=CREAM)
d.line((46, 208, 500, 208), fill=ACC, width=3)
d.text((46, 224), "Several pieces of furniture in one", font=bold(21), fill=CREAM)
d.text((46, 254), "crafting session, in the time of one.", font=bold(21), fill=CREAM)
d.text((46, 310), "BepInEx 6 mod  \u00b7  furniture crafting tables", font=bold(14), fill=GREY)

def row(y, label, note, value):
    d.rectangle((641, y, 1240, y + 48), fill=TAN, outline=(112, 78, 44), width=3)
    d.text((658, y + 13), label, font=mono(20), fill=DARK)
    d.text((830, y + 15), note, font=bold(15), fill=(100, 76, 50))
    d.text((1222 - d.textlength(value, font=mono(20)), y + 13), value, font=mono(20), fill=DARK)

row(41, "AMOUNT", "PageUp / PageDown", "x15")
row(101, "MATERIALS", "taken at the start", "x15")
row(161, "TIME", "same as one piece", "53m")

def button(x, w, text, fill, color):
    d.rectangle((x, 230, x + w, 276), fill=fill, outline=(112, 78, 44), width=3)
    d.text((x + (w - d.textlength(text, font=mono(20))) / 2, 241), text, font=mono(20), fill=color)

button(847, 188, "CRAFT ALL", TAN, DARK)
button(1052, 188, "CRAFT", RED, CREAM)
d.text((641, 297), "Ctrl+PageUp crafts as many as your materials allow", font=bold(14), fill=GREY)

img.save(os.path.join(os.path.dirname(os.path.abspath(__file__)), "header.png"), optimize=True)
