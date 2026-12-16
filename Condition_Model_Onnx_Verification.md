# ONNX model verification

I ran the packaged ONNX model through ONNX Runtime on the prepared held-out test images.

- Images: 612
- Result: 63.2% accuracy, 0.611 macro F1
- Input: `image`, dynamic batch × 3 × 224 × 224
- Output: `calibrated_logits`, dynamic batch × 4
- Provider: CPUExecutionProvider
- Runtime inference: passed

These labels are provisional defect-to-grade mappings, not human-verified product grades. This verifies the ONNX artifact and its output shape on real dataset images; it does not verify that the ASP.NET app builds or that SQL Server and browser flows work. No .NET SDK or LocalDB was available here, and an SDK download attempt failed at TLS authentication.
