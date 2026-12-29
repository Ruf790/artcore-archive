#!/usr/bin/env python3
"""Draws assets/files/*.ico: a sheet with a zipper and the name of the format, one for each type of Formats.Extensions.
Every size is drawn by itself; the small ones without the zipper and with bigger letters. Needs Playwright with Chromium, Pillow and the font Inter."""
import io, os, re
from PIL import Image
from playwright.sync_api import sync_playwright
root = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
out = root + "/assets/files"
exts = re.findall(r'"(\w+)"', re.search(r"Extensions =\s*\{(.*?)\}", open(root + "/src/Core/Formats.cs", encoding="utf-8").read(), re.S)[1])
red, purple, blue, green, grey, orange = ("#ee4b55", "#c01c27"), ("#9b6bf2", "#6d3fd1"), ("#3d9bf5", "#1767c9"), ("#2fbf84", "#128a59"), ("#7d8ca3", "#53617a"), ("#f58a3c", "#cf5f12")
colors = {"zip": red, "rar": purple, "7z": blue, "iso": grey, "img": grey, "wim": grey, "cab": grey, "rpm": orange, "deb": orange, "arj": orange, "lzh": orange, "lha": orange, "001": blue, "archive": ("#e8434d", "#b81a24")}

def svg(ext, px):
    a, b = colors.get(ext, green)
    small, t = px <= 24, "AA" if ext == "archive" else ext.upper()
    s = f'<defs><linearGradient id="g" x1="0" y1="0" x2="0" y2="1"><stop offset="0" stop-color="{a}"/><stop offset="1" stop-color="{b}"/></linearGradient></defs>'
    w = 10 if small else 7
    s += f'<path d="M60 12H160L212 64V228a16 16 0 0 1-16 16H60a16 16 0 0 1-16-16V28A16 16 0 0 1 60 12Z" fill="#fff" stroke="#b9c2cf" stroke-width="{w}"/>'
    s += f'<path d="M160 12V50a14 14 0 0 0 14 14H212Z" fill="#dfe4eb" stroke="#b9c2cf" stroke-width="{w}" stroke-linejoin="round"/>'
    if not small: s += "".join(f'<rect x="{110 - (13 if i % 2 == 0 else 0)}" y="{28 + i * 13}" width="13" height="8" rx="2" fill="#8a96a8"/>' for i in range(7))
    x, y, h, f = (6, 88, 126, 92) if small else (20, 122, 86, 62)
    f = f * {1: 1.15, 2: 1.12, 3: 1, 4: .8}[len(t)]
    s += f'<rect x="{x}" y="{y}" width="{256 - 2 * x}" height="{h}" rx="16" fill="url(#g)"/><text x="128" y="{y + h / 2 + f * .364}" font-family="Inter" font-weight="800" font-size="{f}" fill="#fff" text-anchor="middle">{t}</text>'
    return f'<style>*{{margin:0}}svg{{display:block}}</style><svg width="{px}" height="{px}" viewBox="0 0 256 256" xmlns="http://www.w3.org/2000/svg">{s}</svg>'

os.makedirs(out, exist_ok=True)
sizes = [16, 20, 24, 32, 40, 48, 64, 96, 128, 256]
with sync_playwright() as p:
    page = p.chromium.launch().new_page()
    for e in exts + ["archive"]:
        im = []
        for px in sizes:
            page.set_viewport_size({"width": px, "height": px})
            page.set_content(svg(e, px))
            im.append(Image.open(io.BytesIO(page.screenshot(omit_background=True))).convert("RGBA"))
        im[-1].save(f"{out}/{e}.ico", sizes=[(s, s) for s in sizes], append_images=im[:-1])
print(len(exts), "icons")
