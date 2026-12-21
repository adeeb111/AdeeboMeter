# AdeeboMeter 1.1.9 - plan

Started 6 Dec 2026, after 1.1.8 shipped. Branch: **dev-1.1.9**.

## To fix
- [x] **Terminal (AdeeboShell): "--------" like marks show up when you type something** (Adeeb, 6 Dec, 1.1.8).
  **21 Dec, found on the real PC:** only with the Terminal focused. The caret blink repaints the input row alone, and
  `OnPaint` filled the background with anti-aliasing on - the fill's top edge came out half-covered, a 1 px grey line across
  the whole terminal (135,138,144 on 16,22,33). The background is now filled with anti-aliasing off; checked with focus and
  a blinking caret for 12 s - no line.
  14 Dec: his screenshot shows a full-width line between the output and the prompt. Fixed on suspicion, not reproduced: the
  rows can no longer paint into the window bar (clipped below it), and the caret repaint starts at its own row (it began 2 px
  higher, cutting the row above). Waiting for his look on the real PC.
  Not reproduced yet - needs a screenshot, or what was typed and whether the marks show while typing or after Enter.
  - Looked at so far: the page is clean before typing (1.1.8, 125% scale, English, light theme). No code prints a dashed
    line while you type; only some commands' output has dashes (`diff`, the ping summary, the certificate output).
  - The input line repainted on its own (what the cursor blink does) matched a full repaint off-screen, Cascadia Mono and
    Consolas, with the window not focused. Not tested: the focused cursor (the green block and its glow), real key presses,
    and the website's Terminal playground (`docs/shell.html`).
  - Code: `src/Ui/TermView.cs` (`OnPaint`, `InvalidateCaret`), `src/Ui/FullView.Shell.cs` (`ShChar`).
  - Add a self-test check with the fix.

## Weekly drive check (designed and built 14 Dec)
One slow scan per drive, kept on disk, used in many places. The pages always show the last finished check.

### When and how
- [x] **Weekly by default**, only when the PC has been idle about 5 minutes, on mains power, no game or full-screen app,
  Battery saver off. Settings switch "Check my drives every week while the PC is idle" (on by default, `Cfg.Known`).
- [x] **Scan now** by hand: starts at once, no 10-minute limit, a Stop button; a stopped scan is picked up by the next one.
- [x] Top of My storage: "Checked 3 days ago · next check in about 4 days [Scan now]"; while running
  "Checking C: · 41% [Stop]" with a bar, saying the old check is shown until it's done.
- [x] One drive at a time, C: first. USB and network drives skipped.

### Staying light (must hold at 10 million files)
- [x] One thread, Windows background mode (`THREAD_MODE_BACKGROUND_BEGIN`: low CPU, disk and memory priority, no admin).
- [x] Batches with sleeps. Weekly: about 2-3% CPU on average, pauses when the PC is used, the CPU is over 20% or a disk
  is busy (disk: over 80% busy, from the sampler). Scan now: about 10%, slows down instead of pausing; half speed on battery. Both pause for games/full screen.
- [x] Memory stays inside the app's limit (99 MB): the walk streams (files are added to their folder's total and
  forgotten); near 85 MB it keeps fewer folder levels; past that it stops cleanly and keeps the old check.
- [x] **Resume**: each finished folder 1-2 levels down is saved to `storage-<drive>.partial`; after sleep, restart or reboot
  the walk skips finished folders. The new check is written to its own file and swapped in only when complete.
