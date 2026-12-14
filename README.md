<p align="center"><img src="docs/favicon.svg" width="88" alt="AdeeboMeter"></p>
<h1 align="center">AdeeboMeter</h1>

<p align="center">
<a href="https://github.com/adeeb111/AdeeboMeter/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/adeeb111/AdeeboMeter?label=download&color=1F6FEB"></a>
<a href="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml"><img alt="Build" src="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml/badge.svg"></a>
<img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
<img alt="No admin" src="https://img.shields.io/badge/admin%20rights-none-2DA44E">
<img alt="No telemetry" src="https://img.shields.io/badge/telemetry-none-2DA44E">
<a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-8250DF"></a>
</p>

<p align="center"><b>Free, local-first network troubleshooter and monitor for Windows 10 and 11 — no admin rights, no cloud.</b><br>Is it your PC, your Wi-Fi, your router, your ISP, DNS or the internet? One glance tells you.</p>

<p align="center"><a href="https://apps.microsoft.com/detail/9PFGXJPL9CLJ?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get it from Microsoft Store"></a></p>
<p align="center"><b><a href="https://adeebometer.com/">Website</a></b> · <a href="https://apps.microsoft.com/detail/9PFGXJPL9CLJ">Microsoft Store</a> · <a href="https://github.com/adeeb111/AdeeboMeter/releases/latest">Download</a> · <a href="https://adeebometer.com/#theory">Theory of Everything</a> · <a href="https://github.com/adeeb111/AdeeboMeter/discussions">Discussions</a></p>

<p align="center"><img src="docs/img/screenshot.png" alt="AdeeboMeter: the engineer view and the corner widget on a Windows desktop" width="860"></p>

**Know what's wrong. Show anyone.** Is it me, my PC or the network? One glance tells you - and one click shows it to anyone.

AdeeboMeter is a small Windows companion for people who live on the network. A faded card in the corner of your screen tells you — in one plain sentence — whether your PC, your Wi-Fi, your provider, DNS or the internet is the problem, and what to do about it. When something is really wrong, one click opens an engineer view with everything you'd otherwise dig out of Task Manager, `ping`, `tracert`, `netsh` and Wireshark.

> **No cloud. No telemetry. Never listens.** Every packet it sends is listed in *About* — and you can switch each one off.

## What it does

