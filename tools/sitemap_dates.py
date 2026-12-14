"""Sitemap lastmod for the hand-written top pages (home, app, lab, get... in every language) = the day each last changed in git (hunters17, plan 7) - hand-written pages kept their old dates.
python3 tools/sitemap_dates.py   (run before publishing; a page with uncommitted changes gets today)"""
import re, subprocess, datetime
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]; sm = ROOT / "docs" / "sitemap.xml"; t = sm.read_text(encoding="utf-8")
dirty = set(subprocess.run(["git", "status", "--porcelain", "--", "docs"], capture_output=True, text=True, cwd=ROOT).stdout.split())
today = datetime.date.today().isoformat(); n = 0
def fix(m):
    global n
    loc = m.group(1); rel = loc.split("adeebometer.com/", 1)[1]
    f = "docs/" + (rel + "index.html" if rel == "" or rel.endswith("/") else rel if rel.endswith((".html", ".pdf")) else rel + ".html")
    if not (ROOT / f).exists() or f.count("/") > 2 or any(x in f for x in ("/blog/", "/learn/", "/kb/")): return m.group(0)   # the hand-written top pages only; generated ones carry their own dates
    d = today if f in dirty else subprocess.run(["git", "log", "-1", "--format=%cs", "--", f], capture_output=True, text=True, cwd=ROOT).stdout.strip() or m.group(2)
    if d != m.group(2): n += 1
    return "<loc>%s</loc><lastmod>%s</lastmod>" % (loc, d)
t = re.sub(r"<loc>([^<]+)</loc><lastmod>([^<]+)</lastmod>", fix, t)
sm.write_text(t, encoding="utf-8", newline="\n"); print("sitemap: %d dates changed" % n)
