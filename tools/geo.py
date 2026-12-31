"""Reviewed public facts -> readable HTML, schema and optional discovery index.

Standard library only. Default is read-only validation; --write updates generated
files. --live adds bounded external link checks, never an AI visibility test.
"""
import argparse
import csv
import html
import json
import re
import sys
import urllib.error
import urllib.request
import xml.etree.ElementTree as ET
from html.parser import HTMLParser
from pathlib import Path

ROOT = Path(__file__).resolve().parents[1]
DOCS = ROOT / 'docs'
SITE = 'https://adeebometer.com/'
FACTS = ROOT / 'geo/products/adeebometer.json'


def local_page(path):
    if not path or path.endswith('/'):
        return DOCS / (path + 'index.html')
    candidate = DOCS / path
    if not candidate.suffix and not candidate.is_file():
        candidate = DOCS / (path + '.html')
    return candidate


class Page(HTMLParser):
    def __init__(self):
        super().__init__()
        self.canonical = []
        self.description = ''
        self.robots = ''
        self.lang = ''
        self.title = ''
        self.in_title = False
        self.missing_alt = 0

    def handle_starttag(self, tag, attrs):
        a = dict(attrs)
        if tag == 'html':
            self.lang = a.get('lang', '')
        if tag == 'title':
            self.in_title = True
        if tag == 'meta' and a.get('name', '').lower() == 'description':
            self.description = a.get('content', '')
        if tag == 'meta' and a.get('name', '').lower() == 'robots':
            self.robots = a.get('content', '')
        if tag == 'link' and a.get('rel') == 'canonical':
            self.canonical.append(a.get('href', ''))
        if tag == 'img' and 'alt' not in a:
            self.missing_alt += 1

    def handle_endtag(self, tag):
        if tag == 'title':
            self.in_title = False

    def handle_data(self, data):
        if self.in_title:
            self.title += data


def inventory(locations):
    """Review candidates, not automatic rewrites of multilingual canonicals."""
    rows = []
    for url in locations:
        if not url.startswith(SITE):
            continue
        path = url[len(SITE):]
        target = local_page(path)
        if target.suffix != '.html' or not target.exists():
            continue
        p = Page()
        p.feed(target.read_text(encoding='utf-8-sig'))
        issues = []
        if not p.title.strip(): issues.append('missing-title')
        if not p.lang: issues.append('missing-html-lang')
        if not p.description: issues.append('missing-description')
        if p.canonical != [url]: issues.append('review-canonical')
        if 'noindex' in p.robots.lower(): issues.append('sitemap-noindex-conflict')
        if p.missing_alt: issues.append('images-without-alt')
        rows.append({'url': url, 'title': p.title.strip(), 'canonical': p.canonical, 'issues': issues})
    return rows


