"""Prepares the three person-cutout networks compared in the CutoutLab scene (Assets/CutoutLab), as files
Unity's Inference Engine can load, in Assets/CutoutLab/Models/ (not committed: see the README there).

  RVM.onnx        Robust Video Matting, MobileNetV3 (GPL-3.0). Fixed to a 1280x720 input that the network
                  itself shrinks to 512x288 (downsample_ratio 0.4) and grows back with its guided filter.
                  in  src [1,3,720,1280] RGB 0-1, r1i..r4i (its memory of the previous frames)
                  out pha [1,1,720,1280] alpha, r1o..r4o (the new memory). The foreground output is dropped.
  MODNet.onnx     MODNet, webcam checkpoint (Apache 2.0). Fixed to 512x288, with its (x - 0.5) / 0.5
                  normalisation built in.
                  in  input [1,3,288,512] RGB 0-1     out output [1,1,288,512] alpha
  SelfieMulticlass.tflite   MediaPipe Selfie Multiclass 256x256 (Apache 2.0), unchanged: Unity imports LiteRT.
                  in  [1,256,256,3] RGB 0-1           out [1,256,256,6] class probabilities (0 = background)

Each one is checked against the original with onnxruntime on a test picture before it is written.

Usage (Python with numpy, onnx, onnxruntime, onnxslim, pillow and torch, CPU build is enough):
  python prepare_comparison_models.py <downloads> <MODNet source> <output folder>
<downloads> must hold the original files:
  rvm_mobilenetv3_fp32.onnx         https://github.com/PeterL1n/RobustVideoMatting/releases/download/v1.0.0/rvm_mobilenetv3_fp32.onnx
  modnet_webcam_portrait_matting.ckpt   the official checkpoint (Google Drive link in github.com/ZHKKKe/MODNet,
                                        mirrored at huggingface.co/DavG25/modnet-pretrained-models)
  selfie_multiclass_256x256.tflite  https://storage.googleapis.com/mediapipe-models/image_segmenter/selfie_multiclass_256x256/float32/latest/selfie_multiclass_256x256.tflite
<MODNet source> is a checkout of github.com/ZHKKKe/MODNet (for the network definition).
"""
import os
import shutil
import sys

import numpy as np
import onnx
import onnxruntime as ort
from onnx import helper, numpy_helper

DOWNLOADS, MODNET_SRC, OUT = sys.argv[1], sys.argv[2], sys.argv[3]
REPO = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
os.makedirs(OUT, exist_ok=True)


def test_picture(width, height):
    """The test person (Assets/Shared/Resources/TestPerson.png, a person over pure green) over a grey wall."""
    from PIL import Image
    p = np.asarray(Image.open(os.path.join(REPO, "Assets/Shared/Resources/TestPerson.png")).convert("RGB")
                   .resize((width, height), Image.BILINEAR), dtype=np.float32) / 255
    a = np.clip(1 - (p[..., 1] - np.maximum(p[..., 0], p[..., 2])), 0, 1)[..., None]
    wall = np.array([0.62, 0.6, 0.56], np.float32)
    return np.clip(p * a + wall * (1 - a), 0, 1), a[..., 0]


def nchw(image):
    return image.transpose(2, 0, 1)[None].astype(np.float32)


def report(name, alpha, truth):
    iou = np.logical_and(alpha > 0.5, truth > 0.5).sum() / max(1, np.logical_or(alpha > 0.5, truth > 0.5).sum())
    print(f"  {name}: IoU {iou:.4f} with the test person's alpha")


