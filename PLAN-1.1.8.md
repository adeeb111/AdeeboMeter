# AdeeboMeter 1.1.8 - plan

Started 29 Nov 2026, after 1.1.7 shipped (GitHub signed 29 Nov, Microsoft Store published 30 Nov). Branch: **dev-1.1.8**.
Released together as one 1.1.8. Design first: each new screen is shown to Adeeb before it's built.

```
done: hardening ─► S. "Is this PC secure?" (mockup → OK → build) ─► open items ─► one 1.1.8
```

## Done so far
| What | Commit |
|---|---|
| Regex timeout for the whole app (5 s, ReDoS guard) + self-test | 322f1cb5 |
| CodeQL scanning (C#, JavaScript, workflows) - findings under Security > Code scanning | 322f1cb5 |
| Signed win64 zip written with `/` paths (PowerShell 5.1 wrote `\`) | 322f1cb5 |
| Night mode: scrollbars turn dark with the theme (a call swallowed by a `//` comment) | 06049e59 |
| Every comment after code is `/* */` - C# (2,387) and website JS (452); CI fails on `//` after code | 1d69dd80, 8a56a0f4 |

## S. "Is this PC secure?" - agreed 30 Nov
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

## Open items (from 28-30 Nov, not decided yet)
- **Verdict test bench:** containerlab + netem breaks a link on purpose (loss at the ISP hop, DNS failure, MTU black
  hole, jitter, Wi-Fi drop...) and checks AdeeboMeter names the right culprit. Proposed 30 Nov.
- **"The verdict was wrong" button:** opens a pre-filled GitHub issue with the report; no tracking.
- **Home idle CPU:** 0.83 / 1.46 / 0.96 % in the three 1.1.7 release runs - right on the 1 % line.
- **Security:** read the first CodeQL findings; Adeeb turns on secret scanning, push protection, Dependabot.
- From 28 Nov, waiting for Adeeb: Simple mode (hides pages), buddy line on results, merging What's wrong? /
  Investigate / Network Doctor, widget red-dot "Why?" button.
