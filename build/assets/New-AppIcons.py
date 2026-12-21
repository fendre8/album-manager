"""Draws the app icons (original artwork) into src/AlbumManager.App/Assets.

Run from the repo root: python build/assets/New-AppIcons.py
A rounded blue tile with a tilted back photo and a front photo showing a sun
over two hills. Everything is drawn at 4x and downsampled for smooth edges.
"""
import os
from PIL import Image, ImageDraw

OUT = os.path.join("src", "AlbumManager.App", "Assets")
BLUE = (37, 99, 235)
BLUE_DARK = (29, 78, 216)
PAPER = (255, 255, 255)
BACK = (219, 234, 254)
SKY = (191, 219, 254)
SUN = (251, 191, 36)
HILL1 = (34, 197, 94)
HILL2 = (21, 128, 61)


def glyph(size, tile=True):
    """The icon at size×size; without the tile (transparent) for unplated taskbar icons."""
    s = size * 4
    im = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    d = ImageDraw.Draw(im)
    if tile:
        d.rounded_rectangle([0, 0, s - 1, s - 1], radius=s * 0.22, fill=BLUE)
        d.rounded_rectangle([0, s * 0.55, s - 1, s - 1], radius=s * 0.22, fill=BLUE_DARK)
        d.rectangle([0, s * 0.55, s - 1, s * 0.75], fill=BLUE_DARK)
    # back photo, tilted
    back = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    b = ImageDraw.Draw(back)
    b.rounded_rectangle([s * 0.22, s * 0.20, s * 0.80, s * 0.68], radius=s * 0.03, fill=BACK)
    back = back.rotate(12, resample=Image.BICUBIC, center=(s * 0.5, s * 0.45))
    im.alpha_composite(back)
    # front photo
    x0, y0, x1, y1 = s * 0.18, s * 0.32, s * 0.82, s * 0.80
    d.rounded_rectangle([x0, y0, x1, y1], radius=s * 0.03, fill=PAPER)
    m = s * 0.04
    ix0, iy0, ix1, iy1 = x0 + m, y0 + m, x1 - m, y1 - m
    pic = Image.new("RGBA", (s, s), (0, 0, 0, 0))
    p = ImageDraw.Draw(pic)
    p.rectangle([ix0, iy0, ix1, iy1], fill=SKY)
    w = ix1 - ix0
    p.ellipse([ix0 + w * 0.62, iy0 + w * 0.10, ix0 + w * 0.84, iy0 + w * 0.32], fill=SUN)
    p.polygon([(ix0 - w * 0.1, iy1), (ix0 + w * 0.35, iy0 + (iy1 - iy0) * 0.40), (ix0 + w * 0.80, iy1)], fill=HILL1)
    p.polygon([(ix0 + w * 0.35, iy1), (ix0 + w * 0.72, iy0 + (iy1 - iy0) * 0.55), (ix1 + w * 0.1, iy1)], fill=HILL2)
    mask = Image.new("L", (s, s), 0)
    ImageDraw.Draw(mask).rectangle([ix0, iy0, ix1, iy1], fill=255)
    im.paste(pic, (0, 0), Image.composite(pic.getchannel("A"), mask, mask))
    return im.resize((size, size), Image.LANCZOS)


def on_canvas(w, h, icon_size):
    """The tile centred on a transparent w×h canvas (wide tile, splash screen)."""
    im = Image.new("RGBA", (w, h), (0, 0, 0, 0))
    g = glyph(icon_size)
    im.alpha_composite(g, ((w - icon_size) // 2, (h - icon_size) // 2))
    return im


def main():
    os.makedirs(OUT, exist_ok=True)
    out = lambda name: os.path.join(OUT, name)
    for scale in (100, 200):
        f = scale / 100
        glyph(int(44 * f)).save(out(f"Square44x44Logo.scale-{scale}.png"))
        glyph(int(150 * f)).save(out(f"Square150x150Logo.scale-{scale}.png"))
        glyph(int(50 * f)).save(out(f"StoreLogo.scale-{scale}.png"))
        on_canvas(int(310 * f), int(150 * f), int(110 * f)).save(out(f"Wide310x150Logo.scale-{scale}.png"))
        on_canvas(int(620 * f), int(300 * f), int(200 * f)).save(out(f"SplashScreen.scale-{scale}.png"))
    for t in (16, 24, 32, 48, 256):
        glyph(t).save(out(f"Square44x44Logo.targetsize-{t}.png"))
        glyph(t, tile=False).save(out(f"Square44x44Logo.targetsize-{t}_altform-unplated.png"))
        glyph(t, tile=False).save(out(f"Square44x44Logo.targetsize-{t}_altform-lightunplated.png"))
    glyph(256).save(out("AppIcon.ico"), sizes=[(16, 16), (24, 24), (32, 32), (48, 48), (64, 64), (256, 256)])


if __name__ == "__main__":
    main()
