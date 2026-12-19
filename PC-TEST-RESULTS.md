# PC test - dev-1.1.9 - 19 Dec 2026 (home PC)

Branch dev-1.1.9 at `a3364b94` plus the fixes in this commit. Home PC, Windows 11 Pro, 125% display, Wi-Fi.
Not run: the work PC (none here). Screenshots in `pc-test-shots/`. The repo is public, so `en-link.png` (router MAC),
`en-apps.png` / `ar-apps.png` (installed programs) and `en-shell.png` (user and PC name) stay on the PC, not pushed.

```
pull a3364b94 ─► static checks ─► build + self-test ─► pages at 125% ─► 5 read-only reviews of all 263 changed
                 (CI, 5 langs)                          (screenshots)     source files since v1.1.8 + site + translations
                                                                                 │
              commit ◄── self-test ALL PASSED ◄── 5 fixers, one area each ◄──────┘ (Ask / Ctrl+K left out - Adeeb)
```

## Self-test

| Run | Result |
|---|---|
| 1 (installed 1.1.8 still running) | 1 FAIL: memory after everything 122 MB (limit 120) |
| 2 | memory 76 MB; 1 FAIL in my own new check (fixed) |
| 3 | memory 122 MB again; my Basic-auth check too broad (fixed) |
| 4 (first fixes) | ALL PASSED - memory 120 MB, right at the line |
| 5 (everything below) | 3 FAIL: page draw 50-71 ms with other programs at 46% CPU; a new Arabic line lost its "1"; the assistants test used a name that can't resolve (now refused before asking) - test and line fixed |
| 6 (rebased on c1d1dc90 "Pages ready before you open them" + 4448e08e) | **ALL PASSED** - .NET objects 8 MB, private 120 MB, other programs 9% CPU |

The old memory check was a coin toss on Windows (122 / 76 / 122 / 120 MB, same code; the GitHub runner swung 76 / 121).
Fixed - see "Memory check" below. Real use: **widget alone 0.06% CPU, 39 MB private** over 2 minutes; pages opened by
`--view` 46-70 MB.

## The handover boxes

