<p align="center"><img src="docs/favicon.svg" width="88" alt="AdeeboMeter"></p>
<h1 align="center">AdeeboMeter</h1>

<p align="center">
<a href="https://github.com/adeeb111/AdeeboMeter/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/adeeb111/AdeeboMeter?label=download&color=1F6FEB"></a>
<a href="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml"><img alt="Build" src="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml/badge.svg"></a>
<img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
<img alt="No admin" src="https://img.shields.io/badge/admin%20rights-none-2DA44E">
<a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-8250DF"></a>
</p>

<p align="center"><b>Your PC. Your network. Human-readable. Agent-ready.</b></p>
<p align="center">Is it my PC, my Wi-Fi or my internet provider?<br>A free network and PC monitor for Windows 10 and 11. No admin rights, no cloud, no tracking.</p>

<p align="center"><a href="https://apps.microsoft.com/detail/9PFGXJPL9CLJ?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get it from Microsoft Store"></a></p>
<p align="center"><a href="https://adeebometer.com/">Website</a> · <a href="https://github.com/adeeb111/AdeeboMeter/releases/latest">Download</a> · <a href="HOW-TO-USE.md">How to use it</a> · <a href="CHANGELOG.md">What's new</a></p>

<p align="center"><img src="docs/img/screenshot.png" alt="AdeeboMeter: the engineer view and the corner widget on a Windows desktop" width="860"></p>

AdeeboMeter sits as a faded card in the corner of your screen. When something breaks, it tells you in one sentence what's wrong and whose fault it is. Open the full window from the tray icon to see the evidence.

| Page | What you get |
|---|---|
| Home | Whether everything is fine right now. If it isn't, *What's wrong?* checks one layer at a time and stops at the first one that's broken. |
| My Internet | How much data each app used today or over the last 7 or 30 days, a world map of who your PC is talking to, and where a slow site or game loses its time. |
| My PC | What's slowing the PC down and what's filling its drives, plus the graphics card and the rest of the hardware. |
| My Apps | Every installed app: its size, who signed it, how much it's used, its crashes, and what starts with Windows. |
| My Security | Risky settings, what your PC is connected to, and which apps used your camera or microphone. |
| AI & Agents | Each AI app or agent on the PC and what it uses. |
| Toolbox | 254 tools, including ping, MTR, DNS, TLS, Wi-Fi, SNMP and iperf3. Each one opens with an example. |
| Terminal | The same app from the keyboard, with Linux-style commands and scripts. |
| Lab | Draw your network, break something in it and see what stops working. You can also walk around your home with a laptop to find the rooms with weak Wi-Fi. |
| History | A replay of any minute from the last few days, and a list of what happened this week. |

Once a day, while you aren't using the PC, the app checks My PC, My Internet and My Security so the results are there when you open them. You can change the time or turn this off in Settings.

AI assistants on the PC can ask it too, once you turn that on in *Settings > General > AI assistants*. How that works: [adeebometer.com/agents.html](https://adeebometer.com/agents.html).

It's available in English, French, Spanish, Arabic, Bengali and Chinese.

## Install

1. Get it from the [Microsoft Store](https://apps.microsoft.com/detail/9PFGXJPL9CLJ), which keeps it updated, or download the zip from [Releases](../../releases).
2. If you took the zip, extract all of it, then open AdeeboMeter.exe and choose Install. It installs only for you and doesn't need admin rights.
3. Look at the bottom-right corner of your screen.

Please don't download it from anywhere else. Malicious ads often push fake copies of network tools. GitHub Actions builds every release from this source, and each release lists its SHA-256. To check a file, run `Get-FileHash AdeeboMeter.exe` in PowerShell and compare it with the release page. The signer in Properties > Digital Signatures is Open Source Developer MdAhasanul Adeeb Khan.

To build it yourself, double-click `build_exe.cmd`. It uses the C# compiler that comes with Windows, so you don't have to install anything. When the build finishes, it runs the app's self-test.

## Privacy policy

AdeeboMeter sends none of your information anywhere unless you ask it to.

- It never listens for connections and has no telemetry, account or updater.
- In the background it only pings your router and one internet address, and makes a DNS lookup now and then. *About > What leaves your PC* lists every packet, and you can switch each one off.
- When you start a check, it contacts only the address you typed or the server the tool names on screen.
- Online lookups are off by default. When on, they send public IP addresses (never private ones) to [RIPEstat](https://www.ripe.net/about-us/legal/ripe-ncc-privacy-statement/) and [PeeringDB](https://www.peeringdb.com/aup), and let the security checkup ask Cloudflare's encrypted DNS one question and Microsoft for one TLS handshake. They turn themselves off after the time you picked.
- Windows itself counts the data each app uses. AdeeboMeter reads that count when you open the page and doesn't save or send it.
- History deletes itself after 30 days by default. The list of what happened stays a year. You can change both in Settings.
- Everything it remembers stays on your PC and is removed with the app, except your encryption key list and backups in Documents\AdeeboMeter, so files sent to you still open after a reinstall.

## Code signing policy

Releases from 1.1.5 on are signed by *Open Source Developer MdAhasanul Adeeb Khan* with a Certum open-source code signing certificate. The key stays in Certum's cloud and is unlocked from the author's phone for each signing.

- Every release file is built by this repository's GitHub Actions workflow from the public source, with every action pinned to an exact commit. Nothing built on a personal PC is published.
- The author signs only that exe, with a timestamp, and approves each release by hand.
- Each release lists the SHA-256 of the signed files and of the exe as GitHub built it, which GitHub's build provenance covers.

Committer, reviewer and approver: [adeeb111](https://github.com/adeeb111), with multi-factor authentication on.

## Help and more

[Report a problem](https://github.com/adeeb111/AdeeboMeter/issues/new/choose) · [Ideas and questions](https://github.com/adeeb111/AdeeboMeter/discussions) · [How it works](docs/THEORY-OF-EVERYTHING.md) · [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md)

AdeeboMeter is free. If it saved you some time, you can [donate](https://paypal.me/adeeb1111) (PayPal, Canadian dollars).

## License, name and logo

Created by Adeeb Khan. Copyright © 2026 Adeeb Khan.

- From 1.1.7 the code is under the [GNU GPL v3](LICENSE): you can use, change and share it, and if you share a changed copy, its source has to stay open under the GPL.
- 1.1.6 and earlier stay under the [MIT License](LICENSE-MIT-up-to-1.1.6).
- The name AdeeboMeter™ and its logo are Adeeb Khan's and aren't covered by the license. A changed copy needs its own name and logo ([NAME-AND-LOGO.md](NAME-AND-LOGO.md)).
- The Hall of Fame signing key isn't in this repository. A build from this code works fully, but its award cards say "unofficial build".
