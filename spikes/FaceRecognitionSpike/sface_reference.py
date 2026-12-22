"""Compares the embeddings of `embed` with OpenCV's own FaceDetectorYN + FaceRecognizerSF.

Usage: python sface_reference.py <photoFolder> <faces.json> <yunet.onnx> <sface.onnx>
"""
import json, os, sys

import cv2
import numpy as np
from PIL import Image, ImageOps

folder, faces_json, yunet, sface = sys.argv[1:5]
rec = cv2.FaceRecognizerSF.create(sface, '')
det = cv2.FaceDetectorYN.create(yunet, '', (320, 320), 0.7, 0.3, 5000)
images = {}


def load(name):
    if name not in images:
        up = ImageOps.exif_transpose(Image.open(os.path.join(folder, name))).convert('RGB')
        W, H = up.size
        found = []
        for side in (1280, 2560):  # the two passes of the app
            s = min(1.0, side / max(W, H))
            w, h = round(W * s), round(H * s)
            det.setInputSize((w, h))
            _, faces = det.detect(np.asarray(up.resize((w, h), Image.BILINEAR))[:, :, ::-1].copy())
            if faces is not None:
                faces = faces.copy()
                faces[:, 0:14:2] *= W / w
                faces[:, 1:14:2] *= H / h
                found.append(faces)
            if s == 1.0:
                break
        images[name] = np.asarray(up)[:, :, ::-1].copy(), found
    return images[name]


def embed(img, row):
    e = rec.feature(rec.alignCrop(img, row)).flatten().astype(np.float64)
    return e / np.linalg.norm(e)


rows = json.load(open(faces_json, encoding='utf-8'))
print('OpenCV', cv2.__version__, '- faces:', len(rows))
print('same landmarks | per OpenCV pass (1280, 2560): similarity, largest landmark difference in px | smooth vs plain')
for r in rows:
    img, found = load(r['file'])
    x, y, w, h, score = r['box']
    same = embed(img, np.array([[x, y, w, h, *r['landmarks'], score]], np.float32))
    e = np.array(r['embedding'])
    passes = []
    for faces in found:
        centre = faces[:, :2] + faces[:, 2:4] / 2 - np.array([x + w / 2, y + h / 2])
        nearest = np.argmin((centre ** 2).sum(axis=1))
        if np.abs(centre[nearest]).max() < w / 2:
            own = faces[nearest]
            diff = np.abs(own[4:14] - np.array(r['landmarks'])).max()
            passes.append(f"{e @ embed(img, own[None, :]):.5f}, {diff:.2f}")
        else:
            passes.append('not found')
    print(f"{e @ same:.5f} | {' / '.join(passes)} | {e @ np.array(r['smooth']):.5f}")
print('embedding length:', len(rows[0]['embedding']))
