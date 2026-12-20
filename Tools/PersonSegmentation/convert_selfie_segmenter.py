"""Converts Google's MediaPipe Selfie Segmentation (landscape) model from LiteRT (.tflite) to ONNX, for
Unity's Inference Engine (Assets/Shared/Resources/SelfieSegmenter.onnx).

Why: Inference Engine imports LiteRT, but not MediaPipe's custom operator Convolution2DTransposeBias
(the model's last layer). This script rewrites the graph op by op as plain ONNX (that custom op becomes
a ConvTranspose), with the weights unchanged (float16 -> float32), and changes the layout to NCHW:
  input  "image": [1, 3, 144, 256], RGB in [0, 1]
  output "mask":  [1, 1, 144, 256], person probability in [0, 1]
It only knows the operators this model uses and stops on anything else.

Usage (needs numpy, onnx and tflite; ai-edge-litert and onnxruntime to check the result):
  python convert_selfie_segmenter.py selfie_segmenter_landscape.tflite SelfieSegmenter.onnx [check images.npy...]

The .tflite comes from Google's official download (Apache License 2.0):
  https://storage.googleapis.com/mediapipe-models/image_segmenter/selfie_segmenter_landscape/float16/latest/selfie_segmenter_landscape.tflite
"""
import sys

import numpy as np
import onnx
import tflite
from onnx import TensorProto, helper, numpy_helper

SRC, DST = sys.argv[1], sys.argv[2]
buf = open(SRC, "rb").read()
model = tflite.Model.GetRootAsModel(buf, 0)
graph = model.Subgraphs(0)
B = tflite.BuiltinOperator

op_names = []
for i in range(model.OperatorCodesLength()):
    code = model.OperatorCodes(i)
    if code.CustomCode():
        op_names.append(code.CustomCode().decode())
    else:
        op_names.append(max(code.BuiltinCode(), code.DeprecatedBuiltinCode()))

nodes, inits = [], []
consts = {}   # tensor index -> numpy array (tflite layout)
names = {}    # tensor index -> ONNX name (activations, NCHW)


def shape(t):
    return [int(d) for d in graph.Tensors(t).ShapeAsNumpy()]


def tensor_name(t):
    return graph.Tensors(t).Name().decode().replace("/", "_").replace(":", "_")


def buffer_array(t):
    tensor = graph.Tensors(t)
    data = model.Buffers(tensor.Buffer()).DataAsNumpy()
    if isinstance(data, int):
        return None
    dtype = {tflite.TensorType.FLOAT32: np.float32, tflite.TensorType.FLOAT16: np.float16,
             tflite.TensorType.INT32: np.int32}[tensor.Type()]
    return np.frombuffer(data.tobytes(), dtype).reshape(shape(t))


def const(name, array):
    inits.append(numpy_helper.from_array(np.ascontiguousarray(array), name))
    return name


def activation(out, fused):
    # Fused activation of the tflite op, as a separate ONNX node.
    if fused == tflite.ActivationFunctionType.NONE:
        return out
    if fused == tflite.ActivationFunctionType.RELU:
        nodes.append(helper.make_node("Relu", [out], [out + "_relu"]))
        return out + "_relu"
    raise NotImplementedError(f"fused activation {fused}")


