"""Envigma's icon: an Enigma cipher rotor (26 teeth, alphabet ring) with an E hub, on the blue tile of
the IISDeploy family. Small sizes get simpler drawings so they stay crisp.

Needs Python 3 with Pillow (pip install pillow) and Windows' Segoe UI fonts.

Usage: python Tools/MakeIcon.py Envigma.Wpf/Assets [preview folder]
Writes app.ico (16-256, PNG frames), logo-64.png (title bar) and logo-256.png (README) to the assets
folder; with a preview folder also a contact sheet on dark and light backgrounds and a 4x zoom of the
small sizes."""
import io
import math
import os
import struct
import sys

from PIL import Image, ImageDraw, ImageFont

S = 1024                      # drawing canvas; every size is drawn here and scaled down
TILE_FROM, TILE_TO = (0x3B, 0x82, 0xF6), (0x63, 0x66, 0xF1)   # IISDeploy/Envigma accent gradient
WHITE = (255, 255, 255, 255)
RING = (0xC7, 0xD2, 0xFE, 255)       # indigo-200: the alphabet ring
LETTERS = (0x63, 0x66, 0xF1, 255)    # indigo-500: ring letters
HUB_LETTER = (0x43, 0x38, 0xCA, 255) # indigo-700: the E


def font(names, size):
    for name in names:
        path = os.path.join(r"C:\Windows\Fonts", name)
        if os.path.exists(path):
            return ImageFont.truetype(path, size)
    raise FileNotFoundError(names)


def tile():
    gradient = Image.new("RGBA", (S, S))
    px = gradient.load()
    for y in range(S):
        for x in range(S):
            t = (x + y) / (2 * (S - 1))
            px[x, y] = tuple(round(a + (b - a) * t) for a, b in zip(TILE_FROM, TILE_TO)) + (255,)
    mask = Image.new("L", (S, S), 0)
    ImageDraw.Draw(mask).rounded_rectangle((0, 0, S - 1, S - 1), radius=int(S * 0.22), fill=255)
    out = Image.new("RGBA", (S, S), (0, 0, 0, 0))
    out.paste(gradient, (0, 0), mask)
    return out


def centered_text(draw, text, fnt, center, fill):
    left, top, right, bottom = draw.textbbox((0, 0), text, font=fnt)
    cx, cy = center
    draw.text((cx - (right - left) / 2 - left, cy - (bottom - top) / 2 - top), text, font=fnt, fill=fill)


def rotor(detail, ticks=26):
    """detail: 'simple' (disc + big E), 'mid' (disc + a dial of ticks + E: teeth would read as a settings
    gear at this size), 'full' (26 teeth + alphabet ring + E: the Enigma rotor)."""
    img = tile()
    draw = ImageDraw.Draw(img)
    c = S / 2

    teeth = 26 if detail == "full" else 0
    disc = S * (0.36 if teeth else 0.40)
    if teeth:
        outer = S * 0.425
        half = math.pi / teeth * 0.52
        for i in range(teeth):
            a = -math.pi / 2 + i * 2 * math.pi / teeth
            points = [
                (c + (disc - 4) * math.cos(a - half), c + (disc - 4) * math.sin(a - half)),
                (c + outer * math.cos(a - half * 0.78), c + outer * math.sin(a - half * 0.78)),
                (c + outer * math.cos(a + half * 0.78), c + outer * math.sin(a + half * 0.78)),
                (c + (disc - 4) * math.cos(a + half), c + (disc - 4) * math.sin(a + half)),
            ]
            draw.polygon(points, fill=WHITE)
    draw.ellipse((c - disc, c - disc, c + disc, c + disc), fill=WHITE)

    if detail == "mid":
        inner, outer, half = S * 0.30, S * 0.365, math.pi / ticks * 0.42
        for i in range(ticks):
            a = -math.pi / 2 + i * 2 * math.pi / ticks
            draw.polygon([
                (c + inner * math.cos(a - half * 0.7), c + inner * math.sin(a - half * 0.7)),
                (c + outer * math.cos(a - half), c + outer * math.sin(a - half)),
                (c + outer * math.cos(a + half), c + outer * math.sin(a + half)),
                (c + inner * math.cos(a + half * 0.7), c + inner * math.sin(a + half * 0.7)),
            ], fill=LETTERS)

    if detail == "full":
        ring = S * 0.265
        width = int(S * 0.014)
        draw.ellipse((c - ring, c - ring, c + ring, c + ring), outline=RING, width=width)

    if detail == "full":
        letter_font = font(["seguisb.ttf", "segoeuib.ttf"], int(S * 0.052))
        radius = S * 0.312
        for i, letter in enumerate("ABCDEFGHIJKLMNOPQRSTUVWXYZ"):
            angle = -90 + i * 360 / 26
            glyph = Image.new("RGBA", (int(S * 0.09), int(S * 0.09)), (0, 0, 0, 0))
            centered_text(ImageDraw.Draw(glyph), letter, letter_font, (glyph.width / 2, glyph.height / 2), LETTERS)
            glyph = glyph.rotate(-(angle + 90), resample=Image.BICUBIC, expand=True)
            x = c + radius * math.cos(math.radians(angle)) - glyph.width / 2
            y = c + radius * math.sin(math.radians(angle)) - glyph.height / 2
            img.alpha_composite(glyph, (int(round(x)), int(round(y))))

    hub_size = {"simple": 0.62, "mid": 0.36, "full": 0.30}[detail]
    hub_font = font(["seguibl.ttf", "segoeuib.ttf"], int(S * hub_size))
    centered_text(draw, "E", hub_font, (c, c + S * 0.004), HUB_LETTER)
    return img