- [x] A drive that took over an hour is checked every week anyway, never more often.
- [x] Never: reading the disk's file table or the change journal (both need admin), skipping folders by their date
  (a file growing doesn't change it).
- [x] Self-test: a walk stopped part-way goes on to the same totals; what a walk keeps is the same with 6x the files; paced at
  1.5 it stays under half the PC. (Not millions of real files - too slow for the self-test; memory is bounded by design.)

### Cloud (never download anything)
- [x] Online-only files (`RECALL_ON_DATA_ACCESS`, `OFFLINE`) are counted as cloud, never opened - already true.
- [x] **New:** never go inside online-only folders (`RECALL_ON_OPEN`, 0x40000) - walking them makes the cloud app fetch the
  list from the internet. Count them as "in the cloud, not listed".
- [x] **New:** only walk real local disks (NTFS/ReFS). Cloud drive letters (Google Drive's G: and similar) get a dashed chip
  "in the cloud, not checked", no Scan button. Confirm how Google Drive shows up on Adeeb's PC before relying on the rule.
- [x] "In the cloud" card: per cloud folder (OneDrive, Dropbox...), only-in-cloud size and "kept on this PC" (real space)
  with an Open button.
- [x] **One shared check for every feature that opens files** (Ask, hash tools, Doctor...): skip anything online-only unless
  the user opened that exact file. Fix at the source, not per feature. Same rule goes into MINDBOT-BUGS.md for the
  MindBot host (the AdeeboAsk pilot downloaded a whole cloud folder and crashed the PC).
  Done on dev-1.1.9: `Storage.OnlineOnly(path)`, used by the walk and the Gamer's library read - the only features that read
  files on their own. The AdeeboAsk bridge gives MindBot no files at all, so the crash came from a host that reads documents
  (PDFBrick): MINDBOT-BUGS.md B25, as a patch for `integration/mindbot-ask` (applied from the PC session).

### What the check shows
- [x] **History per drive**: date, used space, top ~200 folder sizes (a few KB per check). Scan now counts too.
- [x] **When C: fills up**: past checks + dashed forecast; needs 2+ checks, quiet until then.
- [x] **What grew this week**: folders up (amber) and down (green), against the previous check.
- [x] **Leftovers from removed apps** ("probably"): AppData / Program Files folders no installed app matches.
  Open folder + "Not a leftover" (hides a wrong guess for good). Never deletes.
- [x] **Biggest folders** on the drive (top 10, bars).
- [x] **Code folders** (node_modules, .venv... count + largest) - only when over 1 GB. **Games and virtual machines**.
- [x] **My apps reads every drive's check**: real sizes for apps on D: (a `D:` tag); amber "+3.1 GB" when it grew.
- [x] Elsewhere: Home line only when a drive is over 85% full or fills within 3 months; Ctrl+K "My PC is slow" (drive free,
  "nearly full" when under 5 GB or 95%); one History line per check; Ctrl+K "what's eating my disk?".
- [x] Every new text in all 5 languages (no new tool, so no `examples.txt` entry); self-test checks for history, growth, leftovers.
- [ ] On Adeeb's PC: confirm OneDrive's "In the cloud" card and how Google Drive's letter shows (the log has a
  `drive check: G:\ "label" format` line per drive).

## Ready before you open it (19 Dec, Adeeb's design; built on a branch, waiting for his look)
```
 idle 5 min, plugged in, no game ──▶ soft run (SoftRun.cs, 5 min a day at most, oldest answer first)
                                        │ each answer kept as it finishes (ToolMemory)
        PC Care · Security · My Internet · Home ◀── open at once, with each answer's age
                                        └── Check again: the same checks, in front of you
```
- [x] Soft run: reads this PC only; stops when you come back; off, when away (default) or after an hour you pick; 2 / 5 / 10 minutes
- [x] Security opens with its answers: what needs you, who used the camera / mic / location, what protects you
- [x] New tools: full speed, weak charger, what woke this PC, headset in calls, camera and mic use, browser extensions
- [x] Walk my home (Lab) replaces the walk test on Your Wi-Fi: why a room is bad, before and after; old rooms carried over
- [x] Tools shown on PC Care and Internet traffic too; Home's "Something you may not know"
- [ ] On Adeeb's PC: USB 3 in a slow port, screen rate, the headset in a real call, the charger's meter, wake-ups, Walk my home in 3 rooms

## Data by app, and Home PC / Strict (19 Dec, Adeeb's go)
- [x] My Internet > Internet traffic, first card: data by app - today / 7 / 30 days, Windows' own counts (`AppBytes.cs`), asked when the
  page opens; nothing in the background, nothing kept, no admin. "new" = not seen in the 23 days before. No alert, no blocking
- [x] My PC > Security: Home PC / Strict - the same answers judged harder (`Security.Judge`), nothing checked again. Home PC is the
  default; other pages always go by it. Not a standard (no STIG / CIS), never called one
- [ ] On Adeeb's PC: the card fills in; what the row without a name is; 30 days really goes back 30; the work PC; the Store copy

## Terminal at work (14 Dec, from Adeeb's day with tech-support files under /mnt/c)
- [x] `allow <folder>` makes a folder writable (asked once, kept; `allow -r` takes it back); never a drive, Windows, Program
  Files, ProgramData, AppData or the user folder itself; same link and name checks as /data
- [x] `where`: an emulated shell, here = which real folder, writable or not, what can be written, how Windows paths map
- [x] A copied prompt (user@host:~$, [x]$, PS C:\>, C:\>, A:node#, $) or a placeholder (..., <file>) isn't run: says why and
  puts the cleaned line back (a block: shown again, Enter runs it)
- [x] "no such file / folder" lists close names; Tab puts a name with a space in quotes
- [x] `peek <pattern> <file>` (grep -n -i -C 2 -m 50, any size); `redact` masks passwords, keys, communities, hashes; the file is
  never changed
- [x] Redirects: the place is checked before the command runs; the file is written when it ends - a failed command with nothing
  to say leaves no empty file (and `sort f > f` works)
- [x] Line numbers on the right for each command's output (`numbers off` hides them); plain output coloured (errors red,
  warnings amber, good words green, addresses cyan, times purple, sizes blue); grep's matches stand out
- [ ] Toposhell's /data and layout differences: that's the Topogram repo, not this one

## 21 Dec checks (real PC, HANDOVER-PC-TEST.md sections A and C)
Passed:
- [x] A1 Terminal marks - found and fixed (see To fix, first item)
- [x] A5 Data by app - the card fills in; Today / 7 days / 30 days; the row with no name is "Windows doesn't say which app"
- [x] C1.4 PC Care has no Security tile; its Security link is there
- [x] C2.1 Overview ring and 12 lock chips match the Checkup
- [x] C2.2 a new start-up item (a test Run entry) - "New start-up item: ..." within a minute, with "Expected"
- [x] C2.4 python on 0.0.0.0:8000 is said; on 127.0.0.1:8001 nothing is said
- [x] C2.7 Location lists apps with their last use (system ones too: svchost, dasHost - Windows' own record)
- [x] C2.13 World without the setting: "No snapshot yet" and a way to turn it on, no crash
- [x] C3.3/C3.4 passport over --tool: Edge, Chrome (signer, data, crashes); svchost "No installed app called"
- [x] C4.5/C4.7/C4.8 --tool security_events, privacy_log, away_summary, app_passport, world_snapshot answer JSON
  (with Settings > AI assistants on; off, the plain message)
Found and fixed:
- [x] Signatures: WinVerifyTrust was declared with "[MarshalAs(LPStruct)] ref Guid" - every file came back "provider
  unknown", so every signed program (Edge, Teams, DU Meter...) read "no signature" in All apps, Passport and Start-up,
  "publisher changed" could never fire, and Signed.By refused everything
- [x] Start-up: the signer was looked up by the bare file name - every item said "file not found"; ASUS pads its Run value
  with NULs ("Program")
- [x] All apps: "Installed 73" above "68 apps"; "0 seen running this week" with Edge running (a session needs 10% CPU or
  300 MB) - the tiles count the list's apps, running now counts; the Last used bars were all full
- [x] Passport: Edge "not in Windows' count" when the traffic card hadn't been opened yet; "not seen running" while running
- [x] History: "Drive G: is getting full" (Google Drive's letter reports C:'s space), and each drive line again on every
  start of the app (17 times in a day) - now once a day per drive and level
- [x] History: "claude updated: 19.39161.4 -> 2.1.353.0" - Claude desktop and Claude Code are both claude.exe; versions are
  now kept per product
- [x] Checkup "3 things to fix" / ring "2 to fix · 11 worth a look" / Overview "Nothing to look at" - one count now
- [x] Overview "What changed": the text ran into "✓ Expected"
- [x] Arabic: the side bar cut "AI & Agents" - shorter text
- [x] World: 60-120 ms a paint and a 2.3 s freeze (self-test FAIL "pages draw fast") - your country's outline goes into
  the kept map picture, and the picture is copied pixel for pixel instead of resampled
Still open:
- [x] B, the Ask pilot (automated: --askbench, 21 Dec): dev merged into integration/mindbot-ask, MindBot pinned to main
  9614ea6, two bench runs and the 20 questions; fixed there: the Memory map unstyled, a double Approve that ran nothing,
  "PC's maxed out" at 49% CPU, disk questions under two problems. Results in PILOT-MINDBOT-ASK.md, MindBot bugs B25-B26
  (MindBot#8, #9). Left for hands: Run after 1 s and Esc on the strip, Ctrl+K into Ask, Memory undo; Ask has no on/off yet
- [x] C1.6 Arabic: the bodies of My Security (Overview, Privacy, World), Passport, Start-up and AI & Agents are mirrored
  (21 Dec, Adeeb: "mirror the new pages in Arabic too"). One place does it (FullView.Mirror.cs): the page paints through a
  flipped transform; text, the map and icons are drawn unflipped where the flip puts them; click areas flip with the page;
  English lines (tool output) keep their own direction; arrows turn. Self-test: "the new pages in Arabic"
- [ ] Not done here (need hands or other hardware): A2-A4, A6-A14, C2.3, C2.5, C2.6, C2.8-C2.11, C2.14-C2.16, C3.5 "Windows'
  setting" click, C3.6 150+ apps, C4.1-C4.4, C4.6

