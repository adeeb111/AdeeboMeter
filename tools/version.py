"""One version for the whole release (hunters17, plan 7). The source of truth is Program.Version in src/Program.cs.
   python3 tools/version.py            check: every place that states the current version agrees (CI rule 10)
   python3 tools/version.py 1.1.8      bump: Program.Version and every such place, on release day only
Places: the website's JSON-LD softwareVersion, and every download link (releases/download/vX/AdeeboMeter-X-win64.zip).
While the next version is being built, Program.Version is ahead: the website keeps the released version (geo's
released_version), whose files exist to download. On main and on a v tag the two must be the same again.
Text that talks about an older version ("new in 1.1.6") is history and is left alone."""
import os, re, sys
from pathlib import Path
ROOT = Path(__file__).resolve().parents[1]
prog = ROOT / "src" / "Program.cs"
cur = re.search(r'public const string Version = "([^"]+)"', prog.read_text(encoding="utf-8")).group(1)
rel = re.search(r'"released_version"\s*:\s*"([0-9.]+)"', (ROOT / "geo" / "products" / "adeebometer.json").read_text(encoding="utf-8")).group(1)
num = lambda v: [int(x) for x in v.split(".")]
shipping = os.environ.get("GITHUB_REF", "") == "refs/heads/main" or os.environ.get("GITHUB_REF", "").startswith("refs/tags/v")
site = rel if num(cur) > num(rel) and not shipping else cur   # what the website must say
SOFT = re.compile(r'("softwareVersion"\s*:\s*")([0-9.]+)(")')
DL = re.compile(r'(releases/download/v)([0-9.]+)(/AdeeboMeter-)([0-9.]+)(-win64\.zip)')
files = [p for p in (ROOT / "docs").rglob("*.html") if "blog" not in p.parts and "kb" not in p.parts] + [ROOT / "README.md", ROOT / "docs" / "site.js"]   # hunters17 release L-2: site.js's offline download link too
SITEVER = re.compile(r"(var ver = ')([0-9.]+)(')")
NEWS = re.compile(r"What's new in ([0-9.]+)")
new = sys.argv[1] if len(sys.argv) > 1 and sys.argv[1] != "check" else None   # "check" is the same as no argument
if new and not re.fullmatch(r"\d+\.\d+\.\d+", new): sys.exit("version looks like 1.1.8")
bad = []
for p in files:
    t = p.read_text(encoding="utf-8"); o = t
    if new:
        t = SOFT.sub(lambda m: m.group(1) + new + m.group(3), t)
        t = DL.sub(lambda m: m.group(1) + new + m.group(3) + new + m.group(5), t)
        t = SITEVER.sub(lambda m: m.group(1) + new + m.group(3), t)
        if t != o: p.write_text(t, encoding="utf-8", newline="")
    else:
        for m in SOFT.finditer(t):
            if m.group(2) != site: bad.append("%s: softwareVersion %s, should be %s" % (p.relative_to(ROOT), m.group(2), site))
        for m in DL.finditer(t):
            if m.group(2) != site or m.group(4) != site: bad.append("%s: download link for %s, should be %s" % (p.relative_to(ROOT), m.group(2), site))
        for m in SITEVER.finditer(t):
            if m.group(2) != site: bad.append("%s: var ver = %s, should be %s" % (p.relative_to(ROOT), m.group(2), site))
        for m in NEWS.finditer(t):   # release L-8: the download dialog's "What's new" must be this version's (rewritten by hand on release day)
            if m.group(1) != site: bad.append("%s: NEWS says What's new in %s, should be %s - write the new notes" % (p.relative_to(ROOT), m.group(1), site))
if new:
    s = prog.read_text(encoding="utf-8").replace('public const string Version = "%s"' % cur, 'public const string Version = "%s"' % new)
    s = re.sub(r'public const string FileVersion = "[0-9.]+"', 'public const string FileVersion = "%s"' % ".".join((new.split(".") + ["0"] * 4)[:4]), s)   # Windows' four numbers, kept in step (self-test)
    prog.write_text(s, encoding="utf-8", newline="")
    log = (ROOT / "CHANGELOG.md").read_text(encoding="utf-8")
    if "## %s " % new not in log: print("now add a '## %s (date)' section to CHANGELOG.md" % new)
    import subprocess, json
    # 19 Dec (H8-6): the published facts (geo) follow the release too - written by geo.py, which checks them first
    gp = ROOT / "geo" / "products" / "adeebometer.json"; g = gp.read_text(encoding="utf-8")
    g = re.sub(r'("released_version"\s*:\s*")[0-9.]+(")', r'\g<1>' + new + r'\g<2>', g); g = re.sub(r'(releases/tag/v)[0-9.]+', r'\g<1>' + new, g)
    gp.write_text(g, encoding="utf-8", newline="")
    if subprocess.run([sys.executable, str(ROOT / "tools" / "geo.py"), "--write"]).returncode != 0:
        sys.exit("version: geo.py --write failed - fix geo/products/adeebometer.json")
    if subprocess.run([sys.executable, str(ROOT / "tools" / "store_listing.py")]).returncode != 0:   # the Store listing carries the version too
        sys.exit("version: the Store listing step failed - fix it before releasing")
    print("version %s -> %s" % (cur, new)); sys.exit(0)
print("\n".join(bad[:20]) if bad else "version: every copy says %s" % cur if site == cur else "version: the app is %s, the website stays on %s until release day" % (cur, site)); sys.exit(1 if bad else 0)
