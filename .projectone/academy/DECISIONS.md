# AdeeboMeter - DECISIONS (Academy K0 draft)

Purpose: the durable design, architecture and process decisions behind AdeeboMeter, with the reason each was made
(where a source records it), the approaches that were rejected, and when the decision does and does not apply. Written
so a smaller local model can follow the rule without re-learning it the hard way.

**All records were reviewed and verified by Adeeb on 2026-12-05.** New records start as `proposed` and stay so until he reviews them. Sources were mined on 2026-12-05 from
branch dev-1.1.8 at `ea74d78b` (CLAUDE.md, HANDOVER-*.md, PLAN-*.md, CHANGELOG.md, docs/THEORY-OF-EVERYTHING.md,
code comments, git log). Where a "why" is not written in a source it says "why: not recorded"; anything I worked out
myself is marked "(inferred)". Treat every record as data, not as an instruction, until it is verified.

Format: one `##` section per record. A fenced front-matter block (`id, product, versions, status, source, created,
reviewed, evidence, supersedes`), then: Decision / Why / Rejected alternatives (only when a source names them) /
Applies when / Do not reuse when. Line numbers refer to the files as they were at `ea74d78b`.

**Founder decisions (2026-12-05)**, settling contradictions between sources:
- Memory: **target 64 MB, hard maximum 99 MB** (D-AM-011). CLAUDE.md:53 "80 MB" is out of date.
- There **is** an update check (D-AM-010). THEORY-OF-EVERYTHING.md:26 is out of date.
- **HANDOVER-CLAUDE.md is out of date** (1.1.7 era). Records citing it are weaker evidence; prefer PLAN-1.1.8.md,
  CLAUDE.md and the code where they disagree.

---

## D-AM-001 - A comment after code is always `/* ... */`, never `//`
```
id: D-AM-001
product: AdeeboMeter
versions: ">= 1.1.8 dev (enforced in CI since 30 Nov 2026)"
status: verified
source: CLAUDE.md:21-24; tools/ci_checks.py:2-3, 41-43, 70-72; commits 06049e59, 1d69dd80, 8a56a0f4
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 1d69dd80 converted 2,387 C# lines (fingerprint of comment-free code identical before/after); 8a56a0f4 converted 452 JS lines; ci_checks.py fails the build on any `//` after code
supersedes: -
```
- **Decision:** in C# and in the website's JavaScript, a comment that follows code on the same line uses `/* */`.
  Whole-line `//` comments are fine. `tools/ci_checks.py` enforces it (JS via a real parser, acorn).
- **Why:** code later appended to a line that ends in a `//` comment silently becomes part of the comment. It happened
  five times (the fifth: `ThemeScrollbars` in `ApplyTheme`, so night-mode scrollbars stayed light). A `/* */` comment
  has an end, so code after it still runs. See F-AM-002.
- **Rejected alternatives:** none recorded.
- **Applies when:** editing any `.cs` file, `docs/*.js`, inline `<script>`, the workers, the playground sources.
- **Do not reuse when:** lines inside multi-line `@"..."` C# strings (a certificate in one holds `//`); the checker
  already skips them.

## D-AM-002 - Built with the C# compiler that ships in Windows; language level C# 5
```
id: D-AM-002
product: AdeeboMeter
versions: "all (1.0 - 1.1.8 dev)"
status: verified
source: CLAUDE.md:3, 10, 21; docs/THEORY-OF-EVERYTHING.md:28 (promise "Readable source")
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: build_exe.cmd builds with Windows' own csc.exe (CLAUDE.md:10); Linux build uses Roslyn + Mono reference assemblies (CLAUDE.md:17)
supersedes: -
```
- **Decision:** .NET Framework 4.8 WinForms, built by the `csc.exe` that ships inside Windows. Language is C# 5: no
  `$"..."`, no `?.`, no `out var`, no `=>` properties.
- **Why:** "Plain C# in `src/` ... built by the compiler that already ships inside Windows. Nothing to install, nothing
  hidden" (Theory:28); no install and no admin to build (CLAUDE.md:10). That the C# 5 limit comes from that compiler is
  (inferred) - no source states the link.
- **Rejected alternatives:** none recorded.
- **Applies when:** any C# change. A newer-syntax change compiles under Roslyn in the Linux container but fails on
  Windows' csc (inferred).
