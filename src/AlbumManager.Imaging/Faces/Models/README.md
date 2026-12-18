# Face detection model

| File | What it is |
|---|---|
| `face_detection_yunet_2023mar_dynamic.onnx` | YuNet, the face detector of the [OpenCV Zoo](https://github.com/opencv/opencv_zoo/tree/main/models/face_detection_yunet), with its input and output sizes declared symbolic so that ONNX Runtime accepts any image size. Weights unchanged. |
| `LICENSE-YuNet.txt` | The model's MIT licence (Copyright (c) 2020 Shiqi Yu). Shipped next to the model. |
| `make_dynamic_yunet.py` | Produces the model above from the original. |

Source: `face_detection_yunet_2023mar.onnx` from the OpenCV Zoo, the same file
as `scripts/crop/models/` (SHA-256 `8f2383e4…2552fa4`). Result: SHA-256
`85260e29…c0e446b`. To reproduce (needs `pip install onnx`):

```powershell
python src/AlbumManager.Imaging/Faces/Models/make_dynamic_yunet.py scripts/crop/models/face_detection_yunet_2023mar.onnx src/AlbumManager.Imaging/Faces/Models/face_detection_yunet_2023mar_dynamic.onnx
```

Why it is needed: the original declares a fixed 1×3×640×640 input. OpenCV
ignores that, ONNX Runtime enforces it ([ADR-0004](../../../../docs/adr/0004-imaging-and-face-detection-libraries.md)).

YuNet paper: W. Wu, H. Peng, S. Yu, *YuNet: A Tiny Millisecond-level Face
Detector*, Machine Intelligence Research, 2023.