def frame(size):
    if size <= 24:
        drawing = rotor("simple")
    elif size <= 64:
        # 26 ticks blur into a grey ring below 48 px; 13 keep their gaps.
        drawing = rotor("mid", ticks=26 if size >= 48 else 13)
    else:
        drawing = rotor("full")
    return drawing.resize((size, size), Image.LANCZOS)


def write_ico(path, images):
    """ICO with PNG-compressed frames (Windows Vista and later read these at every size)."""
    blobs = []
    for im in images:
        buffer = io.BytesIO()
        im.save(buffer, "PNG")
        blobs.append(buffer.getvalue())
    offset = 6 + 16 * len(images)
    header = struct.pack("<HHH", 0, 1, len(images))
    entries = b""
    for im, blob in zip(images, blobs):
        w = 0 if im.width >= 256 else im.width
        entries += struct.pack("<BBBBHHII", w, w, 0, 0, 1, 32, len(blob), offset)
        offset += len(blob)
    with open(path, "wb") as f:
        f.write(header + entries + b"".join(blobs))


def main():
    assets = sys.argv[1]
    preview = sys.argv[2] if len(sys.argv) > 2 else None
    sizes = [16, 20, 24, 32, 40, 48, 64, 128, 256]
    frames = {size: frame(size) for size in sizes}
    write_ico(os.path.join(assets, "app.ico"), [frames[s] for s in sizes])
    frames[64].save(os.path.join(assets, "logo-64.png"))
    frames[256].save(os.path.join(assets, "logo-256.png"))
    if preview is None:
        print("written", assets)
        return
    os.makedirs(preview, exist_ok=True)

    # Contact sheet: every size at 1:1, plus 16/24/32 enlarged 4x (nearest) to judge the pixels.
    sheet = Image.new("RGBA", (1100, 560), (0, 0, 0, 0))
    for row, background in enumerate([(0x0B, 0x0F, 0x17, 255), (0xF3, 0xF4, 0xF6, 255)]):
        band = Image.new("RGBA", (1100, 280), background)
        x = 20
        for size in sizes:
            band.alpha_composite(frames[size], (x, 140 - size // 2))
            x += size + 18
        sheet.alpha_composite(band, (0, row * 280))
    zoom = Image.new("RGBA", (3 * 4 * 32 + 80, 4 * 32 + 40), (0x0B, 0x0F, 0x17, 255))
    x = 20
    for size in (16, 24, 32):
        zoom.alpha_composite(frames[size].resize((size * 4, size * 4), Image.NEAREST), (x, 20))
        x += size * 4 + 20
    sheet.save(os.path.join(preview, "icon-sheet.png"))
    zoom.save(os.path.join(preview, "icon-zoom.png"))
    print("written", assets)


main()