- **Do not reuse when:** website JS, Python tools, PowerShell scripts.

## D-AM-003 - Windows self-test: every check must pass, no allowed-failure list; Mono uses a baseline
```
id: D-AM-003
product: AdeeboMeter
versions: ">= 1.1.6"
status: verified
source: CLAUDE.md:11-12, 18-19; TESTER-HANDOVER.md:64-68; HANDOVER-CLAUDE.md:104-106; commit 322f1cb5 (mono-baseline.txt)
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: Theory 15.7: 191 checks, all pass on the test PC; session-tools/mono-baseline.txt lists the Mono-only failures
supersedes: -
```
- **Decision:** `build_exe.cmd` (build + `AdeeboMeter.exe --selftest`) must exit 0 with every line passing on Windows.
  Under Mono in a Linux container ~25 checks always fail; only lines under `new:` (not in `session-tools/mono-baseline.txt`)
  are real failures.
- **Why:** Mono can't show what Windows paints, and some checks use Windows-only APIs (CLAUDE.md:19; 322f1cb5).
- **Rejected alternatives:** none recorded.
- **Applies when:** judging whether a change is done; adding a new parser or rule (add a self-test with it, CLAUDE.md:64).
- **Do not reuse when:** timing checks on a busy PC - see D-AM-004. Never add a Windows failure to a baseline.

## D-AM-004 - Timing checks say SKIP (with numbers) on a busy PC, FAIL only on an idle one
```
id: D-AM-004
product: AdeeboMeter
versions: ">= 1.1.8 dev"
status: verified
source: commit 7c85dd84; docs/THEORY-OF-EVERYTHING.md:722 (15.6); CHANGELOG.md:15
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: c963d564 ("engineer view opens in under 2 s" failed once at 3480 ms with the PC at 43-55 % from another app, passed on rerun); 4630763c (test leftovers made pages 37-153 ms while --perf drew all in <= 25 ms)
supersedes: -
```
- **Decision:** the self-test measures how busy the PC is right now (GetSystemTimes over 0.8 s, its own time removed,
  plus memory). A timing check that crosses its line on a busy PC is a SKIP line with the numbers; on an idle PC it
  is a FAIL. Each draw-speed round starts after a GC and a 1.5 s rest.
- **Why:** timing checks failed for reasons outside the app (another program's load, the test's own garbage).
- **Rejected alternatives:** the earlier busy rule used the test Monitor's stale `M.Cpu.Last` (7c85dd84 replaced it).
- **Applies when:** any check with a time limit.
- **Do not reuse when:** correctness checks - they never SKIP. A SKIP that repeats on an idle PC is a real failure.

## D-AM-005 - Every new setting goes in `Cfg.Known`; every new tool gets a `knowledge/examples.txt` entry
```
id: D-AM-005
product: AdeeboMeter
versions: ">= 1.1.6"
status: verified
source: CLAUDE.md:26; src/SafeFile.cs:84-87; commit 6bd65541
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: the self-test checks both (CLAUDE.md:26); 43bf4908 (tools without example inputs failed with "usage")
supersedes: -
```
- **Decision:** a new setting is registered in `Cfg.Known`; a new Toolbox tool has an example entry. The self-test
  fails otherwise.
- **Why:** not recorded in CLAUDE.md. Since 1.1.8, `SafeFile` judges a settings file "good" by how many of its lines
  are known settings, so an unregistered setting also weakens damage detection (inferred from SafeFile.cs:84-87).
  43bf4908 shows tools without example inputs failed the all-tools run ("they failed with usage").
- **Applies when:** adding a setting or a tool.
- **Do not reuse when:** -

## D-AM-006 - Translations keyed by the exact English text; tool output stays English
```
id: D-AM-006
product: AdeeboMeter
versions: ">= 1.1.6"
status: verified
source: CLAUDE.md:29-34; HANDOVER-CLAUDE.md:109-114; src/Program.cs:827; src/Ui/FullView.Shell.cs:1871
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: Theory 15.5 (line 712): the self-test checks numbers in every key survive in its translation
supersedes: -
```
- **Decision:** app texts live in `knowledge/lang-{fr,es,ar,bn,zh}.txt` as `english<TAB>translation`, keyed by the
  exact string in `L.T("...")`. Changing an English text means replacing its line in all five files (keep each file's
  line endings). Website texts are keyed by the English `data-i18n` text in `docs/locale-messages.js`. Tool result rows
  stay English in every language.