def same_pads(in_hw, out_hw, kernel, stride):
    pads = []
    for i in range(2):
        total = max((out_hw[i] - 1) * stride[i] + kernel[i] - in_hw[i], 0)
        pads.append((total // 2, total - total // 2))
    return [pads[0][0], pads[1][0], pads[0][1], pads[1][1]]


def options(op, cls):
    table = op.BuiltinOptions()
    o = cls()
    o.Init(table.Bytes, table.Pos)
    return o


# Input: NCHW in ONNX, transposed back where tflite expects NHWC is never needed because every
# op is rewritten in NCHW.
inp = graph.InputsAsNumpy()[0]
_, H, W, C = shape(inp)
names[inp] = "image"
graph_input = helper.make_tensor_value_info("image", TensorProto.FLOAT, [1, C, H, W])

for i in range(graph.OperatorsLength()):
    op = graph.Operators(i)
    kind = op_names[op.OpcodeIndex()]
    ins, outs = list(op.InputsAsNumpy()), list(op.OutputsAsNumpy())
    out = tensor_name(outs[0])

    if kind == B.DEQUANTIZE:
        consts[outs[0]] = buffer_array(ins[0]).astype(np.float32)
        continue

    def value(t):
        if t in names:
            return names[t]
        array = consts.get(t)
        if array is None:
            array = buffer_array(t).astype(np.float32)
        # Per-channel constants of element-wise ops: [C] or [1,1,1,C] -> [1,C,1,1].
        return const(tensor_name(t) + "_nchw", array.reshape(-1)[None, :, None, None] if array.size > 1 else array.reshape(1))

    if kind in (B.CONV_2D, B.DEPTHWISE_CONV_2D):
        weights, bias = consts[ins[1]], consts[ins[2]]
        if kind == B.CONV_2D:
            o = options(op, tflite.Conv2DOptions)
            kernel = weights.transpose(0, 3, 1, 2)                 # OHWI -> OIHW
            group = 1
        else:
            o = options(op, tflite.DepthwiseConv2DOptions)
            kernel = weights.transpose(3, 0, 1, 2)                 # 1HWC -> C1HW
            group = kernel.shape[0]
            assert o.DepthMultiplier() == 1
        assert o.DilationHFactor() == 1 and o.DilationWFactor() == 1
        stride = [o.StrideH(), o.StrideW()]
        in_hw, out_hw = shape(ins[0])[1:3], shape(outs[0])[1:3]
        pads = same_pads(in_hw, out_hw, kernel.shape[2:], stride) if o.Padding() == tflite.Padding.SAME else [0, 0, 0, 0]
        w = const(out + "_w", kernel)
        b = const(out + "_b", bias)
        nodes.append(helper.make_node("Conv", [names[ins[0]], w, b], [out], kernel_shape=list(kernel.shape[2:]),
                                      strides=stride, pads=pads, group=group))
        names[outs[0]] = activation(out, o.FusedActivationFunction())
    elif kind == "Convolution2DTransposeBias":
        # MediaPipe's custom op: custom options are TfLiteTransposeConvParams {padding, stride_w, stride_h}.
        padding, stride_w, stride_h = np.frombuffer(op.CustomOptionsAsNumpy().tobytes(), np.int32)[:3]
        weights, bias = consts[ins[1]], consts[ins[2]]
        kernel = weights.transpose(3, 0, 1, 2)                     # OHWI -> IOHW
        in_hw, out_hw = shape(ins[0])[1:3], shape(outs[0])[1:3]
        k = kernel.shape[2:]
        total = [(in_hw[j] - 1) * [stride_h, stride_w][j] + k[j] - out_hw[j] for j in range(2)]
        assert padding == 1 and min(total) >= 0  # SAME
        pads = [total[0] // 2, total[1] // 2, total[0] - total[0] // 2, total[1] - total[1] // 2]
        nodes.append(helper.make_node("ConvTranspose", [names[ins[0]], const(out + "_w", kernel), const(out + "_b", bias)],
                                      [out], kernel_shape=list(k), strides=[int(stride_h), int(stride_w)], pads=pads))
        names[outs[0]] = out
    elif kind in (B.ADD, B.MUL):
        cls = tflite.AddOptions if kind == B.ADD else tflite.MulOptions
        fused = options(op, cls).FusedActivationFunction() if op.BuiltinOptions() is not None else 0
        nodes.append(helper.make_node("Add" if kind == B.ADD else "Mul", [value(ins[0]), value(ins[1])], [out]))
        names[outs[0]] = activation(out, fused)
    elif kind in (B.RELU, B.HARD_SWISH, B.LOGISTIC):
        onnx_op = {B.RELU: "Relu", B.HARD_SWISH: "HardSwish", B.LOGISTIC: "Sigmoid"}[kind]
        nodes.append(helper.make_node(onnx_op, [names[ins[0]]], [out]))
        names[outs[0]] = out
    elif kind == B.MEAN:
        axes = buffer_array(ins[1]).tolist()
        assert sorted(axes) == [1, 2] and options(op, tflite.ReducerOptions).KeepDims()
        nodes.append(helper.make_node("ReduceMean", [names[ins[0]]], [out], axes=[2, 3], keepdims=1))
        names[outs[0]] = out
    elif kind == B.RESIZE_BILINEAR:
        o = options(op, tflite.ResizeBilinearOptions)
        mode = "align_corners" if o.AlignCorners() else "half_pixel" if o.HalfPixelCenters() else "asymmetric"
        size = buffer_array(ins[1]).tolist()
        sizes = const(out + "_sizes", np.array([1, shape(ins[0])[3], size[0], size[1]], np.int64))
        nodes.append(helper.make_node("Resize", [names[ins[0]], "", "", sizes], [out], mode="linear",
                                      coordinate_transformation_mode=mode))
        names[outs[0]] = out
    else:
        raise NotImplementedError(f"operator {kind} ({op_names[op.OpcodeIndex()]})")

result = graph.OutputsAsNumpy()[0]
nodes.append(helper.make_node("Identity", [names[result]], ["mask"]))
_, OH, OW, OC = shape(result)
onnx_graph = helper.make_graph(nodes, "selfie_segmenter_landscape", [graph_input],
                               [helper.make_tensor_value_info("mask", TensorProto.FLOAT, [1, OC, OH, OW])], inits)
onnx_model = helper.make_model(onnx_graph, opset_imports=[helper.make_opsetid("", 14)],
                               producer_name="Matte Studio convert_selfie_segmenter.py")
onnx_model.doc_string = ("MediaPipe Selfie Segmentation (landscape) by Google, Apache License 2.0, "
                         "converted from LiteRT to ONNX (NCHW) for Matte Studio.")
onnx.checker.check_model(onnx_model)
onnx.save(onnx_model, DST)
print("saved", DST, len(nodes), "nodes")

# Optional check: the ONNX model must give the same mask as the original on the given images.
if len(sys.argv) > 3:
    import onnxruntime as ort
    from ai_edge_litert.interpreter import Interpreter
    from PIL import Image
    tfl = Interpreter(model_path=SRC)
    tfl.allocate_tensors()
    sess = ort.InferenceSession(DST)
    worst = 0.0
    for path in sys.argv[3:]:
        img = np.asarray(Image.fromarray(np.load(path)).resize((W, H), Image.BOX), np.float32) / 255
        tfl.set_tensor(tfl.get_input_details()[0]["index"], img[None])
        tfl.invoke()
        a = tfl.get_tensor(tfl.get_output_details()[0]["index"])[0, ..., 0]
        b = sess.run(None, {"image": img.transpose(2, 0, 1)[None].copy()})[0][0, 0]
        worst = max(worst, float(np.abs(a - b).max()))
    print(f"max |tflite - onnx| over {len(sys.argv) - 3} images: {worst:.2e}")
