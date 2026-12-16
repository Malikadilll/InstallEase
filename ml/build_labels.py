"""Build A-D labels and leakage-safe splits from everything in ml/data/raw/.

Improvements over the original report's labelling:
  * Grade uses defect count and covered area, not only the single most severe box.
  * Classification datasets with an undamaged class ("good") give real A images,
    instead of relying only on detection images that merely have no boxes.
  * Roboflow augmented copies (name_jpg.rf.<hash>.jpg) and visually identical
    images (perceptual hash) are grouped, and a group never spans two splits.
  * Optional count/area grade upgrades (off by default, see config.yaml).
  * Human labels from ml/data/labels_manual.csv override proxy labels. Once there
    are >= 200 of them, the test split is built from human-labelled images only.

Output: ml/data/labels.csv
Usage:  ml\\.venv\\Scripts\\python ml\\build_labels.py
"""
import csv
import hashlib
import random
import re
from collections import Counter, defaultdict
from pathlib import Path

import yaml
from PIL import Image

ROOT = Path(__file__).resolve().parent
RAW = ROOT / "data" / "raw"
OUT = ROOT / "data" / "labels.csv"
MANUAL = ROOT / "data" / "labels_manual.csv"
IMG_EXT = {".jpg", ".jpeg", ".png", ".bmp", ".webp"}
GRADES = "ABCD"
RANK = {g: i for i, g in enumerate(GRADES)}


def norm(name: str) -> str:
    return re.sub(r"[\s_\-]+", "", str(name).lower())


def group_stem(path: Path) -> str:
    """Roboflow names copies <orig>_jpg.rf.<hash>.jpg; strip to <orig>. Laptop photos are
    named <deviceID>_<6-digit photo no>_<side>: keep only the device ID so every photo of
    one physical device stays in the same split."""
    s = re.sub(r"_(jpe?g|png|bmp|webp)\.rf\.[0-9a-f]+$", "", path.stem, flags=re.I)
    return re.sub(r"_\d{6}_[A-Za-z-]+$", "", s)


def dhash(path: Path) -> str:
    with Image.open(path) as im:
        im = im.convert("L").resize((9, 8))
        px = list(im.tobytes())
    bits = "".join("1" if px[r * 9 + c] > px[r * 9 + c + 1] else "0" for r in range(8) for c in range(8))
    return f"{int(bits, 2):016x}"


def yolo_names(ds: Path):
    for y in ds.rglob("data.yaml"):
        names = yaml.safe_load(y.read_text()).get("names")
        if isinstance(names, dict):
            names = [names[k] for k in sorted(names)]
        return names
    return None


def proxy_grade(boxes, cfg, class_map, unknown):
    """boxes: list of (class_name, area_fraction). Returns grade or None (skip)."""
    p = cfg["proxy"]
    if not boxes:
        return "A" if p["empty_is_a"] else None
    sev, area = [], Counter()
    for name, a in boxes:
        g = class_map.get(norm(name))
        if g is None:
            unknown[name] += 1
            continue
        sev.append(g)
        area[g] += a
    if not sev:
        return None
    grade = max(sev, key=RANK.get)
    if grade == "A":  # an "undamaged" box next to damage boxes is meaningless
        return "A"
    if not p.get("upgrades"):
        return grade
    if grade == "B" and (sev.count("B") >= p["many_defects"] or area["B"] >= p["area_upgrade_b"]):
        grade = "C"
    if grade == "C" and area["C"] >= p["area_upgrade_c"]:
        grade = "D"
    return grade


def scan(cfg):
    class_map = {norm(k): v for k, v in cfg["class_map"].items()}
    unknown, rows = Counter(), []
    for ds in sorted(p for p in RAW.iterdir() if p.is_dir()):
        names = yolo_names(ds)
        imgs = [f for f in ds.rglob("*") if f.suffix.lower() in IMG_EXT]
        for img in imgs:
            if names is not None:  # YOLO detection export
                lbl = Path(str(img.parent).replace("images", "labels")) / (img.stem + ".txt")
                if not lbl.exists():
                    continue
                boxes = []
                for line in lbl.read_text().split("\n"):
                    parts = line.split()
                    if len(parts) < 5:
                        continue
                    cls = int(float(parts[0]))
                    nums = list(map(float, parts[1:]))
                    if len(nums) == 4:  # bbox: cx cy w h
                        a = nums[2] * nums[3]
                    else:  # polygon x1 y1 x2 y2 ...: shoelace area (a box would overstate thin scratches)
                        xs, ys = nums[0::2], nums[1::2]
                        a = abs(sum(xs[i] * ys[i - 1] - xs[i - 1] * ys[i] for i in range(len(xs)))) / 2
                    boxes.append((names[cls] if cls < len(names) else str(cls), a))
                grade = proxy_grade(boxes, cfg, class_map, unknown)
                kind = "empty" if not boxes else "proxy"
            else:  # folder classification export: <split>/<class>/<img>
                cname = img.parent.name
                grade = class_map.get(norm(cname))
                if grade is None:
                    unknown[cname] += 1
                kind = "class"
            if grade is None:
                continue
            rows.append({"path": str(img.relative_to(ROOT)).replace("\\", "/"), "grade": grade,
                         "kind": kind, "source": ds.name, "stem": f"{ds.name}/{group_stem(img)}"})
    return rows, unknown


