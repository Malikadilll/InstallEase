"""Manual A-D labeling tool (local web page, standard library only).

Run:   ml\\.venv\\Scripts\\python ml\\label_tool.py      then open http://localhost:8765
Keys:  A B C D = grade   X = unusable (blurry / not a device)   S = skip   Z = undo last

Order: images in the test split first (so the evaluation becomes human-verified),
then the ones where the model is least sure or disagrees with the proxy label
(if ml/output/predictions.csv exists). Labels are saved to ml/data/labels_manual.csv
after every key press; re-run build_labels.py and train.py afterwards.
"""
import csv
import json
import mimetypes
from http.server import BaseHTTPRequestHandler, ThreadingHTTPServer
from pathlib import Path
from urllib.parse import parse_qs, unquote, urlparse

import yaml

ROOT = Path(__file__).resolve().parent
LABELS = ROOT / "data" / "labels.csv"
MANUAL = ROOT / "data" / "labels_manual.csv"
PREDS = ROOT / "output" / "predictions.csv"
RUBRIC = yaml.safe_load((ROOT / "config.yaml").read_text())["rubric"]


def load_queue():
    with LABELS.open(newline="") as f:
        rows = list(csv.DictReader(f))
    preds = {}
    if PREDS.exists():
        with PREDS.open(newline="") as f:
            preds = {p["path"]: p for p in csv.DictReader(f)}

    def priority(r):
        p = preds.get(r["path"])
        uncertain = float(p["confidence"]) if p else 1.0
        disagree = 0 if p and p["pred"] != r["grade"] else 1
        return (r["split"] != "test", disagree, uncertain)

    rows.sort(key=priority)
    for r in rows:
        p = preds.get(r["path"])
        r["model"] = f"{p['pred']} ({float(p['confidence']):.0%})" if p else ""
    return rows


def load_manual():
    if not MANUAL.exists():
        return {}
    with MANUAL.open(newline="") as f:
        return {m["path"]: m["grade"] for m in csv.DictReader(f)}


def save_manual(manual):
    tmp = MANUAL.with_suffix(".tmp")
    with tmp.open("w", newline="") as f:
        w = csv.writer(f)
        w.writerow(["path", "grade"])
        w.writerows(manual.items())
    tmp.replace(MANUAL)


QUEUE, MANUAL_LABELS = load_queue(), load_manual()

PAGE = """<!doctype html><html><head><meta charset="utf-8"><title>InstallEase labeling</title><style>
body{font-family:system-ui,sans-serif;margin:0;background:#111;color:#eee;display:flex;height:100vh}
#img{flex:1;display:flex;align-items:center;justify-content:center;background:#000}
#img img{max-width:100%;max-height:100vh}
aside{width:340px;padding:18px;box-sizing:border-box;overflow:auto}
button{width:100%;margin:4px 0;padding:10px;font-size:15px;text-align:left;border:0;border-radius:6px;cursor:pointer;background:#2a2a2a;color:#eee}
button b{display:inline-block;width:26px}
button.sug{outline:2px solid #7c6cff}
.meta{font-size:13px;color:#aaa;line-height:1.6;word-break:break-all}
progress{width:100%}
</style></head><body><div id="img"><img id="pic"></div><aside>
<h3 style="margin-top:0">Grade this device</h3><div id="btns"></div>
<button onclick="send('X')"><b>X</b>Unusable / not a device</button>
<button onclick="next(1)"><b>S</b>Skip</button><button onclick="undo()"><b>Z</b>Undo last</button>
<p class="meta" id="meta"></p><progress id="prog"></progress><p class="meta" id="count"></p></aside>
<script>
const R=__RUBRIC__;let i=0,hist=[],item=null;
const btns=document.getElementById('btns');
for(const g of 'ABCD'){const b=document.createElement('button');b.id='b'+g;b.innerHTML='<b>'+g+'</b>'+R[g];b.onclick=()=>send(g);btns.appendChild(b)}
async function load(){const r=await (await fetch('/item?i='+i)).json();if(r.done){document.getElementById('meta').textContent='All done!';return}
item=r;i=r.index;document.getElementById('pic').src='/img?p='+encodeURIComponent(r.path);
for(const g of 'ABCD')document.getElementById('b'+g).className=(g==r.proxy?'sug':'');
document.getElementById('meta').innerHTML='Suggested (proxy): <b>'+r.proxy+'</b>'+(r.model?' &middot; model: '+r.model:'')+'<br>split: '+r.split+' &middot; source: '+r.source+'<br>'+r.path;
document.getElementById('prog').max=r.total;document.getElementById('prog').value=r.labelled;
document.getElementById('count').textContent=r.labelled+' labelled of '+r.total+' ('+r.test_left+' test images left)'}
async function send(g){await fetch('/label',{method:'POST',body:JSON.stringify({path:item.path,grade:g})});hist.push(i);next(1)}
function next(d){i+=d;load()}
async function undo(){if(!hist.length)return;i=hist.pop();await fetch('/label',{method:'POST',body:JSON.stringify({path:(await (await fetch('/item?i='+i+'&exact=1')).json()).path,grade:''})});load()}
document.onkeydown=e=>{const k=e.key.toUpperCase();if('ABCDX'.includes(k)&&k.length==1)send(k);else if(k=='S')next(1);else if(k=='Z')undo()};
load();
</script></body></html>""".replace("__RUBRIC__", json.dumps(RUBRIC))


