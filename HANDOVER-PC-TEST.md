# Handover: PC tests for 1.1.9, and the Ask (MindBot) integration

Written 20 Dec 2026 for the session on Adeeb's PC (`C:\Users\ahasa\AdeeboMeter`). Two jobs:
**A** test what the cloud session built on dev-1.1.9 on real Windows, **B** bring the Ask pilot up to date and test it.
Fix what fails. Build once and test once at the end, then push. Delete this file when both jobs are done.

```
 dev-1.1.9 (Windows CI green at 4603c1f4)          integration/mindbot-ask (last touched 15 Dec)
   ├─ A: the checks only a real PC can do             ├─ 20 dev commits behind (all of 19-20 Dec)
   │                                                  ├─ MindBot pinned at d6b0f14 (old: MindBot main
   │                                                  │   has moved a lot since, Gemini base merged 19 Dec)
   └─ stays the release branch                         └─ B: merge dev in, re-pin MindBot, bench, 20 questions
```

## Start

```powershell
cd C:\Users\ahasa\AdeeboMeter
git fetch origin
git checkout dev-1.1.9
git pull origin dev-1.1.9
.\build_exe.cmd notest
```

Close the running AdeeboMeter first (the build kills it). Open a page directly with `AdeeboMeter.exe --view <page[:sub]>`.

## A. Real-PC checks on dev-1.1.9

Mono can't paint or call these, so nobody has seen them work yet. Tick them in PLAN-1.1.9.md as they pass.

| # | What | How to check | Pass when |
|---|---|---|---|
| A1 | Terminal marks (PLAN line 6) | Terminal, type a few words, let the caret blink 10 s | no `--------` marks left above or below the input row |
| A2 | Cloud drives (PLAN line 71) | My storage with OneDrive and Google Drive mounted | OneDrive's "In the cloud" card fills in; Google Drive's letter shows; nothing gets downloaded |
| A3 | New hardware checks (PLAN line 86) | USB 3 stick in a slow port, screen rate, headset in a real call, charger, what woke the PC | each row says something true for this PC |
| A4 | Walk my home | Network Lab, Walk my home, 3 rooms | each room gets a reading; other networks' access points with the same name are counted, a stranger's are not |
| A5 | Data by app (PLAN line 93) | My Internet > Internet traffic, the first card; Today / 7 days / 30 days | the card fills in; say what the row with no name is; 30 days really reaches back 30 |
| A6 | Data by app, offline | pull the cable / Wi-Fi off, open the card, reconnect, open again | after reconnecting it refreshes at once (no 5-minute wait) |
| A7 | Data by app, Arabic | Settings > language Arabic, same card | title, pills, bars, "new" tags and arrows all mirror |
| A8 | Security Home PC / Strict | Security page, switch between the two | Strict flags more (Npcap open to all, Wireshark below 4.6.11 / 5.0.1) |
| A9 | The Store copy | the Microsoft Store install | A5 and A8 work there too (packaged app) |
| A10 | Find my switch port | Toolbox, on a cable connection to a switch that sends LLDP or CDP | port and switch name show |
| A11 | Sniff with history | Toolbox, Sniff with history, 30 s | packets show; Task Manager > Details: tshark runs at low integrity (dumpcap does the capture) |
| A12 | Streamer lag graph | turn on PNG for OBS, then Win+D | no crash; the PNG keeps its last picture |
| A13 | MCP | an AI assistant connected, ask for check_destination with a bad target, then a good one | the bad one is refused without using one of the 6 measuring checks |
| A14 | The work PC | the admin-restricted one | A5 and A8 say plainly what Windows didn't give, nothing crashes |

The 45-minute `--deeptest` runs only on a release event; making the v1.1.9 draft release starts it before signing.
Nothing to run for it now.

## B. Ask (MindBot) integration

Background: `PILOT-MINDBOT-ASK.md` and `MINDBOT-BUGS.md` on the branch. Decided since: MindBot is the only Ask
(the old Ctrl+K answer card goes, 15 Dec); Ask doesn't control the buddy's lines (persona and mood stay in Settings,
17 Dec); answering stays within 40 MB on top of the app. **Never edit MindBot's code in this repo**: its bugs go in
MINDBOT-BUGS.md and as issues on adeeb111/MindBot.

### B1. Bring the branch up to date

```powershell
cd C:\Users\ahasa\AdeeboMeter
git checkout integration/mindbot-ask
git pull origin integration/mindbot-ask
git merge origin/dev-1.1.9
```

If the merge stops on conflicts, keep dev-1.1.9's side for everything outside `ask/`, `tools/ask/` and the Ask files
(`AskWindow*`, `WebView2Host*`), and the branch's side inside them. Then:

```powershell
cd C:\Users\ahasa\MindBot
git fetch origin
git checkout main
git pull origin main
npm install
cd C:\Users\ahasa\AdeeboMeter
node tools\ask\build.mjs C:\Users\ahasa\MindBot
node tools\ask\build.mjs --check
.\build_exe.cmd notest
```

The build writes `ask/mindbot`, `ask/app.js`, `ask/mindbot.css` and the new pin in `ask/MINDBOT-PIN.txt`.
If MindBot main no longer builds its library the old way (`npm run build:lib`), say so in MINDBOT-BUGS.md and stop
there: that's MindBot's to fix, not this repo's.

### B2. Test

1. **Bench:** `AdeeboMeter.exe --askbench` (about 100 s). Compare with the 13 Dec table in PILOT-MINDBOT-ASK.md:
   browser open and idle (was 58-68 MB), peak answering (82-86 MB), AdeeboMeter.exe peak (62-68 MB, hard max 99),
   resting closes the browser (0 MB), median answer (34-36 ms).
2. **The 20 questions** in `ask/questions.txt`, typed by hand in the Ask window (tray > Ask). For each: did it measure
   instead of keeping the problem as a fact, is the offered check the right one, is the answer true for this PC.
3. **Old bugs:** B23 (100 turns: does the page still grow past ~2 pages?) and B24 (one-step plans repeat the title).
4. **Run cards:** "run a speed test" > the strip at the bottom asks Run / Not now; Run works only after 1 s; Esc is Not now.
5. **Memory tab:** say "remember my router is in the basement", check it shows, undo it, check it's gone.
6. **Rest and wake:** Ask open, switch to another window for 3 min, come back: the chat is all there in under 1 s.
7. **Ctrl+K:** type a problem in the search: it opens in Ask, and the old answer card doesn't appear anywhere.
8. **Off:** close Ask and wait 3 min: Task Manager shows no msedgewebview2 left for it. If the branch has no on/off switch for Ask yet, note it (every app is meant to get one, off by default).

### B3. Record

- Add the new bench column to PILOT-MINDBOT-ASK.md, and new MindBot bugs (B25 on) to MINDBOT-BUGS.md with the
  question, what it did, what it should do, severity; file each on adeeb111/MindBot.
- Commit on integration/mindbot-ask and push it. Don't merge it into dev-1.1.9: Adeeb decides that.

## Finish

```powershell
cd C:\Users\ahasa\AdeeboMeter
git checkout dev-1.1.9
.\build_exe.cmd
git add -A
git commit -m "PC test fixes for 1.1.9"
git push origin dev-1.1.9
```

Say in a few lines what passed, what failed and what was fixed. Clean up test copies, downloads and scratch files
on the PC afterwards.
