"""Link the published destination-check tutorial after lesson/localization builds.

English only: translations remain with the translation owner. External video is
a link, so the lesson makes no third-party requests or video-rich-result claims.
"""
import json
import re
from pathlib import Path

DOCS = Path(__file__).resolve().parents[1] / "docs"
ROUTE = "learn/open-website.html"
URL = "https://www.youtube.com/watch?v=pS8tbI_Z1aU"
TITLE = "One Website Won’t Load but Others Work? Check This"
DESCRIPTION = "Follow DNS, TCP, TLS and HTTP when one website won’t load but others work. Watch a Windows connection check, then learn what each stage can and cannot prove."
CARD = '''<!--destination-tutorial:start-->
<section class="card" id="destination-tutorial" aria-labelledby="destination-tutorial-heading">
<h2 id="destination-tutorial-heading">One website won’t load. Where did it stop?</h2>
<p>In AdeeboMeter on Windows, open <b>Check a destination</b>, enter the address and let the check finish. Follow the request in order.</p>
<ol>
<li><b>DNS — find the address.</b> No answer? Check the name and compare the resolver’s answer.</li>
<li><b>TCP — open the connection.</b> No connection? Check the tested port and path.</li>
<li><b>TLS — check identity and encryption.</b> Read the certificate name and trust result.</li>
<li><b>HTTP — ask for the page.</b> Read the status. A response does not prove the whole page loaded.</li>
</ol>
<p>English audio · about 4 minutes · real AdeeboMeter check.</p>
<p><a class="cta" href="https://www.youtube.com/watch?v=pS8tbI_Z1aU">Watch: One Website Won’t Load but Others Work? Check This</a></p>
<div class="grid" aria-label="Two different measurements in the video">
<div class="card"><b>30 ms ping</b><p>A quick round trip.</p></div>
<div class="card"><b>TCP: just over 1 second</b><p>Longer to open the connection.</p></div>
</div>
<p>These readings are from the video, not a benchmark. Its screenshot was taken while the check was running; the shown HTTP result is 200 OK. Finish your own check and repeat unusual results before deciding what caused a problem.</p>
<details><summary>Jump to a check</summary>
<ul>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=42s">0:42 — DNS lookup</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=82s">1:22 — TCP connection</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=98s">1:38 — TLS and certificate trust</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=121s">2:01 — HTTP response</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=139s">2:19 — IPv4 and IPv6</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=157s">2:37 — MTU</a></li>
<li><a href="https://www.youtube.com/watch?v=pS8tbI_Z1aU&amp;t=176s">2:56 — Traceroute</a></li>
</ul></details>
<p>Go deeper: <a href="/learn/dns.html">DNS</a> · <a href="/learn/tcp.html">TCP</a> · <a href="/learn/tls.html">TLS</a> · <a href="/learn/http.html">HTTP</a>.</p>
</section><!--destination-tutorial:end-->
'''


def install():
    page = DOCS / ROUTE
    source = page.read_text(encoding="utf-8")
    source = re.sub(r"<!--destination-tutorial:start-->.*?<!--destination-tutorial:end-->\s*", "", source, flags=re.S)
    source, count = re.subn(r'(<div class="card one">.*?</div>\s*)', lambda m: m[1] + CARD, source, count=1, flags=re.S)
    if count != 1:
        raise ValueError("Destination lesson introduction not found")
    for pattern in (r'(<meta name="description" content=")[^"]*(")', r'(<meta property="og:description" content=")[^"]*(")'):
        source = re.sub(pattern, lambda m: m[1] + DESCRIPTION + m[2], source, count=1)

    def relate(match):
        data = json.loads(match[2])
        if data.get("@type") == "LearningResource":
            data["description"] = DESCRIPTION
            subjects = data.get("subjectOf", [])
            subjects = subjects if isinstance(subjects, list) else [subjects]
            data["subjectOf"] = [item for item in subjects if not (isinstance(item, dict) and item.get("url") == URL)] + [{
                "@type": "CreativeWork", "name": TITLE, "genre": "Video tutorial",
                "url": URL, "inLanguage": "en", "datePublished": "2026-12-03",
                "publisher": {"@type": "Organization", "name": "AdeeboMeter"},
            }]
        return match[1] + json.dumps(data, ensure_ascii=False, separators=(",", ":")) + "</script>"

    source = re.sub(r'(<script type="application/ld\+json"[^>]*>)(.*?)</script>', relate, source, flags=re.S)
    # the sitemap is checked first: a page is never written when the sitemap step would then fail
    sitemap = DOCS / "sitemap.xml"
    smap = sitemap.read_text(encoding="utf-8")
    smap, count = re.subn(r'(<loc>https://adeebometer.com/' + re.escape(ROUTE) + r'</loc>)(?:<lastmod>[^<]+</lastmod>)?', lambda m: m[1] + '<lastmod>2026-12-03</lastmod>', smap)
    if count != 1:
        raise ValueError("Destination lesson must appear once in the sitemap")
    page.write_text(source, encoding="utf-8", newline="\n")
    sitemap.write_text(smap, encoding="utf-8", newline="\n")
    print("Published destination tutorial linked from the English connection lesson.")


if __name__ == "__main__":
    install()
