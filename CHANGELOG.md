# Changelog

Facts only: what each version reads, shows and checks. Created by Adeeb Khan.

## 1.1.9 (not released yet)

Your PC. Your network. Human-readable. Agent-ready. Your apps, your security and your graphics card get their own pages, history builds itself quietly, and checks can run on their own.

### New
- My Apps (its own section): All apps lists every installed app with its install, data, cache and logs, last use, internet use and CPU. Passport is one app on one page: publisher and signature, hours used, memory, crashes, disk, internet data, camera and microphone use, start-up. Start-up lists what starts with Windows, who signed it and what is new. Nothing is changed.
- My Security (its own section): Overview, Connections, Privacy (camera, microphone and location this week), Checkup and World. It notices a new start-up item, a changed proxy or hosts file, an app waiting for connections, an app whose signature changed, a much larger upload than usual and Wi-Fi that got less secure. These go into History, never a pop-up. Settings > Watch my security turns it off. World's threat snapshot is off until you turn it on.
- AI & Agents: each AI app or agent on the PC with every process it started, its CPU, memory, graphics memory and connections, its sessions and crashes, and what it costs from the plan and power price you type. Reading token counts from Claude Code and Codex logs is off until you turn it on.
- GPU and Hardware (My PC): graphics card use per program, memory, and on NVIDIA cards temperature, power and clocks; the processor, memory sticks, disks, board and screens against what they are rated for, and what holds the PC back in one line.
- Find out why: one diagnosis that weighs the network, processor, memory, disk, graphics card, drivers and hardware errors together, and says how sure it is, what is less likely and what couldn't be read.
- History keeps itself: every event is marked major or minor, problems close together become one incident with a recording from 5 minutes before to 5 minutes after, and there is a daily summary. It also keeps app sessions, part swaps and wear, each network's normal and your provider's line quality per day. How long, how big and which kinds are in Settings > History & data; Pause recording stops it for an hour or until tomorrow.
- Flow (Terminal, and Toolbox > My checks): build a check from steps and let it run by hand, on a schedule or on an event such as the internet dropping or a lag spike. 11 ready-made flows, a limit on how often an event may run one, and every result kept 90 days or 200 MB. A flow that runs by itself uses only steps that change nothing.
- Data by app (My Internet): what each app used, from Windows' own counts, with an optional 30-day limit per app that History mentions at 80% and 100%.
- Pages ready before you open them: once a day, while the PC is idle, AdeeboMeter reads this PC for 5 minutes at most. Pages open with that answer and its age; Check again reads it live.
- Ask (pilot): a small chat window for questions about this PC. It runs here and sends nothing. Off from the start: one click turns it on, in the tray menu, in Settings > General, or when you type a question in the search (Ctrl+K).
- Lab > Walk my home: walk with a laptop and see which rooms have weak Wi-Fi.
- Six more PC checks (full speed, weak charger, what woke this PC, headset in calls, camera and microphone use, browser extensions) and one for slow AI on this PC. 254 tools in all.
- Easy to read text: Atkinson Hyperlegible, a type made for tired or weak eyes, in Settings > Text.
- For AI assistants: history, incidents, before and after, the graphics card, hardware, app passports and flows can be asked over MCP, from the Terminal (`am`) or with `AdeeboMeter.exe --tool`. Off until you turn it on.
- An assistant can now ask `capabilities` (what AdeeboMeter can answer), `what_happened` (any past time) and `diagnose`. Answers say how far to trust them and what wasn't measured. One setup path keeps working after an update, and adeebometer.com/agents.html explains the setup.
- My storage (My PC): what fills a drive, as a map you click into, and where space can come back - Downloads, the Recycle Bin, temp files, big files untouched for 6 months, and each app's install, cache and data. It deletes nothing and says what it can't see.
- Weekly drive check: each local drive is walked once a week - once a day while "Get the pages ready once a day" is on, as it is from the start - while the PC is idle and plugged in (one slow thread in Windows' background mode, paused while you use the PC, play, or the CPU or disk is busy), or at once with Scan now. A walk that stops goes on later from where it stopped. It never opens a file's contents, never goes inside a folder that's only in the cloud, and skips cloud drive letters. Settings > Background checks turns it off.
- From the checks: when a drive fills up (a chart and a date), what grew since the last check, cloud folders (only in the cloud vs kept on this PC), probable leftovers of removed apps (unchanged for 60 days; Open folder or Not a leftover), the biggest folders, code folders and games and virtual disks. My apps reads every drive's check and marks apps that grew; Home shows a line when a drive is nearly full or filling within 3 months; Ctrl+K answers "what's eating my disk?"; What's happened gets a line per check.
- My storage adds how old your files are, and counts games, virtual machines and code by what they're for. The apps moved to My Apps.
- History > What's happened: this PC and network's last 7 days - every notification as it was shown (and the ones Windows held back, with why), network events, restarts and who asked for them, updates installed, drives getting full. It replaces What changed; the same thing again within 3 hours folds into one line.
- Ctrl+K answers a question in English ("why is my internet slow?") from the live numbers and the normal for this network, and opens the checks that fit. Another language gets one plain line saying it only understands English.
- AI assistants: Settings > General > Home network for assistants (off) - until it's on, checks an assistant starts can't reach this PC or your home network.
- `--soak <minutes>` walks every page and writes a leak verdict; an hourly line in the log watches handles, GDI, threads and memory.
- Terminal at work: `allow <folder>` lets you write beside your files (asked once), `where` shows what's readable and writable and how Windows paths map, `peek` shows matches with line numbers, `redact` masks passwords and keys for sharing. A copied prompt or a placeholder is caught before it runs; a missing file lists close names; Tab quotes names with spaces. Output is coloured by what it is, grep's matches stand out, and each command's lines are numbered on the right.
- Terminal: `gpustat`, `hwinfo`, `diagnose`, `capture`, `replay` (an incident's recording) and `worldoutages`.

### Changed
- Security and Connections moved from My PC to My Security, and Security is now called Checkup. The Wi-Fi walk test moved to Lab.
- No more pop-ups, except the broker and kick-off reminders you set. Everything else is recorded, with a mark on the tray icon for a major event.
- The corner widget opens once for a problem that lasts 20 seconds, for a minute, then stays folded for at least 15 minutes.
- Network story moved from History to My Internet.

### Fixed
- Updating is safer: your newest settings always come along and an older copy is kept beside them, an AdeeboMeter.policy file is carried over, and the earlier version stays until the new one has run for 3 minutes. If an update fails, the earlier version starts again and the window says why.
- An AI assistant set up under 1.1.8 keeps working after the update: while AI assistants are on, the old path stays as a link to the new program.
- No hangs: live capture, WMI (10 s), DNS (5 s), stuck Toolbox tools (15 s), the Terminal's `read -t`, report printing, Sniff and the assistants' pipe all give up instead of freezing the window; at most 16 stuck name lookups and 8 stuck checks.
- Lighter: a covered window drops to the slow pace, fewer process lists, and repaints only what changed (verdict strip, connection rows, the corner while the mouse rests, the editor caret).
- Security: settings can't be slipped in through a line break; tshark reads packets at low integrity; helper processes are capped at 1.5 GB; the assistants' approval card waits 1 s before Yes works; a remembered phone is forgotten after 30 days without a link; the phone link waits for a late message instead of dropping the session.
- Investigate's deadlines compared local time with UTC.
- Verdicts never read green on something unchecked: PC Care's Security needs its own check, a check that just failed shows, "All fine" and Home's PC line need the areas checked, Ask says "can't call it fine" when the router, names or loss aren't measured. Secrets in environment values are hidden by their shape, a settings import asks before turning on downloads or Terminal write folders, a Yes to an assistant after it was turned down does nothing, and Ctrl+K shows Ask and Investigate rows.
- The well-dry hunt's Mediums: checks that couldn't run are said instead of reading fine (What's wrong?, My PC is slow, the full checkup, the hotel, market and go-live checks, the Wi-Fi score, the VPN check, the ISP report, the health check, the security and DNS honesty rows on SERVFAIL); Ask understands "not slow" and judges steady numbers; assistants' quick questions no longer wait behind a long check, and a busy window never adds a pin later; My storage finds moved Known Folders, removable drives, another disk on the same letter, and what PC Care would really clear from Temp; Delete all saved history also forgets usage, normal and devices; a clock set back or forward no longer stalls saves or deletes history; settings imports ask before a view or preset turns checks back on.
- Something that wasn't measured is grey and says so, everywhere: dots, gauges, tiles, banners and the phone. A refused connection or an unresolved name is no longer counted as loss.
- Calculators, on the PC and on the phone page: bits and bytes read the same way everywhere, one strict reader for numbers and prices, "1 day a year" and "1 TB per quarter" read by their period, several fees add up, and long tons, dBW, 16x16 and 80+80 MHz are understood or refused by name.
- Website: the phone page's calculators match the PC, the Microsoft Store button shows in French, Spanish, Arabic and Bengali, and tables and long links no longer run off a phone's screen.
- My storage: hard links counted once, sparse and compressed files at their size on disk, long paths.
- "X uses the most" names a program only after a real reading, and only when it explains a fair share of the load. Windows' own parts are called by a plain name and never something to close.
- An app's memory is the figure Task Manager shows, the same on every page; it used to be counted two to three times too high.
- A wrong clock can't delete history or invent an outage any more: until the date is believable, nothing is deleted by age.
- Hotel and café sign-in pages, a VPN that drops for a moment and a PC that slept are told apart from a real outage.
- A portable copy on a stick that can't be written to no longer writes into the installed copy's data.
- Numbers that can be read two ways ("5.000", "50,45") are asked about instead of guessed, on the PC and on the phone page.
- The top bar fits in every language, and an update no longer finds the old copy still closing.
- One judge behind the diagnosis: Home, the phone, Ask, What's wrong?, The internet is slow, It felt slow and Find out why take their verdict from the same rules. A fault that comes and goes is called that, with the count, and the headline stays steady.
- One address that doesn't answer isn't an outage any more: a second one is asked before the internet is blamed.
- The Toolbox's certificate and port tools say what is really wrong: an expired certificate, a wrong name, an unknown issuer, a refused port or no answer.
- The provider report no longer calls a strained PC healthy, and lists slow spells apart from outages. The PC report includes apps with known flaws.
- The processor has one base speed and one reason for being held back on the pages and reports. "Memory is full" needs memory that has really run out.
- Ask and Ctrl+K answer for the day, app and measure in the question, or say what they can't do. A time AdeeboMeter wasn't running is "not recorded", never "no problems".
- About 190 texts reworded in plainer words, and about 2,100 Arabic and 1,560 Chinese texts corrected.
- Phone page: Back returns to the screen before, typed numbers stay, and an old tab says which day its result is from.

## 1.1.8 (2026-12-06)

Where the internet goes, how sure each answer is, and a PC that's looked after: My Internet on a world map, Confirmed or Likely on every verdict, PC Care in eight areas, a security check, AI assistants that can ask AdeeboMeter (off unless you turn them on), and a full test of 1.1.7 on a real Windows PC. Every fix has a self-test check; 204 checks pass on Windows.

### New
- My Internet: who this PC talks to, on a shared world map - apps, countries, encrypted share, IPv6 share and the busiest addresses. Tabs: Internet traffic, Where's the break? (every layer, PC to the internet), World outages (last 24 hours, compared with your own connections) and Check a destination (TCP, TLS and HTTP cards that say what they saw).
- Network Lab: your path on the same world map - paste an address and see it travel, with about 25 main undersea cables, your provider's upstreams, peers and exchanges, the VPN exit, and satellite links (Starlink, Amazon Leo, geostationary by delay) drawn as dish, satellite and far end instead of a fake line on the ground.
- Confirmed or Likely: every network verdict says how sure it is and what it rests on.
- PC Care in eight areas (Storage, Speed, Battery and sleep, Devices, Windows, Stability, Security, Start-up), each from the Toolbox's own tools, with kept answers on every page and Ready cards. New rules and checkups, start-up, blue-screen and printer tools, and "did the fix work".
- Is this PC secure? (My PC > Security): Windows' locks, missing Windows fixes, apps on CISA's actively-exploited list and certificate reminders. It never says "secure" - it says nothing risky was found, or which parts weren't checked.
- AI assistants (Settings > General > AI assistants): an assistant on this PC, such as Claude Desktop, can ask AdeeboMeter through `AdeeboMeter.exe --mcp`. Four levels - Off (the default), Look, Look and run checks, Act - and acting asks first, in the window or a pop-up you choose. Only your Windows user, never from the network, no port and no admin rights. Limits: 30 questions a minute, 3 heavy checks per 10 minutes, one check at a time.
- Settings > General > Text: AdeeboMeter's own type (Barlow) or Windows' (Segoe UI).
- The website's home page: "Check something now" - tools you can use right on the site.
- Terminal: pasted Windows paths keep their backslashes, `cd` into a folder with spaces, and `/home/<your name>` works.

### Fixed
- The 1.1.7 test on a real Windows PC and four review rounds (hunters17: 201 findings, 108 of them Low): release blockers, security, wrong answers, speed, translations, website and release machinery, each checked in the code before it was changed.
- Languages: English -> Bangla, Arabic or Chinese -> English puts AdeeboMeter's type back on every page and button (fonts are kept per screen scale and per script); captions already on screen change language at once, open side windows follow, and a settings import applies the language fully.
- Security: the AI-assistant pipe takes a second question while one is being answered, turns away the network and checks it's talking to your own AdeeboMeter; an imported settings file never gives an assistant more access; the approval card shows only the parsed destination. Also: an app-wide regex time limit, private-address checks when a site is reached (not only by name), size limits on every whole-file read, no silent HTTPS -> HTTP fallback in the speed test, CSV formula guard on every Unicode space, CodeQL scanning, and a signed zip.
- Wrong answers: "Delete all saved history" clears the Doctor's snapshots too; no "things got worse" on a healthy PC; PC Care never says fine when a tool is missing; no checkup speed test on a phone hotspot; Sports, the phone page, the security checkup and the Markets data (half days, the 2026 Shanghai calendar, old rates dated) say what's true.
- PC Care: the count, the bar and the tiles agree; tile lines are short and translated ("Needs 2 days of history", "Memory full - Windows is using the disk"); a memory-only warning calms down instead of staying red.
- Looks: no grey frames on tabs and chips, no ghost headers in the process list, the top line never overlaps in any language or scale, and long lines wrap.
- Lighter: busy-PC timing checks skip instead of failing, one Windows call for the process list, badges once a second, the memory trim off the window thread, unchanged quotes don't redraw Markets, and smaller pages (Terminal, Destination, switch port) redraw only what changed.
- Settings and Points: a junk file isn't taken as settings, a damaged one is recovered once from its backup, and only one AdeeboMeter starts.
- Website: the offline cache always finishes loading a page, 102 topics everywhere, the live page ignores a crafted link, and every comment after code is `/* */` (CI checks it with a real parser).

## 1.1.7 (2026-11-29)

Simpler for people who aren't network engineers, and more for the ones who are: plain names and a grouped sidebar, a welcome and four "Using AdeeboMeter" lessons, PC Care, Network Doctor, Flow, a deeper Terminal, a bigger Lab of its own, markets for 16 countries and Chinese - 242 tools - plus the fixes from a 244-finding QA round. From 1.1.7 the code is under the GNU GPL v3.

### New
- Simpler: AdeeboShell is now **Terminal**, AdeeboLab the **Lab** (Network Lab), Adeebo Points **Points**, and Time machine **History**. The sidebar groups pages by what people look for - Home, Check, My PC, History, Learn - with the Toolbox, the Terminal, the Lab and the view pages as their own entries (a saved bar gets the Terminal and the Lab once). Home has four ready-made buttons: Check my PC, Check my connection, Check a website, Report for my ISP. Each reading on Home says in plain words what it means; the engineer numbers sit behind *Extra numbers for engineers*. The wordiest descriptions are cut to one or two sentences.
- Welcome: new installs get four short cards after setup (what it does, getting around, changing things, when something's wrong), each with Skip. Settings › General › Welcome cards brings them back. Learn starts with four "Using AdeeboMeter" lessons, in the app and on the website.
- PC Care (My PC, first page): eight cards that run the Toolbox's own PC tools when the page opens - Quick tidy, Windows Update, drivers and devices, crashes and hangs, disk, memory/disk/heat, battery, adware and unwanted programs. Quick fixes without admin rights: clean temp files a week old (it asks first), flush DNS, restart Explorer, reset the Store cache, and Windows' own pages for startup apps, uninstalling and a Security scan. Startup entries are changed only with Windows' own switches.
- Check my PC (Toolbox › The PC, and Home): one verdict on this PC - what's inside, what holds it back, power plan, startup, disk health and SSD life, battery wear, crashes and failed services, what changed in 14 days. Every row opens the tool that digs deeper.
- Network Doctor (My PC): what changed on this PC - Windows updates, drivers, new hardware, restarts and crashes, and a small daily snapshot of adapters, routes, DNS, proxy, hosts file, firewall profiles, apps, services, startup items and scheduled tasks - lined up with how each day went. It names one suspect with its evidence ("a suspect, not proof"), or says there isn't one. 30 days kept, only with History on.
- Flow (Terminal's second tab): build a check from blocks (Tool, Say, Wait, Repeat, For each, If it works, Set, Note) with the script beside it; editing either one changes the other. Run goes through the Terminal's own fence.
- Terminal, deeper Linux: `sort -h -V -c -R` and real `-k` keys, `find -exec -size -mtime -empty`, `xargs -n -I -0`, `grep -A -B -C -m -x -P -L`, `tac paste column fold comm diff split expr bc numfmt xxd od file cal` and a small `jq`, brace expansion, `[[ ]]` with `=~`, and here-documents. Fixed: `ping -c`, `dig +short`, `netstat -r`, `hostname -I`, `date -u`, `who`.
- Lab: Break it has eight faults (firewall rule and duplex mismatch are new), each with what you'd notice and the tool that catches it. Also 8 scored Challenges, a Multicast theater (IGMP and PIM joins and prunes) and a Cellular scene (attach, data session, GTP tunnel, four ways to break it). People who had Learn's Labs tick from the six faults of 1.1.6 keep it.
- New PC tools, read-only and without admin rights: the DLLs a program needs, handle and GDI counts with growth, environment variables and PATH, the USB tree with each device's power against its port's budget, PCIe links and a calculator, SSD endurance, disk latency per disk, monitor EDIDs, and battery capacity history.
- Your market: Markets follows a country - 16 built in (Canada, United States, United Kingdom, Bangladesh, France, Mexico, Spain, Saudi Arabia, China, Germany, Japan, India, Brazil, Nigeria, Australia, Sweden) or Custom market. It is picked from the Windows region and changed on the Markets page or in Settings. Every rate is shown in your own currency. Your exchange's hours and holidays are worked out by rule, or from a published table; where neither exists the page says "not checked". Your index comes first, and the football leagues follow the country. Companies are shown as cards. The company picker has local names for India, Brazil, Australia and Sweden: share prices outside the US need a paid plan from the quote service.
- Sports is its own view and can be hidden; a team removed with × can be brought back with Undo for a few seconds.
- Chinese (Simplified): the app, the website and the phone page, on par with the other four languages.
- Dates and times follow your Windows region. The text stays sharp after a screen-scale change, because the app follows each screen's scale itself.
- Settings › General › Updates: Check now.
- Website: phone visitors get "Send it to my PC" (share sheet, mail, calendar reminder or adeebometer.com/get). A checkup runs in any browser (/check, six languages): delay, jitter, speed, delay while busy, DNS and IPv6, and it says plainly what a browser can't see. There are browser Terminal and Lab playgrounds (English) and illustrated blog cards.
- License: the GNU GPL v3 from 1.1.7; 1.1.6 and earlier stay MIT. The name and logo stay Adeeb Khan's ([NAME-AND-LOGO.md](NAME-AND-LOGO.md)).

### Fixed
- The 1.1.7 QA round: 244 findings, each checked in the code before it was changed. The fixes cover core pages, Terminal and Flow, markets and data, translations, Network Lab and the corner widget, the phone page, the website and speed.
- Terminal and Flow: depth caps, regex timeouts, temporary files kept inside /data (never through a link), memory guards, `elif` in Flow, and Flow saves checked by the fence.
- Translations: about 300 new lines in all five languages. Progress lines, the felt-slow and Windows Update verdicts, the roast and the import texts are now translated. A language switch keeps the phone's live session.
- Markets and the widget: holiday-aware fetching, no tile for your own currency, honest currency tiles, early closes in London, Sydney and Madrid, and cross rates for keyless currencies. A sports league that fails keeps today's games.
- ISP report: loss inside a VPN tunnel is never blamed on the provider. The short message is in the app's language, and the full detail stays for their network team.
- PC Care and the Doctor: a failed check is never "fine", link-speed wobble is ignored, and failed log reads are said.
- Lighter: the Classic tab row is one window; countdowns, live cards and Outlook repaint only what changed; the memory trim is quieter (99 MB budget); timers are disposed.
- Website: the four "Using AdeeboMeter" lessons are on the site; 242 tools everywhere; each language has its own manifest; the offline cache never hangs; the Terminal and Lab playgrounds carry the site bar; the Games tile and page say the games are in English.
- Hunters15 (the last check on 1.1.6): the widget can't be taken over mid-drag, one pop-up style, prices and companies, the ISP report, the website, the tester script and the relay.
- Not in 1.1.7, by decision: voice packs for the website in Spanish, Arabic and Bengali; a translated Hall of Fame card; a translated 404 page. The Games quiz and order games stay English and are marked "English" on the translated sites.

## 1.1.6 (2026-11-24)

Speaks five languages, a keyboard shell, AdeeboLab, newspaper pages for Markets, Sports and Outlook, a Gamer HUD and a calmer Home - 232 tools in six Toolbox sections - plus the fixes from two bug hunts, a security hunt and a shell review.

### New
- Languages: the whole app in French (Canada), Spanish, Arabic (right to left) and Bengali. The globe button beside VIEW opens a card with each language and a preview; Restart finishes the switch. The buddy's personas speak Spanish, Arabic and Bengali too (French personas still speak English).
- AdeeboShell: the app from the keyboard, Linux style. Every Toolbox tool is a command with the same checks and answers; pages are folders; ls, cd, cat, grep, sed, awk, cut, tr, sort, xargs; pipes and redirects; variables, $( ), $(( )), if/for/while/until/case, functions with local, arrays; scripts with source and ./run.sh; parallel; jobs; nano and vim; iperf3 with its real flags; df, du, free, ps, top, uptime, lsblk, ip, ss and /proc as files. Nothing in it starts another program; a script's test traffic needs a --yes typed at the prompt.
- AdeeboLab: draw a network, see a packet's path, break one thing and watch where it fails - from your own LAN, path, Wi-Fi, phone or VPN.
- Home as a gateway: one verdict with the path, the four live numbers, watch warnings, big icon tiles, Toolbox by topic, and a NOW line (router, internet, Wi-Fi, PC load) on Streaming and Markets.
- Markets, Sports and Outlook as newspaper pages: any Bank of Canada currency, commodities, world exchange hours, stock movers once a day for everyone (or your own key at your own pace), live scores, your teams, the weather with your network's slow hours.
- Gamer Zone HUD: ping as a gauge with its grade, the last minute with spikes and losses, one verdict.
- Time machine: open any minute from a red result, a spike or a buffering dip; pin a minute and compare it with now.
- Learn: 8 new money lessons (orders, spread, market hours, dividends, P/E, bonds, volatility, crypto) - for learning, never advice.
- Hardware nerds: every part of the PC against its own ceiling, its own Toolbox section.
- Community: a small heart beside Settings - who makes it, the promises, and the ways to help.
- AdeeboShell is fenced to AdeeboMeter's own folder: it starts in `/` (pages, tools, data), never starts another program, and changes files only inside `/data` - your Windows folder and drives are read-only (no way out through a trailing dot or space, a junction, a symlink or a hard link). `open /data` shows that folder in File Explorer to paste scripts in; `home` goes back from anywhere; after every `cd` a hint says where you are and what to type next.
- Ready-made scripts in `/data/scripts`: network-check, system-check, destinations-check, wifi-check, call-check, isp-evidence, security-check and all-tools (plus health-check, five-at-a-time, every-tool); the shell's welcome shows the connection right now and every script with what it does. A script you delete stays deleted.
- AdeeboShell shows what it's doing: a passing status line while a command is quiet; `alltools` with [n/N], each tool's output as it comes and the time per tool; a scroll bar, scrollback that holds still while output arrives, and Copy all / Save log buttons.
- No silent waits: anything that takes 5 seconds or more - a Toolbox tool, Windows' Wi-Fi report, the health or security check, any Windows command or WMI query - shows in the footer with its seconds, and the note clears when it's done.
- The keyboard reaches everything: the arrow keys move across the window - from the sidebar into the page and back, along the header and the page's tab rows - as well as between a page's tiles.
- AdeeboLab: double-click (or F2) renames again; devices and text resize from a blue corner handle, like areas; dragging follows the pointer exactly and snaps on release (Shift: free); panning and zooming move only the picture, and the dot grid moves with it.
- The Theory of Everything PDF for 1.1.6, with slides on languages, AdeeboShell and its fence, AdeeboLab, and the keyboard.

### Fixed
- Bug hunt round 2 (216 findings), the security hunt (SEC-01..14), the 1.1.6 bug hunt carry-overs and the shell review (94 findings and both carry-overs).
- AdeeboLab deep check (42 findings): a lab file can no longer carry script into the lab window (the drawing is read whole and written back, never pasted in); Show my path no longer freezes the app; the CGNAT check says "can't tell" when only your router answers; CUBIC follows RFC 9438 (Reno-friendly growth, fast convergence) and random loss isn't capped; the buffer line, queue delay and your real download are drawn to the same scale as the simulation; bufferbloat rises smoothly; "Save a copy of all my diagrams"; the last edit is kept when the lab window closes; games shuffle and the Heist can't be won by one button.
- At logon, the first 45 seconds while Windows joins the network no longer show "Not connected" or log a false "No network connection".
- Smoother pages: narrower redraws, gliding scroll, no blinking on Every tool, a faster first paint, no freeze card after sleep or while dragging.
- Toolbox pictures play once, then rest for 50 s.
- From the 1.1.6 PC test: the newspaper masthead no longer runs into the laurels; badge names, the Connections count and the lab's cards are no longer cut off; Your Wi-Fi counts the seconds while Windows answers and retries instead of "Asking..." for good; every window that reaches the taskbar carries the AdeeboMeter icon; `lsblk` lists partitions on Intel RST RAID disks; `console`, `dnscmp` and `ntp` get example inputs; headings no longer run into their notes in shell text; drive letters read "C:, D:"; "1 sudden power-off"; disk busy never below 0%.
- Roast, the letter to your provider and the six-month review wait for a day of history (two hours graded a line F); Windows' evidence reads the DHCP lease's real end time.
- Shell review round 3: `test -w` and `ls -l` follow the /data rule; `open .` inside /data; `/DATA` and other capitalisations; `cat` on a page or tool entry; `readonly` enforced, `unset a[-1]`, `local` arrays, `local` inside `$( )`, `$(( ))` nesting capped; lsblk never lists a disk twice; scrollback keeps its place on resize; Copy and Save work inside nano, vim and less.
- Security recheck: the captive-portal test and the relay read a bounded amount; the phone link signs how many matching words it uses, so it can't be talked down to four (a phone now asks a 1.1.5 PC to update); the web inspector checks every redirect; "Open link" from the phone opens only a real web address; tokens, keys and passwords are masked in the shell's history and saved logs.
- Full-suite hunt: entering a football-data.org key no longer turns football off; IPv6 traceroute shows the right hop addresses; the checkup's speed test follows a data cap or Penny set later; the Picture menu's Bluetooth, Encrypt and Quick Share links are back; postponed and cancelled games are shown; a refused report is kept, not deleted; weather keeps humidity and wind across a restart; uploads over 850 Mb/s are measured; edits to speedservers.txt count at once; DNS answers A and AAAA together; one lost ping no longer understates the path MTU; a single failed DNS lookup is checked again before the headline turns red; a cable with no DHCP answer (169.254) says so; Break the Adeebo Award says 9 to win.
- Shell: `sed 's/a/b/; s/c/d/'`, `read` inside functions and `$( )`, grep's long options (unknown ones are an error), `head -n -5`, `rm` of a missing file, `sort -n`, `df path`, `find -name` case, `exit` in a pipeline, awk `exit` in END, and `xargs cd`.
- Sharper text: the letters are smooth again - ClearType in the windows, grey smoothing in the corner widget and saved pictures (the "fuller" stroke setting from 22 Nov made them jagged).
- Hunt round 6: the kick-off reminder works with the window closed and for every followed team; a router whose hardware address keeps flipping is noted once, then every 30 minutes with a count; a click on a balloon does what that balloon said; busy days keep their newest events; grade pills readable in light themes; the Toolbox counts all 232 tools; decimal commas in the money calculators (1,5 is 1.5); the phone's calculators match the PC's again; honest texts for the data a checkup uses (up to 500 MB), the Gamer preset and what leaves your PC (the phone's waiting room).
- Shell: `"$f"bak`, `"$d"/*.txt`, `[ab]` classes in file names, `"$@"` and `$*`, `${x:-two words}` and `${x:-${y}}`, `readonly` everywhere, and `sed '2s/a;b/c/'`.
- Hunt round 6, core: Wi-Fi roam/channel/signal notes at most every 5 minutes; a long slowdown no longer becomes "normal"; the router-latency jump detector starts from the network's best answers; networks told apart by Wi-Fi name when the router's hardware address can't be read (and what was learned moves over when it can); an internet that never answers says so instead of "All quiet"; game week stats weighted by real samples; Compare refuses runs with too few probes; two open games don't chop each other's sessions; an update that waits on your open dialog says so.
- Shell, round 6: $(( )) with 010, 0x1F, 2#101, & | ^ ~ << >>, ?: and ++ / += ; 1>&2; ~user; honest exit codes (basename, dirname, mkdir, touch, stat, which, unset, local, grep); ls -t -S -r, wc -L, head/tail -c, uniq -f -s and an output file, read's backslashes and last line, ${v/pat/[&]}, */file globs, every tr class, xargs quotes, seq fractions and -w, sleep 1m 30, cd -, awk nextfile, printf %e %g %u %.*s, sort -k2,2 with GNU's tie-break.
- Every build now checks for code hidden in comments, that the site's scripts parse and that the phone and PC agree; a release also runs the deep test.
- Connections by app: who this PC talks to, grouped by app and PID in one bar above the list; the ? beside a state explains it.
- The look, reviewed: Markets and Sports cards dark in a dark theme; pills, ticks and buttons readable in every theme (4.5:1 or better); Network story and the Gamer HUD as calm cards; one set of corners on the PC, the site and the phone; whole-pixel text, never under 12 px.
- Weather: your own place-search and forecast servers, named in the privacy line; a bad server name is said, Cancel puts the old ones back.
- First-run setup resumes at the same question if the window closed halfway.
- Site and phone: the More menu carries How it works, Learn and Blog on narrow screens; the phone's privacy line is on Home too; the phone's Bengali is complete, and the measure buttons and pairing steps follow your language.
- From a result on What's wrong?: open it as a script in AdeeboShell, or as your network in AdeeboLab.
- 24 Nov, final review: "What's wrong?" buttons work in every language; memory budget 99 MB; the replay bonus is +2; the language button is back at the top of the window, and every page of the site has the language picker at the top (a picked language is remembered, a visited one isn't); AdeeboShell leaves with Esc, Ctrl+Tab or Shift+Tab, never follows a broken link out of /data, masks secrets in every echo, keeps the scrollback on Ctrl+L and keeps a line typed while a command runs; dialogs and the install card fit small screens at 200%; the phone's calculators read 1,5 as one and a half, like the PC's.
- 24 Nov, release gate: the widget is moved by resting on it for 2.5 s or by tray › Move widget - "hold Ctrl" is gone, because telling Ctrl alone from Ctrl+C meant watching every key and Windows Defender's machine-learning check flagged that build (Trojan:Win32/Bearfoos.A!ml, a false alarm); the keyboard is never watched. The widget brightens only after a short rest (Settings › Widget › Hover wait, 0.8 s), shows one quiet hint line at its foot that stays put for the whole hover, passes a right-click's press and release, the wheel and a tap to the app underneath, and a finger tap on the unlocked widget opens AdeeboMeter. A new ISP report: the answer and the five stops on page one, the message to paste, hop by hop, lost probes stop by stop, when it happens. The weather shows a moon at night. Small question boxes wrap their text. A tester script (Run-AdeeboMeterTests.ps1) checks Defender, the self-test, every widget style and a live widget run. The website: one site bar on every page (Home, Learn, Blog, Games, Live, More, day/night, Download), a download window instead of GitHub's page, the blog and guides rewritten around the same five stops, the feature pages showing the real widget; the relay's rate-limit store is in place.
- 24 Nov, last round: Markets › Overview has a Companies desk - pick from groups of big names or search, Follow them, put up to four on the widget (private companies are marked); quotes come from your own free key at Financial Modeling Prep, Finnhub or Twelve Data, tried in turn, and a key is checked before it's saved. One pop-up style for every question box (card colours, dark title bar, one blue OK). The language button is calm, like the website's. The Trading card and the key box no longer overlap. Hunters round 14: only a real button release on the widget opens AdeeboMeter; `cp` says which linked folders it skipped. The website's widget pictures are the app's own at 2x, and the Gamer, Streaming and Markets pages show the real full window.

## 1.1.5 (2026-11-17)

A Gamer Zone, a Report for my ISP, the packet journey, Labs, file encryption and keys, a network engineer pack, Examples on every tool, Adeebo Points, French (preview), the Microsoft Store and Windows on ARM - 158 tools in all, five Toolbox sections - plus the fixes from three outside reviews.

### New: Your phone, in one place - and code signing
- Code-signed: AdeeboMeter.exe is signed by "Open Source Developer MdAhasanul Adeeb Khan" (Certum) and timestamped.
- Your phone page (sidebar and the link button on the top line): link with a QR code, Allow / Remember / Accept a file
  answered on the page - never a pop-up - remembered phones, send a file, a link or the clipboard, and "Open it now" for
  a locked file and its code sent from the phone.
- Matching words: before you press Allow, the PC and the phone each show the same 4 words, worked out from both one-time
  keys and the QR code's secret and never sent. Different words, or none on your phone: it isn't your phone.
- Screen peek: the phone can ask for a still picture of any AdeeboMeter page, drawn out of sight on the PC (the window
  you're looking at never moves). Only AdeeboMeter's pages, never the rest of the screen; nothing is saved.
- The PC runs the phone's checks: 16 tools in "Run on your phone" (connection, speed, Wi-Fi safety, VPN leak, calls and
  NAT, port from outside, website from outside, DNS, email setup and more), with "To my phone" under results.
- Toolbox: Every tool - one index by question with Pinned (eight ready-made coloured buttons plus your own, up to 12),
  each tool's runs and points, SNMP's views in one row, and search grouped by question. Hardware nerds has its own section.
- Motion: the logo's needle sweeps when the window opens and breathes every 5 minutes; the buddy types its line (2 s at
  most). All of it off when Windows' "Show animations" is off.
- Phone app: in-app QR scanner (asks for the camera each time), Lock a file with Share and Send to PC, a status line like
  the PC's, smoother pages (no flicker while linked).
- Phone relay: rooms sleep while nobody's talking, and one address can open at most 6 rooms a minute.

### Fixed: QA round 2 (F001-F083)
- Closing a full window now stops and frees its timers and pictures - repeated opens no longer pile up GDI/USER objects or memory.
- Phone page: a broken link shows a message instead of a blank page; times are sent in UTC and shown in the phone's own time, with "the PC's clock is ahead" when it is; unknown values say "not measured" instead of a guess; Copy has a fallback and only says "Copied" when it worked; Save image only appears with a picture, and failed shares fall back to a download.
- Phone link: long results keep the start and end of a path and say how many rows were left out; advice travels with each row.
- Saving files: written to a temporary file first, then swapped in - a crash never leaves half a file; file names carry seconds.
- Board watching: "off" only stops; bad intervals and more than 16 hosts are reported; stopping mid-run logs nothing.
- Uptime uses a true median and never rounds to 100 % while failures exist; the certificate calendar keeps the port and counts days to the exact expiry.
- Server change tracker checks the port you asked for and never saves an outage as the new normal.
- Market-open and go-live checks count an unknown clock, upload or ingest host as a warning, not a pass.
- OBS link tolerates any spacing, checks each answer, and can be stopped.
- Addresses: [IPv6]:port and scheme default ports (https, ssh, rdp, rtmp...) are understood.
- Keyboard: under any picture, Ctrl+Shift+S opens Save picture, Ctrl+Shift+C copies it, Ctrl+Shift+Q opens it on your phone.
- Saved pictures are the same size whatever the window width; the footer never runs off the edge.
- draw.io: race diagrams keep the second timing as its own bar; pictures without a box-and-arrow form go in as an image you can place. JSON says when a picture has no data form.
- CSV uses Windows' list separator, so Excel splits it into columns in every region.
- Phone link: loss above 50 % keeps its size (63 % and 100 % no longer look the same).

### Fixed: tester audit, round 1
- Sidebar: with many tabs on a short screen or at 150-200 % scaling, rows get compact and the rest goes behind a "More... (n)" row - nothing is cut off.
- Toolbox search box never grows wider than the page (narrow windows, high scaling), on first show and on resize.
- Captive-portal check: the DNS lookup no longer holds a thread while Windows waits, and a retry joins the pending lookup.
- Leftover decrypt temp files: cleanup only removes our exact hidden .<id>.part names given as full paths.
- Sidebar icon cache is freed when the theme changes.
- Self-test: every Toolbox tool must belong to a question, and every question must show tools.

### Security: hardening pass
- CSV exports (and the ISP report's raw data) can't run formulas: a cell starting with = + - @ gets a leading apostrophe.
- Secret boxes (passwords, communities, shared secrets - now the OBS password too) never reach a picture, a phone link or an
  export, on top of never being shown, saved or logged.
- The phone page treats a link's content as text only (tested with script and image-handler payloads), caps long texts, and says
  that AdeeboMeter can't check who made a link.
- Files AdeeboMeter keeps (board watch list and log, server snapshots) and files you save are written whole, then swapped in.
- Self-test: hostile strings (script tags, quotes, formulas, ../, right-to-left overrides, nulls, 5,000 characters) go through
  every exit - report HTML, draw.io XML, JSON, CSV, phone links, file names - and fail the test if any guard leaks.
- The code check also fails on deserializers that run code and on shell command lines.

### New: philosophers for the companion
- Four new buddy personas, our own lines in each style (never invented quotes): Marcus Aurelius (Stoic), Aristotle, Taoist (Laozi)
  and Confucius - "The delay lies beyond your router - not yours to carry."
- Words of comfort adds Marcus Aurelius, Aristotle, Taoism and Confucius: short passages from public-domain translations
  (Casaubon, Chase, Legge), word for word with their reference - in calm moments only, like the verses.

### New: for traders, server people and streamers
- Market-open check (GO / CAREFUL / HOLD): 10 timed connections to your broker (average, jitter, worst, lost), your clock against
  a time server (order and fill times), the router, this PC's traffic, updaters and sync apps - shown as a board of tiles.
- Service board: your hosts and ports (or your pinned sites), 5 timed handshakes each - racing lanes, the down ones named.
- Ready to stream? (go-live check): your measured upload against your bitrate, the safe bitrate (about 70% of the upload), what's
  already uploading, and the Twitch / YouTube / Kick ingest server's handshake time - bars with your bitrate as the line.
- What changed on my server? Each run keeps a snapshot - A/AAAA/MX/NS records, which of 10 common ports answer, the certificate
  (issuer, expiry, fingerprint), SSH and SMTP banners - and compares it with the last one; a timeline of every change, last 30 kept.
- Trading session tape: the broker all session from the Trading page's record - its answer time each minute, market open and
  close marked, every slow moment as a band coloured by who caused it (PC, Wi-Fi, home, provider, the broker).
- After-stream report: the same for a stream from the Streaming page - the download each minute, every drop and its cause.
- Service board can keep watching: a number of minutes in its second box re-checks the list that often while AdeeboMeter runs
  (3 handshakes each, in the background) and logs every check; "off" stops it.
- Uptime report: from that log, per host:port - % up, checks, p50 / p95 handshake time and the last time it was down (1-35 days).
- Certificate calendar: every site you watch (typed, pinned, on the board or checked for changes), sorted by days left, with
  the 30-day line - renewals that didn't happen show red.
- OBS link (why frames drop): reads OBS's own numbers through its WebSocket on this PC (OBS 28+, Tools > WebSocket Server
  Settings) - frames dropped by the network vs skipped by the encoder vs lagged by rendering, OBS's CPU, the bitrate it's
  sending - next to your upload, router and internet at that moment. The password isn't saved; it only asks, never changes OBS.
- New motto: Know what's wrong. Show anyone.

### New: take any picture with you - Save, Copy, phone, Bluetooth
- Under every tool picture: Save picture (PNG with a "made with AdeeboMeter" footer), Copy picture (paste into a chat or a mail),
  Open on my phone and Send by Bluetooth.
- Save picture ... offers four files: the picture (PNG); a draw.io / diagrams.net diagram (.drawio) where every actor, step,
  hop, lane and result row is its own box or arrow to move, restyle and annotate; the data as JSON (the picture's own data plus
  every row, for scripts and other tools); and CSV for Excel.
- Open on my phone: a QR code (now up to 858 bytes) carries that picture's own data - the packet exchange, the race, the path or
  the bars - plus the result rows. The phone redraws it at adeebometer.com/r with Copy, Share, Save image, Copy for AI and PDF.
  Works when this PC has no internet at all: the phone loads the page on its own data.
- Send by Bluetooth hands the picture to Windows' own Bluetooth sender, for another PC or an Android phone. AdeeboMeter itself
  still never listens.
- Android: Quick Share appears beside Send by Bluetooth when Google's Quick Share for Windows is installed (fast - Wi-Fi carries
  the file); Bluetooth and the QR say what to tap on Android (Accept, Downloads, Google Lens); the phone page adds Android tips.
- The phone pages get Copy for AI: the result as a ready question to paste into ChatGPT, Claude or Gemini.

### New: QR code opens your result on the phone
- The QR code now shows big in the tool itself (no extra click) and holds a link to adeebometer.com/r. Your result rides in the
  link after the # - the part browsers never send - so the site never sees it; the phone draws the page itself.
- On the phone: the verdict in plain words, This PC → Wi-Fi/cable → provider → DNS → internet, every number graded, the last internet
  checks and your router minute by minute (loss in red), what to do - and Send to my internet provider (a ready message), Share,
  Save as PDF, Copy, Email. Names, the Wi-Fi name and addresses are left out.

### New: Report for my ISP, with pictures
- Picture pages in front of the full table: the answer with what's already ruled out and what we ask the provider to check;
  the path hop by hop (whose stretch, usual vs worst time, loss red only where it starts and carries on); every probe of the run
  for the router, the provider's first hop and the destination; loss by hour of day; 7 days x 24 hours of rough minutes; two routes
  side by side; the message. One self-contained file - Print > Save as PDF keeps the pages.

### New: tool pictures (sixth wave) - over time, the PC, keys
- Timelines: what happened before it broke (the break red, the first suspect amber), updates and what came after, this week's
  changes, what a USB device did - a cursor walks them in order.
- Bars: the slowest hour of each day against your usual, best and worst hours to play, six months month by month, wake-ups by day,
  download time at your real speeds, what keeps growing, GPU per app, background jobs, certificates and their days left (30-day line).
- Gauges for memory, disk and heat; a forecast line that shows the day this month's data reaches your cap.
- Tiles for your month, failed services, Windows' own evidence, drivers and USB history, Bluetooth, the pre-match checklist.
- Keys as two halves (private stays, public travels - to your recipients, your CA, the clients that trust it); a file's fingerprint
  as colours; PEM vs DER, two certificate chains, before/after and two PCs side by side with the differences marked.
- Which game plays best right now races; the ISP report shows the three hops a provider cares about.

### New: tool pictures (fifth wave) - and wave 3's exchanges, from the whole result
- dig, DoH, DHCP, NTP, ARP and address conflicts, RADIUS/TACACS+ and HTTP timing now carry every value of the result: each record
  and TTL (signed or not), the DNS server DoH really uses, gateway and DNS from the lease plus IPv6, stratum and offset, each conflict
  with the other device's MAC, which share of a page load was biggest.
- Roads: who carries your traffic (a colour per network), the hop where the game delay starts, the way out vs the way back.
- Races: cloud regions, two DNS servers, with and without the VPN, a console's four legs.
- Staircases: how far a PC got joining the network, IPv6 readiness - the step it stopped on in red.
- Tiles: open ports, your sites, the doors open on this PC (open to the network vs this PC only), shares, Group Policies.
- Certificates, CSRs, PFX files and key matches as ID cards with a validity bar and today on it; what changed since a snapshot.
- Exchanges: routing protocols heard on the segment, your gateway, DNS hijack and VPN name rules, an ICMP message explained,
  finding the domain controller, the firewall and an app, where Windows looks first (hosts file).

### New: tool pictures (fourth wave) - every protocol, talking
- 50 more tools show their exchange packet by packet: mail and SMTP delivery, SSH banner, STUN and Teams NAT, LDAP, RDP, DHCP options,
  ICMP/UDP/TCP senders, HTTP requests, TWAMP, DSCP marks, Wake-on-LAN, proxy/PAC, VPN leaks, IPv6 ping and router adverts, mDNS/SSDP,
  NetBIOS names, clock and time source, hairpin NAT, 802.1X (EAPOL to RADIUS), UDP MTU, iperf3, HTTPS/certificates, RADIUS lab, and all 14 SNMP tools.
- Built from your result, not a template: the banner the server really sent, the address STUN saw, each 802.1X event in the order
  Windows logged it, every router that announced itself (the rogue one red), each SNMP value that came back, the leak outside the VPN,
  marked vs unmarked ping times, the proxy the PAC file chose. Before a run the same exchange shows how the protocol works.
- One-way protocols (syslog, traps, NetFlow) show that no answer comes - by design. The step that failed is red.

### New: tool pictures (third wave) - packets going back and forth
- Exchange pictures: each tool draws who talks to whom (PC, router, DNS, servers), and a packet travels each step in order, out and back.
  The packet in flight shows what it carries ("Discover · broadcast to everyone · UDP 68 → 67"). Sealed packets carry a padlock.
  Finished steps keep their label, detail and ms, and the next steps show faintly. The exchange loops from the start.
- dig and HTTP now animate too. New pictures: HTTP timing, DoH, DHCP (DORA), duplicate IP, ARP who-has, NTP, RADIUS, TACACS+.
- Races and queues: DNS race lanes (known vs new name), IPv4 vs IPv6, game server comparison, and bufferbloat
  (your pings queued behind big blocks while the line is full).
- Maps: game lag leg by leg, devices around the router (with an ARP ripple), sweep, the route fork (which road a packet takes, VPN or not),
  certificate chain, subnet overlap, disk space treemap, crashes, battery, hotel Wi-Fi checks.
- Only the picture redraws, and only while the window is active and Windows animations are on.

### New: one front door, side doors, cases and a report
- Front door: type a problem in your own words in the search box ("my Teams call keeps freezing", "netflix buffering") and it opens a case; tool names still open tools. Home has "What's going on?" chips and your recent cases.
- Side doors: "Investigate this ›" where something went wrong - Your week, a stream with dips, a broker day with slow moments, a failed tool result. The case starts with what AdeeboMeter recorded there.
- The case page: what, when and from where; how sure (very sure, fairly sure, likely, a first guess); the minutes around it from History (router, internet, Wi-Fi, lost replies); then the investigation - finding, what was observed with where each fact came from, not established, what to try.
- Make a report: a PDF through Windows' own Microsoft Print to PDF (no admin, nothing installed), or one HTML file where that printer is gone. Verdict, how sure, the path, the minutes, ruled out, not established, next steps and every observation. User, PC and Wi-Fi names left out; made on this PC, nothing sent.

### New: Learn › Money & investing
- Ten new topics, each with a picture and a check question: bull and bear markets, recession, inflation, compound growth, making money work for you, dips and corrections, emergency fund, money management (50/30/20), spreading the risk, fees and time. Learning only - made-up numbers, never advice.
- Game: Ten years of money - $6,000 a year to place before you know what the year brings; a bear market, a recession with a lost job, an inflation spike and surprise bills; a forced sale in a dip shows what an emergency fund prevents. You against a savings-only ghost and a panic-seller ghost.
- Game: Bull or bear? - six made-up headlines: bull, bear, correction, recession, inflation or noise.

### New: calculators you can see (Work it out)
- One value per box: numbers with a unit picker, choices as chips, counts with - and +, lists with + add - no more "2 4k, 1 call, 1 game" or "200, 60, 12, 2". Typing the old way still works behind the scenes (Copy, Save and Example are unchanged).
- Live: the result follows as you type (150 ms after the last key) - no Run button; only the picture and what's under it repaint.
- A picture for every calculator. Some move - only their own rectangle, only while you can see the window, never with Windows' animations off: LTE/5G and Wi-Fi (a radio sending lanes of parcels: lanes = antennas, lane width = bandwidth, parcel = bits a symbol), E1/T1 (a train of timeslots, one frame every 125 µs), your plan (what's busy filling the line), a file down the line, data in flight (BDP), jitter buffer, UPS, trading latency and game ticks. The rest are drawn still: link budget in dB steps, RAID disks, SLA year bar, storage and compound curves, VLSM block, bits, IPv6 split, stream and data shares.
- New - money and markets (the numbers only, not advice): currency converter (Bank of Canada rate, and what a bank's markup keeps), profit, loss and break-even with fees, position size from risk, average cost, compound growth, a fall and the rise to get back, is my connection fast enough to trade.
- New - commodities: units (barrels, troy ounces, bushels by crop, MMBtu), futures contract value and tick (CME specs), price per unit in Canadian dollars (US$ a barrel to CA$ a litre).
- New - games: ticks behind (tick rate, ping and the game's smoothing).

### New: weather on the buddy and the widget
- Off until you turn it on (Settings > Weather). You type the place - a city or a country; the matches are listed so Ottawa, Ontario and Ottawa, Illinois can't mix. The place you picked shows under the switch, with Change and Remove. The PC's location is never used, so it works where IT has location off.
- Open-Meteo, free and without an account. Normal: one request for today and the next 2 days, then quiet until less than a day is left. Better: every 6 hours while the PC is on. Only the coordinates are sent; only the last day and the coming ones are kept (weather.txt), no history.
- The buddy shows hot, cold, rain, snow or a thunderstorm for 2.5 minutes at :12, :32 and :52 when the hour calls for it - never in the Quiet corner, during a call or with a problem. Hot and cold go by feels-like (28°C and above, -10°C and below).
- Widget: the temperature on the folded strip, and a line like "4°C · rain from 3 pm" on the card. °C or °F.
- Moments now show on the folded strip too (they waited for the card before).

### New: tool pictures (first wave)
- 14 tools draw what they do: packet stack (one full-size packet, layer by layer, against the MTU), encrypt and open (the file, the lock, the code on its own road), ping and TCP ping (the round trip on a scale from great to laggy), dig (who asks whom), HTTP and TLS (the handshake, then the page), speed test (download and upload dials, lag when busy), subnet (the 32 bits, the range with the gateway and your address on it), MTR and MTU (the path, router by router), port test (open, refused or dropped), Wi-Fi link rate and Wi-Fi roams (a day on a line).
- Before a run the picture shows how it works from what is in the boxes; Example and a real run fill it with the result. Drawn from the screen only - nothing is sent to draw it.
- Empty pages (no streams yet, no traffic yet) show a faint sketch of what will land there.

### New: packet journey (Network story)
- Any conversation - a Journey button on every Connections row (UDP game sockets included) and in the Gamer Zone. Shows the label stack at each stop (PC, router, provider, internet, server) and where the time goes: Wi-Fi or cable, provider, distance and queues, from ten pings when you press Measure.
- Capture this conversation (Wireshark with Npcap): one conversation plus ICMP about it, filtered in the capture driver, headers only (128 bytes per packet), stops by itself - Quick 100 packets, Normal 1,000 or 30 s. Uses the rewind buffer for the seconds before you clicked when it's running.
- The packets play along the path, sized by bytes; resends amber, network errors red, stalls marked; a plain-words line per packet; a timeline to jump around.
- Explain this capture: fixed rules, no AI, nothing sent. Decides the kind (call or game, download, web, DNS, VPN, a device at home) and reports stalls and bursts, resends, refused deliveries, packets too big, route changes, this PC sending late, a slow server - each with the moment it's about - and a "can't tell from here" line. UDP loss is never claimed without proof.

### New: Labs (Learn)
- TCP congestion control: Reno and CUBIC side by side, link, round trip, router buffer and random loss; click the graph for a soft (3 duplicate ACKs) or hard (timeout) loss; phases shaded; your own captured download drawn next to the simulation (estimated).
- Loss and the most TCP can do, bufferbloat, a call's jitter buffer, Wi-Fi airtime, how a name gets found, NAT and CGNAT, MTU black holes, which route wins, the game latency budget, QoS queues, subnetting practice. Each opens full screen; local arithmetic except "Do it for real" (DNS) and "Check for CGNAT" (one short trace), on press.

### New: questions and picks
- Why isn't my USB device working? (Windows' problem code in plain words, recent drops, USB power saving, USB network adapters) and Why is my game lagging? (this PC → router → provider → server, uploads, a busy PC) - a verdict, the evidence and one next step. Read-only.
- What changed when it broke? (a timeline around an outage, with the first suspect), Is this Wi-Fi OK to use? (lock, sign-in page, DNS honesty, Public profile, other guests, HTTPS inspection), DNS race, devices on this network kept over time with your labels, drivers, device problems and USB history.
- Work it out: subnet calculator with gateway checks (outside the subnet, network or broadcast address, /31, /32, a mask that disagrees; empty = this PC), packet stack and MTU, VLSM planner, bandwidth and transfer time, decimal / hex / binary.
- Wi-Fi: the least crowded channel, and networks that share a name but not their security; security shown per access point. MTR runs up to 60 minutes with a graph and a CSV recording. The internet weather in one sentence on the Overview.
- Sniff and every short capture now honour the policy's capture switch.

### New: Gamer Zone
- Finds installed games by reading Steam, Epic and Riot's own lists (nothing sent). One click on a game is the consent to ping its regions; until then nothing goes to a game company.
- Per server: ping now / average / worst / p95, jitter, loss, spikes, grade; the best region over 7 days; each spike blamed on your Wi-Fi, your provider or the game's side; Mark lag; a match summary and a redacted report.
- Edit games and servers; Find my match server (with Wireshark); side by side Wi-Fi vs cable; a streamer lag graph (window or overlay.png for OBS); Gamer, Calls and Engineer widget layouts.

### New: Report for my ISP
- The path in layers (router, provider's first hop, provider, destination), hop by hop with owners, loss that carries on (a router that ignores pings is never blamed), 7-day hour pattern, two routes, speed and bufferbloat grade, "already ruled out", a message ready to paste. Saved as HTML with private addresses, MACs and the Wi-Fi name redacted; your public IP only if you type yes.

### New: keys and encryption
- My keys in Windows' own store, CSR, self-signed certificates, certificate and key match, file vs live server, recipients.
- Encrypt a file: share with a code (.adeebo: PBKDF2-SHA256 600,000, AES-256, HMAC-SHA256 checked first), for P-384 recipients (.adeebo, AdeeboMeter only; streams up to 4 GB) or standard RSA (.p7m, up to 50 MB). Codes and passphrases are shown once and never copied into results, saved or put in clipboard history. Key backups go to Documents\AdeeboMeter.

### New: network engineer pack (Engineer section)
- Why didn't this PC join the network?, 802.1X failure decoder, RADIUS client lab (says when a server isn't hardened against BlastRADIUS) with TACACS+, DHCP / IPv6 RA / 802.1X replays and an ICMP error translator on AdeeboMeter's own pcap / pcapng reader, certificate chain compare, SMTP delivery path, sample captures.

### New: Learn, redesigned - and Games
- Learn by goal (cards for Start here, packets, inside the internet, inside the mobile network, Windows, apps, Labs, Games, Check yourself and Learning paths, each with your progress) or All (the list beside the reading pane, with Topics / Labs / Games / Terms chips) - switched like the Toolbox.
- Two new Learn sections, each with how it works, a ladder and a check question: inside the internet (BGP, OSPF and IS-IS, MPLS, L3VPN, multicast for IPTV, how Netflix, HBO and YouTube stream, live football delay) and inside the mobile network (towers, the 4G core, the 5G core, attach and registration, APN/DNN and sessions, NSA vs SA).
- Games, all on a made-up network - nothing real is sent or changed: a network escape room (10 faults, a simulated console, 10 minutes, hints cost time), catch the thief (5 cases), packet detective (10 puzzles) and two quick-fire rounds (ports, address kinds). First solve of each earns Adeebo Points.

### New: gaming, your network over time, sharing
- Gaming: would a GPN help me (traces the way and names the hop), ready to play (pre-match checklist - suggests, never closes anything), best time to play, which game plays best right now, console mode. Gamer Zone: a ping map of every server, match path recording (each router on the way timed every 5 s during a session, so a spike names the hop) and what this PC was doing at each spike. The lag overlay draws your router on the same graph and counts the session's spikes.
- Over time (from History): your month on the network, six months on your network (a review saved to share - written by itself before six months of history roll off), Wi-Fi rush hour, how fast it's online after waking, data cap forecast, how long a download will take at your real speeds, and a network settings snapshot with what changed. History can now be kept for 6 months.
- Privacy and IPv6: VPN leak test (IPv4, IPv6, DNS; with Online lookups on) and an IPv6 readiness score. Sharing: a QR code of the diagnosis (made offline) and a help-a-friend bundle (an encrypted .adeebo). Also: your own paired Bluetooth devices, and IP address conflicts from Windows' log.

### New elsewhere
- Speed test on click (Cloudflare nearest, Vultr and OVHcloud cities, or your own file URL); MTU over UDP; SNI in HTTP & TLS; DSCP compare; app connections; VPN and company proxy awareness (the tunnel as its own layer); outage log with a notification when the internet comes back.
- Fix a problem on the home screen: check everything, or describe it in your own words. Simple / Pro mode.
- Toolbox by question (9 cards, the PC's own checks included) or the classic list; Examples on every tool and empty page: made-up results under an EXAMPLE banner, "Fill the boxes" with documentation addresses only - never saved, copied, compared or counted.
- Adeebo Points: a dashboard of every tool, Learn topic and page; +2 once each (+4 for a big tool), a +3 replay bonus once; Traffic Lab senders and scanners never earn.
- French (preview, Settings › General › Language), Microsoft Store package, Windows on ARM (AnyCPU, native on ARM64), portable mode (AdeeboMeter.portable), `--report out.json` (exit 0-3 verdict, 4 = the report couldn't be made), AdeeboMeter.policy for IT teams (switch-off only; both files combined, the strictest wins, never overwrites your own settings).
- About: Community and support links and Donate.
- Adeebo Points and the Hall of Fame: only things that exist count (a hand-edited points.txt adds nothing), the replay bonus only for tools that have one, a wrong first answer to a check question never pays later, the total is capped at 800 (everything earnable is about 750); 500 points makes the Adeebo Award card with a claim code the Hall of Fame checks.
- Presets, reworked: Penny is much lighter (router every 30 s, internet every 5 min, Wi-Fi every 2 min, no call watching; about 8 checks a minute); Balanced, the default, takes Engineer's timings (router every 2 s, internet every 15 s) and Engineer is merged into it (a saved Engineer becomes Balanced); Balanced reads Wi-Fi every 30 s with the window closed (10 s while it's open), straight from Windows' Wi-Fi service - no netsh.exe started (netsh only if that service can't answer); new Gamer preset: the same, plus up to 16 game servers and the best regions every 10 s. The uncached DNS lookup runs at most once a minute.
- Removed: Find devices (mDNS / SSDP / WS-Discovery). It asked the whole network to answer; known devices still come from the ARP table and the Ping sweep.
- DNS second opinion (Check a destination): when the IT policy turns online lookups off, it asks your PC's own DNS server directly instead of 1.1.1.1 / 8.8.8.8.

### Fixes and safety (from the 1.1.5 reviews)
- Verdicts: loss counts only when it carries on to later hops - and an outage past a hop is real loss; a provider's first hop numbered from 10.x or 100.64.x is the provider's; amber observations never end in "nothing is wrong"; a quiet router isn't blamed when the internet works; a sign-in page is found before blaming anyone; speed grade "A+" never on unmeasured or timed-out pings; IPv4/IPv6 every combination; 802.1X success events aren't failures; BitLocker suspended is amber.
- Any language: Wi-Fi signal, channel, saved networks and WinHTTP proxy are read language-neutrally; "Your Wi-Fi is in great shape" never on no data.
- Files from others: decryption reads each byte once (what's decrypted is what was checked), half-written files are hidden temp files until complete, Stop works, decrypted names can't spoof extensions or use device names, programs are flagged; key backups, recipient files and SNMP answers are validated; pcapng time units, 64-bit lengths and unsupported link types handled.
- Privacy: live-capture leftovers are deleted at start and at logoff; redaction works on text before HTML and never eats words; reverse lookups ask PTR only; the widget hides during presentations and full-screen apps and is excluded from screen capture; files planted next to an exe in Downloads are ignored; speedservers.txt can't aim at this PC, the router or a LAN address.
- Safety: an interception root can no longer pass as public by borrowing a CA's name - public roots are matched by thumbprint; the policy covers the speed-test server check; the Traffic Lab guard knows Entra / Intune devices and says when it can't tell; Esc clears a box instead of closing the view; a held Enter presses once; Ctrl+Alt+A is skipped on keyboards where AltGr+A types a letter; "Delete all saved history" asks first; Import checks the file first.
- Weight: the widget rests while hidden or locked and redraws the unhovered card only when it changes; the view repaints its side panels only on change; the lag-graph overlay repaints only on change; SNMPv3 keys are worked out once per device; no busy loops when a loader fails, the lag-graph PNG is written only when it changes, pcap replays keep only the frames they read, GPU and disk tools have timeouts, painted pages don't flicker at the scrollbar edge.
- Accessibility: Tab and Enter reach the painted buttons and links; switches report on/off; status dots carry a shape as well as a colour; High Contrast colours are honoured; tabs and button bars wrap instead of cutting off.

## 1.1.4 (2026-11-09)

A Security tab, a Traffic Lab, "What's wrong?", 35 new tools (103 in all, plus 42 security checks), honest SNMP, and the fixes from four outside reviews.

### New: Security tab
- **One "Security checkup" button** - a scorecard (risky · worth a look · good · info / can't tell), problems first; click any check to run it again; Copy as text.
- **42 defensive checks, no admin**: this PC (antivirus, firewall per network type, BitLocker, Secure Boot, UAC, Windows Update and pending restart, Windows version still supported, SMBv1, SMB signing, Remote Desktop and NLA, Remote Assistance, LLMNR / NetBIOS / mDNS, WPAD, ports open to the network, root certificates added for you, hosts file, proxy, unsigned startup programs, scheduled tasks in writable folders, LSA protection / Credential Guard, memory integrity, SmartScreen, AutoPlay, everyday admin account, screen lock, saved open Wi-Fi, PowerShell policy); your network (Wi-Fi security, DNS honesty, TLS interception, ARP spoofing signs, a second DHCP server, UPnP, router admin over http, router Telnet / FTP / TR-069, public IPv6, DNS leak on VPN, new devices); your sites (certificate expiry, old TLS, security headers, SPF / DKIM / DMARC).
- Reads settings only; never tries a password, never scans beyond your own router, changes nothing. Every fix opens the Windows screen (or your router's page) where you act. The two checks that ask the internet (DNS vs an encrypted resolver, TLS interception) run only with online lookups on.

### New: What's wrong?
- First card in Investigate: this PC -> the link -> your router -> the internet -> names -> the way in, stopping at the first broken layer. Reuses what's measured; re-tests only what's stale (TCP when ping is blocked). Weak-but-working layers are named, never "all clear"; events around then are labelled as not causes; hands over to the matching guided check.

### New: Traffic Lab (fourth Toolbox section)
- ICMP builder (size, don't-fragment, TTL, gap; IPv4 / IPv6), UDP and TCP senders (text or hex), ARP who-has, DHCP options from the server, SNMP test trap (send only), NetFlow v5 test record, Wake-on-LAN with SecureOn, syslog with facility.severity; iperf3, bufferbloat and DSCP ping moved here.
- One target; at most 10 packets a second and 1,000 in all; on a company domain or VPN nothing is sent without the "allowed to send test traffic" tick; Stop works; each send is logged.

### New tools elsewhere
- Network: HTTP request builder, STUN, many ports for one service, every IP behind a name, Remote Desktop reachable?, Active Directory / LDAP reachable?, DNS answer compare, before / after snapshot, compare two saved results, My sites.
- Devices: name of a device (NetBIOS / LLMNR / mDNS / PTR), find devices (mDNS / SSDP / WS-Discovery), shared folders (SMB), remote access commands (ssh / scp / sftp / keys, filled in; click to copy).
- SNMP: Snapshot, Find a MAC, VLANs, PoE, LAG (LACP), Printer, UPS.
- Windows: Certificates & files - inspect a certificate, check a PFX (key never exported), decode a CSR, convert PEM / DER, hash a file and compare, decode Base64 / JWT, certificate commands; services that failed to start.
- Investigate › Health: **Quick tidy** - temp files, Recycle Bin, disk space, startup, frozen or memory-hungry apps, recent installs; each opens the Windows screen, nothing is deleted or changed.

### SNMP - honest numbers
- A column the device didn't give shows n/a and a "Not read" line - never 0. One 2-minute limit per view; Stop says "Stopped - partial result".
- Interfaces: CRC column, and "Since HH:mm" lists what changed per port (by ifIndex) - counter deltas, resets, up / down - kept in memory only.
- A saved walk's unreadable number shows as its own text.

### Widget and the Internet dot
- The widget claims "always on top" again after sleep, unlock or a display change, and every 30 s; tray › Widget on screen; today's down / up in the graph corners, the month against your cap.
- With the internet check off, ISP and Internet are grey (never red) and nothing is pinged - also with the main view open.

### Fixes and safety
- Secrets are never kept after a run: password / secret / community boxes are blanked in Copy, Save and Compare and masked on screen; HTTP sign-in headers are hidden and a request body isn't kept.
- Live capture drops impossible lines instead of counting them. Check a destination and Health results have Copy as text and Save. Search: "Did you mean ...?". Bufferbloat says inconclusive when the iperf3 server ignores ping.
- Release gate: the deep test says INCOMPLETE (not ALL PASSED) when its time cap skips checks; GitHub's build runs the self-test before uploading anything; build_exe.cmd returns the self-test's result.

## 1.1.3 (2026-11-08)

A Toolbox you can find your way around, stricter SNMPv3, and the fixes from two outside reviews of 1.1.2.

### Toolbox - redesigned
- **Three sections** - Network · Devices · Windows - each opening on a home page with a card per group and your recent tools; every tool page has a way back.
- **Quick buttons** on every Toolbox page: SNMP · Switch ports · MTR · Port test · dig · HTTP & TLS · iperf3 · Ping sweep.
- **SNMP is one tool with view buttons** - Overview · Interfaces · Traffic · CPU & memory · Neighbours · Sensors · Walk · MIBs - and the device and credentials carry across them.
- **The PC checks moved to Investigate › Health** ("Look deeper": memory, disk, space, background jobs, crashes, leaks, graphics, what changed, battery) and run there.
- **Search ranks its results**: *wifi* opens Wi-Fi roams, *nslookup* opens dig, *traceroute* opens MTR, *printers* opens ping sweep; plurals and punctuation are understood; a result from another section says where it lives.
- Keyboard: Esc clears an active search instead of closing the window; F1 explains the tool the keyboard is on; Ctrl+C copies the result; Ctrl+PageDown / PageUp step through the SNMP views; "All N tools ›" opens the group in the list; every tool says how long it takes (iperf3 counts both directions and -t / -O).
- Copy and Save use the inputs the result was run with, not what's in the boxes now; CSV also guards cells that start with spaces before = + - @; an MTU result is saved with its real time.
- Links (Copy, Save, Compare, Investigate ›) were nearly invisible in the dark theme since 1.0 - fixed. Input boxes and buttons are no longer clipped at 125%.

### SNMP
- **SNMPv3 replies are checked as RFC 3414 asks**: same message ID, same engine, same user, a signature of the right length checked at its parsed place, and inside the 150-second time window. A reply below the requested security is refused - unsigned, or unencrypted when you asked for privacy. Discovery only accepts the device's Report to our own request. Note: a `:` can't be used in the user name or auth password, because it separates the parts (the privacy password may contain one). A privacy password without an auth password is refused instead of being sent unprotected; `v3-sha1:` works, an unknown algorithm is an error. A device that rebooted is re-learned at once. SHA-256 key localisation has a test vector.
- A walk that stops part-way shows **Partial result** at the top (and in Copy / Save); walks stop after 2 minutes.
- Traffic times each direction on its own; a missing reading shows n/a and a counter that went backwards shows reset - never 0.
- CPU / memory colours only RAM, disks and flash (cached and shared memory are full by design).
- Bracketed IPv6 with a port (`[2001:db8::1]:161`); negative INTEGERs; values over 127 bytes; error codes in more than one byte; the MIB index has a size limit and can be read while it's rebuilt.

### Honest results
- Check a destination and the health check say red findings in plain words; the header's Investigate › link picks the right check when the PC is red, the gateway is slow or DNS fails during a call.
- **Bufferbloat**: no grade without load in both directions, "inconclusive" when most pings are lost (never an invented number), ping loss per direction, pings the iperf3 server itself by default, and says the grade assumes the line was really full.
- iperf3: UDP at the rate you asked for is no longer called slow; an unknown direction word is refused; Advanced -R / --both / -t (also as -t20 or --time=20) win over the plain controls; host:port and the "50m" shorthand go through the same limits as the options.
- Wi-Fi roams cover the real last 24 hours (yesterday included) and "back and forth" means back to the access point it just left.
- New devices are listed in What changed during a network's first day too (only the pop-up waits); the very first visit to a network is its baseline and lists nothing; a sweep lists ten and counts the rest.

### Network checks
- **Revocation is checked only when you press it.** The HTTP inspector and Check a destination were asking the certificate authority on every run.
- Teams UDP test accepts answers only from the relay it asked, with the STUN magic cookie; RADIUS checks a Message-Authenticator when the reply has one.
- dig: a short or damaged record (names and SOA included) never loses the records after it; DS and TLSA digests are shown in full.
- HTTP / TLS: the chain view says when it's cut; the revocation check reports any other chain problem instead of a clean "not revoked".
- NTP reads time correctly after February 2036.
- HTTP timing stops after 5 minutes overall (30 s per download); a capture you stopped can't restart itself; the history merge after a sniff can't be left running; a stalled TLS check closes its connection before cleaning up.
- Monitor can be stopped and started again.

### Corrections to earlier notes
- 1.1.2 "online lookups read at most 16 KB": they read in 16 KB pieces, up to 4 MB.
- 1.1.2 "IPv6 path MTU in ping and trace": in IPv6 ping only. "DHCP options": router, DNS and domain.
- 1.1.1 "TLS handshakes give up after 8 s": DoT gives up after 6 s.

## 1.1.2 (2026-11-08)

SNMP that reads like a person wrote it, a friendlier Toolbox, more engineer's tools - and the loose ends from the 1.1 reviews.

### SNMP - read-only, never changes a device, never listens
- **Views that answer questions**: what is this device, interfaces (status, speed, errors, discards - problems first), traffic per port (two readings 5 s apart), CPU and memory, neighbours (LLDP), sensors (temperature, optics).
- **Walk any OID or MIB name** (GETBULK, up to 2,000 values, paced, Stop): rows rebuilt into tables joined by index, the useful columns first, values decoded ("not changed since the device booted" instead of 0).
- **Your own MIB folder**: drop a vendor's .mib files in the folder (*Open MIB folder*); a strict local reader indexes object names, tables, enumerations and descriptions once - nothing in a MIB is ever run. **Search your MIBs** for "temperature", "optic", "fan"... and one click walks just that table.
- **SNMPv3** (user-based security): no auth, auth (MD5, SHA-1, SHA-256) and auth + AES-128 privacy - type `v3:user:authpass:privpass`. Keys are localised as RFC 3414 says, checked against its own test vectors. Credentials are masked, kept for this session only, never in Copy, Save or the compare key.

### Toolbox - easier to use
- **Two lines per tool**: the name and what it answers. Search understands everyday words (wifi, slow, lag, traceroute, nslookup, printer...).
- **Keyboard**: arrows, Page Up / Down, Home / End and Enter in the tool list; typing jumps to search; **F1** explains whatever is under the mouse, or the tool you're in.
- **Labels stay above the boxes** while you type, and every tool says how long it takes before you press Run.
- **iperf3 in plain words**: direction (both, upload, download) and seconds, with iperf3's own options under Advanced.
- **Ping sweep**: a tick-box ("this is my own network, or I'm allowed to scan it") instead of typing yes - never ticked by default, never remembered.
- **Save...** next to Copy as text: .txt, or .csv for a spreadsheet (cells that start with = + - @ can't turn into formulas). Only where you choose, only when you press it.
- **A red verdict is never a joke** - the plain words, whatever voice is set - and it links straight to the Investigate check that fits (*Investigate ›* in the header).

### New and deeper tools
- **Latency under load (bufferbloat)** with your own iperf3 server: idle delay, then delay while downloading and uploading, graded A+ to F.
- **DSCP-marked ping**: marked and unmarked pings in turn, compared - and honest that only a capture proves the marking left the PC.
- **Who announces itself**: mDNS, SSDP / UPnP, LLMNR and NetBIOS on your segment (Wireshark + Npcap; listens only).
- **DHCP lease**: obtained, renews (T1), rebinds (T2), expires, server and options; where each IPv6 address came from and how long it stays.
- **Wi-Fi roams and drops** (24 h): every hop between access points, back-and-forth roams marked. Roams now record which access point they moved from and to.
- **dig**: HTTPS / SVCB (HTTP/3, Encrypted Client Hello), DS, DNSKEY (with key tag), TLSA, SSHFP, IPv6 reverse names - and queries over DoH when the server is an https:// address.
- **HTTP and TLS inspector**: every header, security headers explained (and which are missing), the whole certificate chain with keys, signatures and validity dates, "not valid yet" - and a revocation check (OCSP / CRL) only when you press it.
- **IPv6**: the path MTU Windows learned (Packet Too Big) in IPv6 ping and trace; *Check a destination* tries the same port over IPv6 next to IPv4.
- **Keep this capture**: Sniff captures are still deleted on exit - one click copies the newest where you choose.

### Reliability
- Live capture starts and stops under one lock and its reader thread is joined; Monitor waits for its threads on stop; history tidying no longer holds the sampler.
- Ping sweep has one deadline for the whole sweep (90 s); iperf3 keeps UDP loss and jitter per stream with -P and checks the UDP connect reply; online lookups read at most 16 KB and escape what they send; the list of seen devices is capped.
- The build workflow is split: the build job can only read the repository; a separate release job, which never runs the build script, is the only one that can sign provenance and attach files.

### Not in this version
- Per-monitor DPI (moving the window between a 100% and a 200% screen) - it means re-laying-out every owner-drawn page live; too risky to rush. Windows scales the window instead, slightly soft.

## 1.1.1 (2026-11-08)

A patch from the first day of use and four outside code reviews.

- **New-device alerts are off by default.** Phones join Wi-Fi with a private, changing hardware address, and office networks are full of other people's devices - so every new device is still listed in What changed, but a pop-up only comes if you choose *Tell me when a new device joins → Home networks only* (Settings). Even then: never on a company network or VPN, never for private addresses, not in the first day on a network, at most one an hour.
- **Copy as text** on every Toolbox result (including the MTU and MTR tables) - for a ticket or a chat. Built only when you press it; a RADIUS secret is never included.
- **Neighbours (ARP table)** in the Toolbox: who this PC has talked to on its network, with makers, private addresses and virtual routers. Nothing is sent.
- **Replies are only taken from the server you asked.** NTP, SNMP, RADIUS, TWAMP and DNS sockets are connected to that server; STUN checks the transaction ID and the server's address; NTP checks its answer echoes your question (and reports "kiss of death" and unsynchronised servers instead of an offset); TWAMP checks the reflector echoed your timestamp; SNMP checks it's a reply to this GET with no error.
- **Harder parsing:** the SNMP reader checks every length before using it, handles long values (descriptions over 127 bytes) and nesting has a limit; the JSON reader refuses nesting deeper than 64 (a hostile iperf3 server could otherwise end the app); DNS checks the TCP answer and every record's length. The RADIUS reply check is tested against RFC 2865's own example.
- **Nothing waits forever:** TLS handshakes give up after 8 s (HTTP timing, encrypted DNS, mail, TLS inspector); iperf3 streams connect within 5 s each and Stop is checked between them.
- **Child programs never start in the folder AdeeboMeter runs from** (Downloads): netsh, tshark, dumpcap and the rest start in their own folder, so they can't pick up a planted DLL.
- **iperf3 always cleans up:** Stop, or a test running a minute past its length, closes every socket at once (breaking any wait); sockets close even when a test fails; a stopped test says "stopped - no result" instead of a number.
- **Clearer protocol verdicts:** RADIUS tells "secret matches and Status-Server answered properly" from "signed with this secret but not the answer Status-Server expects"; SNMP checks the reply's community and handles out-of-range values; NTP refuses timestamps that don't add up and calls the offset what it is - an estimate from one server.
- Smaller: iperf3 rate capped at 10 Gb/s and port checked; the syslog test strips line breaks; TWAMP no longer claims a synced clock, accepts 40-byte replies and says when loss can't be put on a direction; Wake-on-LAN no longer shows green for a packet it can't confirm; sustained ping starts with 50 pings (10 s); a destination typed elsewhere no longer replaces the gateway in sustained ping and SNMP; "Settings > Online lookups" named correctly; the build workflow treats the release tag as data.
- File version in the exe has the four numbers Windows expects.

## 1.1 (2026-11-08)

Troubleshoot anything from the PC - the path, the way back, the PC itself, and an engineer's toolbox.

### Toolbox - now its own section (everything on press, outbound only)
- **Find a tool**: type mtu, dns, radius, slow... - searches names and explanations; Enter opens the first match. Recent tools on top (this session only), groups fold away.
- **Grouped by the question**: Path & routing · Is it reachable? · Speed & quality · Names & time · Network devices · Windows · The PC.
- **One target**: type a host once - every tool that looks at a destination starts with it.
- **Compare with the last run**: run a tool again with the same inputs and see what changed, row by row (kept in memory only).
- **Routing, as a PC can see it**: which route Windows picks for a destination (VPN or not, the matching route and metric); your gateway as a VRRP / HSRP / GLBP virtual router, with takeovers on the timeline; IPv6 routers and prefixes (rogue router advertisements); load sharing (ECMP), reroutes, hidden tunnel hops and delay jumps in MTR; slow plug-in (spanning tree without port fast) on the timeline.
- **Routing protocols on my segment** (needs Wireshark + Npcap): listens for OSPF, EIGRP, RIP, IS-IS, PIM, LDP, BFD, VRRP / HSRP, IPv6 RAs, extra DHCP servers, spanning tree changes, LLDP / CDP and DTP - and says which ones don't belong on a user network. AdeeboMeter never sends a routing packet.
- **MTU per hop**: the biggest packet that reaches each hop - *Next hop*, *Probe all* or click a hop; names the drop (PPPoE, VPN, GRE) and silent black holes.
- **MTR**: loss and delay per hop over 1-10 minutes, read properly (loss that doesn't carry on is just a router ignoring pings).
- **The way back**: reply-TTL asymmetry per hop, Record Route, how the internet reaches you (with online lookups), and the command to run from the far end.
- **Who carries my traffic (BGP)**: AS and owner per hop, handovers and internet exchanges, delay per network, the destination's prefix, RPKI and route changes, and who you leave the internet through.
- **Why does it fail?**: which proxy a URL uses (and WPAD / PAC / WinHTTP), hosts file, DNS hijack and the VPN's name rules, port test (refused vs dropped), Teams UDP test with NAT type, clock check.
- **Speed**: iperf3 client to your own server (TCP up / down / both, parallel, UDP with jitter and loss), sustained ping with a loss timeline, nearest cloud.
- **DNS and web**: dig for any record (and TRACE from the root down), HTTP and TLS inspector.
- **Your network**: your own router (public address, CGNAT, hairpin / NAT loopback), ping sweep with makers (asks first on company networks), Wake-on-LAN, subnet calculator (IPv4 / IPv6).
- **Protocols** (clients only, never logs in): TCP ping, HTTP timing repeated (DNS / connect / TLS / first byte / download), encrypted DNS (DoH, DoT), NTP query, mail server (SMTP / IMAP / POP greeting, STARTTLS, certificate), SSH banner, SNMP v2c get, syslog test message, RADIUS Status-Server (secret masked, never saved), TACACS+ reachability, TWAMP-light to your reflector (loss and jitter each way), IPv6 ping and trace.
- **Windows**: address conflicts, network profile and firewall, adapter power saving / speed / driver, DHCP, and why 802.1X network sign-in failed; domain controllers (and their Kerberos / LDAP / SMB / RPC / GC ports), Group Policy applied, certificates that expire soon, firewall rules for an app, what's listening, event log errors in 24 h explained, where the PC gets its time.
- **The PC**: memory pressure, disk latency, heat / throttling, driver interrupts, frozen windows, slow leaks, crashes and hangs, background jobs, graphics card per app, what changed in 7 days, battery health, disk users / health / space trend and where the space went.

### Hardening
- DLL planting protection: once it starts, the app loads DLLs only from System32, never from the folder it runs in (Downloads).
- File details (product name, version) set in the exe; release builds carry GitHub build provenance; the build workflow pins every action to an exact commit.
- `--deeptest`: hostile input into every tool, real runs, repeat-run leak check and UI stress, at low priority with a time cap - writes AdeeboMeter-deeptest.txt. Found and fixed: switching away from Ping sweep crashed the Toolbox.

### Fixes and polish
- Cards never cut a value: a name and value that don't fit on one line get two; the Wi-Fi neighbours columns and the button rows fit the window.
- Walk test: rename or remove a room.
- Network story packets show arrows and names correctly (Wireshark's UTF-8 output).
- No "new device" alerts for devices a ping sweep finds - they were already there.
- Pages redraw cleanly when their height changes while scrolled.

### Investigate
- Two new guided checks: **Works at home, not on VPN or at work** and **My PC is slow**. "Won't open" now also checks the hosts file, proxy and clock; "Calls freeze" tests UDP to Teams.

### Online lookups (opt-in, timed)
- Settings > Online lookups: off by default; switch on for 5 min - 3 h (30 min default), a header chip shows the time left and turns them off. Only public IP addresses go to RIPEstat and PeeringDB over HTTPS.

### Time machine
- History and Replay now include the PC: disk latency and memory read back from disk, every minute ("it was the disk, not the Wi-Fi"); frozen apps on the timeline.

## 1.0 (2026-11-08)

The first public version: a quiet Windows companion that tells you, in one glance, whether your PC, your Wi-Fi, your provider, DNS or the internet is the problem — what to do about it, and the whole story when you want it.

### Highlights
- **Corner widget** — faded, click-through, folds into a small chip when a window covers the corner. One sentence
  verdict, five dots from your PC out to the internet.
- **Engineer view** (tray icon or Ctrl+Alt+A) — six sections: Overview, Monitor, Investigate, Network story, Time machine, Learn.
- **Your Wi-Fi** — band, channel and width, signal in dBm, roaming support, neighbouring networks on your channel, why
  Wi-Fi dropped. **Your cable** — speed, and the switch, port and VLAN you're plugged into (LLDP / CDP).
- **Check a destination** — DNS, route, ping, TCP, TLS, HTTP, path MTU and a trace, then the path story: who carries
  your traffic, NAT, tunnels, firewalls and load balancing.
- **Live capture** (with Wireshark) — what your traffic is made of, bytes per app, Teams call quality, rogue DHCP.
- **Plain English everywhere** — hover anything with a **?** cursor; 160 terms and 72 programs explained.
- **Light by design** — Penny / Balanced / Engineer presets; about half a percent of one CPU core in the background.

### Find your way
- **Six sections**: Overview · Monitor · Investigate · Network story · Time machine · Learn, each with its own pages underneath - room to grow.
- **Overview** start page: the verdict, router / internet / DNS / traffic right now, what needs attention, today, and where everything lives.
- **Investigate a problem**: "The internet is slow", "A website or app won't open", "Calls freeze or sound robotic", "I keep disconnecting" - each ends with Finding · What I observed · Not established · Next test.
- **Evidence labels** on every finding: measured · Windows-reported · seen in packets · inferred · unavailable.
- **Details** switch (header): raw values, sources and the exact time each was read.
- **Replay** (Time machine): drag through any day of history - the five dots, the numbers against the day's middle value, and what changed 15 minutes either side; jump to the next problem.
- **Corner widget**: visibility 20-100 %, and a **bigger widget** (tray menu or Settings).

### Watch smarter
- **History on by default** (3 days; Settings 1-90, rolling delete), one line a minute with peaks, finished days compressed (~15 KB a day).
- **What changed**: the week at a glance (7 days x 24 hours), data usage today / this month per network with an optional monthly cap, what's normal on this network, latency under load (bufferbloat), after-call summaries, suggestions and new devices.
- **Alerts** only when there's something to do (Wi-Fi keeps dropping, internet gone, slower than usual, a suspicious new program, a new device, cap at 80%); quiet hours 22-07; silent while you present or play full screen.
- **Slower than usual for this network** - learns what's normal for each network (told apart by the router's hardware address, so it works with location off).
- **Your Wi-Fi**: Wi-Fi health score that works with location off (router link, link speed, adapter errors, drops), Wi-Fi advisor (quieter channel, better band, sticky access point, Windows' Wi-Fi power saving), look-alike networks (evil twin), and the walk test.
- **Watch and suggest**: first-time internet use, programs in Downloads / Temp or without a publisher, night-time connections, big unexpected uploads - with how to block it. Never blocks.
- **HTTPS inspection**: Check a destination says when a certificate was re-signed by a root that isn't on Microsoft's public list (a company proxy - or a man in the middle).
- **New devices** on your network, from the ARP table (nothing scanned).
- **Meeting replay**: one sentence after each Teams call about what went wrong on the network. Numbers in memory only; nothing about the call is saved.
- **Health tools you press**: pre-call check, DNS speed test, VPN map (split tunnel), and "What can AdeeboMeter see here?" (what IT allows on this PC).
- **Watch a pinned destination all day** (opt-in): one ping every 30 s, graphed.
- **Local crash note** with a "report this" button that opens a pre-filled GitHub issue (no user names or folders).
- **Check for updates** in About opens the website, which compares versions - the app itself never checks.
- **Settings export / import.**

### Understand everything
- **Network story**: follow any app (the busiest is picked for you) or a site through seven boxes - App → Windows → Wi-Fi / Cable → Router → Provider → Internet → Server; click a box for what happens there (the routing table and "which route wins", packet sizes and MTU, how your PC got its addresses, the path); *Time each step* shows name · connect · lock · first byte.
- **With Wireshark**: the real handshake as a ladder, any packet explained layer by layer, "what my PC is saying" (protocols, IPv6, QUIC, LLMNR / NetBIOS / mDNS / SSDP chatter), call packet priority (DSCP).
- **Teams & Office end to end**: process families (with their WebView2 helpers), every connection labelled by role, "Teams fell back to TCP", how a Teams call and Outlook connect, "Why is Outlook slow?".
- **Inside Windows**: who started whom (process tree), how Windows starts (boot chain with live PIDs), inside each svchost, what starts with Windows and who added it, what a program is doing right now (CPU, memory, disk, connections, why it started), deep dives.
- **Learn**: 43 topics - start here (how apps use the internet), protocols, Windows, Teams and Office - each two lines, a picture and one "if it goes wrong" line, with "See it live on my PC" (Wireshark); **Ctrl+K** jumps to anything.

### Install, update, remove
- **One file installs itself**: double-click AdeeboMeter.exe and choose *Install*, *Update* or *Just run it from here*.
  Per user (`%LOCALAPPDATA%\Programs\AdeeboMeter\<version>`), no administrator rights, a Start menu entry and an entry
  in Settings > Apps; your settings and "Start with Windows" come along.
- **Remove** from Settings > Apps or the tray menu (*Uninstall AdeeboMeter...*) — folder, settings and history.
- **Updates** ask the running copy to step aside, then replace it; older versions are removed.
- **Icon** on the exe, the Start menu and Settings > Apps.
- **Website** with a download button, the Theory of Everything as slides, and a suggestion box:
  https://adeeb111.github.io/AdeeboMeter/

### Privacy and security
- No cloud, no account, no telemetry, no auto-update; never opens a listening port (checked at every start).
- History, data usage and what's normal per network stay on this PC (3 days by default, 1-90); meeting replay keeps numbers in memory only.
- What it sends is listed in *About* with your current settings, and each item can be switched off.
- No administrator rights, no shell; Windows tools by full System32 path; TLS 1.2 / 1.3 with Windows' certificate
  checks; builds clean against Microsoft's .NET security and quality analyzers with every rule on.

### Known limitations
- Not code-signed yet: SmartScreen asks once (*More info > Run anyway*).
- No AS numbers / BGP data (would need an internet service); traces use ICMP (TCP/UDP traces need admin).
- Wi-Fi name, signal and neighbours on Windows 11 need *Location* allowed for desktop apps; without it AdeeboMeter falls back to a Wi-Fi health score from the router link, link speed, adapter errors and drops.
- Live capture and *Find my switch port* need Wireshark (tshark + Npcap).

### Under the hood
- Releases are tagged `v<version>` and built by `release.ps1` on GitHub's Windows runner; the app installs and
  removes itself (no Setup.cmd).
- Self-test: 27 checks (install paths, the settings line, the icon, every explanation, evidence kinds, investigations and learn topics; the view walk visits all 13 pages); `--perf` times every page on your own PC.
- Source in `src/`, one file per part; `build_exe.cmd` and `release.ps1` compile `/recurse:src\*.cs`.
- The knowledge (programs, terms, learn topics) moved to plain-text `knowledge/*.txt`, packed **gzip-compressed inside the exe** and unpacked only when a page asks; released when the engineer view closes.

## beta-0.6.3 (2026-11-07)

Release pattern, steadier self-test.

- **Download**: a versioned zip with Setup.cmd / Uninstall.cmd (replaced in 1.0 by the exe installing itself);
  releases built by `release.ps1` on GitHub's Windows runner, notes from this changelog.
- **Build**: `build_exe.cmd` replaces build.ps1 (double-click; no PowerShell execution policy in the way).
- **Self-test**: the handle-leak check opens and closes the engineer view 30 times and allows 10 handles of drift (the
  old 12-handle failure was measurement noise); closing the view drops its icon and hover card explicitly.

## 0.6.2 and earlier (before the release pattern)

Fixes from the first runs on a real PC:

- **Your PC**: TCP rows Windows reports with state 0, or closed with no remote end, show as BOUND.
- **DNS cache**: when Windows needs elevation to show it, the view says so instead of showing it empty.
- **What's running**: programs under your user profile (Documents and the like) count as "yours", not "elsewhere".
- **Your Wi-Fi / cable**: with no adapter matched, the first active adapter is used, else one plain sentence.
- **ISP**: learned once from a 6-hop trace to 1.1.1.1 and the reverse name of the first public hop ("provider: …").

What 0.6 brought - renamed to AdeeboMeter (settings and "start with Windows" of the old name move over by themselves).

- **Your Wi-Fi**: band, channel, channel width (HT / VHT / HE), signal in dBm, 802.11k/v/r roaming support, the channel
  map of who else is on the air, why Wi-Fi dropped (Windows' WLAN event log), devices on your network (ARP), driver age.
- **Your cable**: speed and duplex, and from LLDP / CDP (needs Wireshark, on demand) the switch, port and VLAN.
- **The path story**: who carries your traffic (reverse names), where networks hand over, private / CGNAT / public
  hops, PPPoE (MTU 1492), load balancing, firewalls inferred from refusals, the return path from reply TTLs.
- **Live capture**: Teams / RTP call quality (jitter RFC 3550, MOS), rogue DHCP servers.
- **Header**: day / night switch, About, Settings, Back to corner.
- **Settings**: Penny / Balanced / Engineer (18 / 36 / 74 checks a minute); optional 7-day history.
- **Explanations**: every process and every term on hover (what it is, how it works, why it matters, what to do).
- **Captive portal**: Windows' own NCSI probe; DNS second opinion via 1.1.1.1 / 8.8.8.8.
