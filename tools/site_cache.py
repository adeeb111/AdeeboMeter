"""Refresh the offline page list and content hash after the final language/site-bar pass."""
import hashlib
import json
import re
from pathlib import Path

DOCS = Path(__file__).resolve().parents[1] / "docs"
page = DOCS / "sw.js"
source = page.read_text(encoding="utf-8")
match = re.search(r'CORE = (\[.*?\]), EXTRA = (\[.*?\]);', source)
if not match:
    raise SystemExit("sw.js: missing offline file lists")
core, extra = (json.loads(group) for group in match.groups())
# senior web review 2 Dec: pages load only their own language's words (docs/locale-load.js -> docs/locale/<code>.js);
# locale-messages.js stays the one file people and tools edit, and the per-language files are written from it here
_raw = (DOCS / "locale-messages.js").read_text(encoding="utf-8-sig")
_all = json.loads(_raw[_raw.index("{"):_raw.rindex("}") + 1])
(DOCS / "locale").mkdir(exist_ok=True)
_split = {}
for _code, _table in _all.items():
    _split[_code] = "/* written by tools/site_cache.py from locale-messages.js - edit that file, not this one */\n(window.AdeeboMeterMessages = window.AdeeboMeterMessages || {})[" + json.dumps(_code) + "] = " + json.dumps(_table, ensure_ascii=False, indent=1) + ";\n"
core = ["/locale-load.js" if p == "/locale-messages.js" else p for p in core]
import sys
for _code, _text in _split.items():
    _f = DOCS / "locale" / (_code + ".js")
    if "--check" in sys.argv:
        if not _f.exists() or _f.read_text(encoding="utf-8").replace("\r\n", "\n") != _text: raise SystemExit("docs/locale/" + _code + ".js is stale - run python3 tools/site_cache.py and commit it")
    else: _f.write_text(_text, encoding="utf-8", newline="\n")
extra.extend("/locale/" + c + ".js" for c in _all)
# the English problem pages that have translations (their translations were kept, they weren't)
extra.extend("/" + p.name for p in sorted((DOCS / "fr").glob("*.html")) if (DOCS / p.name).exists())
extra.extend("/" + name for name in ("adeeboshell.html", "adeebolab-guide.html", "shell.html", "get.html", "agents.html"))   # QA site ML-3: the download page too
extra.append("/media/wifi-or-provider-poster.jpg")  # the small local poster, not the full MP4
extra.extend(["/img/tile-isp.webp", "/img/tile-lab.webp"])  # the home page tiles' real pictures (28 Nov)
extra.extend(["/hall-of-fame.json", "/img/poster.png", "/media/tour-poster.jpg", "/img/app/icon-512.png", "/img/app/maskable-512.png",
              "/vendor/jsqr/jsQR.js", "/vendor/tesseract/tesseract.min.js", "/vendor/tesseract/worker.min.js"])   # hunters17: what pages load but the offline copy missed (tesseract's big language and engine files stay online-only)
extra.extend(["/home.css", "/home-foot.css", "/try.js"])  # the short home page and its demo (22 Dec)
extra.append("/blog-articles.css")
extra.append("/blog-index.css")
extra.append("/check.html")  # lab L-4: the home page's "check" tile works offline too (the translated ones are kept below)
extra.extend("/blog/" + p.name for p in sorted((DOCS / "blog").glob("*.html")) if p.name != "index.html")
for language in ("bn", "fr", "es", "ar", "zh"):
    # QA 1.1.7 phone L-16 (Adeeb): a translated page installs the app with its own language's name, description and shortcuts
    for p in sorted((DOCS / language).rglob("*.html")):
        raw = p.read_bytes(); linked = raw.replace(b'<link rel="manifest" href="/manifest.webmanifest">', b'<link rel="manifest" href="/' + language.encode() + b'/manifest.webmanifest">')
        if linked != raw:
            if "--check" in sys.argv: raise SystemExit(str(p.relative_to(DOCS)) + ": links the English manifest - run python3 tools/site_cache.py")   # 19 Dec (H8-11): a check never edits pages
            p.write_bytes(linked)
    extra.append("/" + language + "/manifest.webmanifest")
    extra.extend("/" + p.relative_to(DOCS).as_posix() for p in sorted((DOCS / language).rglob("*.html")))
extra.extend("/" + p.relative_to(DOCS).as_posix() for p in sorted((DOCS / "kb/voice/zh").glob("*.json")))
extra = list(dict.fromkeys(path for path in extra if path not in core))
version = hashlib.sha256(b"".join((DOCS / path.lstrip("/")).read_bytes().replace(b"\r\n", b"\n") for path in core + extra)).hexdigest()[:12]   # the same V on a Windows checkout (CRLF) as here
source = re.sub(r'const V = "am-[a-f0-9]+"', 'const V = "am-' + version + '"', source)
source = re.sub(r'CORE = (\[.*?\]), EXTRA = (\[.*?\]);',
                lambda _: "CORE = " + json.dumps(core) + ", EXTRA = " + json.dumps(extra) + ";", source)
import sys
if "--check" in sys.argv:   # hunters17: CI - the committed sw.js must already be what this script would write (V matches the files)
    if page.read_text(encoding="utf-8").replace("\r\n", "\n") != source.replace("\r\n", "\n"): raise SystemExit("sw.js is stale - run python3 tools/site_cache.py and commit it")
    print(f"sw.js up to date: {version}"); raise SystemExit(0)
page.write_text(source, encoding="utf-8", newline="\n")
print(f"Final offline cache: {version}, {len(core) + len(extra)} files")
