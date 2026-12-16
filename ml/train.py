"""Fine-tune an A-D condition classifier and export ONNX for the ASP.NET app.

Improvements over the original model (frozen MobileNetV2 + linear head on cached features):
  * Whole network is fine-tuned (head warm-up, then all layers), with augmentation.
  * Class-weighted, label-smoothed loss; early stopping on validation macro-F1.
  * Horizontal-flip test-time augmentation.
  * Prior correction strength chosen on validation only (same idea as before).
  * Normalisation is baked into the ONNX graph: the app feeds RGB in [0,1].

Outputs in ml/output/: condition_model.onnx, metrics.json, report.md, predictions.csv
Usage:  ml\\.venv\\Scripts\\python ml\\train.py [--quick]
"""
import csv
import json
import sys
import time
from collections import Counter
from pathlib import Path

import numpy as np
import torch
import torch.nn as nn
import yaml
from PIL import Image
from torch.utils.data import DataLoader, Dataset
from torchvision import models, transforms

ROOT = Path(__file__).resolve().parent
DATA = ROOT / "data"
CACHE = DATA / "cache"
OUT = ROOT / "output"
GRADES = "ABCD"
MEAN, STD = [0.485, 0.456, 0.406], [0.229, 0.224, 0.225]
BASELINE = {"accuracy": 0.6324, "macro_f1": 0.6107}


def cached(path: str, size: int) -> Path:
    """Resize once to (size+32) shorter side and cache as JPEG for fast epochs."""
    dst = CACHE / str(size) / (path.replace("/", "__").rsplit(".", 1)[0] + ".jpg")
    if not dst.exists():
        dst.parent.mkdir(parents=True, exist_ok=True)
        with Image.open(ROOT / path) as im:
            im = im.convert("RGB")
            s = (size + 32) / min(im.size)
            im.resize((max(1, round(im.width * s)), max(1, round(im.height * s))), Image.BICUBIC).save(dst, quality=92)
    return dst


class Images(Dataset):
    def __init__(self, rows, tf, size):
        self.rows, self.tf, self.size = rows, tf, size

    def __len__(self):
        return len(self.rows)

    def __getitem__(self, i):
        r = self.rows[i]
        with Image.open(cached(r["path"], self.size)) as im:
            x = self.tf(im.convert("RGB"))
        return x, GRADES.index(r["grade"])


def build_model(arch):
    if arch == "efficientnet_b0":
        m = models.efficientnet_b0(weights=models.EfficientNet_B0_Weights.IMAGENET1K_V1)
    else:
        m = models.mobilenet_v3_large(weights=models.MobileNet_V3_Large_Weights.IMAGENET1K_V2)
    m.classifier[-1] = nn.Linear(m.classifier[-1].in_features, 4)
    return m


@torch.no_grad()
def predict(model, loader):
    model.eval()
    logits, ys = [], []
    for x, y in loader:
        logits.append((model(x) + model(torch.flip(x, dims=[3]))) / 2)  # flip TTA
        ys.append(y)
    return torch.cat(logits).numpy(), torch.cat(ys).numpy()


def confusion_matrix(y, p, labels=range(4)):
    cm = np.zeros((len(labels), len(labels)), dtype=int)
    for a, b in zip(y, p):
        cm[a, b] += 1
    return cm


def precision_recall_fscore_support(y, p, labels=range(4), zero_division=0):
    cm = confusion_matrix(y, p, labels)
    tp = np.diag(cm).astype(float)
    pred, true = cm.sum(0), cm.sum(1)
    prec = np.divide(tp, pred, out=np.zeros_like(tp), where=pred > 0)
    rec = np.divide(tp, true, out=np.zeros_like(tp), where=true > 0)
    f1 = np.divide(2 * prec * rec, prec + rec, out=np.zeros_like(tp), where=(prec + rec) > 0)
    return prec, rec, f1, true


def accuracy_score(y, p):
    return float(np.mean(np.asarray(y) == np.asarray(p))) if len(y) else 0.0


def macro_f1(y, p):
    return float(precision_recall_fscore_support(y, p)[2].mean())


def run_epoch(model, loader, opt, loss_fn, sched=None):
    model.train()
    total, n = 0.0, 0
    for x, y in loader:
        opt.zero_grad()
        loss = loss_fn(model(x), y)
        loss.backward()
        opt.step()
        if sched:
            sched.step()
        total += loss.item() * len(y)
        n += len(y)
    return total / max(n, 1)