class Handler(BaseHTTPRequestHandler):
    def log_message(self, *a):
        pass

    def send(self, body, ctype="application/json", code=200):
        data = body if isinstance(body, bytes) else body.encode()
        self.send_response(code)
        self.send_header("Content-Type", ctype)
        self.send_header("Content-Length", str(len(data)))
        self.end_headers()
        self.wfile.write(data)

    def do_GET(self):
        u = urlparse(self.path)
        q = parse_qs(u.query)
        if u.path == "/":
            return self.send(PAGE, "text/html; charset=utf-8")
        if u.path == "/item":
            i = int(q.get("i", ["0"])[0])
            if "exact" not in q:  # advance to the next unlabelled image
                while i < len(QUEUE) and QUEUE[i]["path"] in MANUAL_LABELS:
                    i += 1
            if i >= len(QUEUE):
                return self.send(json.dumps({"done": True}))
            r = QUEUE[i]
            test_left = sum(1 for x in QUEUE if x["split"] == "test" and x["path"] not in MANUAL_LABELS)
            return self.send(json.dumps({"index": i, "path": r["path"], "proxy": r["grade"], "model": r["model"],
                                         "split": r["split"], "source": r["source"], "total": len(QUEUE),
                                         "labelled": len(MANUAL_LABELS), "test_left": test_left}))
        if u.path == "/img":
            p = (ROOT / unquote(q["p"][0])).resolve()
            if ROOT not in p.parents or not p.is_file():  # only serve files inside ml/
                return self.send("not found", "text/plain", 404)
            return self.send(p.read_bytes(), mimetypes.guess_type(p.name)[0] or "image/jpeg")
        self.send("not found", "text/plain", 404)

    def do_POST(self):
        if self.path != "/label":
            return self.send("not found", "text/plain", 404)
        d = json.loads(self.rfile.read(int(self.headers["Content-Length"])))
        if d["grade"] in ("A", "B", "C", "D", "X"):
            MANUAL_LABELS[d["path"]] = d["grade"]
        else:
            MANUAL_LABELS.pop(d["path"], None)
        save_manual(MANUAL_LABELS)
        self.send("{}")


if __name__ == "__main__":
    print(f"{len(QUEUE)} images, {len(MANUAL_LABELS)} already labelled. Open http://localhost:8765  (Ctrl+C to stop)")
    ThreadingHTTPServer(("127.0.0.1", 8765), Handler).serve_forever()
