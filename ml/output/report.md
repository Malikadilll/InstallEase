# Condition model retraining report

| | Baseline (old) | This run |
|---|---|---|
| Test accuracy | 63.2% | 64.0% |
| Test macro F1 | 0.611 | 0.626 |

- Architecture: mobilenet_v3_large fully fine-tuned (full run)
- Test images: 614 (human-labelled only: False)
- Prior-correction alpha (chosen on validation): 0.0
- Per-class F1: A 0.591, B 0.530, C 0.642, D 0.742
- ONNX: input `image` [batch,3,224,224] RGB scaled to 0..1 (normalisation is inside the model); output `calibrated_logits` [batch,4] in order A,B,C,D.

Confusion matrix (rows actual, columns predicted, A/B/C/D):
```
  55   12   12   12
  24   84   43   36
   6   14   96    9
  10   20   23  158
```

Note: the baseline was measured on a different test split and dataset, so the two columns are
only roughly comparable. Unless the test split is human-labelled, these numbers measure agreement
with proxy defect-to-grade labels, not real-world grading accuracy.
