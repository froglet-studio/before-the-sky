"""Bake the HUD font atlas for Koto.Present (engine/src/Koto.Present/Fonts/hud-font.bin).

Usage: python engine/tools/make-hud-font.py [font file] [out file]
Default font: assets/fonts/ChakraPetch-SemiBold.woff2 (SIL OFL 1.1, see assets/fonts/OFL.txt).

Layout of the .bin (little endian): "KFNT", u16 cell, u16 cols, u16 rows, u16 first, u16 count, u16 ascent,
then per glyph u8 advance (pixels at the cell size), then the atlas (cols*cell by rows*cell, one byte of coverage
per pixel), deflate-compressed (raw deflate, no zlib header).
"""
import struct, sys, zlib
from PIL import Image, ImageDraw, ImageFont

font_path = sys.argv[1] if len(sys.argv) > 1 else "assets/fonts/ChakraPetch-SemiBold.woff2"
out = sys.argv[2] if len(sys.argv) > 2 else "engine/src/Koto.Present/Fonts/hud-font.bin"
CELL, FIRST, COUNT, COLS = 48, 32, 95, 16
ROWS = (COUNT + COLS - 1) // COLS
font = ImageFont.truetype(font_path, 38)
ascent, descent = font.getmetrics()
img = Image.new("L", (COLS * CELL, ROWS * CELL), 0)
d = ImageDraw.Draw(img)
adv = []
top = (CELL - (ascent + descent)) // 2
for i in range(COUNT):
    ch = chr(FIRST + i)
    x, y = (i % COLS) * CELL, (i // COLS) * CELL
    w = font.getlength(ch)
    adv.append(min(255, int(round(w))))
    d.text((x + 4, y + top), ch, font=font, fill=255)
raw = img.tobytes()
comp = zlib.compressobj(9, zlib.DEFLATED, -15)
data = comp.compress(raw) + comp.flush()
with open(out, "wb") as f:
    f.write(b"KFNT" + struct.pack("<6H", CELL, COLS, ROWS, FIRST, COUNT, top + ascent))
    f.write(bytes(adv))
    f.write(data)
print(out, len(data), "bytes")