- **Corner widget** — faded (30 % by default, up to 100 %), small or a little bigger, never takes clicks, folds away behind your windows. A verdict in one sentence and five dots from your PC to the internet.
- **Home** — the verdict, router / internet / DNS / traffic right now, each in plain words, with how sure it is (**Confirmed** or **Likely**) and what it rests on, and four ready-made buttons: *Check my PC*, *Check my connection*, *Check a website*, *Report for my ISP*. **What's wrong?** when you can't name it: layer by layer from your PC to the internet, stopping at the first broken one, or pick the problem (*slow*, *won't open*, *calls freeze*, *keeps disconnecting*, *works at home but not on VPN*, *my PC is slow*): **Finding · What I observed · Not established · Next test**. New installs get four short welcome cards.
- **My Internet** — who this PC talks to on a world map (apps, countries, encrypted share, IPv6 share, the busiest addresses); **Where's the break?** through every layer; **World outages**; **Check a destination** (DNS → route → TCP → TLS → HTTP → MTU → trace); and **Network story**, any app from your PC to the server, box by box: the **packet journey** follows one conversation with — with Wireshark — its real packets (headers only, stops by itself), explained in plain words.
- **My PC** — **My storage**: what fills a drive and where space can come back (it deletes nothing, and says what it can't see); **PC Care** in eight areas (Storage, Speed, Battery and sleep, Devices, Windows, Stability, Security, Start-up) with safe quick fixes that need no admin rights; **Check my PC** gives one verdict; **Network Doctor** lines up what changed on it (updates, drivers, hardware, settings snapshots) with when things got worse; every connection and the app that owns it (*Sniff* a row into Wireshark); your Wi-Fi or cable (a health score and walk test that work even when IT turned location off); every program explained; live capture.
- **Security** (in My PC) — *Is this PC secure?* (Windows' locks, missing fixes, apps on CISA's actively-exploited list) and one checkup, 47 defensive checks of this PC, your network and your sites (firewall, BitLocker, updates, SMBv1, RDP, open ports, added root certificates, ARP spoofing signs, rogue DHCP, router UPnP, certificate expiry, SPF / DMARC…). Reads only; each fix opens the Windows screen where you change it.
- **Toolbox** — 247 tools in six sections (Network · Devices · Traffic Lab · Engineer · Hardware nerds · Windows), by question or as one list, each with a made-up Example to see before you run it, with quick buttons on every page, found by typing (*mtu*, *dns*, *wifi*, *slow*…) or with the keyboard (F1 explains anything), each result one click from your clipboard or saved as .txt / .csv: MTU per hop, MTR, the way back, which route, your gateway (VRRP / HSRP failover), routing protocols on your segment, IPv6; port test, TCP ping, HTTP timing, proxy, Teams UDP, SSH, mail, RADIUS, TACACS+; an iperf3 client, latency under load (bufferbloat), sustained ping, DSCP-marked ping, TWAMP-light; dig (HTTPS / SVCB, DNSSEC, TLSA, over DoH), encrypted DNS, NTP; neighbours (ARP), DHCP lease, Wi-Fi roams, who announces itself (mDNS / SSDP / LLMNR), syslog, your own router (hairpin), ping sweep, Wake-on-LAN, devices on this network kept over time, is this hotel / cafe Wi-Fi OK; calculators (subnet with gateway checks, packet stack and MTU, VLSM, bandwidth, decimal / hex / binary); DNS race; what changed when it broke; why isn't my USB device working; why is my game lagging; drivers and USB history; Windows' own evidence, 802.1X, domain controllers, Group Policy, expiring certificates, firewall rules, what's listening, the event log; and the PC — memory, disk, heat, frozen windows, leaks, crashes, battery, where the space went. Type a target once; run again and compare.
- **History** — replay any minute of the last days (network and PC side by side); **What's happened** in the last 7 days (every notification, restarts, updates, drives filling up); the week as a heatmap, data usage per network, after-call summaries, new devices on your network.
- **Terminal** — the whole app from the keyboard, Linux style: every tool is a command; pipes, `grep`, `sed`, `awk`, `sort`, `find`, `xargs`, `jq`, scripts, `nano` and `vim`. It is fenced to AdeeboMeter's own folder and never starts another program. **Flow**, its second tab, builds a check from blocks, with the script beside it.
- **Lab** (Network Lab, its own entry on the bar) — draw your network, see a packet's path, break one of eight things and watch where it fails; scored challenges, multicast and a cellular scene. Also in the browser, no install.
- **Markets, Sports, Outlook** — your market (16 countries built in, or your own): rates in your currency, your exchange's hours and holidays, your index, companies you follow (prices with your own free key); your teams' scores; the weather next to your network's slow hours. Each one can be hidden.
- **Traffic Lab** — test traffic you build yourself: ICMP (size, DF, TTL), UDP and TCP payloads, ARP who-has, DHCP options, a test trap, a NetFlow record, Wake-on-LAN, iperf3 — one target, capped at 10 packets a second.
- **SNMP, read-only** — v2c and v3 (auth and AES privacy): a one-click snapshot, interfaces with problems first and what changed since your last run, find a MAC, VLANs, PoE, LAG, printers and UPSes, traffic per port, CPU and memory, LLDP neighbours, sensors, and a walk of any OID rebuilt into named tables. Drop your vendor's MIBs in a folder; search them for *temperature* or *optic* and walk that table in one click. It never sets anything and never listens for traps.
- **Learn** — 12 Labs to play with (TCP congestion control with Reno and CUBIC, bufferbloat, a call's jitter buffer, Wi-Fi airtime, NAT and CGNAT, MTU black holes, the game latency budget, subnetting practice and more), and 102 topics, two lines and a picture each - starting with four on *Using AdeeboMeter* - from *the layers in plain words* to *svchost*; inside Windows (who started whom, what starts with Windows).
- **AI assistants** (Settings > General, off by default) — an assistant on this PC, such as Claude Desktop, can ask AdeeboMeter through `AdeeboMeter.exe --mcp`, at one of four levels: Off, Look, Look and run checks, Act.
- **Every fact says where it came from** — measured, Windows-reported, seen in packets, inferred or unavailable. **Details** adds the raw values.
- Hover anything with a **?** cursor for an explanation; **Ctrl+K** jumps to anything, and answers a question in English from the live numbers.

## Get it

**[adeebometer.com](https://adeebometer.com/)** — download, and the Theory of Everything as slides.

1. Easiest: **[get it from the Microsoft Store](https://apps.microsoft.com/detail/9PFGXJPL9CLJ)** (signed, updates itself). Or download `AdeeboMeter-<version>-win64.zip` from [Releases](../../releases) and open it.
2. Double-click **AdeeboMeter.exe** and choose **Install**. (It's code-signed by *Open Source Developer MdAhasanul Adeeb Khan*. While the certificate is new, SmartScreen may still say *More info → Run anyway*.)
3. Look at the bottom-right corner of your screen.

It installs just for you — `%LOCALAPPDATA%\Programs\AdeeboMeter\<version>`, a Start menu entry and an entry in
Settings > Apps — with no administrator rights. **Update**: run the new exe, choose *Update*; your settings come along.
**Remove**: Settings > Apps, or the tray menu. Rather not install? Choose *Just run it from here*.

Windows 10 or 11. **Download it only from the [Microsoft Store](https://apps.microsoft.com/detail/9PFGXJPL9CLJ) or [github.com/adeeb111/AdeeboMeter](https://github.com/adeeb111/AdeeboMeter/releases)** —
fake copies of network tools are a favourite trick of malicious ads. The exe is built by GitHub Actions on a clean Windows
machine with Microsoft's own .NET Framework compiler from this exact source; each release lists its SHA256, and GitHub's
build provenance proves where a file came from: `gh attestation verify AdeeboMeter.exe -R adeeb111/AdeeboMeter`.

**Build it yourself** (nothing to install — the compiler ships inside Windows): double-click **`build_exe.cmd`**.
Releases are packaged by `release.ps1` and tagged `v<version>`; what changed is in [CHANGELOG.md](CHANGELOG.md).

## Use it

| To… | Do this |
|---|---|
| Open the engineer view | Click the tray icon, or press **Ctrl+Alt+A** |
| Go back to the corner | **Esc** (in a box, Esc clears it first; while a tool runs it waits), minimise, the X, or *Back to corner* |
| Use it from the keyboard | **Tab** walks the buttons and links on a page, **Enter** presses; Connections: arrows and Enter (Sniff) |
| Quit completely | Right-click the tray icon → **Exit** (nothing keeps running) |
| Day / night | The sun/moon switch in the header |
| Raw values and sources | **Details** in the header |
| Jump to anything | **Ctrl+K** |
| Tune how much it watches | **Settings** → Penny / Balanced / Gamer |
| Bigger corner widget | Tray menu → **Bigger widget** |

## Privacy and security

- Never listens on a port (it checks itself at every start), no cloud, no account, no telemetry, no updater.
- Tests and tools run only when you press them, and contact only what you typed or what they name on screen.
- In the background it pings your router and one internet address and asks DNS now and then (8 to about 70 small checks a minute, by preset); About > What leaves your PC lists every one.
- **Online lookups** (BGP and network owners) are off by default; switched on, they run for 5 minutes to 3 hours, then turn themselves off. They send public IP addresses to RIPEstat and PeeringDB; with them on, the Security checkup also asks Cloudflare's encrypted DNS about www.microsoft.com and opens one TLS handshake with it.
- History, data usage and what's normal stay on your PC and delete themselves (3 days by default). Live captures are deleted when you stop, at the next start and at logoff.
- No admin rights; tools never run through a shell; tools run by full System32 path (the Terminal is AdeeboMeter's own, fenced to its folder, and starts no other program); inputs validated; capture paths fenced in; DLLs load only from System32.
- A damaged settings file is caught at start and recovered from its backup; a file that isn't AdeeboMeter's settings is never read as settings.
- TLS with Windows' own certificate validation (Windows picks the version - 1.2 or 1.3 on a current Windows).
- Builds clean against Microsoft's .NET security and quality analyzers with every rule on - run `tools/analyze.sh` to check it yourself.
- `AdeeboMeter.exe --selftest` runs over 190 checks, including "never listens", leak tests and parser tests. `--deeptest` feeds every tool hostile input, repeats them to catch leaks and stresses the UI.

## Code signing policy

Releases from 1.1.5 on are code-signed, usually within a day of being published (the signature is added after GitHub's build), by **Open Source Developer MdAhasanul Adeeb Khan** with a Certum open-source code signing certificate (the key is kept in Certum's cloud and unlocked from the author's phone for each signing).

- Every release file is built by this repository's GitHub Actions workflow from the public source - nothing built on a personal PC is ever published. Every action in the workflow is pinned to an exact commit.
- The author then signs that exe (and nothing else) and timestamps it, so the signature stays valid after the certificate ends.
- Each release carries SHA-256 fingerprints of the signed files, and the fingerprint of the exe exactly as GitHub built it, which GitHub's build provenance covers (`gh attestation verify` on the unsigned exe; signing adds only the signature).
- Each release is approved by hand.

**Team roles:** committer, reviewer and approver — [adeeb111](https://github.com/adeeb111). Multi-factor authentication is on for GitHub.

## Privacy policy

AdeeboMeter will not transfer any information to other networked systems unless you ask it to.

- It never listens for connections, has no telemetry, no account and no updater.
- Checks and tools you start contact only the address you typed, or the one the tool names on screen. *About* lists live every packet your current settings send, and each can be switched off.
- *Online lookups* are off by default. Switched on, they send public IP addresses (never your private addresses) to [RIPEstat](https://www.ripe.net/about-us/legal/ripe-ncc-privacy-statement/) and [PeeringDB](https://www.peeringdb.com/aup) over HTTPS - and let the Security checkup ask Cloudflare's encrypted DNS one question and Microsoft for one TLS handshake - and turn themselves off after the time you choose.
- The speed test, the Gamer Zone and the Report for my ISP contact servers only when you start them (a game only after you click it); *About* names each one.
- Everything AdeeboMeter remembers stays on your PC; removing the app (Settings > Apps) removes it - except your encryption key list and key backups (Documents\AdeeboMeter), so files sent to you still open after a reinstall.

## How it works

Read **[The Theory of Everything](docs/THEORY-OF-EVERYTHING.md)** — every part of the code explained in plain words.

## Feedback and help

[Report a problem](https://github.com/adeeb111/AdeeboMeter/issues/new/choose) · [Ideas & questions](https://github.com/adeeb111/AdeeboMeter/discussions) · [Contributing](CONTRIBUTING.md) · [Security](SECURITY.md) · [Changelog](CHANGELOG.md)

---

## Donate

AdeeboMeter is free. If it saved you time, you can **[donate](https://paypal.me/adeeb1111)** to cover the cost to keep this app free and running: [$5](https://paypal.me/adeeb1111/5CAD) · [$10](https://paypal.me/adeeb1111/10CAD) · [$20](https://paypal.me/adeeb1111/20CAD) · [$50](https://paypal.me/adeeb1111/50CAD) · [other amount](https://paypal.me/adeeb1111) (PayPal, Canadian dollars).

## License, name and logo

Created by Adeeb Khan · Copyright © 2026 Adeeb Khan.

- **From 1.1.7: [GNU GPL v3](LICENSE).** Free to use, change and share. If you share a changed copy, you share its
  whole source under the GPL too, with the copyright notice — nobody can turn AdeeboMeter into a closed product.
- **1.1.6 and earlier** stay under the [MIT License](LICENSE-MIT-up-to-1.1.6) they were released with.
- **AdeeboMeter™ and its logo are Adeeb Khan's.** The license covers the code, not the name: a changed or rebuilt copy
  needs its own name and logo, and mustn't look like it comes from AdeeboMeter. Rules: [NAME-AND-LOGO.md](NAME-AND-LOGO.md).
- **Not in this repository, on purpose:** the Hall of Fame signing key. A build made from this code works fully, but
  its award cards say "unofficial build".