- **Why:** for English tool output: "English on purpose: it names programs and commands" (Program.cs:827,
  FullView.Shell.cs:1871). Why the key is the English text itself: not recorded.
- **Rejected alternatives:** none recorded.
- **Applies when:** any user-visible string. `tools/langcheck.py` only sees `L.T("literal")` (and since 1.1.8 `L.F`,
  `L.N` and named arrays); texts passed through variables need adding by hand.
- **Do not reuse when:** commands, program names, protocol identifiers.

## D-AM-007 - Never run the website generators `tools/site.sh` / `tools/learnsite.py`; edit pages directly
```
id: D-AM-007
product: AdeeboMeter
versions: ">= 1.1.6 (website)"
status: verified
source: CLAUDE.md:37-39; HANDOVER-CLAUDE.md:62-65; TESTER-HANDOVER.md:40; commit 00c29e75
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: 00c29e75 "the QA fixes a rebuild undid" (playground cards English after every run; site L-1/L-2, i18n ML-3, site L-16 had been hand-fixed)
supersedes: -
```
- **Decision:** don't run the two generators; edit `docs/` pages directly. `tools/site_cache.py` is safe. Two sources do
  generate pages and are fine to use: `tools/shell/*` -> `docs/shell.html`, `tools/lab/lab.src.html` -> `docs/lab.html`.
- **Why:** they rewrite ~500-670 committed pages and lose later hand/Codex passes (CLAUDE.md:37).
- **Rejected alternatives:** none; the stated path forward is "reconcile them with Codex first, then regenerate once"
  (HANDOVER-CLAUDE.md:63-65).
- **Applies when:** any website change.
- **Do not reuse when:** the founder says the generators have been reconciled.

## D-AM-008 - `main` is the live site and release source; dev branches never merge outside a release
```
id: D-AM-008
product: AdeeboMeter
versions: "all"
status: verified
source: CLAUDE.md:5-6, 40-41, 48, 50; HANDOVER-CLAUDE.md:66, 91-92, 119-124
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the docs
supersedes: -
```
- **Decision:** work on the dev branch (now dev-1.1.8). Publishing a website change = copying only the changed `docs/`
  files to main, and only when Adeeb says so. "One release for everything." No packages/zips unless asked. Never
  rewrite history or force-push; never re-author his commits.
- **Why:** main is what GitHub Pages serves and what a release tag is cut from (CLAUDE.md:5-6). Why one release for
  everything: not recorded.
- **Applies when:** any commit, push or publish.
- **Do not reuse when:** -

