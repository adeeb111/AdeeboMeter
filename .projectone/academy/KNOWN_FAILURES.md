# AdeeboMeter - KNOWN FAILURES (Academy K0 draft)

Purpose: real bugs and failure classes that already happened in AdeeboMeter - what it looked like, why it happened,
the accepted fix, what proves it, how to avoid repeating it, and whether the same pattern still exists elsewhere.
Written so a smaller local model can recognise the class before it ships again.

**All records were reviewed and verified by Adeeb on 2026-12-05.** New records start as `proposed` and stay so until he reviews them. Sources were mined on 2026-12-05 from
branch dev-1.1.8 at `ea74d78b` (code comments, git log, PLAN-*.md, CHANGELOG.md, docs/THEORY-OF-EVERYTHING.md).
Where no evidence was found it says "none found"; anything I worked out myself is marked "(inferred)". Only fixed
issues are described (open security findings are kept out of the public repo on purpose - see D-AM-020).

Format: one `##` section per record. A fenced front-matter block (`id, product, versions, status, source, created,
reviewed, evidence, supersedes`), then: Symptom / Root cause / Fix / Evidence / How to avoid / Still open elsewhere?
Line numbers refer to the files as they were at `ea74d78b`.

**Founder decision (2026-12-05):** HANDOVER-CLAUDE.md is out of date (1.1.7 era); records that cite it
are weaker evidence. Memory budget is 99 MB; there is an update check (see DECISIONS.md).

---

## F-AM-001 - Number formatting chose its decimals before rounding: 9.96 MB/s showed "10.0"
```
id: F-AM-001
product: AdeeboMeter
versions: "<= 1.1.8 dev before ea74d78b (widget fixed); other formatters still open"
status: verified
source: src/Ui/SpeedWidget.cs:31-33 (Draw.Rate); commit ea74d78b; reported as hunters12 L3
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: ea74d78b - 19/19 hidden acceptance checks; --selftest ALL PASSED, built and run as ProjectONE's build account
supersedes: -
```
- **Symptom:** the corner widget showed "10.0 MB/s" for 9.95-9.999 (kb/s, Mb/s, MB/s, Gb/s alike) instead of "10".
- **Root cause:** `v.ToString(v < 10 ? "0.0" : "0")` tests the unrounded value; "0.0" then rounds 9.96 up to "10.0".
  The unit choice on the line above already decided after rounding (`Math.Round(v) >= 1000`), the decimals did not.
- **Fix:** `v.ToString(Math.Round(v, 1, MidpointRounding.AwayFromZero) < 10 ? "0.0" : "0", ...)`.
- **How to avoid:** whenever a format (decimals, unit, suffix) depends on the size of a number, decide on the value
  *as it will be displayed* (rounded the same way the format rounds), not on the raw value. Test the boundary: 9.94,
  9.95, 9.96, 9.999, 10.0, and the unit edges 999.6 / 0.9996.
- **Still open elsewhere?** Yes - same `v < 10 ? "0.0" : "0"` (or equivalent) on the raw value:
  - `src/Checks/IspReport.Visual.cs:25` `N1`
  - `src/Checks/IspReport.cs:23` `F`
  - `src/Checks/Protocols.cs:26` `Ms`
  - `src/Checks/Sectors.cs:19` `Ms`
  - `src/Gamer/Gamer.cs:892` `Fx`
  - `src/Ui/FullView.Gamer.cs:60` `Ms`
  - `src/Ui/FullView.ShellSys.cs:113` `Human` (`bytes < 10`)
  - `src/Checks/TcpInfo.cs:41` `Ms` (`us < 10000` on microseconds)
  - `src/Capture/Journey.cs:215` `Ms` (`s < 0.01` on seconds)
  - same class at other precisions: `src/Checks/SnmpTools.cs:276` (`< 10 ? "0.00" : "0.0"`),
    `src/Ui/WidgetPlus.cs:386` (`< 10 ? "0.0000" : "0.00"`)
  - `src/Ui/FullView.ShellMore.cs:373` (numfmt: `Math.Ceiling(d*10)/10` then "0.0" - 9.96 gives "10.0") (inferred)
  - Not affected (inferred): `src/Ui/FullView.ShellMore.cs:681` - `t` is already an integer or `Math.Round(ms, 1)`.

