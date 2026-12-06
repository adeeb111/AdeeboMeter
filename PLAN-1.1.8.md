# AdeeboMeter 1.1.8 - plan

Started 29 Nov 2026, after 1.1.7 shipped (GitHub signed 29 Nov, Microsoft Store published 30 Nov). Branch: **dev-1.1.8**.
Released together as one 1.1.8. Design first: each new screen is shown to Adeeb before it's built.

```
done: hardening ─► Sat 5 Dec: fix order 1-8 ─► S. "Is this PC secure?" ─► L. Lab "My internet" map ─► one 1.1.8
                                                 (each: mockup → OK → build)
```

## Done so far
| What | Commit |
|---|---|
| Regex timeout for the whole app (5 s, ReDoS guard) + self-test | 322f1cb5 |
| CodeQL scanning (C#, JavaScript, workflows) - findings under Security > Code scanning | 322f1cb5 |
| Signed win64 zip written with `/` paths (PowerShell 5.1 wrote `\`) | 322f1cb5 |
| Night mode: scrollbars turn dark with the theme (a call swallowed by a `//` comment) | 06049e59 |
| Every comment after code is `/* */` - C# (2,387) and website JS (452); CI fails on `//` after code | 1d69dd80, 8a56a0f4 |
| **L. My internet** built (L1-L10): world map with every country name, ~23 main undersea cables, path placed from router names / exchanges / registered place with a light-speed check, delay per stretch, route changes, 2nd path, VPN exit, provider changes + upstreams/peers/exchanges, satellite (dish → satellite → far end), apps by country (registry lists, off by default), PNG + text export. Lab tile, `lab world <a> [b] [--online]`. 7 self-tests. exe +~100 KB | (this commit) |

## S. "Is this PC secure?" - agreed 30 Nov - **built 2 Dec** (Toolbox > THE PC > Is this PC secure?; a row in Check my PC; look at it on Windows)
Built as below, with one change: **S2 doesn't download Microsoft's MSRC documents** - one month is ~20 MB of JSON. It compares
the newest installed update with the month's Patch Tuesday (offline) and, with the list on, counts the missing months'
Windows flaws on CISA's list. S3 flags for sure only WinRAR (6.23 / 7.13) and 7-Zip (24.09); any other app on the list says
"check the version" unless it was installed after the newest listed flaw. S4: the Home certificate reminder now counts this
PC's own certificates (with their private key). Security checkup: 42 -> 47 checks (Defender definitions, updates paused,
old TLS turned on, guest account, PowerShell 2.0). Setting: Settings > Privacy & online lookups > Security lists (Off / Weekly / Daily).
One check (a Toolbox tool and a Home quick check result row), verdict first, a few red/amber rows, each with a
**Fix** that opens the right Windows page. Short text, a bar per finding, no alarms that can't be acted on.

```
             ┌─ S1 Settings  - is the PC set up safely?           (offline, no admin)
Check ───────┼─ S2 Patches   - is Windows up to date?             (Microsoft's monthly list)
             └─ S3 Apps      - any app with an actively exploited flaw?  (CISA list)
S4 Certificates: Home reminder 30 and 7 days before a cert on this PC or a watched site expires
```

**S1 Settings (no download, no admin):** Defender on + definition age; firewall on (all profiles); Secure Boot;
BitLocker (shell property, readable without admin); Remote Desktop on without NLA; SMBv1; UAC level; Windows Update
paused; old TLS (1.0/1.1) turned on; guest account; PowerShell 2.0. Anything Windows won't show a normal user says so
("can't see this without admin") - never guessed.

**S2 Windows patches:** this PC's build + UBR vs **Microsoft's MSRC security updates** (CVRF API, public, no key).
Result like "Missing November's fixes: 63 flaws, 2 being attacked" (the 2 = also on the CISA list). Fix = Windows Update.

**S3 Apps vs CISA KEV** (Known Exploited Vulnerabilities - only flaws used in real attacks, public JSON, no key):
installed apps (the Uninstall keys the app already reads) matched by vendor + product, plus a small curated list of
"fixed in version X" for common apps (browsers, 7-Zip, WinRAR, Java, Zoom, VLC, Acrobat Reader, Notepad++, PuTTY...)
in `knowledge/`. Only a version below the fixed one is flagged; a name-only match says "check the version".

**S4 Certificates:** the `certs` and `certcal` tools exist; add a Home "Watch" line at 30 and 7 days before expiry.

**Downloads:** weekly by default, daily as an option, **off until the user turns it on** (Settings > Updates area).
Public lists only (~2 MB, cached in AppData); nothing about the PC is ever sent. One background fetch, then done -
inside the penny budget. Works offline with the last lists (shows their date). Sources and what's sent go in the
privacy page and the Settings text, like every other network feature.

**Not doing:** matching every installed app against the full CVE database (NVD). App names and versions don't map
cleanly to NVD product IDs, so it would raise many false "vulnerable" alarms - noise people learn to ignore.

**Tests:** self-test checks for the KEV and MSRC parsers (saved sample files), the version compare, and a PC with no
internet (S1 still works, S2/S3 say "no list yet").

## L. Lab views + "My internet" map - idea 1 Dec, **built 1 Dec** (look at it on Windows: Network Lab > My internet)
**As built (1 Dec) - differences from the notes below:**
- The website's Lab can't reach any server (`connect-src 'none'`), so there it opens a **sample path** (documentation
  addresses and networks), not RIPE's view. Your own map needs the app.
- L5 country lists are ~15 MB a download (not 1-2 MB) - so **at most once a month**, off by default (Settings >
  Privacy & online lookups > Country lists for the world map). Listed in "What leaves this PC".
- L8: picture (PNG) and "Copy as text", addresses hidden by default. **QR/link not done** - the Lab's QR opens
  diagrams, not this view; add later if wanted.
- Privacy page lines (6 languages) for the map, the country lists and the new-version check: done 1 Dec.
- The click-through on Windows is still to do - nothing here has been seen on a real PC yet.

**Lab views today** (`src/Labs/LabViews.cs`, handed to `docs/lab.html` as `AM_VIEWS`; app only, hidden on the public
playground): All, LAN, Path (traceroute), Wi-Fi, Phone, VPN. **New: L1 "My internet"** - a world map of how traffic
really goes, instead of plain AS numbers (like bgp.he.net, but drawn on the globe).

```
paste IP / name ─► traceroute (Path view) ─► each hop: network (RIPEstat) + place (clues below) ─► map + network chain
                                                                                     │
                                       light-speed check: RTT too low for that city? ─► dashed "estimated" pin
```

**Screen:** map on top (pins per hop, solid line = place confirmed, dashed = estimated, gaps for `*` and hidden
hops); below it the chain of networks (your ISP ─ exchange ─ transit ─ destination), each with hop count and RPKI.
Tap a network: name, AS, prefixes, peers/upstreams. AS numbers live in that detail, not the main picture. Input
box: paste an IP or a name; empty = your default target. Mockup shown in chat 1 Dec; no clickable mockup needed -
build it, then Adeeb looks at it with `--view`.

**Where a hop is (in this order):** city code in the router name (`tor`, `nyc`, `lhr`, airport/city lists in
`knowledge/`), PeeringDB exchange/facility cities (already used), then country only. **Sanity check:** 1 ms RTT ≈
100 km of fibre one way - a pin that breaks it drops to "estimated" or to the country. Never guess a street.

**Data (all opt-in, the same switch as the other online checks):** RIPEstat network-info, as-overview,
asn-neighbours (new: upstreams/peers), rpki-validation; PeeringDB netixlan/fac. Only hop addresses are sent -
same as the existing lookups; say so in the privacy page and the view's footer.

**Map:** the whole world is always in the background with **every country's name**, so when you zoom in you know
where you are. Bundled public-domain outline (Natural Earth admin-0, simplified, ~150 KB), drawn as vector - works
offline, no map tiles, no third-party requests from the page (`connect-src 'none'` stays). Zoom with the wheel or
pinch, drag to pan; names appear by size (big countries first, small ones as you zoom in) so they never pile up.
**Country names stay English in every language** (Adeeb, 1 Dec) - not added to the translation files.

**Undersea cables (agreed 1 Dec):** faint dotted lines on the same map, so you see how continents connect.
**Only a few main undersea trunks (Adeeb, 1 Dec)** - ~20-30 picked routes (transatlantic, transpacific,
Europe-Asia via the Red Sea, the Americas' and Africa's coasts, Australia), no land cables, not every cable: the
full set clutters the map and weighs ~300 KB; the picked set is ~30-50 KB. Data:
**OpenStreetMap** submarine telecom cables (ODbL - free to bundle with credit; the data file ships with its ODbL note,
credit in About/legal). **Not TeleGeography's cable map** - its data is non-commercial (CC BY-NC-SA) or a paid
licence, so it can't go in a GPL app sold/shipped through the Store. Label it "main undersea cables". Traceroute can't tell which cable you used, so the path never "snaps" to a cable; the cables are background.

**One map for everything (agreed 1 Dec):** L1-L4 and the cables all draw on the same bundled world map and the same
pin/line code - one asset, one renderer, no extra build weight per feature. Layers you can switch on/off
(full list below L8).
- **L2 Where the delay comes from:** each line segment coloured by the delay it adds (the jump in RTT from the hop
  before); the worst segment named under the map and handed to What's wrong? as evidence.
- **L3 Route changed:** keep the last path per target (small, in AppData, with history's keep-days); next trace shows
  "Path to X now goes via Chicago, +18 ms since yesterday" and draws the old path faint.
- **L4 Compare two places:** a second target drawn on the same map in a second colour; the split point is marked.
- **L5 Where your PC is talking now:** live connections (the app already lists them per app) as pins per country,
  sized by traffic. Country from the RIRs' public delegated-stats files (bundled/refreshed with the weekly lists in S,
  off by default) - **no addresses are sent anywhere**. Local network and VPN traffic shown apart.

- **L6 VPN on the map:** when a VPN is on (the VPN view already detects it), pin where your traffic comes out (the
  VPN's exit address, same place clues as L1) and draw PC ─► VPN exit ─► destination; the part inside the tunnel is
  one dashed line, because traceroute can't see inside it.
- **L7 Your provider's problems:** RIPE's routing changes for your provider's network (bgp-updates, already fetched
  for another check) shown on its pins - e.g. "47 route changes in the last hour" in amber; ties into What's wrong?
  when the ISP is the culprit. Same opt-in as the other lookups.
- **L8 Share it:** export the map as PNG/SVG and as a QR/link snapshot using the Lab's existing export and QR code
  (no upload, no third-party service). Hop addresses can be hidden before sharing (on by default for the link/QR).

- **L9 Satellite internet (Starlink, Amazon Leo, Viasat/HughesNet):** knowing "it's satellite" is easy; knowing
  *which* satellite or ground station isn't. How the app tells:
  1. **Network name** of your public IP / first public hop (RIPEstat, already used): Starlink = AS14593 (SpaceX),
     Amazon Leo (was Kuiper) = AS801 AMAZON-LEO; a small list in `knowledge/` so new ones are a text edit.
  2. **Local clues, no internet needed:** Starlink's dish answers at 192.168.100.1 and its gateway is 100.64.0.1
     (carrier NAT); the second hop is ~25-40 ms even when it's the "next door" router. A geostationary service
     (Viasat, HughesNet) shows ~600 ms at the first public hop - physics, so that alone says "satellite (GEO)".
  3. **Where you land:** the provider's PoP (city code in the hop name, same as L1) is the first solid pin.
  On the map (Adeeb, 1 Dec): **no line on the ground for the space part** - no cable that isn't there. Draw it as
  three 2D icons: **your dish** at your pin ─► **a satellite** floating above the map between them (with its orbit
  label: "low orbit ~550 km, ~30 ms" or "geostationary 36,000 km, ~600 ms") ─► **the far end** (ground station / PoP)
  at its pin, with two short beams up and down. Only the beams are drawn, never a path along the surface. The
  satellite icon is a symbol, not a real position - we never claim which satellite or ground station. Ties into the
  verdicts: satellite RTT/jitter is normal for that link, so What's wrong? shouldn't blame the "ISP hop" for it.

- **L10 Your ISP's neighbours (like bgp.he.net's Peers tab):** tap your provider (or any network on the path):
  - **Upstreams / peers / customers** from RIPEstat `asn-neighbours` (left = towards the internet core, right =
    customers; each with how many of RIPE's collectors see it, used as a strength bar). Names from as-overview.
  - **Where it peers:** PeeringDB `netixlan` (already used) - every exchange the ISP is at, with speed, pinned on the
    map at the exchange's city; its data centres from PeeringDB `netfac`.
  - On the map: the ISP's pin with spokes to its exchanges (solid, known cities) and a ranked list of upstreams
    under it (networks have no single place, so no fake lines for those). Top 5 shown, "show all" for the rest.
  - **Say it honestly:** "Seen in public routing data". Upstreams show reliably; many private peers never show up in
    public collectors, so the peer list is a floor, not the full list. bgp.he.net has the same limit.
  - Same opt-in as the other lookups; only the network number is sent, nothing about the PC.

Layers then: countries+names · cables · path · 2nd path · live connections · VPN · provider problems · satellite · ISP neighbours.

**Cost (penny budget, checked 1 Dec):** the Lab opens in its own Edge app window (`LabLink.cs`), so the map's
memory and drawing live in that window, not in AdeeboMeter's 80 MB, and end when it closes.
- **Size:** world map ~150 KB + ~25 main undersea cables ~50 KB + city codes ~50 KB → **exe +~0.25 MB, budget 1 MB.**
  The RIR country file for L5 (~1-2 MB) is downloaded with S's weekly lists, off by default, never bundled.
- **CPU:** **nothing runs while the Lab is closed** - no timer, no background trace. A trace runs only when you
  paste an address. L5 reads connections only while that layer is open. The widget is untouched.
- **Network:** ~10-30 small lookups per trace, cached for a day (PeeringDB a week); opt-in.
- **Drawing:** one canvas, redrawn only on pan/zoom; names culled by zoom; cables simplified so the whole world is
  a few thousand points. Must stay smooth on a modest laptop.
- **Self-test:** exe size growth ≤ 1 MB; no new timer alive with the Lab closed; map data loads in < 200 ms.

**Say it honestly on screen:** anycast addresses (8.8.8.8, 1.1.1.1) show the nearest copy, not HQ; carriers can
hide hops (MPLS) so the line jumps; the map is the way out - the way back can differ.

**Website Lab (no app):** a browser can't traceroute. There the same box shows the BGP route as RIPE's public
collectors see it (networks, no cities), labelled "as seen from RIPE, not from you". The city map needs the app.

**Tests:** self-test for the rDNS city-code parser, the light-speed check, and an anycast/hidden-hop sample path
(saved file, no network). `--view lab:internet` to look at it. New setting (if any) in `Cfg.Known`; translations
for every on-screen text.

## Saturday 5 Dec - fix order (hunters17, 30 Nov)
Review of dev-1.1.8 @ `8a56a0f4`: **201 new findings** (0 Critical, 1 High, 15 Medium, 79 Medium-Low, 106 Low),
verdict **ready with small fixes**. Full tables: the reviewer's `hunters17/` folder (core, shell, lab, widget, site,
phone, network, attack, perf, data, release, readiness). **Not copied here on purpose** - the repo is public and some
are open security holes; the lines below are enough to work from. Work top to bottom; tick as you go.

