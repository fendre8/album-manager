"""Generate the self-made test images in this folder (CC0, no personal content).

Usage (from the repository root, Python 3.12+ with scripts/requirements.txt):
    python tests/fixtures/generate_fixtures.py

Every image is drawn here; nothing is downloaded. Re-running overwrites the files.
The "upright" picture used for the orientation set is 60x40: red block top-left,
green top-right, blue bottom-left, white elsewhere. Each orientation_N.jpg stores
the pixels so that applying EXIF orientation N gives that upright picture.
"""
import io
import os

import pillow_heif
from PIL import Image, ImageCms, ImageDraw

pillow_heif.register_heif_opener()
HERE = os.path.dirname(os.path.abspath(__file__))
ORIENTATION, MAKE, MODEL, SOFTWARE, DATETIME = 0x0112, 0x010F, 0x0110, 0x0131, 0x0132
EXIF_IFD, DTO, DTD, OFFSET, OFFSET_ORIG, OFFSET_DIG = 0x8769, 0x9003, 0x9004, 0x9010, 0x9011, 0x9012

# Inverse of what a viewer applies for each orientation value.
STORE = {
    1: lambda im: im,
    2: lambda im: im.transpose(Image.Transpose.FLIP_LEFT_RIGHT),
    3: lambda im: im.transpose(Image.Transpose.ROTATE_180),
    4: lambda im: im.transpose(Image.Transpose.FLIP_TOP_BOTTOM),
    5: lambda im: im.transpose(Image.Transpose.TRANSPOSE),
    6: lambda im: im.transpose(Image.Transpose.ROTATE_90),
    7: lambda im: im.transpose(Image.Transpose.TRANSVERSE),
    8: lambda im: im.transpose(Image.Transpose.ROTATE_270),
}


def upright(w=60, h=40):
    im = Image.new('RGB', (w, h), 'white')
    d = ImageDraw.Draw(im)
    bw, bh = w // 3, h // 3
    d.rectangle([0, 0, bw - 1, bh - 1], fill=(255, 0, 0))
    d.rectangle([w - bw, 0, w - 1, bh - 1], fill=(0, 255, 0))
    d.rectangle([0, h - bh, bw - 1, h - 1], fill=(0, 0, 255))
    return im


def camera_exif(orientation=1):
    ex = Image.Exif()
    ex[ORIENTATION] = orientation
    ex[MAKE] = 'FixtureCam'
    ex[MODEL] = 'Model 1'
    ex[SOFTWARE] = 'generate_fixtures.py'
    ex[DATETIME] = '2025:06:20 09:00:00'
    sub = ex.get_ifd(EXIF_IFD)
    sub[DTO] = '2025:06:14 18:30:12'
    sub[DTD] = '2025:06:14 18:30:13'
    sub[OFFSET] = '+02:00'
    sub[OFFSET_ORIG] = '+02:00'
    sub[OFFSET_DIG] = '+02:00'
    return ex


def save(im, name, **kw):
    path = os.path.join(HERE, name)
    im.save(path, **kw)
    print(f'{name:28} {os.path.getsize(path):6} bytes')


def main():
    srgb = ImageCms.ImageCmsProfile(ImageCms.createProfile('sRGB')).tobytes()

    for o, store in STORE.items():
        save(store(upright()), f'orientation_{o}.jpg', quality=95, subsampling=0, exif=camera_exif(o))

    save(upright(), 'camera_srgb_icc.jpg', quality=95, exif=camera_exif(), icc_profile=srgb)

    xmp = ('<?xpacket begin="" id="W5M0MpCehiHzreSzNTczkc9d"?>'
           '<x:xmpmeta xmlns:x="adobe:ns:meta/"><rdf:RDF xmlns:rdf="http://www.w3.org/1999/02/22-rdf-syntax-ns#">'
           '<rdf:Description rdf:about="" xmlns:xmp="http://ns.adobe.com/xap/1.0/" '
           'xmlns:photoshop="http://ns.adobe.com/photoshop/1.0/" '
           'xmp:CreateDate="2024-12-24T17:45:00+01:00" photoshop:DateCreated="2024-12-24T17:45:00+01:00"/>'
           '</rdf:RDF></x:xmpmeta><?xpacket end="w"?>').encode()
    save(upright(), 'xmp_only.jpg', quality=95, xmp=xmp)

    save(upright(), 'no_metadata.jpg', quality=90)

    rgba = upright().convert('RGBA')
    ImageDraw.Draw(rgba).rectangle([25, 15, 34, 24], fill=(0, 0, 0, 0))
    save(rgba, 'screenshot_alpha.png')

    heic = pillow_heif.from_pillow(upright())
    heic.save(os.path.join(HERE, 'camera.heic'), quality=90, exif=camera_exif().tobytes())
    print(f'{"camera.heic":28} {os.path.getsize(os.path.join(HERE, "camera.heic")):6} bytes')

    # PNG content with a .jpg name, as messaging apps sometimes save
    buf = io.BytesIO()
    upright().save(buf, 'PNG')
    with open(os.path.join(HERE, 'png_named_jpg.jpg'), 'wb') as fh:
        fh.write(buf.getvalue())

    with open(os.path.join(HERE, 'empty.jpg'), 'wb'):
        pass
    with open(os.path.join(HERE, 'not_an_image.jpg'), 'w', encoding='utf-8') as fh:
        fh.write('This is a text file with a .jpg extension.\n')
    with open(os.path.join(HERE, 'notes.txt'), 'w', encoding='utf-8') as fh:
        fh.write('Unsupported extension.\n')
    print('done')


if __name__ == '__main__':
    main()
