"""Prepares the person-cutout network of Matte Studio, Assets/Shared/Resources/RVM.onnx, from the original
Robust Video Matting model (RVM v1.0.0, MobileNetV3, Apache License 2.0: see
Assets/Shared/Resources/RVM-LICENSE.txt for where it comes from and why that license).

  RVM.onnx   Fixed to a 1280x720 input that the network itself shrinks to 512x288 (downsample_ratio 0.4,
             now a constant) and grows back with its guided filter.
             in  src [1,3,720,1280] RGB 0-1, r1i..r4i (its memory of the previous frames)
             out pha [1,1,720,1280] alpha, r1o..r4o (the new memory). The foreground output is dropped.
             Simplified with onnxslim. Unity's Inference Engine loads it as it is (PersonSegmenter.cs).

It is checked against the original with onnxruntime on the test person before it is written.

Usage (Python with numpy, onnx, onnxruntime, onnxslim and pillow):
  python prepare_rvm.py <rvm_mobilenetv3_fp32.onnx> [output, default Assets/Shared/Resources/RVM.onnx]
The original model:
  https://github.com/PeterL1n/RobustVideoMatting/releases/download/v1.0.0/rvm_mobilenetv3_fp32.onnx
  sha256 88d4531297118f595bf2fd60f6f566aec2e559393802d1f436c380f0cbbd2828
"""
import hashlib
import os
import sys

import numpy as np
import onnx
import onnxruntime as ort
from onnx import numpy_helper

W, H, RATIO = 1280, 720, 0.4
ORIGINAL_SHA256 = "88d4531297118f595bf2fd60f6f566aec2e559393802d1f436c380f0cbbd2828"
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
SRC = sys.argv[1]
DST = sys.argv[2] if len(sys.argv) > 2 else os.path.join(REPO, "Assets/Shared/Resources/RVM.onnx")


def test_picture():
    """The test person (Assets/Shared/Resources/TestPerson.png, a person over pure green) over a grey wall."""
    from PIL import Image
    p = np.asarray(Image.open(os.path.join(REPO, "Assets/Shared/Resources/TestPerson.png")).convert("RGB")
                   .resize((W, H), Image.BILINEAR), dtype=np.float32) / 255
    a = np.clip(1 - (p[..., 1] - np.maximum(p[..., 0], p[..., 2])), 0, 1)[..., None]
    wall = np.array([0.62, 0.6, 0.56], np.float32)
    return np.clip(p * a + wall * (1 - a), 0, 1), a[..., 0]


with open(SRC, "rb") as f:
    digest = hashlib.sha256(f.read()).hexdigest()
if digest != ORIGINAL_SHA256:
    sys.exit(f"{SRC} is not the RVM v1.0.0 MobileNetV3 model (sha256 {digest})")

picture, truth = test_picture()
src = picture.transpose(2, 0, 1)[None].astype(np.float32)

# The original, as its authors run it: memory starts as 1x1x1x1 zeros; a few frames to settle.
original = ort.InferenceSession(SRC)
rec = [np.zeros([1, 1, 1, 1], np.float32)] * 4
for _ in range(4):
    fgr, pha, *rec = original.run(None, {"src": src, "r1i": rec[0], "r2i": rec[1], "r3i": rec[2], "r4i": rec[3],
                                         "downsample_ratio": np.array([RATIO], np.float32)})
shapes = [r.shape for r in rec]
print(f"memory shapes {shapes}")

model = onnx.load(SRC)
g = model.graph
# downsample_ratio becomes a constant, every input and output gets its fixed shape, fgr goes.
g.input.remove(next(i for i in g.input if i.name == "downsample_ratio"))
g.initializer.append(numpy_helper.from_array(np.array([RATIO], np.float32), "downsample_ratio"))
g.output.remove(next(o for o in g.output if o.name == "fgr"))
fixed = {"src": (1, 3, H, W), "pha": (1, 1, H, W),
         **{f"r{k + 1}i": shapes[k] for k in range(4)}, **{f"r{k + 1}o": shapes[k] for k in range(4)}}
for value in list(g.input) + list(g.output):
    for d, v in zip(value.type.tensor_type.shape.dim, fixed[value.name]):
        d.Clear()
        d.dim_value = v

import onnxslim
model = onnxslim.slim(model)
tmp = DST + ".tmp"
onnx.save(model, tmp)

# Same frames through the fixed model, starting from full-size zeros: must match.
session = ort.InferenceSession(tmp)
rec2 = [np.zeros(s, np.float32) for s in shapes]
for _ in range(4):
    pha2, *rec2 = session.run(None, {"src": src, "r1i": rec2[0], "r2i": rec2[1], "r3i": rec2[2], "r4i": rec2[3]})
del session
diff = np.abs(pha2 - pha).max()
iou = np.logical_and(pha2[0, 0] > 0.5, truth > 0.5).sum() / max(1, np.logical_or(pha2[0, 0] > 0.5, truth > 0.5).sum())
print(f"fixed model vs original: max alpha difference {diff:.2e}, {len(model.graph.node)} nodes, IoU {iou:.4f} with the test person")
assert diff < 1e-3
os.replace(tmp, DST)
print(f"written {DST}")