```
1 Release blockers ─► 2 Security ─► 3 Wrong answers ─► 4 Speed ─► 5 Translations ─► 6 Site ─► 7 Release machinery ─► 8 Lows ─► S feature
```

### 1. Release blockers (small, do first)
- [x] **Version identity.** (release.ps1 now refuses a version already tagged at another commit; bump at release time) `Program.Version` is still "1.1.7" and CHANGELOG has no 1.1.8 section. Correction to the
      report: `release.ps1` does **not** throw - it finds the existing `## 1.1.7` section and would build and tag the
      1.1.8 code as **v1.1.7 again**. Make `release.ps1` refuse a version that's already tagged; bump at release time.
- [x] `docs/sw.js:23` - the navigate timeout branch's `.catch(() => {})` must call `done` (last bit of R2-002).
- [x] `FullView.Gateway.cs:132` - "232 tools" -> 242 (better: the live count).
- [x] `release.ps1:33` - dirty check must include `docs/` (`docs/lab.html` is embedded in the exe).
- [x] Deep test INCOMPLETE must fail the release, not warn (`build.yml`, `DeepTest.cs:224`).
- [x] README:94 says releases are signed - say they're signed within a day of publishing.

### 2. Security (Medium / Medium-Low)
- [x] Terminal AllTools transcript write: add the `InData` check (`FullView.Shell.cs:2744`).
- [x] StreamCheck: run the private-address check for the same host too, at connect time (`StreamCheck.cs:163-172`).
- [x] `SafeUrl`: a hostname is checked by name only (`*.nip.io` reaches the LAN) - check the resolved address at
      connect, like StreamCheck (`SpeedTest.cs:84-95`, `Toolkit.cs:708`).
