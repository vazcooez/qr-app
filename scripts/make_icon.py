"""Draws src/CodeSnap/app.ico (a QR-style mark with a scan line). Run: python scripts/make_icon.py"""
from pathlib import Path
from PIL import Image, ImageDraw

S = 256
img = Image.new("RGBA", (S, S), (0, 0, 0, 0))
d = ImageDraw.Draw(img)
d.rounded_rectangle((8, 8, S - 8, S - 8), radius=48, fill=(37, 99, 235))
white, blue = (255, 255, 255), (37, 99, 235)

def finder(x, y):
    d.rounded_rectangle((x, y, x + 64, y + 64), radius=10, fill=white)
    d.rounded_rectangle((x + 12, y + 12, x + 52, y + 52), radius=6, fill=blue)
    d.rounded_rectangle((x + 22, y + 22, x + 42, y + 42), radius=4, fill=white)

finder(44, 44); finder(148, 44); finder(44, 148)
for x, y in [(148, 148), (180, 148), (148, 180), (196, 196), (164, 212), (116, 60), (116, 100), (60, 116), (100, 116)]:
    d.rounded_rectangle((x, y, x + 20, y + 20), radius=4, fill=white)
d.rounded_rectangle((28, 124, S - 28, 134), radius=5, fill=(250, 204, 21))  # scan line

out = Path(__file__).resolve().parent.parent / "src" / "CodeSnap" / "app.ico"
img.save(out, sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (128, 128), (256, 256)])
img.save(out.with_suffix(".png"))
print("wrote", out)