def generate(f):
    version = f['released_version']
    download = f'https://github.com/adeeb111/AdeeboMeter/releases/download/v{version}/AdeeboMeter-{version}-win64.zip'
    schema = {
        '@context': 'https://schema.org', '@type': 'SoftwareApplication',
        '@id': SITE + '#software', 'name': f['name'], 'alternateName': f['alternate_name'],
        'url': SITE, 'description': f['description'], 'softwareVersion': version,
        'operatingSystem': 'Windows 10, Windows 11', 'applicationCategory': 'UtilitiesApplication',
        'softwareRequirements': f['requirements'], 'downloadUrl': download,
        'installUrl': 'https://apps.microsoft.com/detail/9PFGXJPL9CLJ',
        'license': 'https://www.gnu.org/licenses/gpl-3.0.html',
        'offers': {'@type': 'Offer', 'price': '0', 'priceCurrency': 'USD'},
        'featureList': [x['text'] for x in f['features']],
        'releaseNotes': f['release_url']
    }
    e = html.escape
    features = ''.join('<li>' + e(x['text']) + ' <a href="' + e(x['url']) + '">Try or learn more</a></li>' for x in f['features'])
    limits = ''.join('<li>' + e(x) + '</li>' for x in f['limitations'])
    sources = ''.join('<li><a href="' + e(x) + '">' + e(x) + '</a></li>' for x in f['sources'])
    encoded = json.dumps(schema, ensure_ascii=False, indent=2) + '\n'
    page = f'''<!doctype html>
<html lang="en"><head><meta charset="utf-8"><meta name="viewport" content="width=device-width,initial-scale=1">
<title>AdeeboMeter product facts — Windows app and browser playgrounds</title>
<meta name="description" content="Verified AdeeboMeter release facts, requirements, privacy, browser playground capabilities and limits, with source links.">
<link rel="canonical" href="{SITE}product-facts.html"><link rel="alternate" type="application/ld+json" href="/product-facts.json"><link rel="stylesheet" href="/guide.css">
<link rel="icon" href="/favicon.svg" type="image/svg+xml">
<script type="application/ld+json">{encoded}</script></head>
<body><main><nav aria-label="Breadcrumb"><a href="/">AdeeboMeter</a> / Product facts</nav>
<h1>AdeeboMeter. The facts.</h1><p class="dek">{e(f['description'])}</p>
<p>Released version <strong>{e(version)}</strong> · Facts reviewed <time datetime="{f['reviewed']}">{f['reviewed']}</time></p>
<p><a href="{download}">Download for Windows</a> · <a href="{schema['installUrl']}">Microsoft Store</a></p>
<h2>What you can do</h2><ul>{features}</ul>
<h2 id="raspberry-pi">Can I run AdeeboMeter on a Raspberry Pi?</h2>
<p>The 2.0.0 desktop download requires Windows x64. The <a href="https://github.com/adeeb111/AdeeboMeter/blob/linux/PLAN-LINUX.md">separate Linux engine project</a> targets ARM64 without the desktop widget. Check <a href="https://github.com/adeeb111/AdeeboMeter/releases">published releases</a> for a Linux ARM64 package before installing on Raspberry Pi OS.</p>
<h2>Requirements and installation</h2><p>{e(f['requirements'])}</p>
<p>Download the Windows ZIP, extract it and open AdeeboMeter.exe. Choose Install for a per-user installation, or Just run it from here for portable use. To update, run the new executable and choose Update. Remove through Windows Settings &gt; Apps or the tray menu.</p>
<h2>Know the limits</h2><ul>{limits}</ul>
<h2>Privacy and license</h2><p>{e(f['privacy'])} <a href="/privacy.html">Read the privacy policy</a>.</p><p>{e(f['license'])}</p>
<h2>Evidence and release notes</h2><p><a href="{e(f['release_url'])}">Release notes for {e(version)}</a> · <a href="/product-facts.json">Machine-readable facts</a></p><ul>{sources}</ul>
<p>These are publisher-provided facts, not independent reviews or an endorsement by a search engine or AI service.</p>
</main></body></html>\n'''
    # Keep generated facts consistent with tools/site_sync.py without importing
    # that command (its module-level loop rewrites the whole website).
    theme = '<!--theme--><script>try{if(window.top===window.self){var t=localStorage.getItem("am-theme");if(!t||t==="light"||t==="dark")document.documentElement.setAttribute("data-theme",t||"dark")}}catch(e){}</script><!--/theme-->'
    bar = '<!--sitebar--><nav class="sitebar" id="sitebar" aria-label="Site"><a class="sb-brand" href="/"><img src="/img/logo.svg" width="24" height="24" alt=""><span>Adeebo<b>Meter</b></span></a></nav><script src="/site.js"></script><!--/sitebar-->'
    page = page.replace('<head>', '<head>\n' + theme + '\n', 1).replace('</head>', '<link rel="stylesheet" href="/sitebar.css">\n</head>', 1).replace('<body>', '<body>\n' + bar, 1)
    # llms.txt is written by hand (it describes the app to AI agents); only its version and review date come from the facts
    # (agents.md and agent-tools.json, which it links, are made by tools/agent_tools.py)
    llms = (DOCS / 'llms.txt').read_text(encoding='utf-8')
    llms = re.sub(r'Released version: \d+\.\d+\.\d+', 'Released version: ' + version, llms)
    llms = re.sub(r'(AdeeboMeter/releases/tag/v)\d+\.\d+\.\d+', r'\g<1>' + version, llms)
    llms = re.sub(r'Reviewed: \d{4}-\d\d-\d\d', 'Reviewed: ' + f['reviewed'], llms)
    return {'product-facts.html': page, 'product-facts.json': encoded, 'llms.txt': llms}