def dedupe_and_group(rows):
    seen, out = set(), []
    for r in rows:
        h = hashlib.md5((ROOT / r["path"]).read_bytes()).hexdigest()
        if h in seen:
            continue
        seen.add(h)
        r["dhash"] = dhash(ROOT / r["path"])
        out.append(r)
    # union-find over shared Roboflow stem or identical perceptual hash
    parent = list(range(len(out)))

    def find(i):
        while parent[i] != i:
            parent[i] = parent[parent[i]]
            i = parent[i]
        return i

    for key in ("stem", "dhash"):
        first = {}
        for i, r in enumerate(out):
            j = first.setdefault(r[key], i)
            parent[find(i)] = find(j)
    for i, r in enumerate(out):
        r["group"] = find(i)
    return out


def apply_manual(rows):
    if not MANUAL.exists():
        return 0
    manual = {}
    with MANUAL.open(newline="") as f:
        for m in csv.DictReader(f):
            manual[m["path"]] = m["grade"]
    kept = []
    for r in rows:
        g = manual.get(r["path"])
        if g == "X":  # rejected as unusable in the labeling tool
            continue
        if g in GRADES:
            r["grade"], r["kind"] = g, "manual"
        kept.append(r)
    rows[:] = kept
    return sum(1 for r in rows if r["kind"] == "manual")


def split(rows, cfg):
    s = cfg["split"]
    empty_ok = cfg["proxy"].get("empty_in_test", False)
    rng = random.Random(s["seed"])
    groups = defaultdict(list)
    for r in rows:
        groups[r["group"]].append(r)
    n_manual = sum(1 for r in rows if r["kind"] == "manual")
    human_test = n_manual >= 200

    def test_ok(g):
        kinds = {r["kind"] for r in groups[g]}
        return kinds == {"manual"} if human_test else (empty_ok or "empty" not in kinds)

    # stratify by the group's majority grade
    by_grade = defaultdict(list)
    for g, members in groups.items():
        by_grade[Counter(r["grade"] for r in members).most_common(1)[0][0]].append(g)
    for grade, gs in by_grade.items():
        rng.shuffle(gs)
        n = sum(len(groups[g]) for g in gs)
        quota_test, quota_val = s["test"] * n, s["val"] * n
        if human_test:  # test is all human-labelled groups
            quota_test = float("inf")
        t = v = 0
        for g in gs:
            size = len(groups[g])
            if t < quota_test and test_ok(g):
                name, t = "test", t + size
            elif v < quota_val:
                name, v = "val", v + size
            else:
                name = "train"
            for r in groups[g]:
                r["split"] = name
    return human_test


def main():
    cfg = yaml.safe_load((ROOT / "config.yaml").read_text())
    rows, unknown = scan(cfg)
    rows = dedupe_and_group(rows)
    n_manual = apply_manual(rows)
    human_test = split(rows, cfg)
    with OUT.open("w", newline="") as f:
        w = csv.DictWriter(f, ["path", "grade", "split", "kind", "source", "group"], extrasaction="ignore")
        w.writeheader()
        w.writerows(rows)
    print(f"{len(rows)} images -> {OUT}")
    print(f"human labels: {n_manual}  test split from human labels only: {human_test}")
    for sp in ("train", "val", "test"):
        c = Counter(r["grade"] for r in rows if r["split"] == sp)
        print(f"  {sp:5s}", {g: c[g] for g in GRADES}, "total", sum(c.values()))
    print("by kind:", dict(Counter(r["kind"] for r in rows)))
    print("by source:", dict(Counter(r["source"] for r in rows)))
    if unknown:
        print("\nUNMAPPED class names (add them to class_map in config.yaml):")
        for k, v in unknown.most_common():
            print(f"  {k!r}: {v}")


if __name__ == "__main__":
    main()
