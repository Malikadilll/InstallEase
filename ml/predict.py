"""Grade device photos with the ONNX condition model. Called by the ASP.NET app (ConditionModel.cs).

Usage:  python predict.py <model.onnx> <image> [<image> ...]
Prints one JSON object to stdout:
  {"images":[{"path":..., "grade":"B", "confidence":0.71, "probs":{"A":..,"B":..,"C":..,"D":..}} | {"path":..., "error":"..."}],
   "overall": {...same fields, from the average of all readable images...} or null}
Preprocessing matches train.py: EXIF-rotate, RGB, shorter side -> 256 (bicubic), then 224x224, values 0..1.
"""
import json
import sys

import numpy as np
import onnxruntime as ort
from PIL import Image, ImageOps

GRADES = "ABCD"
SIZE = 224


def load(path):
    with Image.open(path) as im:
        im = ImageOps.exif_transpose(im).convert("RGB")
        s = (SIZE + 32) / min(im.size)
        im = im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.BICUBIC)
        im = im.resize((SIZE, SIZE), Image.BILINEAR)
    return np.asarray(im, dtype=np.float32).transpose(2, 0, 1) / 255.0


def softmax(x):
    e = np.exp(x - x.max(axis=-1, keepdims=True))
    return e / e.sum(axis=-1, keepdims=True)


def describe(p):
    i = int(p.argmax())
    return {"grade": GRADES[i], "confidence": round(float(p[i]), 4), "probs": {g: round(float(v), 4) for g, v in zip(GRADES, p)}}


def main():
    if len(sys.argv) < 3:
        print(json.dumps({"error": "usage: predict.py <model.onnx> <image> [...]"}))
        return 2
    sess = ort.InferenceSession(sys.argv[1], providers=["CPUExecutionProvider"])
    results, arrays = [], []
    for path in sys.argv[2:]:
        try:
            arrays.append(load(path))
            results.append({"path": path})
        except Exception as e:  # unreadable/corrupt image: report it, keep going
            results.append({"path": path, "error": str(e)})
    overall = None
    if arrays:
        probs = softmax(sess.run(None, {"image": np.stack(arrays)})[0])
        ok = [r for r in results if "error" not in r]
        for r, p in zip(ok, probs):
            r.update(describe(p))
        overall = describe(probs.mean(axis=0))
    print(json.dumps({"images": results, "overall": overall}))
    return 0


if __name__ == "__main__":
    sys.exit(main())
