# Handover: PC tests for 1.1.9, and the Ask (MindBot) integration

Written 20 Dec 2026, **section C added 21 Dec**, for the session on Adeeb's PC (`C:\Users\ahasa\AdeeboMeter`).
Three jobs: **A** test what the cloud session built on 19-20 Dec on real Windows, **C** the same for 21 Dec (22 commits
after this file was first written: silent history, AI & Agents, Terminal additions, My Security, My Apps),
**B** bring the Ask pilot up to date and test it. Do A and C first, B last (B merges dev, so A and C's fixes go with it).
Fix what fails. Build once and test once at the end, then push. Delete this file when all three are done.

```
 dev-1.1.9 (Windows CI green at 3f0fdcc5)          integration/mindbot-ask (last touched 15 Dec)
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

## C. Real-PC checks for 21 Dec (cb0f8f52..HEAD)

The Linux self-test passes and Windows CI is green, but Mono can't paint these pages or call the Windows parts
(ConsentStore, netsh, Authenticode, RDP, WinRT data usage), so none of it has been seen working on a real PC.

```
 My PC ─ care, storage, health, doctor, procs, link, live     (My apps and Connections moved out)
 My Apps ─ apps (All apps) · passport · startup                (new section)
 My Security ─ secview (Overview) · conn · privacy · security (Checkup, the old page) · world   (new section)
 AI & Agents ─ ai     (now always on the bar)      History ─ changes · replay
```

Open any page with `AdeeboMeter.exe --view <id>`. Settings > History & data has **Watch my security** (on) and
**Pause recording**; Settings > Privacy & online lookups has **World threat snapshot** (off).

### C1. The bar and the moves

| # | What | How | Pass when |
|---|---|---|---|
| C1.1 | Saved bars | start with the user's existing settings.txt (not a fresh one) | My Apps and My Security appear right after My PC, once; nothing else on the bar moved or vanished |
| C1.2 | Every view | Settings > view: Everyday, Gamer, Engineer, Everything | each has My Apps and My Security; Engineer and Everything have AI & Agents |
| C1.3 | AI & Agents with no agent | a PC/user with no AI app or agent | the page is on the bar and says plainly there's nothing connected; no crash |
| C1.4 | My PC is lighter | My PC > PC Care | no Security tile; its Security link opens My Security |
| C1.5 | Old links | Home's "My Security" tile, a Fix-a-problem answer that pointed at Security, `open security` in the Terminal | each lands on the right page (Checkup for `security`) |
| C1.6 | Arabic | language Arabic, every new page | mirrored; numbers stay Latin digits; nothing clipped |

### C2. My Security (`--view secview`, `privacy`, `world`)

| # | What | How | Pass when |
|---|---|---|---|
| C2.1 | Ring and locks | Overview before and after running the Checkup once | "Not checked yet" with a Run button first; after, the 12-segment ring and 12 lock chips match the Checkup page |
| C2.2 | What changed | install any small app that starts with Windows, wait up to 15 min | "New start-up item: ..." appears (amber), also in History; "✓ Expected" hides it, "N marked expected - show them again" brings it back |
| C2.3 | First look is quiet | delete `secwatch.txt` (AdeeboMeter's data folder), restart | nothing is said for what was already there (ports, start-up, proxy, hosts) - only learnt |
| C2.4 | Listening port | run `python -m http.server 8000 --bind 0.0.0.0`, wait 5 min | "python is waiting for connections on port 8000"; `--bind 127.0.0.1` says nothing |
| C2.5 | Proxy and hosts | Settings > Proxy on with any address; add a line to hosts (admin editor - Adeeb does this, not the app) | each is said once within 15 min; undo both after |
| C2.6 | Camera and microphone | open the Camera app 1 min, then a call/voice recorder | Privacy: both cards fill in, the Today strips show the minutes, "using it now" while open; Overview's camera card too. On the work PC say if ConsentStore is blocked |
| C2.7 | Location | Privacy, last card | lists apps with their last use, or "No app on record" - nothing invented |
| C2.8 | Remote session | Remote Desktop into the PC from another one (or skip if not possible) | "Remote session" chip on Overview and a History line; it goes when back at the screen |
| C2.9 | Pause recording | tray > Pause recording for 1 hour | the chip "Recording paused until hh:mm - resume" shows; History adds nothing meanwhile; clicking the chip resumes |
| C2.10 | While you were away | leave the PC untouched 2 h+ (or sleep it, or shut down overnight - the 21 Dec fix starts from History's last minute) | one card: time away, data used, counts; Dismiss hides it; gone after 12 h |
| C2.11 | Before and after | Mark now, wait 30 min | the card compares internet/router delay, loss, CPU, memory with sensible numbers |
| C2.12 | This PC's checks | the three rows (Is this PC secure?, Unwanted programs, Browser extensions) | each runs on click and shows its kept answer after |
| C2.13 | World | Settings: World threat snapshot on, World > Refresh | **expected to fail until Adeeb redeploys the Live worker and adds its `RADAR_TOKEN` secret** - then it must say "not set up on the Live service yet", never crash. After the redeploy: map shades, your country outlined, Aimed at / Comes from switch, top 5 |
| C2.14 | Flaws this week | World, last card, with Security lists on | rows say On this PC - update it / updated since / Not on this PC, and are true for installed apps |
| C2.15 | Wi-Fi | connected Wi-Fi, 15 min | nothing said for a normal WPA2/WPA3 network (the downgrade warning is only for the same name getting weaker) |
| C2.16 | Signer | leave it running a day with normal app updates | no false "publisher changed" lines after ordinary updates (Chrome, Teams, Edge) |

### C3. My Apps (`--view apps`, `passport`, `startup`)

| # | What | How | Pass when |
|---|---|---|---|
| C3.1 | All apps summary | open All apps | four tiles: Installed (and seen this week), On disk, "Not seen running yet - watching since ..." (sessions are new, under 85 days), Worth a look |
| C3.2 | New sorts | Last used, Internet use, CPU | the number and bar on each row follow the sort; an app running now says "now"/today, not "not seen running" |
| C3.3 | Passport from everywhere | open a passport from: All apps (row > Passport), Connections (click the app's name), What's running (Passport ›), My Internet > Data by app (a row), Privacy (an app), Start-up (a row) | each opens the right app; a process that isn't an installed app (svchost) says it isn't in the list |
| C3.4 | Passport content | Chrome, Teams, OneDrive, something unsigned | publisher/signature true; CPU, memory, data, disk tiles plausible; crashes count matches Reliability Monitor roughly; History lines name the app |
| C3.5 | Start-up page | | every item Task Manager > Startup apps shows; signed-by right; Startup-folder shortcuts don't say "file not found"; "Windows' setting ›" opens Startup apps |
| C3.6 | Speed and memory | All apps on a PC with 150+ apps | summary fills within ~10 s; AdeeboMeter stays under 99 MB (target 64) |

### C4. History, agents and the Terminal (19-21 Dec work not in A)

| # | What | How | Pass when |
|---|---|---|---|
| C4.1 | History page | `--view changes` after a day of use | major/minor lines, daily summary, sessions of games/calls/AI apps, part swaps, network fingerprints - each true for this PC |
| C4.2 | Flight recorder | `--view replay` after a dropout | the minutes around it replay; the file stays small (a few MB a day) |
| C4.3 | History keep settings | Settings > History & data: keep time, the 150 MB cap | the size shown matches the folder; lowering the cap trims |
| C4.4 | AI & Agents | with Claude desktop / an MCP agent connected, ask it two questions | the agent shows with its processes, history and "1 agent hour"; questions are shared fairly between assistants |
| C4.5 | Terminal `am` | `am help`, `am <Tab>`, `am security_events hours=48`, `am privacy_log`, `am away_summary`, `am app_passport app=chrome`, `am world_snapshot`, `am catalog \| jq length` | each answers JSON; Tab offers the questions; catalog length = number of questions |
| C4.6 | Terminal new commands | `capture start` / `capture summary` / `capture stop` (Wireshark installed), `replay`, `worldoutages` | each works and stops by itself at its limit |
| C4.7 | Command line | `AdeeboMeter.exe --tool app_passport app=chrome` with the app running | the running copy answers; with it closed, a plain message |
| C4.8 | MCP | an agent asks security_events, app_passport, away_summary | answered, read-only; nothing changed on the PC |

Record results by ticking PLAN-1.1.9.md (add a "21 Dec checks" block if there isn't one), not in a new file.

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
git commit -m "PC test fixes for 1.1.9 (A and C)"
git push origin dev-1.1.9
```

Say in a few lines what passed, what failed and what was fixed. Clean up test copies, downloads and scratch files
on the PC afterwards.
