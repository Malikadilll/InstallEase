"""Export ml/output/model.pt (written by train.py) to ml/output/condition_model.onnx.

ONNX contract: input "image" float32 [batch,3,224,224] RGB in 0..1 (normalisation is inside);
output "calibrated_logits" float32 [batch,4] in order A,B,C,D.
Needs: pip install onnx onnxscript onnxruntime
"""
import sys
from pathlib import Path

import numpy as np
import torch

from train import Exported, build_model

OUT = Path(__file__).resolve().parent / "output"


def export() -> float:
    ck = torch.load(OUT / "model.pt", weights_only=True)
    model = build_model(ck["arch"])
    model.load_state_dict(ck["state"])
    exp = Exported(model.eval(), np.array(ck["bias"], dtype=np.float32)).eval()
    size = ck["img_size"]
    path = OUT / "condition_model.onnx"
    torch.onnx.export(exp, (torch.rand(1, 3, size, size),), str(path), input_names=["image"],
                      output_names=["calibrated_logits"], dynamic_shapes={"image": {0: torch.export.Dim("batch", min=1, max=64)}},
                      opset_version=18, dynamo=True, external_data=False)
    import onnxruntime as ort

    sess = ort.InferenceSession(str(path), providers=["CPUExecutionProvider"])
    x = torch.rand(3, 3, size, size)
    with torch.no_grad():
        diff = float(np.abs(sess.run(None, {"image": x.numpy()})[0] - exp(x).numpy()).max())
    print(f"wrote {path}  ({path.stat().st_size/1e6:.1f} MB), max |onnx - torch| = {diff:.2e}")
    return diff


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    export()