# --- RVM ---------------------------------------------------------------------------------------------
def prepare_rvm():
    W, H, RATIO = 1280, 720, 0.4
    src_path = os.path.join(DOWNLOADS, "rvm_mobilenetv3_fp32.onnx")
    picture, truth = test_picture(W, H)
    src = nchw(picture)

    # The original, as its authors run it: memory starts as 1x1x1x1 zeros; a few frames to settle.
    original = ort.InferenceSession(src_path)
    rec = [np.zeros([1, 1, 1, 1], np.float32)] * 4
    for _ in range(4):
        fgr, pha, *rec = original.run(None, {"src": src, "r1i": rec[0], "r2i": rec[1], "r3i": rec[2], "r4i": rec[3],
                                             "downsample_ratio": np.array([RATIO], np.float32)})
    shapes = [r.shape for r in rec]
    print(f"RVM: memory shapes {shapes}")

    model = onnx.load(src_path)
    g = model.graph
    # downsample_ratio becomes a constant, every input gets its fixed shape, fgr goes.
    ratio_input = next(i for i in g.input if i.name == "downsample_ratio")
    g.input.remove(ratio_input)
    g.initializer.append(numpy_helper.from_array(np.array([RATIO], np.float32), "downsample_ratio"))
    fixed = {"src": (1, 3, H, W), **{f"r{k + 1}i": shapes[k] for k in range(4)}}
    for i in g.input:
        dims = i.type.tensor_type.shape.dim
        for d, v in zip(dims, fixed[i.name]):
            d.Clear()
            d.dim_value = v
    for o in list(g.output):
        if o.name == "fgr":
            g.output.remove(o)
    out_shapes = {"pha": (1, 1, H, W), **{f"r{k + 1}o": shapes[k] for k in range(4)}}
    for o in g.output:
        dims = o.type.tensor_type.shape.dim
        for d, v in zip(dims, out_shapes[o.name]):
            d.Clear()
            d.dim_value = v

    import onnxslim
    model = onnxslim.slim(model)
    dst = os.path.join(OUT, "RVM.onnx")
    onnx.save(model, dst)

    # Same frames through the fixed model, starting from full-size zeros: must match.
    fixed_session = ort.InferenceSession(dst)
    rec2 = [np.zeros(s, np.float32) for s in shapes]
    for _ in range(4):
        pha2, *rec2 = fixed_session.run(None, {"src": src, "r1i": rec2[0], "r2i": rec2[1], "r3i": rec2[2], "r4i": rec2[3]})
    diff = np.abs(pha2 - pha).max()
    print(f"  fixed model vs original: max alpha difference {diff:.2e}, {len(model.graph.node)} nodes")
    assert diff < 1e-3
    report("RVM", pha2[0, 0], truth)


# --- MODNet ------------------------------------------------------------------------------------------
def prepare_modnet():
    import torch
    import torch.nn as nn
    W, H = 512, 288
    import importlib.util
    # modnet_onnx.py imports src.models.backbones from the repo root. The repo's onnx/ folder would
    # clash with the onnx module, so the file is loaded directly.
    sys.path.insert(0, MODNET_SRC)
    spec = importlib.util.spec_from_file_location("modnet_onnx", os.path.join(MODNET_SRC, "onnx", "modnet_onnx.py"))
    modnet_onnx = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(modnet_onnx)

    net = modnet_onnx.MODNet(backbone_pretrained=False)
    state = torch.load(os.path.join(DOWNLOADS, "modnet_webcam_portrait_matting.ckpt"), map_location="cpu", weights_only=True)
    state = {k.removeprefix("module."): v for k, v in state.items()}
    net.load_state_dict(state)
    net.eval()

    class Normalised(nn.Module):
        def __init__(self, inner):
            super().__init__()
            self.inner = inner

        def forward(self, x):  # RGB 0-1 in, as Unity gives it
            return self.inner(x * 2 - 1)

    wrapped = Normalised(net).eval()
    picture, truth = test_picture(W, H)
    x = torch.from_numpy(nchw(picture))
    with torch.no_grad():
        expected = wrapped(x).numpy()
    dst = os.path.join(OUT, "MODNet.onnx")
    torch.onnx.export(wrapped, x, dst, input_names=["input"], output_names=["output"], opset_version=17, dynamo=False)
    import onnxslim
    onnx.save(onnxslim.slim(onnx.load(dst)), dst)
    got = ort.InferenceSession(dst).run(None, {"input": nchw(picture)})[0]
    diff = np.abs(got - expected).max()
    print(f"MODNet: ONNX vs PyTorch max alpha difference {diff:.2e}")
    assert diff < 1e-3
    report("MODNet", got[0, 0], truth)


# --- MediaPipe Selfie Multiclass ------------------------------------------------------------------------
def prepare_multiclass():
    src = os.path.join(DOWNLOADS, "selfie_multiclass_256x256.tflite")
    dst = os.path.join(OUT, "SelfieMulticlass.tflite")
    shutil.copyfile(src, dst)
    try:
        from ai_edge_litert.interpreter import Interpreter
    except ImportError:
        print("SelfieMulticlass: copied (ai-edge-litert not installed, not checked)")
        return
    interpreter = Interpreter(model_path=dst)
    interpreter.allocate_tensors()
    picture, truth = test_picture(256, 256)
    interpreter.set_tensor(interpreter.get_input_details()[0]["index"], picture[None].astype(np.float32))
    interpreter.invoke()
    out = interpreter.get_tensor(interpreter.get_output_details()[0]["index"])[0]
    print(f"SelfieMulticlass: output {out.shape}, per-pixel sum {out.sum(-1).min():.3f}-{out.sum(-1).max():.3f} "
          f"(1 = already probabilities)")
    report("SelfieMulticlass", 1 - out[..., 0], truth)


prepare_rvm()
prepare_modnet()
prepare_multiclass()
print("done:", OUT)