| Box | Result | Note |
|---|---|---|
| Text choice - Home, Toolbox, Settings | PASS | Nothing cut or overlapping in Barlow, Segoe UI or Easy to read (`text-*.png`). Digits are one width in all three fonts (measured with GDI+), so live numbers can't jitter. Easy to read's bold text was letter-spaced (grid-fitting) - fixed, not yet looked at on screen. |
| Text choice - widget, tray menu | can't tell | The widget is faded and doesn't show in a screen copy; the tray menu needs a click. Widget width changes with the font (118 / 143 / 142 px). Needs your eye. |
| Text choice - Bangla/Arabic/Chinese hide the chips | can't tell | Not opened in Settings. |
| Privacy page, all six languages | FAIL -> fixed | 20 of 238 text pieces had no translation in any language (already so in 1.1.8); "Delete both folders to remove everything" was false (keys stay in Windows' key store, the remove helper stays in TEMP); open.er-api.com wasn't listed; timings were old. All fixed; checker: 0 missing in every language. On dev-1.1.9 only - not on main. |
| Disk test leftover cleanup | PASS (method changed) | Killing the test can't leave a file - it's opened DeleteOnClose, Windows deletes it. A planted `AdeeboMeter-disktest-*.tmp` dated 2 days back was gone within 15 s of start; a fresh one was kept. |
| Lab edge-profile stays small | FAIL -> fixed | Was 248 MB after the tidy ran (ProvenanceData 169 MB, Entity Extraction, Wallet, Subresource Filter, Shopping weren't on its list). Adeeb: "edge should release them, if not force remove". Now a keep list (Local Storage, IndexedDB, Session Storage, small files); a windowless lab Edge over a minute old is ended first. Tested: 248 MB -> 2.2 MB, Local Storage byte-identical, Lab page fine, Edge starts on it (16 MB after a run); 9 headless lab Edge processes ended, your own Edge untouched (`lab-after-tidy.png`). |
| "at least" / "+N more" on My PC events | can't tell | This PC doesn't have more events than are read. The review agrees it's done (EvLog.Capped is accurate). |
| Charts by time, sleep 10 min | can't tell | Sleeping the PC ends this session. |
| Link page WI-FI DROPS / DHCP 12 rows | can't tell | Only 3 drops today. |
| Speed server picker, dozens of servers | can't tell | Needs clicking. |
| Phone page drop 3 files | can't tell | No phone paired here. |
| SNMP interfaces twice | can't tell | No switch here. |
| Terminal dashes at 125% | PASS idle, typing not tested | No "--------" at 125% (`en-shell.png`). Windows wouldn't give the window focus, so I couldn't type. |
| H9-7 Arabic My storage / My apps | FAIL -> fixed | `ar-storage.png`, `ar-apps.png` (before): list not mirrored, "67 21 · تطبيق GB", status bar "s 10", bars fill from the left. Both pages are now mirrored with numbers kept with their units - not yet looked at on screen. |
| OneDrive card / Google Drive letter | half | Google Drive shows as G: "in the cloud, not checked" (`en-storage.png`). The first scan of C: was still running, so the OneDrive card couldn't be judged. |
| Work PC: Start with Windows stays with the newest copy | can't tell - blocked | The version is still 1.1.8 in `Program.cs`, so the dev build and the installed 1.1.8 look the same. Needs a build that says 1.1.9. Settings now shows which copy owns Start with Windows. |

## Fixed in this commit

Adeeb: "fix everything else" (Ask / Ctrl+K left for later - still in development), "fix the memory check too".
Each fix has a self-test check (SelfTest.Fix19 / Shell / LabWidget and the new SelfTest.Pc19a-e).

**Wrong answers**
- Where it breaks: a sign-in page is looked for whenever names work again (as 1.1.8 did - hunt 19 H4-6 had made portals that accept any 443 connection read "No break"); with the big sites answering, only a redirect or a form counts; a page that merely mentions "http" isn't one.
- Certificates: a root's own SHA-1 seal is fine (DigiCert Global Root CA was amber "replace it").
- Results: `Authorization: Basic <user:password>` is hidden. Terminal `redact`: Cisco type-5/7 secrets (only the digit was masked), TACACS/RADIUS keys, OSPF md5 keys.
- Weather: "Rain unknown" no longer says "no chance of rain" (all five languages).
- Home: "All quiet. Nothing to fix" isn't said over a red/amber PC line; no "full in 230 months" (5-year cap, like My storage).
- Your Wi-Fi: jitter and loss need 10 router pings before a verdict ("still measuring") - it said "calls will feel choppy" from 3.
- Why didn't it join: a step not checked yet doesn't grey a measured internet.
- Is this PC secure: a list you turned off is a choice, not "couldn't be checked".
- Unknown minutes aren't "rough"; a ping run stopped before the first ping is grey, not red "0 of 0"; "800 ms", not "0 s".
- Wi-Fi sign-in: out-of-range / cancelled 8002 events aren't failed sign-ins; a cut read says "at least".
- Disk speed vs its ceiling: both decimal MB/s (was ~5% low). Plan calculator: "2 hd streams" is 2 HD streams.
- My storage: "what grew" counts only folders really absent before (no "VMs +20 GB" for an unchanged folder); your own profile folder (john.smith.CORP) counts as yours; a resumed walk keeps the newest change (no in-use app called a leftover) and the old-temp count; the header says which day its numbers are from.
- My apps: "couldn't read the crash log" / "at least N" instead of "no crashes"; crashes matched by path (another app's Update.exe no longer counts); Windows' estimate says "about"; same-name installs don't share facts (H2-32).
- What's happened: restarts name the real program (was "Program"); a shutdown on French/German/... Windows isn't logged as "Restart".
- Settings: Start with Windows shows on only if the Run key is this copy, and says which copy owns it.
- Privacy page and About > What leaves your PC: see the box above. Markets: no currency fetch while Day's numbers is off.

**Lost data, safety**
- Phones paired under 1.1.8 are kept at upgrade (30 days start from the upgrade, once).
- Settings held at start (antivirus at sign-in): changes are merged and saved once the file reads - were lost all session.
- Assistants with Home network off: `localhost`, single names that resolve home, `127.1` / `2130706433` / `0x7f000001`, home ranges, and names that can't be resolved are refused.
- Lab Edge profile (above).

**Crashes, CPU, leaks**
- What's happened page: no "collection was modified" in paint. My storage breadcrumb click race. A tool-memory file that stays unreadable is set aside instead of blocking every save. Restart Explorer never starts a second Explorer.
- Weekly drive check: a walk stopped by the memory limit waits a day/week instead of restarting every idle minute; a stop keeps its progress; kept walks expire 90 days after last opened (H2-29).
- Widget stops redrawing after 3 empty draws until something changes. On battery the router poll keeps its 1-second pace for 2 minutes after a wake. Font families and a brush are no longer made per paint.

**Arabic (H9-7)**: My apps and My storage mirrored (rows, bars, chevrons, chips, treemap, donut, ages, leftovers...),
numbers kept with their units, the status bar's "10 s". The fill-up chart's time axis still runs left to right - say if it should flip.

**Easy to read**: drawn without grid-fitting in the windows and the tray menu - no letter gaps.

**Text**: github.com examples are now cloudflare.com; ar "Plan download", bn "Start with", es "evening session", ar "nothing more inside".

**Memory check**: it now gates on what this app's code can leak - its .NET objects (limit 40 MB) - after the native heaps
hand back their free space; private bytes are printed and fail only past 160 MB (a gross jump). Handles have their own check.

**Not done, on purpose**: Ask / Ctrl+K (later). The version still says 1.1.8 (a release step). `docs/` changes stay on
dev-1.1.9 until you say publish. Small leftovers noted by the fixers: `tool-results.json.bad-*` files aren't tidied;
HwTests still labels GiB as "GB" in two messages.

Checked and sound: the phone link's crypto, the disk test and cleanup (only their own files), fonts kept alive,
every new setting in Cfg.Known, no C# 6 syntax or `//` after code, translations (0 placeholder or tab errors).
