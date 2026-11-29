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
extra.extend("/" + name for name in ("adeeboshell.html", "adeebolab-guide.html", "shell.html", "get.html"))   # QA site ML-3: the download page too
extra.append("/media/wifi-or-provider-poster.jpg")  # the small local poster, not the full MP4
extra.extend(["/img/tile-isp.webp", "/img/tile-lab.webp"])  # the home page tiles' real pictures (28 Nov)
extra.append("/blog-articles.css")
extra.append("/blog-index.css")
extra.append("/check.html")  # lab L-4: the home page's "check" tile works offline too (the translated ones are kept below)
extra.extend("/blog/" + p.name for p in sorted((DOCS / "blog").glob("*.html")) if p.name != "index.html")
for language in ("bn", "fr", "es", "ar", "zh"):
    # QA 1.1.7 phone L-16 (Adeeb): a translated page installs the app with its own language's name, description and shortcuts
    for p in sorted((DOCS / language).rglob("*.html")):
        raw = p.read_bytes(); linked = raw.replace(b'<link rel="manifest" href="/manifest.webmanifest">', b'<link rel="manifest" href="/' + language.encode() + b'/manifest.webmanifest">')
        if linked != raw: p.write_bytes(linked)
    extra.append("/" + language + "/manifest.webmanifest")
    extra.extend("/" + p.relative_to(DOCS).as_posix() for p in sorted((DOCS / language).rglob("*.html")))
extra.extend("/" + p.relative_to(DOCS).as_posix() for p in sorted((DOCS / "kb/voice/zh").glob("*.json")))
extra = list(dict.fromkeys(path for path in extra if path not in core))
version = hashlib.sha256(b"".join((DOCS / path.lstrip("/")).read_bytes() for path in core + extra)).hexdigest()[:12]
source = re.sub(r'const V = "am-[a-f0-9]+"', 'const V = "am-' + version + '"', source)
source = re.sub(r'CORE = (\[.*?\]), EXTRA = (\[.*?\]);',
                lambda _: "CORE = " + json.dumps(core) + ", EXTRA = " + json.dumps(extra) + ";", source)
page.write_text(source, encoding="utf-8", newline="\n")
print(f"Final offline cache: {version}, {len(core) + len(extra)} files")
