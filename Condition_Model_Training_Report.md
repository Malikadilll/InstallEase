# InstallEase condition model training report

## Result

A MobileNetV2 A–D classifier was trained from the two supplied YOLO defect archives and exported to ONNX for the ASP.NET app. A class-prior correction was selected using validation data only; the test split was used once for the reported final metrics.

- Images after exact-duplicate removal: 4,074
- Split: 2,849 train, 613 validation, 612 test
- Test accuracy: 63.2% (up from 61.1% before calibration)
- Test macro F1: 0.611 (up from 0.595)
- Calibration weight: 0.5, selected on validation
- ONNX Runtime load/output check: passed
- Training device: CPU

Per-class test F1: A 0.508, B 0.583, C 0.631, D 0.721.

Confusion matrix (actual rows, predicted columns, order A/B/C/D):

```text
[[45, 15, 16, 14],
 [21, 93, 32, 24],
 [ 6, 14, 93, 18],
 [15, 27, 23, 156]]
```

## Provisional labels used

The supplied archives do not contain InstallEase A–D labels. I assigned each image the grade of its most severe YOLO defect annotation. Empty annotation files were treated as A. In the electronics dataset: broken/crack → D, dent → C, discoloration/scratch → B. In the laptop dataset: broken parts, missing keys/keyboard/parts, broken bezel and screen crack → D; hard scratch, minor crack and minor dent → C; faded key, minor scratch, screen stain, sticker mark and faded touchpad → B. Images without annotations → A.

This mapping is exploratory. Empty annotations may mean “not annotated,” and defect severity alone does not establish overall device condition.

## Interpretation

The model improved to 63.2% accuracy and 0.611 macro F1 against the provisional labels, still below the proposal’s 80% accuracy and 0.75 macro F1 goals. These results do not establish real-world condition-grading accuracy. To pursue the proposal target, label photographs by human reviewers using the agreed A–D rubric, keep each physical device in only one split, then retrain and evaluate on the untouched test set.
