"""Build docs/AdeeboMeter-Theory-of-Everything.pdf from the Theory of Everything slides on docs/index.html.
The website's slides stay as they are; this adds the release's own slides and version, numbers them, and prints the deck
at 1280 x 720 with Chromium (print styles from index.html).   python3 tools/toe/build_pdf.py"""
import re, asyncio
from pathlib import Path
from playwright.async_api import async_playwright

ROOT = Path(__file__).resolve().parents[2]; DOCS = ROOT / "docs"
VERSION = "1.1.7"
html = (DOCS / "index.html").read_text(encoding="utf-8")
html = re.sub(r"The Theory of Everything · version [0-9.]+", "The Theory of Everything · version " + VERSION, html)
html = html.replace("100+ tools. Type what you need.", "242 tools. Type what you need.")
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
    slide("New in 1.1.7 · simpler", "Plain names. Pages where you'd look.",
          cards("g3", [("b", "", "Grouped by what you look for", "Home, Check, My PC, History, Learn - with the Toolbox, Terminal, Lab and the view pages as their own entries."),
                       ("", "", "Plain names", "Terminal (was AdeeboShell), Lab (was AdeeboLab), Points, History (was Time machine)."),
                       ("", "", "Four buttons on Home", "Check my PC, Check my connection, Check a website, Report for my ISP."),
                       ("", "", "Plain words under each number", "\"Your Wi-Fi is fine\" first; the engineer numbers one tap away."),
                       ("g", "", "A welcome for new installs", "Four short cards, each with Skip, and four Using AdeeboMeter lessons in Learn."),
                       ("", "", "Your region's dates", "Dates and times follow Windows' region; text stays sharp after a screen-scale change.")])),
    slide("New in 1.1.7 · the PC side", "Look after the PC. Find what changed.",
          cards("g3", [("b", "", "PC Care", "Eight cards - updates, drivers, crashes, disk, memory and heat, battery, adware - each opens its tool."),
                       ("g", "", "Safe quick fixes", "Old temp files after asking, flush DNS, restart Explorer, reset the Store cache. No admin rights."),
                       ("", "", "Check my PC", "One verdict on this PC; every row opens the tool that digs deeper."),
                       ("b", "", "Network Doctor", "Updates, drivers, hardware and a daily settings snapshot, lined up with how each day went."),
                       ("", "", "A suspect, not proof", "It names the change after which things got worse - or says there isn't one."),
                       ("", "", "New PC tools", "DLLs, handles, PATH, the USB tree and its power, PCIe links, SSD life, disk latency, monitor EDIDs.")])),
    slide("New in 1.1.7 · Terminal, Flow and Lab", "Type it, build it, break it.",
          cards("g3", [("b", "", "Deeper Linux", "sort -h -V, find -exec, xargs -I, grep -A -B -C, diff, jq, bc, [[ ]] and here-documents."),
                       ("", "", "Flow", "Build a check from blocks with the script beside it; Run goes through the Terminal's own fence."),
                       ("g", "", "Still fenced", "Writes only inside /data; nesting, regex time and memory are capped."),
                       ("b", "", "The Lab on its own", "Its own entry on the bar. Break it has eight faults - firewall rule and duplex mismatch are new."),
                       ("", "", "Challenges", "Eight broken networks to diagnose, scored; a Multicast theater and a Cellular scene."),
                       ("", "", "On the website too", "The Terminal and Lab playgrounds run in any browser, no install.")])),
    slide("New in 1.1.7 · your market and the QA round", "Your country. Your currency. 244 findings checked.",
          cards("g3", [("b", "", "16 markets built in", "Canada to Sweden, or Custom: rates in your currency, your exchange's hours and holidays, your index."),
                       ("", "", "Honest limits", "Holidays not published yet say \"not checked\"; prices outside the US need a paid quote plan."),
                       ("", "", "Chinese", "Simplified Chinese joins the other five languages, on the app, the site and the phone."),
                       ("g", "", "A full code review", "244 findings, each checked in the code before it was changed, with self-tests for the fixes."),
                       ("", "", "Lighter", "One window for the Classic tab row; live cards repaint only what changed."),
                       ("", "", "GPL v3", "From 1.1.7 the code is under the GNU GPL v3; the name and logo stay Adeeb Khan's.")])),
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