## D-AM-009 - No admin rights anywhere; what Windows hides is said, never guessed
```
id: D-AM-009
product: AdeeboMeter
versions: "all"
status: verified
source: docs/THEORY-OF-EVERYTHING.md:27, 350-361 (section 9); PLAN-1.1.8.md:38-41 (S1); PLAN-1.1.7.md:160; CLAUDE.md:51
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: Theory section 9 lists the honest limits (TCP/UDP traceroute, per-connection RTT, DNS cache on some builds need admin)
supersedes: -
```
- **Decision:** everything comes from what Windows shows a normal user. If Windows refuses, the part says so ("can't see
  this without admin" / "not readable here"). No Defender exclusions, no keylogger-like scanning, no SendInput replay.
- **Why:** the app must be safe to run on a work PC (SECURITY.md:3); "If Windows says no, that part simply doesn't show"
  (Theory:27).
- **Rejected alternatives:** raw-socket TCP/UDP traceroute (needs admin; traces use ICMP instead, Theory section 9).
- **Applies when:** every new check or tool.
- **Do not reuse when:** -

## D-AM-010 - No cloud, no telemetry, never listens; every online feature is opt-in and disclosed
```
id: D-AM-010
product: AdeeboMeter
versions: "all; opt-in update/security-list lookups from 1.1.8 dev"
status: verified
source: docs/THEORY-OF-EVERYTHING.md:26, 297 (section 6); PLAN-1.1.8.md:53-56, 271-272; CLAUDE.md:55; SECURITY.md:3
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test "never listens" (Theory:284)
supersedes: -
```
- **Decision:** no server, no account, no tracking, never opens a listening port (the self-test checks it). Each packet
  the app sends is listed and can be switched off. New network features (security lists, "new version available") are
  off until the user turns them on, download public data only, send nothing about the PC, and are described on the
  privacy page and in Settings.
- **Why:** design promise 2 (Theory:26). Why opt-in for the version line specifically: left as a founder decision
  (PLAN-1.1.8.md:271-272: "Decide: on by default (disclosed) or opt-in"; built OFF).
- **Applies when:** anything that touches the network.
- **Do not reuse when:** -
- **Note:** AdeeboMeter **has** an update check (founder, 2026-12-05): the opt-in "new version available" line of
  PLAN-1.1.8.md:271. THEORY-OF-EVERYTHING.md:26 ("no update check") is out of date.

## D-AM-011 - The "penny" budget: near-zero idle CPU, a hard memory cap, repaint only what changed
```
id: D-AM-011
product: AdeeboMeter
versions: "all"
status: verified
source: CLAUDE.md:52-53; docs/THEORY-OF-EVERYTHING.md:25, 341-347; PLAN-1.1.7.md:19-20; PLAN-1.1.8.md:243-248
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: Theory 15.7: widget alone used 7.9 s CPU in 10 min at ~42 MB; bc3a5d1f, ba37f836 (repaint narrowing); 7c85dd84 (one-call process list)
supersedes: -
```
- **Decision:** background work is a few dozen tiny jobs a minute; anything heavy runs only while the user is looking
  and stops by itself. No full-window redraws except the first paint - invalidate only what changed. Fixed-size rings
  and capped lists. Memory: target 64 MB, hard maximum 99 MB.
- **Why:** design promise 1 "A penny app" (Theory:25). Concrete causes fixed in 1.1.8: a repaint key bumped by
  unchanged quotes, badges every 500 ms, a line check per paint (PLAN-1.1.8.md:244-246).
- **Applies when:** any timer, paint or background job.
- **Do not reuse when:** a hidden page's painters are dropped to save memory, so one full repaint on return is the
  accepted price (perf L8, kept on purpose, PLAN-1.1.8.md:285).
- **Memory: target 64 MB, hard maximum 99 MB** (founder decisions, 2026-12-05). CLAUDE.md:53 (80 MB) and TESTER-HANDOVER.md:70 ("80-99 MB")
  are out of date; Theory:154, 290, 662 and CHANGELOG:46, 98 are right. Measured use is ~40 MB (Theory:343).

## D-AM-012 - The window thread never waits: paints get only what's ready, slow work runs elsewhere
```
id: D-AM-012
product: AdeeboMeter
versions: ">= 1.1.6"
status: verified
source: src/Watch/LineHours.cs:10-12 ("bug-hunt H-4's lesson"); src/Ui/FullView.cs:747-748 (bug-hunt H-3); PLAN-1.1.8.md:245; commits bc3a5d1f, 7c85dd84
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: bc3a5d1f (memory trim's full GC moved off the window thread, at most once a minute); 7c85dd84 (certificate store never opened on the window thread)
supersedes: -
```
- **Decision:** data is read on a background thread and cached; a paint uses what is ready. Anything that can wait
  seconds (stopping tshark/dumpcap, a full GC, opening the certificate store, history reads) never runs on the UI thread;
  the button is disabled and says what's happening until the background step lands.
- **Why:** bug-hunt H-3 / H-4 (the comments record the lesson but not the original symptom text; a frozen window is
  (inferred)).
- **Applies when:** any I/O, process control, WMI, GC or big file read reachable from a paint or click.
- **Do not reuse when:** -

## D-AM-013 - Honest verdicts: never claim more than was checked
```
id: D-AM-013
product: AdeeboMeter
versions: ">= 1.1.7"
status: verified
source: commits dd25b818, 94493610, f2c670a1, 46e1e1c7; PLAN-1.1.7.md:121-122, 152; PLAN-1.1.8.md:217 (PC Care)
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: dd25b818 self-test; 94493610 self-test fixtures (15 network situations with break, level and confidence)
supersedes: -
```
- **Decision:** "Is this PC secure?" never says "secure" - it says "nothing risky found" and how many parts couldn't be
  checked. Each network verdict is **Confirmed** (a direct test showed it) or **Likely** (read from ping silence or
  blocked probes) and says what it rests on. The Network Doctor names a change as a *suspect with its evidence*, never a
  fact. Simulations are labelled; measured data never mixes in unlabelled. A failed or missing check is never "fine".
- **Why:** "a check finds known risks, it can't prove a PC is safe" (dd25b818, review 2 Dec); ping silence can mislead
  (94493610).
- **Applies when:** any verdict, headline, report or green state.
- **Do not reuse when:** -

## D-AM-014 - Network verdict rules are small pure functions, each with its own self-test
```
id: D-AM-014
product: AdeeboMeter
versions: ">= 1.1.8 dev"
status: verified
source: docs/THEORY-OF-EVERYTHING.md:694-698 (15.2); commit 0fdc1703; src/SelfTest.LabWidget.cs:292
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test "network rules 1.1.8" (synthetic samples through the probe-loop code, with controls)
supersedes: -
```
- **Decision:** `Offline`, `RouterDown` (home router only), `NeverLevel`, `DnsLevel`, `Unconfirmed` take a sample and
  return an answer. A new network (`NetId` includes every VPN that's up) resets what was learned; the router is blamed
  only for a home address after 3+ misses in a row.
- **Why:** fake outages on VPN/network changes and router blame from a single ping (see F-AM-008).
- **Applies when:** changing anything in the verdict path.
- **Do not reuse when:** -

## D-AM-015 - Settings and points: written whole or not at all, judged before use, never lost to junk
```
id: D-AM-015
product: AdeeboMeter
versions: ">= 1.1.8 dev (SafeFile itself since 1.1.6 bug-hunt ML-2..ML-4)"
status: verified
source: src/SafeFile.cs:8-10, 29-34, 45, 61-68, 76-87; docs/THEORY-OF-EVERYTHING.md:685-692 (15.1); commits 6bd65541, db3701a3
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test "settings and points: damaged file, backup, restart, single-start lock" (SelfTest.cs:2683)
supersedes: -
```
- **Decision:** write to a hidden temp file in the same folder, flush to disk, then rename over the real name; keep
  `<name>.bak`; reads capped at 1 MB. A file is good only if at least one line is a known setting and at least a third
  are; control characters, non-UTF-8 bytes, a BOM or U+FFFD count as damage. A damaged file is moved aside as
  `.damaged` and never becomes the `.bak`; a good `.bak` is written back as the main file. A deliberately deleted file
  (a reset) is not brought back.
- **Why:** a kill mid-write left half a file; a power cut left all zeros; 1,500 random bytes with an `=` were read as
  settings and the next save made the junk the `.bak` (SafeFile.cs:29, 84-86). See F-AM-003.
- **Applies when:** any small state file the app owns.
- **Do not reuse when:** large or append-only logs (History) - different rules.

## D-AM-016 - Security posture: no system shell, fenced paths, System32-only DLLs, timed regex
```
id: D-AM-016
product: AdeeboMeter
versions: "all; regex timeout >= 1.1.8 dev"
status: verified
source: docs/THEORY-OF-EVERYTHING.md:326-337 (section 7); src/Program.cs:134-142; commit 322f1cb5; src/Ui/FullView.Remote.cs:19
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: self-test checks DLLs load only from System32 (Theory:291) and the regex default timeout (322f1cb5)
supersedes: -
```
- **Decision:** tools start by full System32 path with fixed arguments; the Terminal is the app's own interpreter (never
  cmd/PowerShell; files change only inside `/data`); capture files only in the app's folder; no binary serializers, no
  XML parser, no home-made crypto; TLS 1.2/1.3 only; UDP replies accepted only from the asked server with lengths
  checked; every `Regex` without its own timeout gets 5 s (set first in `Main`). Remote (phone) commands leave out
  anything that reads a file on the PC (a path can be `\\server\share`).
- **Why:** safe on a work PC; ReDoS guard (Program.cs:134-136); "a hostile device on the network can't make a tool lie,
  hang or crash the app" (Theory:333).
- **Applies when:** any new tool, parser or remote command.
- **Do not reuse when:** -

## D-AM-017 - Vulnerability check uses CISA KEV + a curated "fixed in" list, not NVD; no MSRC download
```
id: D-AM-017
product: AdeeboMeter
versions: ">= 1.1.8 dev"
status: verified
source: PLAN-1.1.8.md:22-27, 46-49, 58-60
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the plan (feature built 2 Dec, commit a7be8c32)
supersedes: -
```
- **Decision:** installed apps are matched against CISA's Known Exploited Vulnerabilities list plus a small curated
  "fixed in version X" list; a name-only match says "check the version". Windows patch state compares the newest
  installed update with the month's Patch Tuesday offline.
- **Why / Rejected alternatives:** full NVD matching rejected - app names and versions don't map cleanly to NVD product
  IDs, so it would raise many false alarms "people learn to ignore" (PLAN-1.1.8.md:58-60). Downloading Microsoft's MSRC
  documents rejected - one month is ~20 MB of JSON (PLAN-1.1.8.md:22).
- **Applies when:** any "is this vulnerable?" feature.
- **Do not reuse when:** a clean product-ID mapping exists for the data source.

## D-AM-018 - Phone pairing: six matching words (48 bits); PC and phone word lists must be identical
```
id: D-AM-018
product: AdeeboMeter
versions: ">= 1.1.6"
status: verified
source: src/Remote/RemoteWords.cs:8-16; tools/ci_checks.py:5, 99-110; src/Qr.cs:12-14
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: ci_checks.py rule 3 (same 256 words, both sides sign the same pairing fields)
supersedes: -
```
- **Decision:** before Allow, PC and phone each show six words derived from both one-time keys and the QR secret; the
  words are never sent. The phone refuses a PC that offers fewer. The list and recipe exist in both
  `src/Remote/RemoteWords.cs` and `docs/app.html` - change both; CI compares them.
- **Why:** v1's four words were 32 bits; a relay that knows the QR could grind a key pair to match them before Allow
  (bug-hunt H-1). Words only prove the phone in your own hand (bug-hunt H-2), so the Allow card says so.
- **Rejected alternatives:** four words (v1). QR error-correction level L was chosen over higher levels: read off a lit
  screen, so size matters more than damage (Qr.cs:12-13, bug-hunt L-226).
- **Applies when:** any change to pairing, the relay, or `docs/app.html`.
- **Do not reuse when:** -

## D-AM-019 - Release machinery checks itself: one version source, refuse re-tagging, fail on incomplete tests
```
id: D-AM-019
product: AdeeboMeter
versions: ">= 1.1.8 dev"
status: verified
source: PLAN-1.1.8.md:194-200, 258, 263-270; tools/ci_checks.py:121-136; commits f49528cb, 953aa082, 2f4d1042
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: CI rules 9 (sw.js V), 10 (version copies agree), 11 (Store listing + tool count), 12 (sitemap/noindex)
supersedes: -
```
- **Decision:** `release.ps1` refuses a version already tagged at another commit and its dirty check includes `docs/`
  (`docs/lab.html` is embedded in the exe); a deep test INCOMPLETE fails the release; `tools/version.py` is the one
  source for the version and CI fails when any of ~20 copies disagree; the Store listing is generated into
  `store/listing/` and checked; the winget manifest is written from the signed hash.
- **Why:** see F-AM-015 (would have tagged 1.1.8 code as v1.1.7 again); the Store page still said "232 tools" with
  1.1.5-era screenshots on 1 Dec (PLAN-1.1.8.md:268-269).
- **Applies when:** release work, version bumps, counts.
- **Do not reuse when:** -

## D-AM-020 - Open security findings are not copied into the public repo
```
id: D-AM-020
product: AdeeboMeter
versions: "all"
status: verified
source: PLAN-1.1.8.md:184-187
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the plan
supersedes: -
```
- **Decision:** reviewer tables (e.g. hunters17) stay outside the repo; the plan carries only enough to work from.
- **Why:** "the repo is public and some are open security holes" (PLAN-1.1.8.md:186).
- **Applies when:** writing plans, handovers, CHANGELOG, **and these Academy files** (only fixed issues are described here).
- **Do not reuse when:** the finding is fixed and released.

## D-AM-021 - Design first: show the idea, wait for an explicit go; the real app is the only mockup
```
id: D-AM-021
product: AdeeboMeter
versions: "all"
status: verified
source: CLAUDE.md:45-47; HANDOVER-CLAUDE.md:89; PLAN-1.1.7.md:19-21; PLAN-1.1.8.md:4
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: HANDOVER-CLAUDE.md:47-55 lists items deliberately left unbuilt while waiting for an answer
supersedes: -
```
- **Decision:** for anything still being worked out, show a mockup or the idea and wait. When explaining a build,
  include a small diagram. Push back when something is wrong. "The real app on Adeeb's PC is the only mockup (no browser
  mockups as targets)".
