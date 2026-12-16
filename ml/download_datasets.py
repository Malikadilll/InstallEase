"""Fetch datasets into ml/data/raw/<name>/.

Two sources, both optional:
  1. Roboflow Universe projects listed in config.yaml (needs the ROBOFLOW_API_KEY
     environment variable: Roboflow -> Settings -> API Keys).
  2. Zips you already downloaded yourself, placed in ml/data/zips/ (any Roboflow
     export: YOLO detection or folder classification). They are extracted as-is.

Usage:  ml\\.venv\\Scripts\\python ml\\download_datasets.py [--zips-only]
"""
import os
import sys
import zipfile
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parent
RAW = ROOT / "data" / "raw"
ZIPS = ROOT / "data" / "zips"


def extract_zips():
    ZIPS.mkdir(parents=True, exist_ok=True)
    for z in sorted(ZIPS.glob("*.zip")):
        dest = RAW / z.stem
        if dest.exists():
            print(f"[skip] {z.name} already extracted")
            continue
        print(f"[unzip] {z.name} -> {dest}")
        with zipfile.ZipFile(z) as f:
            f.extractall(dest)


def download_roboflow(cfg):
    key = os.environ.get("ROBOFLOW_API_KEY")
    if not key:
        print("ROBOFLOW_API_KEY not set; skipping Roboflow downloads.")
        return
    from roboflow import Roboflow

    rf = Roboflow(api_key=key)
    for d in cfg.get("roboflow", []):
        name = f"{d['workspace']}__{d['project']}"
        dest = RAW / name
        if dest.exists() and any(dest.iterdir()):
            print(f"[skip] {name} already downloaded")
            continue
        print(f"[download] {name} v{d['version']} ({d['format']})")
        try:
            rf.workspace(d["workspace"]).project(d["project"]).version(d["version"]).download(
                d["format"], location=str(dest)
            )
        except Exception as e:  # keep going with the other datasets
            print(f"  !! failed: {e}\n  Check the workspace/project/version on the dataset page.")


def main():
    cfg = yaml.safe_load((ROOT / "config.yaml").read_text())
    RAW.mkdir(parents=True, exist_ok=True)
    extract_zips()
    if "--zips-only" not in sys.argv:
        download_roboflow(cfg)
    print("Datasets in", RAW)
    for p in sorted(RAW.iterdir()):
        n = sum(1 for f in p.rglob("*") if f.suffix.lower() in {".jpg", ".jpeg", ".png", ".bmp", ".webp"})
        print(f"  {p.name}: {n} images")


if __name__ == "__main__":
    main()