- [x] Whole-file reads with no size check: `Valve.Cached`, `EcKeys.All`, `Relay.WaitingText/Flush` (an OOM on the
      outbox thread ends the app), `SecChecks.Hosts`, `ReadShaped`/`sed -i`.
- [x] CSV formula guard: trim every Unicode space, not three (`FullView.Export.cs:322`).
- [x] Remote: put `v` inside the `ok` MAC (`mac2`, all 6 app pages); `forget` only the paired phone's own id; the relay's `now` moves the clock 15 min at most. Was: `forget` only the paired phone's own id; don't trust an unsigned `now`.
- [x] Speed test: no silent HTTPS -> HTTP fallback on any failure (`SpeedTest.cs:205`).

### 3. Wrong answers people see
- [x] "Delete all saved history" leaves the Doctor's snapshots and the in-memory day cache (`Settings.cs:361`, `Doctor.cs:33`, `UpdateBreak.cs:65`).
- [x] Doctor says "things got worse" on a healthy PC with no suspect (`Doctor.cs:198`); cap the hosts-file lines in snapshots.
- [x] PC Care: a missing tool or empty result still says "Everything looks fine"; old fix messages stay after "Check again" (`Care.cs:59,60,70`).
- [x] Checkup speed test (up to 1 GB) runs on a phone hotspot - no hotspot detection (`Guide.cs:43`).
- [x] Sports: background fetches hide headlines for 5 min; "Updated" uses the last attempt on 2 of 3 surfaces;
      `ToLocalTime()` on a dateless game breaks the paint (`Sports.cs:84`); an unknown `leagues=` code breaks the page.