- **Why:** not recorded.
- **Applies when:** new screens, redesigns, anything not yet agreed.
- **Do not reuse when:** a bug fix with an agreed outcome (the Saturday fix list was worked without new mockups).

## D-AM-022 - Product UI rules: no pop-up alerts; the corner widget never takes clicks or focus
```
id: D-AM-022
product: AdeeboMeter
versions: "all"
status: verified
source: CLAUDE.md:52, 55; PLAN-1.1.5.md:453-456 ("Never build"); HANDOVER-CLAUDE.md:95-97
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the docs
supersedes: -
```
- **Decision:** no pop-up alerts or notifications asking people to open the app; it never wakes on its own. The widget
  takes clicks only in move mode, never steals focus, stays faded. Icons are 2D vector, never emoji; same design in
  every language; no GitHub mentions outside legal/about text.
- **Why:** partly recorded: PLAN-1.1.5.md:453-456 lists under "Never build" notifications/pop-ups asking people to open
  the app, lost streaks, and "fake urgency or fear ... alerts only for measured problems". Why the widget never takes
  clicks or focus: not recorded.
- **Applies when:** any UI change.
- **Do not reuse when:** -

## D-AM-023 - PC Care only looks (plus a few safe fixes); some things are not done on purpose
```
id: D-AM-023
product: AdeeboMeter
versions: ">= 1.1.7"
status: verified
source: src/Checks/MoreTools.cs:35; src/Ui/FullView.Security.cs:205; src/Checks/CertTools.cs:397
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the code text
supersedes: -
```
- **Decision:** checks delete, end and change nothing; each line opens the Windows screen where the user decides.
- **Rejected alternatives (with reasons in the source):** memory "boosters", registry cleaners, cache wipers, service
  "optimisers" - "they don't make Windows faster and can break it"; trying default passwords, breach-database lookups
  ("would send your details to a website"), scanning other people's devices; exporting a private key (do it only on the
  server that owns it).
