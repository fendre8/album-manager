"""Make the YuNet model accept any input size (for ONNX Runtime).

face_detection_yunet_2023mar.onnx declares a fixed 1x3x640x640 input and fixed output
lengths. OpenCV ignores that; ONNX Runtime enforces it. Every Reshape inside uses -1 and the
Resize nodes use scales, so declaring the sizes as symbolic is enough - no weights change.

Usage (from the repository root, needs: pip install onnx):
    python src/AlbumManager.Imaging/Faces/Models/make_dynamic_yunet.py \
        scripts/crop/models/face_detection_yunet_2023mar.onnx \
        src/AlbumManager.Imaging/Faces/Models/face_detection_yunet_2023mar_dynamic.onnx
"""
import sys

import onnx

src, dst = sys.argv[1:3]
m = onnx.load(src)
inp = m.graph.input[0].type.tensor_type.shape.dim
inp[2].dim_param, inp[3].dim_param = 'height', 'width'
for out in m.graph.output:
    out.type.tensor_type.shape.dim[1].dim_param = 'anchors_' + out.name.split('_')[1]
del m.graph.value_info[:]  # stale intermediate shapes for 640x640
onnx.checker.check_model(m)
onnx.save(m, dst)
print('saved', dst)