- [x] Phone: STUN reads `e.url` (never set) so "easy-going NAT" can't show; one short download kills the speed test;
      "spread null ms"; watch chart joins across pauses.
- [x] Security checkup verdicts: 8080 open shows green; SMB signing on Win11 24H2; SSH-1 shows green; RunOnce and
      ProgramData tasks unchecked; PFX key never matched to the cert; OpenSSH ranges (Terrapin, CVE-2025-26466, patch level).
- [x] Markets data (Paris 14:05 half days, full 2026 Shanghai table, exchange's own date, converter shows an old rate's date, er-api date in UTC; Boxing Day: Euronext really is closed on 26 Dec weekdays - kept). Was: Paris and Madrid open on Boxing Day; Paris closes 14:05 on 24/31 Dec; Shanghai table (13 days
      missing, Oct 8 wrong); week facts use the PC's date; the converter says "today's" for an old rate; er-api date off by a day in the west.

- [x] **My PC sub-tabs show a box around every tab** (5 Dec: gone with the g.Clear fix 69a6cfb1 - checked on the PC at 4x, no frame pixels) (seen 1 Dec on Adeeb's PC). Tabs must look like every other
      page: words, a 2.5 px blue line under the open one, no fill, no borders (`PillButton` `K.Tab`, `Paper.TabBar`
      app look). The pushed code draws no boxes, so find what does in the build he runs (likely unpushed PC-session changes).
- [x] PC Care tiles, from the same screenshot (5 Dec: the history wording now in SectionSay.Brief - the Hunt5 fix sat in CareLine, which no tile called; memory wording, disk bar and fit were already right): Windows Update shows raw "Verdict: not enough History yet..." cut
      mid-sentence (say "Needs 2 days of history"); Memory "read back from disk: N pages/s" is jargon ("Memory full -
      Windows is using the disk" + a bar); Disk space as a bar; right column may overflow the window. (Adeeb said the
      PC session fixed these - check before redoing.)

- [x] **Terminal: Windows paths** (done 1 Dec: backslashes kept as /, cd joins words when they name a folder, /home/<you> = /home; `ls /home` showing the name not done - /home is your folder) (1 Dec, Adeeb's session). (1) A pasted `C:\Users\name\Documents\...` loses its
      backslashes to escape handling and fails as `C:Usersname...`: a word that starts with a drive letter + `:\` keeps
      its backslashes as `/` (then `Shell.cs:1168` maps it to `/mnt/c/...`), in every command, not just cd.
      (2) `cd` with an unquoted path that has spaces: if the words joined with spaces name a real folder, go there;
      otherwise say "put a path with spaces in quotes". (3) `/home/<your Windows user name>` = `/home` (people coming
      from Linux type it), and `ls /home` shows that name. Self-test each.

### 4. Speed (penny budget)
- [x] Markets: `MarketData.Ver` in the full-repaint key bumps per symbol, even unchanged (`Trade.cs:33`).
- [x] `MemoryTick` runs a full GC on the UI thread (`AppCtx.cs:763`); plus 1.1.7 M8 (GC on every window close).
- [x] Home idle CPU at the 1 % line (0.83 / 1.46 / 0.96 % in the release runs) - 1.1.7 M6 (`UpdateBadges` every 500 ms) and M7 (`LineCheck.Now` per paint) are the likely part.
- [x] Terminal: `sort -h/-V` memo; `held` drift, recount and full re-wrap on trim; status tick repaints the whole terminal. (2 Dec: -h/-V keys parsed once; `held` kept exact as lines come and go; a trim renumbers the wrapped rows instead of wrapping 8,000 lines again; self-test)
- [x] Destination page and Wi-Fi switch repaint the whole page every tick. (2 Dec: Destination repaints only when a step, note or card moves; Find my switch port repaints only its button's seconds)

### 5. Translations
- [x] Names that reach `L.T()` as data have no keys: 17 holidays, 16 markets, 5 exchanges, 31 currencies, commodity **Holidays done (81 names, 1 Dec)**; 2 Dec: langcheck collects markets, exchanges, currencies, commodity groups, leagues and sports from their arrays; 68 names translated - all 5 languages at 0 to do.
      groups, leagues. Teach `langcheck.py` to collect them, then translate.
- [x] Phone app: 29 untranslated strings (trade card, week days, handshake failures, file transfer, game card, camera...). (2 Dec: built sentences go through trFormat, 27 keys in 5 languages, week days from the phone's own locale; camera errors were already keyed)
- [x] Pin error reasons; French address words (`Lines.cs:215`); zh "Switch ports" is the verb; "Gamer" in bn/zh. (2 Dec)

### 6. Website
- [x] "98 topics" -> 102 everywhere (homepages, Hall of Fame, locale keys); Games quiz misses the 4 new lessons. (done; 2 Dec: `tools/phrasebook.py` rebuilt kb/learn1.json - 102 topics, the 4 "Using AdeeboMeter" lessons are in the quiz deck; kb/r1.json picked up the 10 newer tools)
- [x] `sw.js` `V` is stale - and add a CI check that `V` matches the files.
- [x] Offline cache misses `hall-of-fame.json`, `/img/poster.png`, the phone's jsQR + tesseract loaders, the tour
      poster and the 512 px icons; English manifest has no `lang`; hreflang on get/shell/lab.

### 7. Release machinery
- [x] One source for the version + a CI check that every copy agrees (~20 spots: site JSON-LD, dialog, NEWS, Theory). (done: tools/version.py check + bump, CI rule 10)
- [x] Release job: don't exit 0 when only the exe is attached; `finish-release.ps1` should check the notes carry the signed hash.
- [x] Store package failure should be visible; CodeQL on PRs to `dev-*`; winget manifest from the signed hash. (done; winget manifest written by finish-release.ps1)
- [x] Sitemap `lastmod` for the hand-written top pages. (tools/sitemap_dates.py)
- [x] **Store listing in the repo** (`store/listing/<lang>.txt`) and in the version/count CI check. (2 Dec: `tools/store_listing.py` builds them from each language's home page - title, description, the eight feature cards, version; CI rule 11 fails when they or the site's tool count go stale; `version.py` rewrites them on release day. What's new and screenshots stay by hand.) On 1 Dec the Store
      page still said "232 tools" with 1.1.5-era screenshots (Time machine, old tabs) - only "What's new" was updated.
      Release checklist: package + description + What's new + screenshots, every language.
- [x] **winget manifest** written by `finish-release.ps1` from the signed hash, so winget can't lag GitHub. (done)
- [x] **"New version available" line** in Settings + tray (not Store installs): one anonymous request a week to the (built 1 Dec: OFF by default - Settings > Privacy > Look for a new version; flip the default if you want it on)
      GitHub latest-release API, nothing about the PC sent, no pop-up. Decide: on by default (disclosed) or opt-in.

### hunters17 data/i18n report (pasted 1 Dec)
- [x] ML-4 Nigeria companies (Airtel Africa, Seplat Energy - their London listings), L-1 "today's rate only" for the keyless currencies, L-2 rain hour and its own chance, L-7 weather next check counts the widget's hourly checks (2 Dec).
- [x] ML-1 Boxing Day: no change. Euronext's own calendar closed every market on Fri 26 Dec 2025, and 26 Dec 2026 is a Saturday (28-30 Dec 2026 are full trading days - the app adds no substitute day). Checked 2 Dec.
- [x] Still open from 1.1.7: speed-test pings while uploading now go to the upload host (ML-12); USB speed 4 says "USB 3 SuperSpeed Plus" (L-8). Spanish "Doctor", "Hardware", "Streaming" kept: they are the Spanish words (2 Dec).

### 8. Lows (106) - batch by file after 1-7
Shell/awk edge cases (number overflow, unclamped `xxd -c`, `parallel` wait, `ls` materialising, awk NF), widget
(cover check while open, path-strip hit box, first-minute full bar, tray Move while the view is open), lab
(gateway/loop faults on cellular/short paths), and the rest - see the tables.
- [x] 2 Dec, from the lines above only: xxd -c capped at 256 (as GNU), awk NF / $N over 100,000 refused and %d prints big numbers in full, parallel hears Ctrl+C while every slot is busy, ls keeps only the 5,000 it shows while reading a folder. Self-tests.
- [x] **All 108 Lows + widget ML-1 + lab ML-5/ML-6 worked through on 2 Dec** (from the tables Adeeb pasted). Fixed in code, except:
      kept on purpose - widget L-3 (the folded chip opens into the whole block, so a window there does cover the card; judging the
      chip alone would flap), perf L8 (a hidden page's painters are dropped to save memory - one full repaint on return is the
      price), CORE-L5 (the "..." tray item is the placeholder WinForms needs for the submenu), LAB17-L6 (the repeated autumn hour
      lands in the same clock minutes - what a clock-time chart can show), NET-L7 (.NET Framework can't stop AIA fetching; only with
      revocation on - commented); left for release day - CORE-L1 (version), release L-1 (CHANGELOG 1.1.8), site L-5 (the first
      video's real upload date). Release L-8 / L-2: version.py now fails CI until site.js's NEWS and offline link say the new version.
      Look on Windows: the widget's move from the tray with the window open (the window minimises), the cover check while the card is
      open, the path strip hover, Network Lab gateway and loop faults on the 4G/5G example.

## Open items (from 28-30 Nov, not decided yet)
- **Verdict test bench:** containerlab + netem breaks a link on purpose (loss at the ISP hop, DNS failure, MTU black
  hole, jitter, Wi-Fi drop...) and checks AdeeboMeter names the right culprit. Proposed 30 Nov.
- **"The verdict was wrong" button:** opens a pre-filled GitHub issue with the report; no tracking.
- **Home idle CPU:** now in Saturday's list, section 4.
- **Security:** read the first CodeQL findings; Adeeb turns on secret scanning, push protection, Dependabot.
- From 28 Nov, waiting for Adeeb: Simple mode (hides pages), buddy line on results, merging What's wrong? /
  Investigate / Network Doctor, widget red-dot "Why?" button.