class Exported(nn.Module):
    """RGB [0,1] NCHW in -> calibrated logits out (normalisation + prior correction inside)."""

    def __init__(self, model, bias):
        super().__init__()
        self.model = model
        self.register_buffer("mean", torch.tensor(MEAN).view(1, 3, 1, 1))
        self.register_buffer("std", torch.tensor(STD).view(1, 3, 1, 1))
        self.register_buffer("bias", torch.tensor(bias, dtype=torch.float32).view(1, 4))

    def forward(self, image):
        return self.model((image - self.mean) / self.std) + self.bias


def main():
    quick = "--quick" in sys.argv
    cfg = yaml.safe_load((ROOT / "config.yaml").read_text())["train"]
    torch.manual_seed(0)
    torch.set_num_threads(max(1, torch.get_num_threads()))
    size = cfg["img_size"]
    with (DATA / "labels.csv").open(newline="") as f:
        rows = list(csv.DictReader(f))
    if quick:  # tiny random sample, only to check the pipeline runs end to end
        import random
        rows = random.Random(0).sample(rows, min(240, len(rows)))
    split = {s: [r for r in rows if r["split"] == s] for s in ("train", "val", "test")}
    for s, rs in split.items():
        print(s, len(rs), dict(Counter(r["grade"] for r in rs)))

    train_tf = transforms.Compose([
        transforms.RandomResizedCrop(size, scale=(0.6, 1.0), ratio=(0.75, 1.33)),
        transforms.RandomHorizontalFlip(),
        transforms.RandomRotation(10),
        transforms.ColorJitter(0.25, 0.25, 0.2, 0.02),
        transforms.ToTensor(), transforms.Normalize(MEAN, STD)])
    eval_tf = transforms.Compose([transforms.Resize((size, size)), transforms.ToTensor(), transforms.Normalize(MEAN, STD)])
    w = cfg["workers"] if not quick else 0
    kw = dict(num_workers=w, persistent_workers=w > 0)
    train_dl = DataLoader(Images(split["train"], train_tf, size), batch_size=cfg["batch_size"], shuffle=True, drop_last=True, **kw)
    val_dl = DataLoader(Images(split["val"], eval_tf, size), batch_size=64, **kw)
    test_dl = DataLoader(Images(split["test"], eval_tf, size), batch_size=64, **kw)

    print("caching resized images ...")
    for r in rows:
        cached(r["path"], size)

    counts = Counter(GRADES.index(r["grade"]) for r in split["train"])
    prior = np.array([counts[i] for i in range(4)], dtype=np.float64) + 1
    prior /= prior.sum()
    weights = torch.tensor((1 / prior) / (1 / prior).mean(), dtype=torch.float32)
    loss_fn = nn.CrossEntropyLoss(weight=weights, label_smoothing=cfg["label_smoothing"])

    model = build_model(cfg["arch"])
    head_epochs = 1 if quick else cfg["head_epochs"]
    ft_epochs = 1 if quick else cfg["finetune_epochs"]

    # Stage 1: train the head with the backbone frozen.
    for p in model.features.parameters():
        p.requires_grad = False
    opt = torch.optim.AdamW([p for p in model.parameters() if p.requires_grad], lr=cfg["lr_head"], weight_decay=cfg["weight_decay"])
    for e in range(head_epochs):
        t = time.time()
        loss = run_epoch(model, train_dl, opt, loss_fn)
        lv, yv = predict(model, val_dl)
        print(f"[head {e+1}/{head_epochs}] loss {loss:.3f} val macroF1 {macro_f1(yv, lv.argmax(1)):.3f} ({time.time()-t:.0f}s)")

    # Stage 2: fine-tune everything with a cosine schedule and early stopping.
    for p in model.parameters():
        p.requires_grad = True
    opt = torch.optim.AdamW(model.parameters(), lr=cfg["lr_finetune"], weight_decay=cfg["weight_decay"])
    sched = torch.optim.lr_scheduler.OneCycleLR(opt, max_lr=cfg["lr_finetune"], total_steps=max(1, ft_epochs * len(train_dl)), pct_start=0.15)
    best, best_state, bad = -1.0, None, 0
    for e in range(ft_epochs):
        t = time.time()
        loss = run_epoch(model, train_dl, opt, loss_fn, sched)
        lv, yv = predict(model, val_dl)
        f1 = macro_f1(yv, lv.argmax(1))
        print(f"[finetune {e+1}/{ft_epochs}] loss {loss:.3f} val acc {accuracy_score(yv, lv.argmax(1)):.3f} macroF1 {f1:.3f} ({time.time()-t:.0f}s)")
        if f1 > best:
            best, best_state, bad = f1, {k: v.clone() for k, v in model.state_dict().items()}, 0
        else:
            bad += 1
            if bad >= cfg["patience"]:
                print("early stop")
                break
    model.load_state_dict(best_state)
    OUT.mkdir(exist_ok=True)

    # Prior correction: logits - alpha*log(prior), alpha picked on validation only.
    lv, yv = predict(model, val_dl)
    alphas = np.linspace(0, 1, 11)
    alpha = max(alphas, key=lambda a: macro_f1(yv, (lv - a * np.log(prior)).argmax(1)))
    bias = (-alpha * np.log(prior)).astype(np.float32)

    lt, yt = predict(model, test_dl)
    pt = (lt + bias).argmax(1)
    p, r, f, s = precision_recall_fscore_support(yt, pt, labels=range(4), zero_division=0)
    metrics = {
        "label_source": "see build_labels.py (proxy defect grades + any human labels)",
        "arch": cfg["arch"], "quick_run": quick,
        "test_images": int(len(yt)),
        "test_accuracy": float(accuracy_score(yt, pt)),
        "test_macro_f1": float(macro_f1(yt, pt)),
        "val_macro_f1": float(macro_f1(yv, (lv + bias).argmax(1))),
        "prior_correction_alpha": float(alpha),
        "confusion_matrix": confusion_matrix(yt, pt, labels=range(4)).tolist(),
        "per_class": {g: {"precision": float(p[i]), "recall": float(r[i]), "f1": float(f[i]), "support": int(s[i])} for i, g in enumerate(GRADES)},
        "test_from_human_labels_only": all(r_["kind"] == "manual" for r_ in split["test"]) and len(split["test"]) > 0,
        "baseline": BASELINE,
    }

    torch.save({"state": model.state_dict(), "bias": bias.tolist(), "arch": cfg["arch"], "img_size": size}, OUT / "model.pt")
    (OUT / "metrics.json").write_text(json.dumps(metrics, indent=2))
    try:  # needs the onnx packages; if missing, run export_onnx.py later
        from export_onnx import export
        metrics["onnx_max_abs_diff_vs_torch"] = export()
        (OUT / "metrics.json").write_text(json.dumps(metrics, indent=2))
    except Exception as e:
        print(f"ONNX export skipped ({e}). Run ml\\export_onnx.py once the onnx packages are installed.")

    # Predictions for every image: used by the labeling tool to show uncertain ones first.
    all_dl = DataLoader(Images(rows, eval_tf, size), batch_size=64, **kw)
    la, _ = predict(model, all_dl)
    prob = torch.softmax(torch.tensor(la + bias), 1).numpy()
    with (OUT / "predictions.csv").open("w", newline="") as f:
        wr = csv.writer(f)
        wr.writerow(["path", "label", "pred", "confidence", "pA", "pB", "pC", "pD"])
        for row, pr in zip(rows, prob):
            wr.writerow([row["path"], row["grade"], GRADES[pr.argmax()], f"{pr.max():.3f}", *[f"{v:.3f}" for v in pr]])

    cm = "\n".join(" ".join(f"{v:4d}" for v in line) for line in metrics["confusion_matrix"])
    (OUT / "report.md").write_text(f"""# Condition model retraining report

| | Baseline (old) | This run |
|---|---|---|
| Test accuracy | {BASELINE['accuracy']:.1%} | {metrics['test_accuracy']:.1%} |
| Test macro F1 | {BASELINE['macro_f1']:.3f} | {metrics['test_macro_f1']:.3f} |

- Architecture: {cfg['arch']} fully fine-tuned ({'quick smoke run' if quick else 'full run'})
- Test images: {metrics['test_images']} (human-labelled only: {metrics['test_from_human_labels_only']})
- Prior-correction alpha (chosen on validation): {alpha:.1f}
- Per-class F1: {', '.join(f"{g} {metrics['per_class'][g]['f1']:.3f}" for g in GRADES)}
- ONNX: input `image` [batch,3,{size},{size}] RGB scaled to 0..1 (normalisation is inside the model); output `calibrated_logits` [batch,4] in order A,B,C,D.

Confusion matrix (rows actual, columns predicted, A/B/C/D):
```
{cm}
```

Note: the baseline was measured on a different test split and dataset, so the two columns are
only roughly comparable. Unless the test split is human-labelled, these numbers measure agreement
with proxy defect-to-grade labels, not real-world grading accuracy.
""")
    print(json.dumps({k: metrics[k] for k in ("test_accuracy", "test_macro_f1", "prior_correction_alpha")}, indent=1))


if __name__ == "__main__":
    sys.stdout.reconfigure(encoding="utf-8", errors="replace")
    sys.stderr.reconfigure(encoding="utf-8", errors="replace")
    main()
