<p align="center"><img src="docs/favicon.svg" width="88" alt="AdeeboMeter"></p>
<h1 align="center">AdeeboMeter</h1>

<p align="center">
<a href="https://github.com/adeeb111/AdeeboMeter/releases/latest"><img alt="Latest release" src="https://img.shields.io/github/v/release/adeeb111/AdeeboMeter?label=download&color=1F6FEB"></a>
<a href="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml"><img alt="Build" src="https://github.com/adeeb111/AdeeboMeter/actions/workflows/build.yml/badge.svg"></a>
<img alt="Windows 10 and 11" src="https://img.shields.io/badge/Windows-10%20%7C%2011-0078D4">
<img alt="No admin" src="https://img.shields.io/badge/admin%20rights-none-2DA44E">
<a href="LICENSE"><img alt="GPL-3.0 license" src="https://img.shields.io/badge/license-GPL--3.0-8250DF"></a>
</p>

<p align="center"><b>Is it my PC, my Wi-Fi or my internet provider?</b><br>A free network and PC monitor for Windows 10 and 11. No admin rights, no cloud, no tracking.</p>

<p align="center"><a href="https://apps.microsoft.com/detail/9PFGXJPL9CLJ?mode=direct"><img src="https://get.microsoft.com/images/en-us%20dark.svg" width="200" alt="Get it from Microsoft Store"></a></p>
<p align="center"><a href="https://adeebometer.com/">Website</a> · <a href="https://github.com/adeeb111/AdeeboMeter/releases/latest">Download</a> · <a href="HOW-TO-USE.md">How to use it</a> · <a href="CHANGELOG.md">What's new</a></p>

<p align="center"><img src="docs/img/screenshot.png" alt="AdeeboMeter: the engineer view and the corner widget on a Windows desktop" width="860"></p>

A faded card in the corner of your screen says in one sentence what's wrong and whose fault it is. Click it when you want the evidence.

| Where | What it answers |
|---|---|
| Home | Is everything fine right now? If not, *What's wrong?* checks layer by layer and stops at the first break. |
| My Internet | Which app used your data (today, 7 or 30 days), who this PC talks to on a world map, and where a slow site or game is losing time. |
| My PC | What's slowing the PC down, what fills its drives, what each app takes up, who used the camera or microphone, and whether anything risky is open. |
| Toolbox | 253 tools: ping, MTR, DNS, TLS, Wi-Fi, SNMP, iperf3 and more, each with an example first. |
| Terminal | The whole app from the keyboard, Linux style, with scripts. |
| Lab | Draw your network, break one thing and watch where it fails. Walk your home with a laptop to find the weak Wi-Fi rooms. |
| History | Any minute of the last few days replayed, and everything that happened this week. |

My PC, My Internet and Security are checked quietly once a day, so they're ready when you open them. The app speaks English, French, Spanish, Arabic, Bengali and Chinese.

## Install

1. Get it from the [Microsoft Store](https://apps.microsoft.com/detail/9PFGXJPL9CLJ) (updates itself), or download the zip from [Releases](../../releases).
2. Open AdeeboMeter.exe and choose Install. It installs for you only, with no admin rights.
3. Look at the bottom-right corner of your screen.

Download it only from the Microsoft Store or this repository: fake copies of network tools are a common trick in malicious ads. Every release is built by GitHub Actions from this source and lists its SHA-256; check a file with `gh attestation verify AdeeboMeter.exe -R adeeb111/AdeeboMeter`.

To build it yourself, double-click `build_exe.cmd`. It uses the C# compiler that comes with Windows, so there's nothing to install. It then runs the app's own self-test.

## Privacy policy

AdeeboMeter sends none of your information anywhere unless you ask it to.

- It never listens for connections and has no telemetry, account or updater.
- In the background it only pings your router and one internet address and asks DNS now and then. *About > What leaves your PC* lists every packet, and each can be switched off.
- A check you start contacts only the address you typed or the server the tool names on screen.
- Online lookups are off by default. When on, they send public IP addresses (never private ones) to [RIPEstat](https://www.ripe.net/about-us/legal/ripe-ncc-privacy-statement/) and [PeeringDB](https://www.peeringdb.com/aup), and let the security checkup ask Cloudflare's encrypted DNS one question and Microsoft for one TLS handshake. They turn themselves off after the time you picked.
- Data by app is Windows' own count, read when you open the page. AdeeboMeter doesn't keep or send it.
- History deletes itself after 3 days by default.
- Everything it remembers stays on your PC and is removed with the app, except your encryption key list and backups in Documents\AdeeboMeter, so files sent to you still open after a reinstall.

## Code signing policy

Releases from 1.1.5 on are signed by *Open Source Developer MdAhasanul Adeeb Khan* with a Certum open-source code signing certificate. The key stays in Certum's cloud and is unlocked from the author's phone for each signing.

- Every release file is built by this repository's GitHub Actions workflow from the public source, with every action pinned to an exact commit. Nothing built on a personal PC is published.
- The author signs that exe and nothing else, with a timestamp, and approves each release by hand.
- Each release lists the SHA-256 of the signed files and of the exe as GitHub built it, which GitHub's build provenance covers.

Committer, reviewer and approver: [adeeb111](https://github.com/adeeb111), with multi-factor authentication on.

## Help and more

[Report a problem](https://github.com/adeeb111/AdeeboMeter/issues/new/choose) · [Ideas and questions](https://github.com/adeeb111/AdeeboMeter/discussions) · [How it works](docs/THEORY-OF-EVERYTHING.md) · [Security](SECURITY.md) · [Contributing](CONTRIBUTING.md)

AdeeboMeter is free. If it saved you time, you can [donate](https://paypal.me/adeeb1111) (PayPal, Canadian dollars).

## License, name and logo

Created by Adeeb Khan. Copyright © 2026 Adeeb Khan.

- From 1.1.7 the code is under the [GNU GPL v3](LICENSE): free to use, change and share, and a shared changed copy keeps its source open under the GPL.
- 1.1.6 and earlier stay under the [MIT License](LICENSE-MIT-up-to-1.1.6).
- The name AdeeboMeter™ and its logo are Adeeb Khan's and aren't covered by the license. A changed copy needs its own name and logo ([NAME-AND-LOGO.md](NAME-AND-LOGO.md)).
- The Hall of Fame signing key isn't in this repository. A build from this code works fully, but its award cards say "unofficial build".
