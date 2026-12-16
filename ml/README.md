# Condition model pipeline (A–D grading)

Everything runs on CPU from the project folder `C:\Adil\InstallEase`.

## 1. Get the data (pick one or both)
- **Roboflow download:** set your own API key (Roboflow → Settings → API Keys) in your terminal, then run the script:
  ```powershell
  $env:ROBOFLOW_API_KEY = "<your key>"
  ml\.venv\Scripts\python ml\download_datasets.py
  ```
  The dataset list and version numbers are in `ml/config.yaml`; fix a version number there if a download fails.
- **Zips you already have:** copy any Roboflow export zips (YOLO or folder format) into `ml\data\zips\`, then run
  `ml\.venv\Scripts\python ml\download_datasets.py --zips-only`.

## 2. Build labels and splits
```powershell
ml\.venv\Scripts\python ml\build_labels.py
```
If it prints **UNMAPPED class names**, add them to `class_map` in `ml/config.yaml` and run it again.

## 3. Train (about 1–2 hours on this laptop)
```powershell
ml\.venv\Scripts\python ml\train.py
```
Results go to `ml/output/`: `condition_model.onnx`, `metrics.json` and `report.md` (which compares against the old 63.2% / 0.611).

## 4. Manual labelling (the step that improves real accuracy)
```powershell
ml\.venv\Scripts\python ml\label_tool.py
```
Open http://localhost:8765 and press A/B/C/D (X = unusable, S = skip, Z = undo). Test-split images come first,
then the images the model is least sure about. Once you have labelled **200 or more** images, `build_labels.py`
builds the test split from human labels only, so the reported accuracy becomes a real, human-verified number.
Repeat steps 2 and 3 after each labelling session.

## ONNX contract for the app
Input `image`: float32 `[batch, 3, 224, 224]`, RGB scaled to 0..1 (no mean/std, it is inside the model).
Output `calibrated_logits`: `[batch, 4]` in order A, B, C, D; take the argmax.

## How the web app uses the model
The app's "AI condition check" page (owner → Products → **Photos & AI grade**) saves uploaded photos to
`wwwroot/uploads/products/<id>/` and runs `ml/predict.py` with this venv's Python on `Models/condition_model.onnx`
(paths in the `ConditionModel` section of `appsettings.json`). The owner then confirms or changes the suggested grade.

After retraining, copy the new model into the app and re-check existing photos from the product's page:
```powershell
Copy-Item ml\output\condition_model.onnx Models\condition_model.onnx
```
(`train.py --quick` writes a throwaway model to `ml/output/`, so don't copy after a quick run.)
