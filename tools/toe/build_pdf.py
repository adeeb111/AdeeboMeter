"""Build docs/AdeeboMeter-Theory-of-Everything.pdf from the Theory of Everything slides on docs/index.html.
The website's slides stay as they are; this adds the release's own slides and version, numbers them, and prints the deck
at 1280 x 720 with Chromium (print styles from index.html).   python3 tools/toe/build_pdf.py"""
import re, asyncio
from pathlib import Path
from playwright.async_api import async_playwright

ROOT = Path(__file__).resolve().parents[2]; DOCS = ROOT / "docs"
VERSION = "1.1.8"
html = (DOCS / "index.html").read_text(encoding="utf-8")
html = re.sub(r"The Theory of Everything · version [0-9.]+", "The Theory of Everything · version " + VERSION, html)
TOOLS = len(re.findall(r'\bT\("[a-z0-9]+", "', (ROOT / "src" / "Ui" / "FullView.Toolbox.cs").read_text(encoding="utf-8")))   # 19 Dec (H8-5): the Toolbox's real count, never a number typed once
html = re.sub(r"\b\d{3}\+? tools\. Type what you need\.", "%d tools. Type what you need." % TOOLS, html)
html = html.replace("<h3>No shell, ever</h3><p>Windows tools by full System32 path, fixed arguments, a timeout, inside a job object that dies with the app.</p>",
                    "<h3>No system shell, ever</h3><p>Windows tools by full System32 path, fixed arguments, a timeout, inside a job object that dies with the app. The Terminal is AdeeboMeter's own - it starts nothing.</p>")

def slide(kicker, title, body):
    return ('<div class="frame"><section class="slide"><div class="in">\n'
            f'  <div class="kicker">{kicker}</div>\n  <h2>{title}</h2>\n  <div class="body">\n{body}\n  </div>\n'
            '  <div class="foot"><span><b>AdeeboMeter</b> · Theory of Everything</span><span>00</span></div>\n</div></section></div>\n')

def cards(cls, items):
    return f'    <div class="grid {cls}">\n' + "\n".join(
        f'      <div class="card{(" " + c) if c else ""}">{("<span class=num>" + n + "</span>") if n else ""}<h3>{h}</h3><p>{p}</p></div>' for c, n, h, p in items) + "\n    </div>"

NEW = [
    slide("New in 1.1.8 · where your internet goes", "Who your PC talks to. Where it breaks.",
          cards("g3", [("b", "", "My Internet", "Apps, countries, encrypted and IPv6 shares and the busiest addresses, on a world map."),
                       ("", "", "Where's the break?", "Every layer checked, from this PC to the internet."),
                       ("", "", "Check a destination", "What TCP, TLS and HTTP each saw, on the map, and watched if you like."),
                       ("g", "", "Your path on the globe", "Undersea cables, your provider's neighbours, the VPN exit."),
                       ("", "", "Satellites, honestly", "Starlink, Amazon Leo and geostationary links as dish, satellite and far end."),
                       ("b", "", "Confirmed or Likely", "Every verdict says how sure it is and what it rests on.")])),
    slide("New in 1.1.8 · the PC side", "Eight areas. One honest answer each.",
          cards("g3", [("b", "", "PC Care in eight areas", "Storage, speed, battery, devices, Windows, stability, security, start-up."),
                       ("", "", "Short lines", "\"Needs 2 days of history\", \"Memory full - Windows is using the disk\"."),
                       ("g", "", "Is this PC secure?", "Windows' locks, missing fixes, apps with flaws under attack - never just \"secure\"."),
                       ("", "", "Calmer", "A memory-only warning calms down instead of staying red."),
                       ("", "", "Your type", "Settings > Text: AdeeboMeter's Barlow or Windows' Segoe UI, in every language."),
                       ("b", "", "Settings that survive", "A damaged file is recovered once from its backup; one copy starts.")])),
    slide("New in 1.1.8 · AI assistants and the test", "Ask it from your assistant. Tested on a real PC.",
          cards("g3", [("b", "", "AI assistants", "Claude Desktop or another assistant can ask AdeeboMeter - off unless you turn it on."),
                       ("", "", "Four levels", "Off, Look, Look and run checks, Act. Acting asks you first."),
                       ("g", "", "Only you", "Your Windows user only, never from the network, no port, no admin rights."),
                       ("", "", "A real Windows test", "1.1.7 tested on a real PC, then four review rounds: hundreds of fixes."),
                       ("", "", "Security review", "Pipe, settings import and website hardened; regex time limits everywhere."),
                       ("b", "", "204 self-tests", "Every fix has its own check; all pass on Windows.")])),
]
marker = '<div class="frame"><section class="slide"><div class="in">\n  <div class="kicker">Get it</div>'
assert marker in html, "the Get it slide moved"
html = html.replace(marker, "".join(NEW) + marker, 1)

# number every slide's footer in order
n = [0]
def num(m):
    n[0] += 1; return m.group(1) + f"{n[0]:02d}" + m.group(2)
html = re.sub(r'(<div class="foot"><span>.*?</span><span>)\d+(</span></div>)', num, html)
tmp = DOCS / "_toe_print.html"; tmp.write_text(html, encoding="utf-8")

async def main():
    async with async_playwright() as p:
        b = await p.chromium.launch(); pg = await b.new_page(viewport={"width": 1280, "height": 720})
        await pg.goto(tmp.as_uri(), wait_until="load"); await pg.wait_for_timeout(800)
        await pg.add_style_tag(content='body,.slide{font-family:"Inter",system-ui,sans-serif!important}')
        await pg.evaluate("document.querySelectorAll('details').forEach(function(d){d.open=true})")   # the slides sit in the Theory fold on the site (closed by default)
        await pg.emulate_media(media="print")
        await pg.pdf(path=str(DOCS / "AdeeboMeter-Theory-of-Everything.pdf"), width="1280px", height="720px", print_background=True)
        await b.close()
try: asyncio.run(main())
finally: tmp.unlink(missing_ok=True)
print("slides:", n[0])