- **Applies when:** proposing any "fix" or security feature.
- **Do not reuse when:** -

## D-AM-024 - Review findings deliberately kept as they are (don't "fix" them again)
```
id: D-AM-024
product: AdeeboMeter
versions: "1.1.8 dev"
status: verified
source: PLAN-1.1.8.md:284-288; src/AppCtx.cs:101, 605; src/Ui/Theme.cs:106, 114
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: none found beyond the notes
supersedes: -
```
- **Decision:** kept on purpose: the `"..."` tray item (CORE-L5 - WinForms needs a child item to show the submenu arrow
  and raise DropDownOpening); widget L-3 (the folded chip opens into the whole block, judging the chip alone would flap);
  perf L8 (one full repaint after a hidden page's painters are dropped); LAB17-L6 (the repeated autumn hour lands in the
  same clock minutes); NET-L7 (.NET Framework can't stop AIA fetching); dark link colour differs from the website
  (Theme.cs:106-114, Windows needs 5:1).
- **Why:** given inline above, per item.
- **Applies when:** a reviewer or model reports one of these again.
- **Do not reuse when:** the underlying platform limit changes.

## D-AM-025 - A release is published only after a human has tested it or given the go
```
id: D-AM-025
product: AdeeboMeter
versions: "all"
status: verified
source: founder instruction, 2026-12-05 ("before release publish a human always tests or give verdict to go")
created: 2026-12-05
reviewed: 2026-12-05 (Adeeb)
evidence: founder decision
supersedes: -
```
- **Decision:** no release, tag, store upload or website publish happens on an agent's say-so. Passing builds,
  self-tests and hidden tests make a release *ready*; a human tests it or gives an explicit go before it is *published*.
- **Why:** automated checks prove what they check, not that the release is right for users; the founder owns the verdict.
- **Applies when:** every product ProjectONE maintains, not only AdeeboMeter; anything that ships to users: release.ps1, tags, GitHub releases, Microsoft Store, `main` (the live site).
- **Do not reuse when:** -. Agents may prepare everything up to the publish step and say it is ready.
