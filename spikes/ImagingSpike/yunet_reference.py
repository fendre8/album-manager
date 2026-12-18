"""Reference YuNet boxes from scripts/crop/crop23.py, for comparison with the .NET spike.

Usage: python yunet_reference.py <photoFolder> <model.onnx> <out.csv>
Same output format as faces_dotnet.csv (detector = python).
"""
import csv, os, sys, time, unicodedata

sys.path.insert(0, os.path.join(os.path.dirname(os.path.abspath(__file__)), '..', '..', 'scripts', 'crop'))
import cv2  # noqa: E402
from crop23 import load_upright, yunet_faces  # noqa: E402

folder, model, out = sys.argv[1:4]
det = cv2.FaceDetectorYN.create(model, '', (320, 320), 0.7, 0.3, 5000)
exts = ('.jpg', '.jpeg', '.png', '.heic', '.heif')
with open(out, 'w', newline='', encoding='utf-8-sig') as fh:
    w = csv.writer(fh, delimiter=';')
    w.writerow(['file', 'detector', 'ms', 'faces'])
    for name in sorted((f for f in os.listdir(folder) if f.lower().endswith(exts)), key=str.lower):
        up, _, _ = load_upright(os.path.join(folder, name))
        t = time.perf_counter()
        boxes = yunet_faces(det, up)
        ms = round((time.perf_counter() - t) * 1000)
        w.writerow([unicodedata.normalize('NFC', name), 'python', ms,
                    '|'.join(f'{b[0]:.5f},{b[1]:.5f},{b[2]:.5f},{b[3]:.5f},{b[4]:.3f}' for b in boxes)])
        print(name, len(boxes), ms, 'ms')
