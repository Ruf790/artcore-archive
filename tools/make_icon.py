#!/usr/bin/env python3
"""Draws assets/icon.ico and assets/icon.png: "AA" in white on ArtCore red. Needs Pillow; the path of a bold font (Inter) as the argument."""
import os, sys
from PIL import Image, ImageDraw, ImageFont
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
S = 1024
im = Image.new("RGBA", (S, S))
mask = Image.new("L", (S, S)); ImageDraw.Draw(mask).rounded_rectangle((32, 32, S - 33, S - 33), 226, fill=255)
grad = Image.linear_gradient("L").resize((S, S))
im.paste(Image.composite(Image.new("RGB", (S, S), "#b81a24"), Image.new("RGB", (S, S), "#e8434d"), grad), (0, 0), mask)
f = ImageFont.truetype(sys.argv[1], 540)
try: f.set_variation_by_axes([800] if len(f.get_variation_axes()) == 1 else [32, 800])
except OSError: pass
ImageDraw.Draw(im).text((S / 2, S / 2 + 10), "AA", font=f, fill="white", anchor="mm")
im.resize((256, 256), Image.LANCZOS).save(root + "/assets/icon.png")
sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
im.resize((256, 256), Image.LANCZOS).save(root + "/assets/icon.ico", sizes=[(s, s) for s in sizes], append_images=[im.resize((s, s), Image.LANCZOS) for s in sizes])