## F-AM-002 - Code swallowed by a `//` comment at the end of a line
```
id: F-AM-002
product: AdeeboMeter
versions: "<= 1.1.8 dev before 1d69dd80 / 8a56a0f4"
status: verified
source: commits 06049e59, 1d69dd80, 8a56a0f4; tools/ci_checks.py:3, 41-43; src/Ui/FullView.Symptoms.cs:58; CLAUDE.md:21-24
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: five occurrences recorded (night-mode scrollbars, football keys, Bluetooth send links, a lost comma, a hover that never cleared); CI rule 1b/1c now fails the build
supersedes: -
```
- **Symptom:** a feature silently does nothing - e.g. night mode left the scrollbars light; a hover never cleared.
- **Root cause:** a statement was added to the end of a line whose existing comment was `//`, so the new code became
  part of the comment. It compiles, so nothing warns.
- **Fix:** every after-code comment converted to `/* */` (2,387 C# lines, 452 JS lines); `tools/ci_checks.py` fails on
  any `//` after code (JS checked with acorn).
- **How to avoid:** follow D-AM-001; run `python3 tools/ci_checks.py` before committing; when appending to a line,
  read the whole line first.
- **Still open elsewhere?** none found in `src/` / `docs/` (CI enforces). PowerShell/Python have the same trap with `#`
  (inferred; not checked by CI).

## F-AM-003 - Junk or half-written settings file taken as good settings; the junk then became the backup
```
id: F-AM-003
product: AdeeboMeter
versions: "<= 1.1.7; fixed in 1.1.8 dev"
status: verified
source: src/SafeFile.cs:29-31, 61-68, 84-87; commits 6bd65541, db3701a3; CHANGELOG.md:10
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test "settings and points: damaged file, backup, restart, single-start lock" (src/SelfTest.cs:2683); found in the 2 Dec Windows test
supersedes: -
```
- **Symptom:** every setting quietly back to default; recovery from `.bak` happened at every start, or the next start
  began fresh with only `.bak` + `.damaged` left.
- **Root cause:** 1,500 random bytes with an `=` somewhere parsed as settings; the next save made the junk the `.bak`.
  A power cut right after a save could leave all zeros. A good `.bak` was used but not written back.
- **Fix:** see D-AM-015 - judge by known lines (>= 1, and >= 1/3), control chars / non-UTF-8 / BOM / U+FFFD = damage,
  `.damaged` never becomes `.bak`, good `.bak` written back, flush before rename. `points.txt` uses the same path.
- **How to avoid:** a reader that "accepts anything with `key=value`" is not validation. Never let an unvalidated file
  replace the last good copy.
- **Still open elsewhere?** none found for settings/points. Other JSON state files (e.g. `tool-results.json`, checkups)
  have their own handling (Checkups.cs:35 skips one odd entry) - not audited here.

## F-AM-004 - A crashed copy left the single-start lock: "already running" / "isn't answering" when nothing ran
```
id: F-AM-004
product: AdeeboMeter
versions: "<= 1.1.7; fixed in 1.1.8 dev"
status: verified
source: commits 6bd65541, cfe28f13; docs/THEORY-OF-EVERYTHING.md:691-692
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: same self-test as F-AM-003 ("single-start lock")
supersedes: -
```
- **Symptom:** after a killed copy, starting the app asked "isn't answering - close the stuck one?" with no copy
  running; also a false "isn't answering" while the first copy was still starting (cfe28f13).
- **Root cause:** an abandoned lock was not recognised as abandoned.
- **Fix:** an abandoned lock is taken over at once; with no AdeeboMeter running the start waits for the lock.
- **How to avoid:** any single-instance lock must handle "owner died" and "owner still starting" as separate cases.
- **Still open elsewhere?** see F-AM-005 for the other face of single-instance.

## F-AM-005 - The measurement script measured the installed copy, not the new build
```
id: F-AM-005
product: AdeeboMeter
versions: "tools/measure.ps1 before 8f852b4d (5 Dec 2026)"
status: verified
source: commit 8f852b4d
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 8f852b4d message - "The first run measured the installed 1.1.7"
supersedes: -
```
- **Symptom:** resource numbers for "the build" were really the installed 1.1.7's.
- **Root cause:** only one AdeeboMeter runs at a time, so starting the fresh build just woke the running installed copy.
- **Fix:** `-Exe`, else the repo's `AdeeboMeter.exe`; a copy running from elsewhere is closed (restarted at the end);
  any other copy answering is reported, not measured; the report shows the build time.
- **How to avoid:** with a single-instance app, always confirm *which* exe (path + build time) you are testing or
  measuring. Note: this also matters for ProjectONE runs, and the build itself kills the founder's running app
  (CLAUDE.md:14).
- **Still open elsewhere?** none found.

## F-AM-006 - Timing checks failed for reasons outside the app (busy PC, test's own leftovers)
```
id: F-AM-006
product: AdeeboMeter
versions: "1.1.6 - 1.1.8 dev"
status: verified
source: commits 4630763c, c963d564, 2078ea21, 7c85dd84
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 4630763c (pages 37-153 ms in the test vs <= 25 ms under --perf); c963d564 (3480 ms at 43-55 % CPU from another app, rerun 1865 ms passed); 2078ea21 ("never slow" failed twice on Learn at 59-61 ms, PC busy)
supersedes: -
```
- **Symptom:** "engineer view opens in under 2 s" / draw-speed checks fail intermittently.
- **Root cause:** other load on the PC, and garbage left by earlier test steps.
- **Fix:** GC + 1.5 s rest before each round; measure the PC's own busy level now; SKIP with numbers when busy (D-AM-004).
  2078ea21 also made the real cost smaller (Kit.Card's lift filled only where it shows).
- **How to avoid:** never "fix" a timing flake by raising the limit alone; separate environment noise from a real
  regression, and look for a real cost first.
- **Still open elsewhere?** none found.

## F-AM-007 - Deep-test per-tool limit shorter than the tool's own designed run time
```
id: F-AM-007
product: AdeeboMeter
versions: "1.1.7 release run; fixed in b9d5d7da"
status: verified
source: commit b9d5d7da; src/Ui/FullView.DeepTest.cs:111
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: b9d5d7da - Disk latency failed the 1.1.7 release run at the 25 s limit
supersedes: -
```
- **Symptom:** the release run's deep test failed on Disk latency.
- **Root cause:** the tool samples for 30 s by design; the generic limit was 25 s. Handles takes ~20-25 s.
- **Fix:** `space, gpo, battery, cloud, disklat, handles` get 45 s.
- **How to avoid:** a test timeout must be derived from the tool's documented duration plus margin, not a single
  global number. When adding a tool that samples, add it to the long list.
- **Still open elsewhere?** none found.

## F-AM-008 - Fake outages on VPN / network changes; the router blamed from one missed ping
```
id: F-AM-008
product: AdeeboMeter
versions: "<= 1.1.7; fixed in 1.1.8 dev"
status: verified
source: commit 0fdc1703; src/Monitor.cs:318; docs/THEORY-OF-EVERYTHING.md:694-698
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test "network rules 1.1.8" (src/SelfTest.LabWidget.cs:292)
supersedes: -
```
- **Symptom:** outages logged when a VPN came on/off or the network changed; headline/alert blamed the router after a
  single ping.
- **Root cause:** a ping on the old network after the change event counted as a miss; a full-tunnel VPN moved the route;
  the network id missed VPNs (an always-on Tailscale hid a work VPN); a Wi-Fi name Windows hid for a moment looked like
  a new network; the alert used one ping.
- **Fix:** handle the network change before the round's pings; a miss while a change is pending or after the route
  moved is never an outage; id includes every VPN that's up; router blamed only for a home address with 3+ misses in a
  row; proxy / VPN-DNS cases not red. Rules became pure functions (D-AM-014).
- **How to avoid:** any "outage" must be checked against "did the network itself just change?" first.
- **Still open elsewhere?** none found.

## F-AM-009 - A warning that never went away: "memory full" kept the PC red
```
id: F-AM-009
product: AdeeboMeter
versions: "1.1.7; fixed in 1.1.8 dev (4d85a7b8)"
status: verified
source: commit 4d85a7b8
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test for MemLevel thresholds, hysteresis and the 10-minute calm-down (4d85a7b8)
supersedes: -
```
- **Symptom:** "the 1.1.7 warning that never went away" - a PC whose memory was full but coping stayed red.
- **Root cause:** a level was raised on a static condition (full) instead of on harm, with no hysteresis.
- **Fix:** red only when it hurts (commit > 92 %, or memory > 95 % while the disk is busy); full but coping is amber;
  on at 90 %, off below 85 %; amber unchanged for 10 minutes becomes a quiet line and stops colouring the corner.
- **How to avoid:** every threshold alarm needs (a) a harm test, (b) separate on/off levels, (c) a calm-down for a
  steady state the user can't change.
- **Still open elsewhere?** not audited; other threshold rules (disk, temperature, Wi-Fi) may lack hysteresis (inferred).

## F-AM-010 - Window thread blocked by slow work (GC, process stop, certificate store, data reads)
```
id: F-AM-010
product: AdeeboMeter
versions: "1.1.5 - 1.1.8 dev"
status: verified
source: PLAN-1.1.8.md:245; src/Ui/FullView.cs:747-748 (bug-hunt H-3); src/Watch/LineHours.cs:12 (bug-hunt H-4); commits bc3a5d1f, 7c85dd84
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: bc3a5d1f; 7c85dd84 (Home idle CPU had sat at the 1 % line: 0.83 / 1.46 / 0.96 % in the release runs, PLAN-1.1.8.md:246)
supersedes: -
```
- **Symptom:** pauses/freezes in the window; idle CPU on Home near 1 %.
- **Root cause:** `MemoryTick` ran a full GC on the UI thread (and on every window close); stopping tshark/dumpcap waited
  seconds on the window's thread; the certificate store was opened during the first Home paint; paints read data that
  wasn't ready.
- **Fix:** GC off the window thread at most once a minute; stop capture in the background with a disabled button that
  says what's happening; warm certs/board log on a worker; paint only cached data (D-AM-012).
- **How to avoid:** before calling anything from a paint or click handler, ask "can this take more than a frame?".
- **Still open elsewhere?** none found.

## F-AM-011 - Serial timeouts multiplied: ten hung WMI checks waited 90 s each (15 minutes)
```
id: F-AM-011
product: AdeeboMeter
versions: "1.1.7 - 1.1.8 dev"
status: verified
source: src/Ui/FullView.Care.cs:103-105; commit 29fda133
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the code comment
supersedes: -
```
- **Symptom:** PC Care took ~15 minutes when WMI was stuck.
- **Root cause:** each check had its own 90 s limit and ran in turn; one stuck WMI meant all the WMI checks hung.
- **Fix:** once one tool has hung, the others get 30 s each; a hung check says "Couldn't check - didn't answer in N s".
- **How to avoid:** total time = sum of per-step limits. When steps share a dependency, one failure should shorten the
  rest's budget (or fail fast).
- **Still open elsewhere?** not audited for other multi-check runners (checkups, deep test) (inferred).

## F-AM-012 - Fonts disposed while controls still used them: "Parameter is not valid" on paint
```
id: F-AM-012
product: AdeeboMeter
versions: "1.1.6 (fixed 23 Nov 2026)"
status: verified
source: commit 58a7f4e4
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: seen in the 1.1.6 PC self-test log (58a7f4e4)
supersedes: -
```
- **Symptom:** buttons made at an earlier zoom threw `ArgumentException: Parameter is not valid` when painted.
- **Root cause:** a zoom change disposed the previous zoom's font set while controls still referenced it.
- **Fix:** an old zoom's font set is kept, never disposed.
- **How to avoid:** in GDI+, don't dispose a shared `Font`/`Brush` until no control can paint with it.
- **Still open elsewhere?** none found.

## F-AM-013 - Blurry text after a display-scale change; a rebuild loop on two screens; typed text lost on rebuild
```
id: F-AM-013
product: AdeeboMeter
versions: "<= 1.1.6; fixed 28 Nov 2026 (dev-1.1.7)"
status: verified
source: commits 2078ea21, c963d564 (AM-CG-117-001)
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 2078ea21 (log line, --perf 17 pages 338-343 ms vs 358-388 ms); c963d564 self-test "a rebuild keeps typed text"; a real scale change can't be scripted - on the testers' list
supersedes: -
```
- **Symptom:** "sometimes the text looks flaky and sometimes polished"; text typed but not run (an address, a search)
  vanished after a zoom; with two screens at different scales the window would have rebuilt every second.
- **Root cause:** system-DPI-aware app read the scale once at start, so Windows stretched the window like a picture after
  a change; the rebuild did not carry text boxes; the rebuild took the scale from the screen under the pointer, not the
  window's own.
- **Fix:** per-monitor v2 (Windows 10 1703+), checked once a second and never while a mouse button is held; every text
  box carried to the new window by field name (never password boxes); rebuild keeps the window's own screen.
- **How to avoid:** anything that rebuilds a window must carry user state across; a feedback input (pointer position)
  must not drive a rebuild that moves the thing being measured.
- **Still open elsewhere?** none found.

## F-AM-014 - Release script would have tagged new code as the previous version
```
id: F-AM-014
product: AdeeboMeter
versions: "release.ps1 before f49528cb (1 Dec 2026)"
status: verified
source: PLAN-1.1.8.md:194-199; commit f49528cb
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none beyond the plan note (found by review hunters17, corrected by the plan: the script did not throw)
supersedes: -
```
- **Symptom (would-be):** with `Program.Version` still "1.1.7", `release.ps1` found the existing `## 1.1.7` CHANGELOG
  section and would build and tag the 1.1.8 code as v1.1.7 again. Its dirty check also ignored `docs/`, though
  `docs/lab.html` is embedded in the exe.
- **Root cause:** the script trusted the version string and only checked part of the tree.
- **Fix:** refuse a version already tagged at another commit; dirty check includes `docs/`; deep test INCOMPLETE fails
  the release; one version source with a CI check (D-AM-019).
- **How to avoid:** release scripts must fail closed: a reused version, a dirty input that ships, or an incomplete test
  is an error, never a warning. Note the review itself got the failure mode wrong ("throws") - verify claims.
- **Still open elsewhere?** none found.

## F-AM-015 - Website generators silently undid hand fixes
```
id: F-AM-015
product: AdeeboMeter
versions: "website, 1.1.6 - 1.1.8 dev"
status: verified
source: commit 00c29e75; CLAUDE.md:37; HANDOVER-CLAUDE.md:62-65
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 00c29e75 lists QA fixes (site L-1/L-2, i18n ML-3, site L-16) that a regeneration had undone
supersedes: -
```
- **Symptom:** playground cards back in English on translated pages; lesson counts and links wrong again after a run.
- **Root cause:** fixes were made by hand in the generated `docs/` pages, not in the generators, so the next generation
  overwrote them (~500-670 pages).
- **Fix:** the generators were taught the fixes (00c29e75); standing rule D-AM-007.
- **How to avoid:** fix generated output at its source, or don't run the generator. Before regenerating, diff the
  output against what's committed.
- **Still open elsewhere?** yes - `tools/site.sh` / `tools/learnsite.py` are still not reconciled (HANDOVER-CLAUDE.md:63-65).

## F-AM-016 - Signed / unbounded numbers: ICMP sizes went negative; an unread range drew a box millions of px wide
```
id: F-AM-016
product: AdeeboMeter
versions: "1.1.5 - 1.1.6"
status: verified
source: commit eed572b2; src/Ui/FullView.Visuals3.cs:292-294; PLAN-1.1.8.md:283
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: eed572b2 self-tests (ICMP sizes, STUN length, helper output cap)
supersedes: -
```
- **Symptom:** ICMP sizes of 32,768+ went in negative; a VPN-range picture threw GDI+ "Overflow error" on Windows.
- **Root cause:** a 16-bit field read as signed; an unread IPv4 range (IPv6-only run) defaulted to the whole address
  space and was drawn to scale.
- **Fix:** sizes as unsigned 16-bit; no IPv4 range -> say so instead of drawing. In the same pass STUN is read only
  inside its declared length and helper output is capped at 8M chars. Later (2 Dec) the Terminal refused awk `NF`/`$N`
  over 100,000 and capped `xxd -c` at 256.
- **How to avoid:** for every number from the wire or from parsing, decide its width/sign and its maximum; clamp before
  drawing (GDI+ fails on huge coordinates).
- **Still open elsewhere?** none found.

## F-AM-017 - Whole-file and whole-output reads with no size cap (OOM can end the app)
```
id: F-AM-017
product: AdeeboMeter
versions: "<= 1.1.8 dev (fixed in Fix order 2)"
status: verified
source: PLAN-1.1.8.md:208-209; src/SafeFile.cs:13; src/Ui/FullView.Shell.cs:74; commit 5a613460
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the plan tick and code
supersedes: -
```
- **Symptom (would-be):** an out-of-memory on the relay outbox thread ends the app.
- **Root cause:** `Valve.Cached`, `EcKeys.All`, `Relay.WaitingText/Flush`, `SecChecks.Hosts`, `ReadShaped`/`sed -i` read
  whole files without checking size. Earlier: the Terminal buffer allowed 64 M characters (128 MB, over the budget).
- **Fix:** size checks on those reads; `SafeFile.Cap` = 1 MB; Terminal cap 8 M characters (16 MB).
- **How to avoid:** every `ReadAllText`/`ReadAllBytes`/`ReadToEnd` on a file or stream the user or network can
  influence gets a cap first.
- **Still open elsewhere?** not audited beyond the listed functions (inferred risk).

## F-AM-018 - A picture read result rows by names the engine never wrote
```
id: F-AM-018
product: AdeeboMeter
versions: "1.1.5 - 1.1.6 (bug-hunt M-25 .. M-31)"
status: verified
source: src/Ui/FullView.Visuals3.cs:158, 239, 284; src/Ui/FullView.Visuals4.cs:97; src/Ui/FullView.Visuals5.cs:53, 95
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the comments
supersedes: -
```
- **Symptom:** tool pictures fell back to example data or showed nothing for a real run (inferred from the fixes).
- **Root cause:** visuals looked up rows by name strings (`"Idle"`, `"leaves through"`, adapter names, `"host:port (N ms)"`)
  that differed from what `Toolkit`, `RoutingTools`, `PathTools.Overlap`, `Protocols.Ssh/EncryptedDns/Radius/Tacacs`
  actually wrote.
- **Fix:** each visual now reads the engine's own row names (commented per case).
- **How to avoid:** when one part reads another's string output, find the exact producer line and add a self-test
  that runs the real tool and feeds the visual (examples with made-up rows hide the mismatch).
- **Still open elsewhere?** possible anywhere `{lv, name, val, adv, ev}` rows are matched by name (inferred).

## F-AM-019 - Decimal comma read as a thousands mark: "1,5" became 15
```
id: F-AM-019
product: AdeeboMeter
versions: "<= 1.1.6"
status: verified
source: src/Checks/Calc3.cs:15-18 (review 24 Nov)
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the comment
supersedes: -
```
- **Symptom:** calculators turned "1,5" into 15; "50, 45" into 50.45.
- **Root cause:** number parsing ignored the decimal-comma convention and list separators.
- **Fix:** one comma followed by 1-2 digits is a decimal comma (1,5 · 10,25 · 0,99); a mark counts only when a digit
  follows.
- **How to avoid:** the app ships in French, Spanish, Arabic, Bengali, Chinese - parse user numbers culture-aware and
  test with a comma.
- **Still open elsewhere?** not audited for other input boxes (inferred).

## F-AM-020 - A check that measured nothing (and so could not fail)
```
id: F-AM-020
product: AdeeboMeter
versions: "1.1.6"
status: verified
source: src/Ui/FullView.cs:470-471 (bug-hunt R2-001); src/Ui/FullView.cs:967 (R2-019)
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the comments
supersedes: -
```
- **Symptom:** the sitting test's width check always passed.
- **Root cause:** it measured `AutoScrollMinSize`, which is always 0 wide. Similarly the cold first paint was recorded
  but not checked (R2-019).
- **Fix:** measure the real right edge; check the cold first paint in a fresh process (`--perf`).
- **How to avoid:** every new check must be seen failing once (break the thing on purpose) before it is trusted.
- **Still open elsewhere?** not audited (inferred risk in any self-test).

## F-AM-021 - URL safety checked the hostname only, not the address it resolves to
```
id: F-AM-021
product: AdeeboMeter
versions: "<= 1.1.8 dev before Fix order 2 (5a613460)"
status: verified
source: PLAN-1.1.8.md:205-207; commit 5a613460
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the plan tick
supersedes: -
```
- **Symptom (would-be):** a public-looking name (`*.nip.io`) could reach a LAN address.
- **Root cause:** `SafeUrl` judged the name, not the resolved address; StreamCheck checked private addresses for other
  hosts but not the same host at connect time.
- **Fix:** check the resolved address at connect time (like StreamCheck); same for the same host.
- **How to avoid:** any "is this destination allowed?" check must run on the address actually connected to.
- **Still open elsewhere?** none found.

## F-AM-022 - "Everything looks fine" when a check was missing, empty or failed
```
id: F-AM-022
product: AdeeboMeter
versions: "1.1.7; fixed in dev-1.1.7 / 1.1.8 dev"
status: verified
source: PLAN-1.1.8.md:217; commits f2c670a1, 46e1e1c7, 29fda133
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 46e1e1c7 self-tests (PC Care never 'fine' with missing/empty checks)
supersedes: -
```
- **Symptom:** PC Care said "Everything looks fine" though a tool was missing or returned nothing; old fix messages
  stayed after "Check again"; count and bar disagreed.
- **Root cause:** absence of red treated as green.
- **Fix:** a failed or missing check is never "fine"; Check again clears old answers; count and bar come from one state
  (`CareRunState`).
- **How to avoid:** three states, not two: ok / problem / couldn't check. See D-AM-013.
- **Still open elsewhere?** none found; 94493610 applied the same idea to World outages (old list shown grey, not green).

## F-AM-023 - PowerShell 5.1 `Compress-Archive` wrote backslash paths into the release zip
```
id: F-AM-023
product: AdeeboMeter
versions: "release tooling before 322f1cb5"
status: verified
source: commit 322f1cb5; PLAN-1.1.8.md:16
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the commit
supersedes: -
```
- **Symptom:** the signed win64 zip had entry names with `\`.
- **Root cause:** Windows PowerShell 5.1's `Compress-Archive` writes backslashes.
- **Fix:** `finish-release.ps1` writes the zip with `ZipArchive` and forward-slash entry names.
- **How to avoid:** don't use `Compress-Archive` on PS 5.1 for distributable zips.
- **Still open elsewhere?** none found.

## F-AM-024 - Offline cache version `V` in `docs/sw.js` went stale
```
id: F-AM-024
product: AdeeboMeter
versions: "website before 953aa082"
status: verified
source: PLAN-1.1.8.md:258-261; commit 953aa082; tools/ci_checks.py:121-123
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: CI rule 9 (CRLF-proof hash)
supersedes: -
```
- **Symptom:** visitors kept old cached pages; the offline cache also missed `hall-of-fame.json`, posters, 512 px icons,
  jsQR and tesseract loaders.
- **Root cause:** `V` was bumped by hand.
- **Fix:** CI rule 9 checks `V` against the files it lists (hash is line-ending proof).
- **How to avoid:** any hand-maintained copy of derived data needs a CI check (see also version copies, D-AM-019).
- **Still open elsewhere?** none found.