def main():
    ap = argparse.ArgumentParser()
    ap.add_argument('--write', action='store_true')
    ap.add_argument('--release-tag')
    ap.add_argument('--live', action='store_true')
    ap.add_argument('--inventory', help='Write a source-only sitemap HTML audit JSON')
    args = ap.parse_args()
    f = json.loads(FACTS.read_text(encoding='utf-8'))
    errors = []
    def check(condition, message):
        if not condition:
            errors.append(message)
    check(bool(re.fullmatch(r'\d+\.\d+\.\d+', f['released_version'])), 'Invalid released version')
    check(f['release_url'].endswith('/v' + f['released_version']), 'Release URL/version mismatch')
    if args.release_tag:
        check(args.release_tag == 'v' + f['released_version'], 'Published release differs from reviewed facts: update facts in a PR')
    outputs = generate(f)
    sitemap = DOCS / 'sitemap.xml'
    xml = sitemap.read_text(encoding='utf-8')
    fact_url = SITE + 'product-facts.html'
    if args.write and errors:   # 19 Dec (H8-7): facts that don't check out are never written over the published ones
        print('\n'.join(errors)); raise SystemExit(1)
    if args.write:
        for path, text in outputs.items():
            (DOCS / path).write_text(text, encoding='utf-8', newline='\n')
        if fact_url not in xml:
            xml = xml.replace('</urlset>', f'  <url><loc>{fact_url}</loc><lastmod>{f["reviewed"]}</lastmod></url>\n</urlset>')
            sitemap.write_text(xml, encoding='utf-8', newline='\n')
    for path, text in outputs.items():
        check((DOCS / path).exists() and (DOCS / path).read_text(encoding='utf-8') == text, 'Generated output stale: ' + path)
    root = ET.fromstring(xml)
    locations = [n.text for n in root.findall('{*}url/{*}loc')]
    if args.inventory:
        rows = inventory(locations)
        Path(args.inventory).write_text(json.dumps(rows, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
        print('Source inventory:', len(rows), 'HTML pages;', sum(bool(x['issues']) for x in rows), 'pages need review. This is not a live header or accessibility compliance audit.')
    check(len(locations) == len(set(locations)), 'Duplicate sitemap URLs')
    check(fact_url in locations, 'Fact sheet missing from sitemap; run --write after site rebuild')
    # All sitemap URLs must resolve to a repository page/file; no external network needed.
    for url in locations:
        check(url.startswith(SITE), 'Unexpected sitemap origin: ' + str(url))
        if url.startswith(SITE):
            path = url[len(SITE):].split('?')[0]
            candidate = local_page(path)
            check(candidate.is_file(), 'Missing sitemap target: ' + url)
    robots = (DOCS / 'robots.txt').read_text(encoding='utf-8')
    check(bool(re.search(r'User-agent:\s*\*\s+Allow:\s*/', robots, re.I)), 'Review crawler policy: wildcard permission changed')
    check(SITE + 'sitemap.xml' in robots, 'robots.txt lacks sitemap')
    home = (DOCS / 'index.html').read_text(encoding='utf-8')
    schemas = [json.loads(x) for x in re.findall(r'<script[^>]*type="application/ld\+json"[^>]*>(.*?)</script>', home, re.S)]
    apps = [x for x in schemas if x.get('@type') == 'SoftwareApplication']
    check(bool(apps), 'Homepage SoftwareApplication missing')
    for app in apps:
        check(app.get('softwareVersion') == f['released_version'], 'Homepage version differs from facts')
        check('/v' + f['released_version'] + '/' in app.get('downloadUrl', ''), 'Homepage download differs from facts')
        check(app.get('name') == f['name'], 'Homepage product naming differs')
    page = outputs['product-facts.html']
    check('noindex' not in page.lower() and fact_url in page, 'Fact sheet indexing/canonical issue')
    for url in re.findall(r'\]\((https://adeebometer\.com/[^)#?\s]*)', outputs['llms.txt']):
        check(local_page(url[len(SITE):]).is_file(), 'Missing llms.txt link: ' + url)
    # Resolve the generated page's local resource and navigation targets.
    for href in re.findall(r'(?:href|src)="(/[^"#?]*)', page):
        path = href.lstrip('/')
        check(local_page(path).is_file(), 'Missing fact-sheet link: ' + href)
    questions = list(csv.DictReader((ROOT / 'geo/discovery-questions.csv').open(encoding='utf-8', newline='')))
    check(30 <= len(questions) <= 50, 'Discovery inventory must have 30–50 questions')
    check(len({q['id'] for q in questions}) == len(questions), 'Duplicate question IDs')
    check(all(not re.search(r'adeebo', q['question'], re.I) for q in questions), 'Branded discovery question')
    for row in csv.DictReader((ROOT / 'geo/observations.csv').open(encoding='utf-8', newline='')):
        check(row['question_id'] in {q['id'] for q in questions}, 'Unknown observation question')
        check(all(row[k] for k in ['tested_at_utc', 'platform', 'model', 'search_available', 'session_method', 'evidence_path']), 'Incomplete observation metadata')
        evidence = (ROOT / row['evidence_path']).resolve()
        check(evidence.is_relative_to(ROOT / 'geo/evidence') and evidence.is_file(), 'Observation evidence absent/outside evidence folder')
    if args.live:
        urls = list(dict.fromkeys([SITE, SITE + 'robots.txt', SITE + 'sitemap.xml', fact_url] + [x['url'] for x in f['features']]))
        for url in urls:
            try:
                req = urllib.request.Request(url, headers={'User-Agent': 'AdeeboMeterDiscoveryAudit/1.0'}, method='GET')
                with urllib.request.urlopen(req, timeout=12) as response:
                    print('HTTP', response.status, response.geturl(), response.headers.get('Content-Type'))
                    check(response.geturl() == url, 'Redirect: review canonical link ' + url)
                    check('noindex' not in response.headers.get('X-Robots-Tag', '').lower(), 'Live noindex header: ' + url)
            except urllib.error.HTTPError as ex:
                check(ex.code not in (404, 410), 'Confirmed missing live URL: ' + url)
                print('INCONCLUSIVE HTTP', ex.code, url)
            except (OSError, TimeoutError) as ex:
                print('INCONCLUSIVE transport', url, type(ex).__name__)
    for error in errors:
        print('ERROR:', error)
    print(f'{len(questions)} questions; {len(locations)} sitemap URLs; {len(errors)} consistency errors. No AI recommendation tests performed.')
    return bool(errors)


if __name__ == '__main__':
    sys.exit(main())
