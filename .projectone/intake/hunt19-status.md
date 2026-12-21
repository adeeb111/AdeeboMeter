# Hunt 19 - status of every finding (19 Dec 2026, chat session)

For ProjectONE: skip what is listed here. fixed = changed on dev-1.1.9 with the cause fixed; done = fixed earlier
(the 16 Dec agents' branch or the chat's families); kept = looked at, no change, reason given; real ones not listed
here are still open.

| Finding | Status | Note |
|---|---|---|
| H1-21 | fixed | a question ending in "?" gets the English-only note in English too |
| H1-22 | fixed | over 300 characters is a search, never a typo hunt |
| H1-23 | fixed | "laggy" only under lag; "es" stem only after s/x/z/ch/sh |
| H1-24 | fixed | "usual N ms"; 9.96 shows 10 (bars' scales kept: each fact has its own normal range) |
| H1-25 | done | ReadBounded, 95d50b9e |
| H1-26 | fixed | protocolVersion negotiated to one the helper speaks |
| H1-27 | fixed | app off: only the read tools are listed |
| H1-28 | done | SameDest |
| H1-29 | fixed | wrong input types and over-long inputs are refused with a reason |
| H1-30 | fixed | busy pipe says busy, not "not running" |
| H1-31 | done | inFlight stop, 95d50b9e |
| H1-32 | fixed | both sets full: nothing more counted |
| H1-33 | fixed | ongoing outage from yesterday counts today; callers get their own list |
| H1-34 | fixed | router window a few misses at today's pace; Wi-Fi off minutes in isn't "no network" |
| H1-35 | fixed | pid cache holds the program name; reuse re-reads |
| H1-36 | fixed | last 4 hours rolling, said; events capped |
| H1-37 | fixed | usage on the minute's own day; same minute next day flushes |
| H1-38 | fixed | control characters out of the SSID before the key |
| H1-39..46 | fixed/kept | H1-40 status age; H1-41 done; H1-42 kept (ask.txt is inside the exe), logs when empty; H1-43 cosmetic, kept; H1-44 fixed; H1-45 kept (own static site); H1-46 checked not real |
| H2-22 | fixed | grey legend always shown, says file-system overhead |
| H2-23 | fixed | cache by folder name pattern (GPUCache, caches, Temp, Service Worker; not Cachet); Data shows without cache |
| H2-24 | done | My apps page replaced Show all |
| H2-25 | fixed | top-level app folders keep their record past the 4,000 |
| H2-26 | fixed | partly blocked: "≥ size · can't see"; fully blocked counted under the map |
| H2-27 | fixed | centre says "counted"; Other last kept (chart convention) |
| H2-28 | fixed | kept walk: size cap, negatives and NaN refused, node cap |
| H2-29 | fixed | kept walks go with "Delete all saved history" and after 90 days unopened |
| H2-30 | fixed | no disk read in paint; the click checks |
| H2-31 | fixed | AvailableFreeSpace; unread size says "not read" |
| H2-32 | fixed | each data root has its button; expanded app keyed by name, publisher and folder |
| H2-33 | fixed | At is when the walk finished; future At already stale |
| H2-34 | fixed | progress counters read and written whole |
| H2-35 | fixed | slivers under 6 px aren't click targets |
| H3-8 | fixed | the language map is built again only for a menu text not seen before |
| H3-9 | fixed | adapters/ARP and the call probe paced as closed while the window is covered |
| H3-10 | fixed | the process-list buffer shrinks back after a spike |
| H3-11 | fixed | a path not read yet is asked again, never cached as empty |
| H3-12 | fixed | each reverse lookup gets only the time left |
| H3-13 | fixed | a slow folder isn't asked again for a minute |
| H3-14 | fixed | hover cache checks the item, not only the list slot |
| H3-15 | fixed | hard-link check only for files of 64 KB or more |
| H3-16 | fixed | no disk read in paint (H2-30) |
| H3-17 | fixed | cloud and speed-server names looked up together, one budget |
| H3-18 | fixed | caret cell known on the "off" blink too |
| H4-10 | done | info-only counted (hunt 19 H5-3) |
| H4-11 | fixed | 1492 (PPPoE) never the "classic MTU black hole" |
| H4-12 | fixed | rationing said as likely |
| H4-13 | fixed | "Clock vs this server", with direction, points to the Clock check |
| H4-14 | fixed | MSS reasons said as likely |
| H4-15 | fixed | a cut-short USB history says so |
| H4-16 | fixed | certificate store read outside the lock; ended ones not listed |
| H4-17 | fixed | one overlap row per virtual switch and range |
| H4-18 | done | Stuck.WorkFull refuses new tools while let-go ones pile up |
| H4-19 | fixed | Resolve.Why: timeout vs no such name, in every tool that converted empty to 11001 |
| H4-20 | fixed | a fine layer with unread facts says "N not checked" |
| H5-13 | fixed | next steps in the rules' order |
| H5-14 | fixed | PC Care row opens with the answer it shows and its own time |
| H5-15 | done | glow resets only on a new signature |
| H5-16 | fixed | no join on the window's thread; old worker ends on the new generation |
| H5-17 | fixed | Clock.Age (kept answers ahead of now are old) |
| H5-18 | fixed | failed cycle read restarts the window; shares capped at 100% |
| H5-19 | fixed | Cost.Stop in finally (Brain jobs, paint) |
| H5-20 | fixed | foreground cache read again every 15 s |
| H5-21 | fixed | zoom stretches the last drawing, redraws once the wheel stops |
| H5-22 | fixed | "updated" by this PC's fetch time |
| H5-23 | fixed | a late answer is kept when it comes; "Couldn't check" isn't kept for one only late |
| H5-24 | done | chip text by the chip's level (2eae1038) |
| H6-2 | fixed | a failed widget draw is tried again next tick |
| H6-3 | fixed | side-bar meter redrawn when CPU/RAM whole numbers move |
| H6-4 | fixed | the connections status follows capture and sniff state |
| H6-5 | fixed | Ctrl+K palette sized to the working area |
| H6-6 | kept | the active day-plan slot is Effective, fetched within 15 s of the switch; prefetching all day would spend the free calls |
| H6-7 | fixed | face style and fade in the widget's redraw key |
| H6-8 | fixed | a pan without its end is ended before the next |
| H6-9 | fixed | kept capture copied to a side file, moved in at the end; a late finish doesn't overwrite a newer status |
| H7-7 | fixed | country lists download taken atomically |
| H7-8 | fixed | outbox names unique within a millisecond |
| H7-9 | fixed | an unexpected failure is queued; the size limit counted in bytes |
| H7-10 | fixed | phone text keeps line breaks and tabs |
| H7-11 | fixed | only file:// origins count as the lab's keys |
| H7-12 | kept | names from DNS answers are what this PC itself was told - the same names its apps used |
| H7-13 | fixed | journey ports matched by direction |
| H7-14 | fixed | the lab profile matched as a whole path |
| H7-15 | fixed | long extension cut; CONIN$/CONOUT$/CLOCK$ |
| H7-16 | fixed | whois referrals only to public servers |
| H7-17 | fixed | cache file name from letters and digits only |
| H8-3 | fixed | learnsite.py runs the Arabic and Chinese SEO steps too (still: never run it from a session) |
| H8-4 | fixed | sw.js keeps a first copy only when its type fits its name |
| H8-5 | fixed | 247 tools, 102 topics, about 240 checks; build_pdf counts the Toolbox |
| H8-6 | fixed | version.py bumps geo facts and runs geo.py --write |
| H8-7 | fixed | geo.py --write refuses when the facts don't check out |
| H8-8 | fixed | untracked files under src/knowledge/assets count as dirty |
| H8-9 | fixed | the packaged exe must say this version |
| H8-10 | fixed | signed exe but old zip: finishes the rest |
| H8-11 | fixed | site_cache.py --check never edits pages |
| H8-12 | fixed | build.yml fetches tags |
| H9-6 | kept | Where's the break? step values are tool output - English by design |
| H9-7 | open | My storage RTL: needs a look on Windows in Arabic before changing the layout |
| H9-8 | kept | feed names are data; country names follow Windows' language (.NET has no others without language packs) |
| H10-9 | kept | CHANGELOG is history |
| H10-10 | fixed | new-version and security-list tries kept across restarts |
| H10-11 | fixed | the outage page names the real host |
| H10-12 | fixed | follow, gmon, leagues stay out of the export |
| H10-13 | fixed | policy header lists everything online_lookups turns off |
| H10-14 | fixed | the queued note says what the saved copy leaves out |
| H10-15 | kept | not dead: the second half lists the failures for the log; whether SKIP fails is Adeeb's call |
| H10-16 | fixed | HTTP reads grow with the answer; the list gets 32 MB of room |
| H10-17 | fixed | READ ME: what can be switched off, and both download places |
| T1-4 | fixed | hotspot names that run on (iPhone15, GalaxyS24, Pixel8Pro, RedmiNote13) and "...'s phone" |
| T1-5 | fixed | Toolbox CSV guard skips every Unicode space, as Cv |
| T1-6 | fixed | verdict templates matched in English and the language now |
| T1-7 | fixed | the calm line says the reading now, not minutes it doesn't track |
| T1-8 | fixed | measure.ps1: never the --mcp helper; your copy restarted on early exits; typed values win over -Quick; seconds in the stamp; storage and apps pages |
| T1-9 | fixed | plain-HTTP fallback says why it may be; Cloudflare keeps the note |
| T1-10 | fixed | Bluetooth through Native.Searcher; the disk query already had a connect timeout |
| T2-2 | fixed | import asks whenever phonestandby/portal would turn on; reading trims |
| T2-4 | kept | mtr/ispreport write their own result files only - not a path from the phone, nothing that changes the app |
| T2-5 | fixed | dig +trace never follows a referral to a private or local address |
| T2-6 | kept | guessing; the scan list is information, not a verdict |
| T2-7 | fixed | Store.Read reads the last 8 MB, lines up to 4,096 |
| T2-8 | fixed | 30 s in all for an online lookup's answer |
| T3-1 | fixed | IPv6 score: the gateway must be on the same adapter; DNS that couldn't be asked reads "couldn't ask", not a pass |
| T3-2 | fixed | Cap forecast counts fractional days |
| T3-3 | fixed | Packets: dumpcap's exit code is read; a failed capture says so |
| T3-4 | fixed | CertChain: other chain failures are Lv3 (unknown), never fine |
| T3-5 | fixed | worker.js strips user/pass from URLs, on redirects too |
| T3-6 | fixed | Cases: "slow" reaches the PC keys; Sure for Lv0 needs a measured count |
| T3-7 | fixed | IspReport: cable from the primary adapter's type; "wide enough" only when it is |
| T3-12 | fixed | already done in eeeaf240 |
| T4-1 | fixed | Buddy: WorstLevel unknown is 3, no general/verdict line for it |
| T4-2 | fixed | Inspection `sure` used by Picks, DestCheck, SecChecks |
| T4-3 | fixed | Outlook: unknown levels stay unknown; "Rain unknown" row |
| T4-4 | fixed | Checkups: an unreadable file is never overwritten; merged on save |
| T4-5 | fixed | Outages: unreadable "mine" is null + pending, not empty |
| T4-6 | fixed | ToolMemory.Level counts unknown rows at lv 1/2 |
| T4-7 | fixed | Ready chips only from answers in the last 24 h |
| T4-10 | fixed | The red verdict event carries the path part from the levels (Ev.Part); Fun.Layer reads it, words only for History |
| T5-6 | fixed | RemoteDisconnect counts as locked |
| T5-7 | fixed | Before sleep: settings, usage and tool memory written, captures stopped |
| T5-4 | fixed | Windows' own "Set as metered connection" (DusmSvc UserCost=2, no admin) counts as metered for the checkup speed test |
| T5-5 | fixed | A failed settings write re-checks the folder; if it's gone, settings, log and portable data move to AppData from then on (the next start still reads the folder it chooses then) |
| T5-8 | fixed | Checkups note a sleep/network change during the run (Monitor.Epoch): verdict says to run again, those steps aren't kept, no "since" |
| T5-9 | fixed | The minute keeps its own link code; a minute flushed after sleep doesn't run the hourly jobs |
| T5-10 | fixed | SystemEvents.TimeChanged clears the cached time zone |
| T5-11 | fixed | Availability events are a soft change: the same network back keeps its rings, so flaps reach the outage log |
| T6-1 | fixed | devices.txt is read up to its own cap (40,000 rows), so nothing loaded is less than what was written |
| T6-2 | no change | README now says only minute history deletes itself after 3 days - the 400-day / baseline claim isn't there any more |
| T6-3 | fixed | Glyphs disposes the Matrix it keeps; the live-rect helpers read the transform once and dispose it |
| T7-1 | fixed | DASH sets found with IndexOf in one pass; a regex timeout reads as plain words |
| T7-2 | fixed | SecChecks.Run: system folder as working dir, capped stdout, stderr drained (it was already in the job) |
| T7-3 | fixed | parts.txt written flushed + renamed |
| T7-4 | fixed | Store.Write, EcKeys.Save and WriteSafe flush to the disk before the rename (Program.WriteFlushed) |
| T7-5 | fixed | Cert/RADIUS histories: one lock, lazy capped reads, flushed + renamed writes |
| T8-4 | fixed | A view keeps every widget style Settings offers (Corner.Known); the view card names them |
| T8-5 | fixed | Unpinning the watched first destination turns the all-day watch off - it never moves to another address |
| T8-6 | fixed | Phone-connected and crash balloons respect Alerts off, quiet hours, presenting and phone mute (the notes stay) |
| T8-7 | fixed | History off: usage, baselines and seen-apps are kept in memory only, not written |
| T8-8 | fixed | "Right now this PC sends" names the service board, watched devices and stream-server checks |
| T8-9 | fixed | The pace pick no longer undoes the calls answer |
| T8-10 | fixed | A Store copy saves Windows' real startup switch |
| T9-4 | fixed | The tool picture takes the worst row: a warning beside a fine row draws as a warning |
| T9-5 | fixed | USB power verdict: unknown when nothing could be read; "every device read fits (N not read)" when some couldn't |
| T9-6 | fixed | A missing delay-load DLL is a level-1 "starts; a feature may not work", not level 2 |
| T9-7 | fixed | Handles and disk latency stopped early say so; disk latency says the seconds it watched |
| T9-8 | fixed | New key: an unknown purpose or type is asked about; "standard"/"P-384 (...)" as the hint spells them are understood |
| T9-9 | fixed | FreeName skips folders too |
| T9-10 | fixed | Bank of Canada: all seven groups and both Canada series must be there, or it's stale and fetched again |
| T10-1 | fixed | Ask's DNS button opens the DNS race (tool:dnsrace); self-test follows |
| T10-2 | fixed | 14 tb. terms written; the example self-test now fails a tool without one |
| T10-3 | fixed | Security rows: measured only for the four that ask the network; the rest say Windows said so |
| T10-4 | fixed | Everything skips the flows of checkups that ask for a site - no default github.com |
| T11-1 | fixed | The checkup verdict and the busy flag are set together on the UI thread |
| T11-2 | fixed | Revoke and MTU completions drop a let-go run's late ending |
| T11-3 | fixed | Phone and assistant checks on the shared runner go one at a time |
| T11-4 | fixed | Markets search: Enter waits for the search in flight |
| T11-5 | fixed | Where's the break?: Stop is heard between steps and TTL probes; a stopped run says "Stopped", never a break |
| T11-6 | fixed | LiveCapture reader bound to its own tshark; a replaced one's lines are dropped |
| T11-7 | fixed | Timeline events go list → file → alert one at a time (an order lock; readers still only wait on the list) |
| T11-8 | fixed | One checkup at a time across the app (Problem page, Terminal, assistants) |
| T12-7 | fixed | VPN: whole trip graded; far side needs half its probes to answer (loss shown); the row names DNS server or gateway; "adds N ms" is worth a look |
| T12-8 | fixed | PC vs phone: a missing number is "Can't compare" (unknown); most PC requests failing counts as not online |
| T12-9 | fixed | GPN check: a far end that never answered is "Can't tell" (Stop was already handled) |
| T12-10 | fixed | Doctor snapshot marks sections it couldn't read whole (registry, adapters, hosts, tasks at the cap); the diff leaves them out. SystemComponent read as Unwanted does |
| T12-11 | fixed | Server change: a failed MX/NS/cert/banner read against an up server shows "not read this time"; the baseline keeps the last value |
| T12-12 | fixed | HideSecrets: numbers, prefixed/suffixed names, name: value; Bearer hidden first |
| T12-13 | fixed | Signed: a revoked signer is refused (cache-only revocation; unknown falls back to the signature); O= matched as its own part |
| T12-14 | fixed | SNMP: PoE off/unknown, LAG with no known members, printer with unread errors or other/unknown state, UPS source "other" - none green |
| T12-15 | fixed | Network sign-in with one log unread is unknown; an unreadable DHCP log is said |
| T12-16 | fixed | Listen: stopped or cut short says how long it listened, never "heard nothing in 60 s" |
| T12-17 | fixed | Streaming: no far readings = "not measured", never smooth; the dip grid covers 24 hours |
| T12-18 | fixed | Weekly: unmeasured game minutes and unanswered sessions aren't "smooth"; unknown blames count as unsure; the headline says when little was measured |
| T12-19 | fixed | UDP MTU: a refusal after the server answered stops the search ("at least N"); the QUIC no-answer text names the 1,200-byte minimum |
| T12-20 | fixed | Disk test: every 4 KB page unique; a test that wrote under 32 MB or timed no small reads isn't kept as the last result |
| T13-2 | fixed | "ddd t"/"dddd t" became Draw.Loc("ddd HH:mm") - the time shows, in the user's clock style |
| T13-3 | fixed | Draw.io export keeps only XML 1.0 characters (XmlOk) |
| T13-4 | fixed | Shell jq escapes every control character (JqStr) |
| T13-5 | fixed | Terminal copy and saved log drop ANSI/OSC sequences and control characters (ShPlain) |
| T13-6 | fixed | My storage and My apps draw names through Program.Plain |
| T14-3 | fixed | Security picture: a failed apps read says "Couldn't list the installed apps", never "None found" |
| T14-4 | fixed | Every tool is decided for phone/assistants: 19 read-only ones added (4 heavy), 7 stay on the PC; the example self-test fails an undecided tool |
| T15-4 | fixed | Stream check: Wi-Fi signal not read is unknown; "no loss" only when measured; a red step turns "Ready" into "Ready with care" |
| T15-5 | fixed | Cert compare: the same untrusted certificate on both paths is a problem, not green |
| T15-6 | fixed | Week heatmap: "all good" needs most of the hour measured |
| T15-7 | fixed | Trade card: no broker readings is "not measured", never "fine all session" |
| T15-8 | fixed | Over time: Smooth % over measured minutes only; best/worst day need an hour measured and a router reading |
| T15-9 | fixed | DNS race: failures and unanswered new names cost; a stopped race crowns no winner; yours is "as fast as any" only without failures |
| T15-10 | fixed | Journey: one-way or a sliver is "too little to call it healthy" |
| T15-11 | fixed | Link: "great shape" only when every row is clean and read |
| T15-12 | fixed | Is this PC secure?: a stopped run's verdict says not every part ran (unknown) |
| T16-2 | fixed | Mood: quips, koan clock and season lines need a measured calm past the PC |
| T16-3 | fixed | Hide: network kinds carry their number (router, provider, DNS, internet), so getting worse un-hides |
| T17-2 | fixed | Hover facts: INSIDE WINDOWS / PARTS & LINKS send nothing; disk latency and handles say how long they take |
| T17-3 | fixed | Kept tool answers read through Clock.Age everywhere (a time ahead is never fresh) - the last raw comparison changed |
| T17-4 | fixed | Ask's PC answer weighs the kept PC Care answers: "room right now - but a recent check found a problem" |
| T17-5 | fixed | Devices: a list cut at 3,000 says so; a device whose state Windows didn't give isn't "not plugged in" |
| T18-2 | fixed | VPN map: no connections is no verdict; nothing through an up VPN is worth a look |
| T18-3 | fixed | Pre-call: no router is unknown, not 0% loss; a router losing replies dents the verdict |
| T18-4 | fixed | Roast grade: loss and outages count at every grade; unknown loss can't earn an A |
| T18-5 | fixed | Compare connections: "Best for calls and games" needs 95% steady; loss averaged over minutes that measured it |
| T18-6 | fixed | Walk test: heavy loss is red; too few replies is never "good"; "every room good" needs signal or speed seen |
| T19-1 | fixed | Health "Look deeper" and phone/assistant runs keep their answers like a Toolbox run |
| T20-1 | fixed | already in eeeaf240 (Clock.AgeUtc / Clock.Age on the WorldChain and RirCountry files) |
| T21-1 | fixed | Self-test folders/files under the data folder get a unique name; the chain test puts back a file of its name |
| T22-1 | fixed | Used-laptop verdict names the parts that couldn't be read (unknown), never "the battery holds" unread |
| T22-2 | fixed | Sound test: no microphone found is "speakers work - no microphone to test" (unknown) |
| T23-1 | fixed | already in eeeaf240 (Clock.Age on the KEV list) |
| T23-2 | fixed | Outage map: list age read through Clock.Age |
| T23-3 | fixed | already in eeeaf240 (Clock.Age on the six-month review file) |
| T23-5 | fixed | Your week card built in the app's language: formats through L.T, blame names translated |
| T24-1 | fixed | Demo tour runs keep no answers and earn no points |
| T25-1 | fixed | Used-laptop verdict text lists every amber/red row - colour and words agree |
| T25-2 | fixed | Net cap: an unknown link speed or unmeasured disk is said (unknown), never "nothing caps it" |
| T25-3 | fixed | Why slow: NaN readings give an unknown verdict; amber rows below give an amber one |
| T25-4 | fixed | Printer: a queue/Spooler read that failed is unknown, not "nothing stuck" |
| T26-1 | fixed | already in eeeaf240 (NeedFetch refetches a forecast kept from the future) |
| T26-2 | fixed | Install dates ahead of tomorrow aren't "installed in the last 7/14 days" (MoreTools, PcHealth; Unwanted already) |
| T26-4 | fixed | Wi-Fi advisor and health, Line check (verdict, line, tips) and the health check cards in the app's language |
| T27-1 | fixed | Demo tour skips therapy, letter and certcal too (they write reports or the cert calendar) |
| T28-1 | fixed | VPN leaks: an IPv4 leg that couldn't run, or DNS listed on neither side, is "couldn't tell" |
| T28-2 | fixed | Address conflicts: an unreadable log gives no "none in 30 days" row |
| T28-3 | fixed | What changed: "nothing changed" only over what was read - unread sources are named (unknown) |
| T28-4 | fixed | Slow: a leg off or not measured (internet, CPU) is "nothing slow in what was measured" (unknown) |
| T29-1 | fixed | Installer/uninstaller in the app's language (from the installed settings, else Windows'); text wraps inside the card |
| T30-1 | fixed | Buddy face: grey (speechless) while nothing is known; an amber or red headline with no amber leg worries it |
| T30-2 | fixed | Pictures: a step that couldn't be checked is grey, not green (Stairs, cert card, snapshot diff) |
| T30-3 | fixed | Route picture: no route means no green road - it says there's no route |
| T31-1 | fixed | Events stamped ahead of now are left out at the source (EvLog.Recent) and in the three hand-written readers |
| T32-1 | fixed | "My PC is slow" and "Calls freeze" conclude amber when an amber row is above, never "all fine" |
| T33-3 | fixed | QR share sends Snap.Shown - still checking is "not sure", never "All good" |
| T34-1 | fixed | Not-yet-valid certificates are a problem on My certificates, My sites, My keys and the CA match |
| T35-1 | fixed | A minute with no measured second is filed as level 3 (unknown), not 0 |
| T35-2 | fixed | Friend bundle summary uses Snap.Shown ("-", not "OK", while checking) |
| T36-1 | fixed | Slow: red rows count in the catch-all, at their level |
| T36-2 | fixed | What's wrong: a red drive row leads at level 2, never "nothing is wrong" |
| T36-3 | fixed | Works at home, not on VPN: a refused door, a small packet size and a DNS answering made-up names each conclude amber |
| T37-1 | fixed | Where's the break?: the sign-in fetch honours Cfg.Portal and online-lookups-off; the proxy HEAD honours online-lookups-off |
| T38-1 | fixed | Plain path chip: "Internet · fine" needs the internet leg itself measured |
| T39-2 | fixed | by T32-1/T36-1: "My PC is slow" concludes at the level of any amber/red row it observed (WhySlow's included) |
| T40-1 | fixed | Widget market fetches stop when Markets is hidden; currencies only with Day's numbers on |
| T40-3 | fixed | Country lists: after a failed download, one retry in 6 h unless you press a button |
| T41-1 | fixed | Check my connection runs no speed test by default (opt-in only); the report says how to run one |
| T42-1 | fixed | already: Ask's ladder tests Bad() (1 or 2); the facts line follows |
| T42-2 | fixed | Therapy: level-3 events are information, never a trouble spell or the low point |
| T44-1 | fixed | Sports hidden: the widget and Streaming-page fetches stop too |
| T45-1 | fixed | Ask's PC answer: an unmeasured processor/memory/disk is "can't call it fine yet" |
| T47-1 | fixed | SNMP interfaces: counts only for columns read; unread ones are said and the line is unknown |
| T50-1 | fixed | Neighbour wars reads the last 7 days whatever Wi-Fi does; "now" only when the newest hour is recent |
| T50-2 | fixed | Remembered phones: a wrong-length key counts as unreadable; unreadable rows are kept on every save (Forget all clears them) |
| T51-1 | fixed | P-384 key index: unreadable lines are kept and written back; My keys says how many couldn't be read |
| T51-2 | fixed | Saved stream links: a file that couldn't be opened is set aside, never overwritten by the next save |
| T51-3 | fixed | Cert calendar: a run that read nothing doesn't refresh "last looked"; a full run drops sites taken off the list |
| T52-1 | fixed | Certificate/CSR names: a name it can't carry, or more than 30, is asked about - nothing made without it |
| T52-2 | fixed | Cert calendar says which entries weren't sites and that only 20 were checked |
| T53-1 | fixed | Is this PC secure?: installs are kept by name and version - an old copy shows beside the new |
| T55-1 | fixed | What's running: the detail card lists other files running under the same name (on demand - the 1 s sampler stays light) |
| T56-1 | fixed | Settings that couldn't be read are held (5 retries) and never written over |
| T56-2 | fixed | A store that couldn't be read is never written over; Delete clears the mark |
| T58-1 | fixed | Example-fill guard judges host:port, host/path and [IPv6] by the host; IPv6 outside 2001:db8::/32 fails |
| T58-2 | fixed | What's listening: one row per process (pid shown when names clash), each port group with its own scope |
| T59-1 | fixed | MIB index with an unreadable file is marked partial and rebuilt next time |
| T60-1 | fixed | Security checkup: partial runs say "N of M checks ran"; Copy as text marks it partial |
| T60-2 | fixed | Report: Send stays off once queued; the outbox keeps one copy of a report and refuses (never evicts) when full |
| T61-1 | fixed | Watched device: every ARP address of the MAC is tried, last-known first; the one that answers is kept |
| T62-1 | fixed | Problem checkup stopped early: never a green all-clear, says "Stopped early"; LastVerdict keeps the last finished one |
| T62-2 | fixed | Hall of Fame card: a queued card isn't queued again |
| T62-3 | fixed | Teams/Office page: a same-named exe outside Program Files / Windows / LocalAppData\Microsoft isn't labelled |
| T63-1 | fixed | Cert calendar: a failed file read isn't cached; a failed PC store read retries in 10 min, not tomorrow |
| T64-1 | fixed | Background "update broke it" names every change of that day (shared ByDay with the tool) |
| T65-1 | fixed | VPN check: a client name only counts from an installed place (shared Native.InstalledPlace) |
| T66-1 | fixed | Inspection: an empty or unreadable Windows trust list is read again after 10 min |
| T67-1 | fixed | Lab: unreadable management keys count as managed (asks for the tick) and are looked at again in 10 min |
| T67-2 | fixed | Device names: only a finished identification is kept; late answers are kept once in; description reads have a 5 s total |
| T67-4 | fixed | File facts kept per path and file time; a failed read isn't kept |
| T67-8 | fixed | Pcap: IPv4 total length 0 (offload) uses the frame's end |
| T69-1 | fixed | Restart Explorer ends and counts only %SystemRoot%\explorer.exe |
| T70-1 | fixed | Flow: an unreadable script isn't opened as an empty flow (no overwrite on Save) |
| T70-2 | fixed | sha256sum -c checks every sums file named |
| T70-3 | fixed | Game clocks wait while another game is open |
| T72-1 | fixed | Pop-up card cut keeps the last paragraph (the question) |
| T73-1 | fixed | Report (PDF): a late report from an older run is left alone (generation) |
| T74-1 | fixed | Cert compare, AAA, server-change and route histories: an unreadable history is never written over |
| T74-2 | fixed | Inside Windows: a failed refresh keeps the list; a failed first load retries after 30 s, not every paint |
| T76-1 | fixed | Find my match: uses the game as it is now; nothing saved while its editor is open |
| T78-1 | kept | PrivatePageCount in SYSTEM_PROCESS_INFORMATION is bytes (.NET's own PrivateMemorySize64 reads the same field) - no change |
| T80-1 | fixed | Connect: unreadable PC counters say "not cleared" instead of "not the cause" |
| T3-8 | fixed | = T3-5 above (worker.js strips user:pass) |
| T3-9 | fixed | = T3-6 above (Cases: "slow" reaches the PC keys) |
| T3-10 | fixed | = T3-6 above (Sure for Lv0 needs measured observations) |
| T3-11 | fixed | = T3-7 above (ISP report: cable and "wide enough" only when known) |
| T4-8 | fixed | ToolMemory.Level: a "u" row at Lv1/2 counts beside rows that judged |
| T4-9 | fixed | Ready chips coloured by today's answer only |
| T81-1 | fixed | PVID table flags a native VLAN that isn't on the switch or has no untagged ports |
| T81-2 | fixed | Listen: past 200 packets, a new sender / DHCP server is still kept |
| T82-1 | fixed | Slow and PC flows: unreadable counters read "not cleared", never "quiet" |
| T83-1 | fixed | Trade LOSS (1 MIN): the last 60 s by the samples' own time |
| T84-1 | fixed | Line Check: loss deduction keeps growing (up to 70) |
| T84-2 | fixed | OBS: the last 3 s of drops count, not only since the stream started |
| T85-1 | fixed | Is it down: with online lookups off the PC isn't tried or blamed; the phone's answer stands alone |
| T86-1 | fixed | Wi-Fi score: loss over 20% costs 60 |
| T86-2 | fixed | Line Check: latency deduction keeps growing (up to 70) |
| T87-1 | fixed | Wi-Fi score: router over 150 ms costs 60 |
| T87-2 | fixed | Line Check: dip-days deduction up to 30 |
| T88-1 | fixed | IPv6 readiness: a forbidden reach test is grey and out of the score (of 4) |
| T89-1 | fixed | Wi-Fi score: jitter steps 15 / 30 / 50 |
| T89-2 | fixed | Wi-Fi score: drops steps 5 / 25 / 50 |
| T90-1 | fixed | Stream score: a one-quality stream playing smoothly is 100 |
| T91-1 | fixed | Console verdict: a bad console leg is never "fine" |
| T91-2 | fixed | Pre-match: "nothing in the way" needs router, traffic and signal measured |
| T92-1 | fixed | Settings import: repeated keys count once (pins stay a list) |
| T93-1 | fixed | Stream no-ladder verdict uses the slow moments, like the score |
| T94-1 | fixed | Printer: stopped printing is a problem; other/unknown status is "can't tell" (grey) |
| T95-1 | fixed | Best/worst hours show the spikes (P95) they are ranked by |
| T97-1 | fixed | Check my PC: warned disks and screens with advice are never the ones cut; +N more counted |
| T99-1 | fixed | = T97-1 |
| T99-2 | fixed | Update-break: room for 800 updates / 600 driver events before filtering |
| T100-1 | fixed | Memory: below-rated sticks come first; +N more counted |
| T101-1 | fixed | Hosts file judged whole (up to 500,000 lines; more says so) |
| T102-1 | fixed | Disk picture: no made-up cache cliff - "too quick to draw" |
| T103-1 | fixed | SENDS: shares (SMB with your account), dc (DNS + 6 ports) |
| T103-2 | fixed | SENDS: asexplore (RIPEstat/PeeringDB), hotel (HTTP test page + DNS) |
| T104-1 | fixed | Felt-slow picture: no made-up timeline under YOUR RESULT |
| T104-2 | fixed | Neighbourhood picture: no made-up devices under YOUR RESULT |
| T104-3 | fixed | Memory picture: no made-up sticks/channels under YOUR RESULT |
| T106-1 | fixed | VPN-leak picture: no made-up green steps under YOUR RESULT |
| T106-2 | fixed | Gateway picture: no made-up 192.168.1.1 under YOUR RESULT (hops picture too) |
| T106-3 | fixed | Net-capacity picture: no made-up pipes under YOUR RESULT |
| T107-1 | fixed | Call priority: UDP-family call packets only; green only when most are marked |
| T108-1 | fixed | SENDS: certcmp (TLS handshake), route (DNS for a name), printer (printer ports) |
| T109-1 | fixed | Duplicate-IP picture needs the "Address conflicts" row; unread log gets no picture |
| T109-2 | fixed | Hash picture: no made-up fingerprint or "does NOT match" when nothing was read |
| T111-1 | fixed | Network Doctor: an unreadable snapshot says so, never "Nothing changed" |
| T111-2 | fixed | UDP-MTU picture: no made-up 1452 under YOUR RESULT |
| T114-1 | fixed | DNS compare: SERVFAIL/REFUSED can't compare; NXDOMAIN isn't the same as an empty answer |
| T114-2 | fixed | Kick-off outlook: a week the line was down counts as a drop |
| T114-3 | fixed | Game compare: an unreadable file is never written over |
| T116-1 | fixed | DASH $Number%0Nd$ width capped at 2 digits |
| T119-1 | fixed | HLS/DASH ladder: set-based dedupe, at most 200 qualities |
| T120-1 | fixed | DNS race: REFUSED/SERVFAIL are failures, not fast answers |
| T120-2 | fixed | already done (DnsAsk.Answered: NXDOMAIN counts as a failure) |
| T120-3 | fixed | Mail protection: SERVFAIL/REFUSED is "couldn't check" |
| T120-5 | fixed | Domain controllers: an answer with no SRV records is red, not "0 listed" |
| T121-1 | fixed | KEV list: at most 5,000 entries, future dates dropped |
| T122-1 | fixed | Roams picture reads the event rows (levels 6/7) |
| T122-2 | fixed | Listening: an unread connection table says so, not "0 ports" |
| T123-1 | fixed | ARP: Arp.Table(out failed); a failed read isn't "0 neighbours" |
| T123-2 | fixed | Security headers: an error page (4xx/5xx) isn't judged |
| T124-1 | fixed | Sports: at most 300 games kept per feed |
| T125-1 | fixed | Saved Wi-Fi: profiles that couldn't be read are counted; "none open" only when all were read |
| T125-2 | fixed | Hotel check: unread neighbour table isn't "none - kept apart" |
| T127-1 | fixed | Trusted roots: a machine-store interceptor is named even beside a user root |
| T129-1 | fixed | Overlap: "none" only when every adapter and the route table were read |
| T168-1 | fixed | Disconnects: VPN drops counted by event level, not words |
| T170-1 | fixed | What changed: updates and sleep/wake chosen by provider and event number |
| T172-1 | fixed | 802.1X: 15503 disconnected and 15514 failed by number |
| T175-1 | fixed | Six months: a stopped run isn't saved |
| T181-1 | fixed | KEV: an answer under 90% of the kept list doesn't replace it |
| GATE-M1 | fixed | already done - Lv3 "u", "off", "too old" rows qualify the verdict |
| GATE-M2 | fixed | already done - an answer without its list is refused |
| GATE-M3 | fixed | already done - map and log use MineAt; history filters by End |
| GATE-M4 | fixed | already done - "installed after" is Lv3 with the caveat |
| GATE-M5 | fixed | already done - provider-out rules lead network flows only |
| GATE-M6 | fixed | already done - not-sent kept regardless of age (500 cap) |
| H1-40 | fixed | already done (measured_seconds_ago / readings_stale) |
| H1-39 | kept | old Ask - replaced by MindBot (Adeeb's decision); not changed here |
| H1-42 | kept | old Ask - replaced by MindBot |
| H2-38 | fixed | heading says "not changed for 6 months" (it measures last-changed) |
| H2-39 | fixed | EstimatedSize read as unsigned; over 1 TB (written in bytes) ignored |
| H3-19 | fixed | already done (Reset clears NoPhone) |
| H3-20 | fixed | already done (timeout vs not found) |
| H3-21 | fixed | page menu hover uses the row's width, like the paint |
| H4-22 | kept | wuauserv "manual" is Windows' normal trigger-start - not a sign updates are off |
| H4-23 | fixed | already done (README no longer states a count) |
| H5-25 | fixed | already done (own-country dot) |
| H6-10 | fixed | already done (left press and release on the same row) |
| H6-11 | fixed | palette rows give their title and line to screen readers (ToString) |
| H6-12 | fixed | already done |
| H6-13 | fixed | already done (SpeedRows includes the day plan) |
| H6-14 | fixed | already done (settingsNote survives the reopen) |
| H6-15 | fixed | already done (ClipTip) |
| H7-18 | fixed | already done |
| H7-19 | fixed | already done |
| H7-20 | fixed | already done |
| H7-21 | fixed | already done |
| H8-13 | fixed | already done (fonts step || goto fail) |
| H8-14 | fixed | release.ps1 zips by hand with "/" entry names |
| H8-15 | fixed | already done (sitemap checked before writing; string subjectOf handled) |
| H8-16 | fixed | already done (every homepage's count is checked) |
| H8-17 | fixed | geo facts cite the v1.1.8 tag commit |
| H8-18 | fixed | already done (version.py checks store_listing's exit code) |
| GATE-H8-2 | fixed | already done (learnsite.py keeps the committed sw.js) |
| H9-9 | fixed | already done (zh homepage in the tuple) |
| H9-10 | kept | Arabic dual/11+ forms need plural support in L.T - a translation-engine change, listed for 1.1.10 |
| H10-18 | fixed | already done (SelfTest.Site.cs implements SiteTests) |
| H10-19 | fixed | already done (config.* matched before signalling) |
| H10-20 | fixed | runmono.sh and CLAUDE.md point at the baseline file instead of a stale count |
| T1-11 | fixed | one helper Draw.D1 (decimal chosen after rounding) used by the ISP report, Gamer, Journey and TCP info |
| T1-12 | fixed | already done |
| T3-13 | fixed | already done (one drive per try; discard storm judged) |
| T4-11 | fixed | MemStr: KB under 1 MB; unit chosen after rounding |
| T4-12 | fixed | PC Care header says the day when the check isn't from today |
| T5-12 | fixed | already done |
| T5-13 | fixed | already done (kick-off said on wake up to 15 min after the start) |
| T5-14 | fixed | already done |
| T6-4 | fixed | already done (JobsPerMinute counts the Brain PC jobs) |
| T6-5 | fixed | already done |
| T6-6 | fixed | already done |
| T6-7 | fixed | already done (packs built outside the lock) |
| T6-8 | fixed | already: HOW-TO-USE lists Sports fan, the Gamer + Streamer names and 中文 |
| T6-9 | fixed | CONTRIBUTING: the real release steps (version.py, publish, finish-release signing, winget, Store); CLAUDE.md: site_cache.py writes docs/locale/*.js |
| T7-6 | fixed | PEM blocks found by a linear scan, not a backtracking regex |
| T7-7 | fixed | already done |
| T7-8 | fixed | already done |
| T7-9 | fixed | already done |
| T7-10 | fixed | already done (trace rolls at 256 KB - self-test) |
| T8-11 | fixed | already done |
| T8-12 | fixed | already done |
| T9-11 | fixed | already done |
| T9-12 | fixed | Environment: no PATH at all is red, not "every folder exists" |
| T9-13 | fixed | Replay: "no offer", "no ACK" and "no RA" in a capture read only in part are grey and say "in the part read" |
| T9-14 | fixed | already done (the four dead members are gone) |
| T10-5 | fixed | already done (basis text changed) |
| T10-6 | fixed | privacy page: what an uninstall keeps (key list, recipients, certificates, points, your lines) and that Documents\AdeeboMeter is never touched - six languages, dated 19 Dec |
| T10-7 | fixed | already done |
| T10-8 | fixed | already done |
| T10-9 | fixed | already done |
| T10-10 | fixed | already done |
| T10-11 | fixed | conhost is "leave it" (closing it ends the console program) |
| T10-12 | fixed | already done (codes up to 8 letters) |
| T11-9 | fixed | already done (Reset under pcLock) |
| T11-10 | fixed | already done |
| T11-11 | fixed | already done |
| T12-21 | fixed | already done |
| T12-22 | fixed | already done |
| T12-23 | fixed | already done |
| T12-24 | fixed | already done (next day's hours read) |
| T12-25 | fixed | already done (PC fine only with CPU and memory measured; loss unknown is grey) |
| T13-7 | fixed | already done (BOM) |
| T13-8 | fixed | Export, Remote, Report and Relay JSON all go through Json.Write; Trunc never splits a pair |
| H1-41 | fixed | already done (only asks that ran are listed) |
| H1-43 | kept | the ongoing outage's "so far" length refreshes with the 60 s list - cosmetic, by design |
| H1-44 | fixed | already done |
| H1-45 | kept | adeebometer.com is our own static site; nothing on it reflects a parameter |
| H1-46 | fixed | MCP: ids must be a string or number; one bad message returns an error instead of ending the session |
| H2-36 | fixed | Size: unit after rounding (no "1024 GB"/"1024 MB"); Age never negative |
| H2-37 | fixed | "Files in this folder" is never folded into "N smaller folders" |
| H2-40 | fixed | Storage trail: names cut, the middle folds into "…" so it fits beside the total |
| H4-21 | fixed | Break check tries servers in use now first (app and port already paired) |
| T13-9 | fixed | Moments, Replay, WhyFails and link-rate durations/rates: unit picked after rounding |
| T14-5 | fixed | NOW line: hidden Wi-Fi signal is grey; no adapter is "not yet", never "Cable" |
| T14-6 | fixed | already done (whole-word matches) |
| T14-7 | fixed | already done (onlinemin raised asks first) |
| T14-8 | fixed | already done (exponents read) |
| T15-13 | fixed | PathLv: waiting/unknown legs are unknown (Levels.Combine) |
| T15-14 | fixed | Toolbox last-run dot uses ToolMemory.Level |
| T15-15 | fixed | Security picture lock: Levels.Combine - fine only when every part was |
| T15-16 | fixed | already done (silent end with 1-3% loss is "can't tell") |
| T15-17 | fixed | already done (proxy + failed DNS says so) |
| T16-4 | fixed | already done (all-unknown is speechless) |
| T16-6 | fixed | "Why it started": a startup entry counts only when its command points at this file |
| T16-7 | fixed | already done (the day is stamped) |
| T16-8 | fixed | already done (failed PNG write retries and says why) |
| T17-1 | fixed | already done (featured tools from other groups) |
| T17-6 | fixed | already done |
| T17-7 | fixed | already done |
| T100-2 | fixed | Domain controllers: the real count, "+N more", and a row saying only the first 3 were tested |
| T100-3 | fixed | SENDS for udpmtu: don't-fragment UDP (QUIC 443 / DNS 53), no pings |
| T100-4 | fixed | History pins: a "+N older" chip reaches every pin |
| T101-2 | fixed | Before/after snapshot reads the whole hosts file (up to 500,000 lines) |
| T101-3 | fixed | What changed: up to 5,000 uninstall entries per key before the date filter |
| T102-2 | fixed | Hidden warning comes back when a path leg that wasn't bad goes bad |
| T102-3 | fixed | Widget mini graph: the first seconds fill from the right (RightAlign) |
| T102-4 | fixed | Pin watch header counts pings instead of claiming minutes it can't vouch for |
| T102-5 | fixed | Trade chart: the last 600 seconds by the clock, ending now |
| T102-6 | fixed | Commodity groups placed by date on the range's axis |
| T102-7 | kept | the sparkline claims no span on screen (comment corrected); the card's age label already says how old the newest ping is |
| T103-3 | fixed | SENDS: v6routers and mibs send nothing |
| T103-4 | fixed | What's listening: "+N more programs" row past 25 |
| T103-5 | fixed | SNMP interfaces: busiest by share of speed first; "the 40 busiest shown" |
| T103-6 | fixed | already done (drive chips aren't capped) |
| T103-7 | fixed | Hidden warnings: one hide per kind, kept side by side |
| T104-4 | fixed | Graphics picture: no made-up card under YOUR RESULT |
| T105-1 | fixed | Suspect check: up to 20,000 uninstall entries before the date filter |
| T105-2 | fixed | Unwanted apps: up to 20,000 uninstall entries before the filters |
| T105-3 | fixed | Is this PC secure: every installed app compared (up to 20,000 per key) |
| T106-4 | fixed | Teams picture: no "UDP gets through" when the test couldn't start |
| T106-5 | fixed | ping6 picture: no made-up neighbour steps when nothing was pinged |
| T107-2 | fixed | Route list header counts the routes it lists |
| T107-3 | fixed | Shell escapes read left to right ("\\n" is backslash + n) |
| T107-4 | fixed | Editor :s refuses a result over 5 MB, like paste and yank |
| T108-2 | fixed | SENDS: owners (trace + RIPEstat/PeeringDB), ip46 (TCP 443 v4/v6, no pings) |
| T109-3 | fixed | arpwho picture: no made-up reply when no ARP was sent |
| T109-4 | fixed | syslog/trap/netflow/wol pictures: none without a "Sent" row |
| T109-5 | fixed | SENDS for dupip: nothing - it reads Windows' log |
| T110-1 | fixed | already done (printf escapes read in the program only) |
| T110-2 | fixed | tr sets read escapes left to right (one shared ShUnesc) |
| T110-3 | fixed | sed replacement read left to right (SedRep: \1, &, \&, \n, \t, \\) |
| T110-4 | fixed | awk sub/gsub stop at 8 M characters like joining |
| T111-3 | fixed | SMTP path picture: none when no server was reached |
| T111-4 | fixed | SSH picture: none when nothing was knocked on |
| T111-5 | fixed | RDP picture: no "3389 open" when nothing was knocked on |
| T111-6 | fixed | udpsend/tcpsend/twamp/radiuslab pictures: none when nothing went out |
| T111-7 | fixed | https picture: none when no handshake happened; any refused ("u") run gets no picture (one rule in PaintToolVisual) |
| T112-1 | fixed | awk replacement read left to right (AwkRep) |
| T112-2 | fixed | seq -s capped as it grows |
| T112-3 | fixed | printf counts what one format builds against the 8 M cap |
| T112-4 | fixed | awk printf/sprintf stop at 8 M characters |
| T113-1 | fixed | Month report lists every provider dip (500, then "and N more") |
| T113-2 | fixed | Devices on your network: router first, sorted before the 40 are kept, "+N more" row |
| T113-3 | fixed | Sports consent text says the real pace (30 min, 1-5 min around a followed game) |
| T114-4 | fixed | SNMP since-last-run: all counters n/a is "couldn't compare", not "nothing grew" |
| T115-1 | fixed | ISP report outages: the longest first, the rest counted |
| T115-2 | fixed | Currency consent text: fetched while the page is open or the widget shows a currency |
| T115-3 | fixed | Proxy picture: none when Windows wasn't asked |
| T116-2 | fixed | DASH $$ is a literal $ |
| T117-1 | fixed | HTTP picture: none when no page came back |
| T117-2 | fixed | NTP picture: none when no time came back |
| T117-3 | fixed | RADIUS/TACACS picture: none when nothing was sent |
| T117-4 | fixed | Key pictures: none when nothing was made |
| T117-5 | fixed | Hosts / DNS-rules pictures: none when the file or DNS wasn't read |
| T119-2 | fixed | Decide.Fill: one pass - inserted text is never read as a {key} |
| T120-4 | fixed | SMTP path MX: SERVFAIL/REFUSED is "couldn't check"; NXDOMAIN is "doesn't exist" |
| T121-2 | fixed | Weather places: a set, parsing stops at the 8 shown |
| T121-3 | fixed | Redact: the Wi-Fi name is hidden before the placeholders go in |
| T122-3 | fixed | GPO picture reads the producer's "Applied" rows; none when nothing listed |
| T122-4 | fixed | Crash picture matches the short, translated day names the producer writes |
| T122-5 | fixed | Shares picture: none when nothing was listed |
| T122-6 | fixed | Port picture: none when no knock happened (red alone isn't "dropped") |
| T122-7 | fixed | Mail picture: none when no greeting was read |
| T122-10 | fixed | Certificate card: none when the certificate couldn't be read |
| T122-11 | fixed | NRPT: rules that couldn't be read aren't "none" |
| T122-8 | fixed | DSCP picture: none when nothing was pinged |
| T122-9 | fixed | Firewall picture: a blank app box is a "u" refusal - no picture (one rule) |
| T123-3 | fixed | HTTP timing: a fast error page makes the headline amber and says the status |
| T123-4 | fixed | Mail check: a non-220 greeting stops there - no "STARTTLS not offered" from a refusal |
| T124-2 | fixed | Clean: the home folder placeholder can't be matched by a username |
| T125-3 | fixed | Is it down: a 5xx answer counts as down |
| T126-1 | fixed | Bank of Canada series: believable dates only, at most 7,300 days |
| T127-2 | fixed | Arp.Table() throws on a failed read; consumers say "couldn't read" and mark nobody gone |
| T127-3 | fixed | Name broadcasts: NetBIOS that couldn't be checked isn't "all off" |
| T128-1 | fixed | Weather forecast: one entry per hour, at most 200 |
| T129-2 | fixed | Program connections: a failed read says so, never "reading..." forever |
| T129-3 | fixed | Route table: empty (a failed read) says "couldn't read", never "NO ROUTE" or "0 routes" |
| T129-4 | fixed | Time source "unknown" is grey, not green |
| T130-1 | fixed | Apps with attacked flaws: amber first, the rest counted past 12 |
| T131-1 | fixed | Commodity index: one value a date before the last five |
| T131-2 | fixed | World outages: one event per code and start, one service per name |
| T131-3 | fixed | Network neighbours: one row per ASN |
| T131-4 | fixed | Sports: one row per game (league, teams, start) |
| T131-5 | fixed | Sports headlines: one story per link |
| T132-1 | fixed | VPN: a failed route read makes "what goes through it" unknown, not "split tunnel" |
| T132-2 | fixed | Destination route: only RPKI "valid" is green; unknown/unsigned grey |
| T132-3 | fixed | compare failure says "Couldn't read History" and retries after 2 min |
| T133-1 | fixed | firewall rules: all matches kept, blocks first, top 30; early stop said and grey |
| T134-1 | fixed | CISA list deduped by CVE |
| T134-2 | fixed | MX list deduped by host |
| T135-1 | fixed | LSA: unread Device Guard is grey "Windows doesn't say", not "off" |
| T136-1 | fixed | Air log: your own access point always in the 40 |
| T136-2 | fixed | WlanApi.LastCapped; lab note says "400+" when Windows gave more |
| T137-1 | fixed | Resolve.Uniq at the source (Addresses, Strict, Toolkit.Open) |
| T138-1 | fixed | Firewall: unread Security Center = grey "couldn't tell", not OFF |
| T138-2 | fixed | hostnamectl: chassis left out when WMI unread |
| T139-1 | fixed | same source dedupe as T137-1 |
| T140-1 | fixed | Routes.LastCapped; Visibility says "5000+ routes" |
| T140-2 | fixed | WLAN interface pick reads up to 64 adapters |
| T140-3 | fixed | Arp.LastCapped; Visibility and Picks add "+" |
| T141-1 | fixed | Security.OtherFirewallOn shared; WinEvidence off profile with another firewall on is grey, unread is grey |
| T141-2 | fixed | DefSig: Defender status unread + another AV on = not a risk |
| T142-1 | fixed | "and N more" counted after dedupe |
| T143-1 | fixed | process snapshot guard raised to 50000 (far past any real PC) |
| T143-2 | fixed | DXGI loop to 256; it ends at NOT_FOUND |
| T144-1 | fixed | Security.FirewallOff shared; firewall rules tool says when the firewall is off |
| T144-2 | fixed | Doctor snapshot also records proxy and firewall policy values |
| T145-1 | fixed | PC report counts restarts and crashes apart from changes |
| T146-1 | fixed | SNMP walk hitting max says "stopped at N values" (partial note shows) |
| T147-1 | fixed | Memory integrity: switched on but not running (WMI) is amber |
| T147-2 | fixed | Over time snapshot records proxy policy values |
| T147-3 | fixed | WPAD reads the PC-wide blob when ProxySettingsPerUser = 0 |
| T148-1 | fixed | Story: listening/unbound sockets not counted as connections |
| T149-1 | fixed | SNMP walk cap now reports partial (T146-1 at source) |
| T149-2 | fixed | PcHealth Size: unreadable folders mark the size as a floor |
| T150-1 | fixed | firewall service turned off (MpsSvc Start=4) = every profile off |
| T150-2 | fixed | new ProxyReg (effective, per-machine aware) used by the snapshot |
| T150-3 | fixed | VpnAware uses ProxyReg |
| T150-4 | fixed | DestCheck.ProxyInfo uses ProxyReg ("?" when unread) |
| T150-5 | fixed | WhyFails proxy rows use ProxyReg |
| T151-1 | fixed | Reach: a body cut by the connection is said, not shown as whole |
| T152-1 | fixed | program connections: idle BOUND sockets not counted as TCP connections |
| T152-2 | fixed | Neighbours headline counts learned entries; fixed ones apart |
| T153-1 | fixed | WinEvidence: firewall service turned off is said, per-profile rows skipped |
| T154-1 | fixed | Visibility ARP count = learned entries |
| T155-1 | fixed | HTTP card says when only part of the header arrived |
| T155-2 | fixed | Lab TCP reply says why reading ended (broke/stopped/4 KB) |
| T156-1 | fixed | Windows Update service turned off is said (amber; grey on company PCs) |
| T157-1 | fixed | shares headline counted by type (folders, printers, other) |
| T158-1 | fixed | NCSI: a 200 cut short is "can't tell", not a portal |
| T158-2 | fixed | SNMP v3 legs say port unreachable too (shared Unreach) |
| T158-3 | fixed | SNMP and RADIUS probes: ICMP refusal said, not "silent" |
| T16-5 | fixed | already fixed: no answer is red, jitter "not measured" |
| T160-1 | fixed | shares picture: "SHARES ON", grouped by type, footer wording |
| T161-1 | fixed | already ReadBlock (reads to the end) |
| T161-2 | fixed | dig: port unreachable said as "refused", not silence |
| T162-1 | fixed | srvchange timeline uses the producer's level |
| T162-2 | fixed | listen picture: one-address doors green, caption/footer say network-reachable TCP only |
| T163-1 | fixed | banner read until the line ends (3 s) |
| T163-2 | fixed | Toolkit.OpenWhy says why a connect failed (no DNS, refused, timeout); cert and TLS rows use it |
| T163-3 | fixed | revocation "couldn't be reached" wording (not "10 s") |
| T164-1 | fixed | felt-slow picture matches the producer's own kinds (notpc lights nothing; every language) |
| T164-2 | fixed | narrowest pipe colour from the row's level |
| T164-3 | fixed | board picture: invalid/over-cap entries are "not checked", never down or "every service answered" |
| T165-1 | fixed | SNMP interfaces: a cut walk neither replaces the snapshot nor is diffed |
| T165-2 | fixed | world path: a trace with only fewer known places isn't "changed" and doesn't replace the kept path |
| T165-3 | fixed | Knock keeps why (refused, no DNS); board, broker and ingest rows say it |
| T166-1 | fixed | verdict layer: a part named only to clear it ("router is fine") doesn't count |
| T166-2 | fixed | allips caption says "N OF M" when capped or stopped |
| T167-1 | fixed | settings snapshot: a part-read isn't saved and missing keys aren't "gone" |
| T167-2 | fixed | trading line check: refused knocks give "Your broker refused", not loss |
| T167-3 | fixed | game ping: no DNS / refused isn't filed as loss; server card says why |
| T168-2 | fixed | sweep picture caption says "IN YOUR /24" on a wider network |
| T168-3 | fixed | space treemap: the whole measured total, "the rest" box draws |
| T169-1 | fixed | trading watch: refused knock is NoProbe with a status line, not loss |
| T169-2 | fixed | pin watch: a name that doesn't resolve isn't a lost ping; card says so |
| T169-3 | fixed | RADIUS before/after: attributes compared only between signed answers |
| T17-8 | fixed | already: lanes wiped under sendLock |
| T17-9 | fixed | already: a failed read is retried on the next answer |
| T171-1 | fixed | a crashed or stopped tool run never becomes the compare baseline |
| T172-2 | fixed | Wi-Fi hardware from the adapter list, not netsh words |
| T172-3 | fixed | ipconfig refusal recognised in any language (short, no records) |
| T173-1 | fixed | a trace stopped part-way isn't kept as the last path |
| T173-2 | fixed | Terminal: a stopped tool run isn't kept as the last answer |
| T174-1 | fixed | w32tm access denied by its code 0x80070005 (any language) |
| T176-1 | fixed | "stuck on old TLS" only for SEC_E_ALGORITHM_MISMATCH; other handshake breaks worded honestly (5 languages) |
| T176-2 | fixed | nltest with no output: grey "couldn't ask", not "no domain controller ()" |
| T177-1 | fixed | world chain: failed lookups never replace a drawing; an offline one is redrawn once lookups are on |
| T178-1 | fixed | 802.1X category reads the reason, ignores "Profile Name:" |
| T178-2 | fixed | switch finder and match finder: an instant capture failure is said, not "nothing heard" |
| T179-1 | fixed | Bank of Canada: a thin answer only updates what it carries; kept file only from a whole answer |
| T179-2 | fixed | exchange rates: a thin answer merges, isn't the day's table or the kept file |
| T179-3 | fixed | Valve list: a much shorter answer keeps the old list |
| T18-10 | fixed | already: too few checks is grey "too few checks to call it" |
| T18-11 | fixed | already: PingLevel(ok, sent) counts sent pings only |
| T18-12 | fixed | deep test: inputs that only ended at the limit make the line SLOW (a fail), never ok |
| T18-13 | fixed | already: loss colours the headline; jitter only across real neighbours |
| T18-7 | fixed | USB verdict grey when power saving couldn't be read |
| T18-8 | fixed | DNS, ROUTE and certificate cards take their step's level (slow DNS amber, no route red) |
| T18-9 | fixed | already: weak key / SHA-1 in the verdict and amber |
| T180-1 | fixed | 802.1X hint: reason first, "Profile Name:" field ignored |
| T180-2 | fixed | scheduled tasks: no task rows read = grey "couldn't list them" |
| T181-2 | fixed | weather: a short answer keeps later known hours |
| T19-2 | fixed | already: the problem line says its age |
| T19-3 | fixed | already: gated tools aren't run by the tour |
| T20-2 | fixed | already: one number (Cfg.NavMax) |
| T20-3 | fixed | already: no half surrogate pairs |
| T20-4 | fixed | already: Settings keeps LastFaith too |
| T20-5 | fixed | sign.ps1: a signature without a timestamp counts as not signed |
| T20-6 | fixed | already: a copy dated ahead is fetched again |
| T21-2 | fixed | already: counts the card's whole list |
| T21-3 | fixed | buddy sheet height uses the paint's column count |
| T21-4 | fixed | already: lookups held off so both checks run |
| T22-3 | fixed | already: unknown layers counted apart |
| T22-4 | fixed | already: unknown channels/ceiling make the verdict grey |
| T22-5 | fixed | disk speed with the disk not found: read/write shown, not judged against a guessed ceiling |
| T22-6 | fixed | already: "Location off" grey |
| T23-4 | fixed | already: Clock.Age treats a future file time as stale |
| T24-2 | fixed | already: KeepReal - test lines never push real history out |
| T25-5 | fixed | already: amber "In use now"/"Link" reach the verdict |
| T25-6 | fixed | CPU verdict amber when it slowed within seconds or runs on battery |
| T25-7 | fixed | already: "an SSD with room" only when both were read |
| T25-8 | fixed | single-channel memory is a narrowest pipe even beside a graphics card |
| T26-5 | fixed | already: all six names translated |
| T26-6 | fixed | market parsers drop days ahead of today (Bank of Canada, BCPI, ER table) - the stale tests then work |
| T27-2 | fixed | the tour showing an example doesn't count as you opening it |
| T27-3 | fixed | already: Volatile.Read/Write |
| T28-5 | fixed | already: watched hours qualify "no drops" |
| T28-6 | fixed | already: server verdict names the amber leg |
| T29-2 | fixed | Stream and Trade pages translate the blame names |
| T29-3 | fixed | already: public NXDOMAIN is grey |
| T29-4 | fixed | already: Clock.Age treats a future removal time as old |
| T30-4 | fixed | already: gauge grey while checking |
| T30-5 | fixed | already: chip text in its own colour |
| T30-6 | fixed | already: all-unknown run is "speechless" |
| T30-7 | fixed | already: Terminal headline grey while checking |
| T31-2 | fixed | already: "Fine before" under a live problem |
| T31-3 | fixed | Ready chips: checked-fine green edge, never-checked fainter |
| T32-2 | fixed | already: the tour skips tools that keep data (Keeps) |
| T32-3 | fixed | Lab failure notes and game notes translated (5 languages) |
| T33-1 | fixed | already: dots use Shown (grey while checking) |
| T33-2 | fixed | already: verdict tile uses Shown |
| T34-2 | fixed | already: unread sources are listed |
| T34-3 | fixed | GPU per app: counters listed but none read = grey, not "nothing uses it" |
| T34-4 | fixed | already: Valve refresh honours online_lookups = off |
| T35-3 | fixed | already: ENG card uses Shown |
| T35-4 | fixed | already: phone gets -1 while checking |
| T35-5 | fixed | already: evening line never over "Checking" |
| T36-4 | fixed | site check: a re-signed certificate makes the verdict amber and says so |
| T36-5 | fixed | drops: no drops but unsettled Wi-Fi (roams, falls, weak) is amber |
| T37-2 | fixed | hotel check honours online_lookups = off |
| T38-2 | fixed | no greeting before "Checking..." |
| T39-3 | fixed | VPN: DNS amber reaches the verdict; "couldn't tell" keeps it from green |
| T39-4 | fixed | VPN: a red door verdict isn't overwritten by the packet-size step |
| T40-2 | fixed | About: widget-driven sports and hourly weather paces said (5 languages) |
| T41-2 | fixed | game lag journey: 3+ spikes reach the verdict |
| T42-3 | fixed | week grid: information events never explain a bad hour |
| T42-4 | fixed | "around then" lists only amber/red events |
| T43-1 | fixed | USB power saving judged by the current power source |
| T43-2 | fixed | game lag: provider verdict names an amber home leg too |
| T44-2 | fixed | Keep It Light honours the hidden Markets section |
| T44-3 | kept | per-run paces for dead symbols, quotes, sports, BoC: each is a bounded retry (minutes), persisting every clock adds file churn; the two that could repeat alerts or hammer a free API (T46-1, T46-3) are persisted |
| T45-2 | fixed | What's happened badge: information events never paint it red |
| T45-3 | fixed | Sports page pill: a live problem beats "not measured" |
| T46-1 | fixed | Keep It Light alert times kept on disk (casual.txt) - no repeat after restart |
| T46-2 | fixed | hidden Gamer Zone: Settings, About and the checks-a-minute count say nothing is sent (5 languages) |
| T46-3 | fixed | exchange-rate failures kept on disk - a restart doesn't ask again at once |
| T47-2 | fixed | SNMP sensors: no scale/precision = raw value, not guessed units; all states unread = grey |
| T47-3 | fixed | SNMP rates: device restart between reads is amber and said |
| T47-4 | fixed | restarting Explorer: a refused end is said (5 languages) |
| T47-5 | fixed | unknown power source: Wi-Fi advice, CPU Power row, health check and USB power saving don't assume "plugged in" |
| T48-1 | fixed | About ledger dots follow the same tests as the text (phone room, policy); policy reason said (5 languages) |
| T48-4 | fixed | six-month review: no balloon when it couldn't be saved |
| T49-1 | fixed | already: Levels.Combine on the NOW line |
| T49-2 | fixed | already: info-only reads "N not checked", not "not checked yet" |
| T49-3 | fixed | plan calculator: counts optional, each item split on commas/and, unknowns listed |
| T50-3 | fixed | AltGr check reads every layout (up to 512) instead of calling many "safe" |
| T48-2 | fixed | air log winner kept by group key - two same-named access points never both crowned |
| T48-3 | fixed | ring per day uses your width on that day |
| T51-4 | fixed | walk test rooms keep date and network; card says when and flags another network (5 languages) |
| T51-5 | fixed | device inventory: unreadable rows and orphaned watches are written back, original dates kept |
| T52-3 | fixed | sequence steps at Lv3 are grey, not green |
| T53-2 | fixed | driver list folds only true duplicates - twins with different drivers both show |
| T54-1 | fixed | export uses the same grey for Lv3 steps |
| T54-2 | fixed | chain files over 8 are said |
| T54-3 | fixed | drivers: problem devices past 20, turned-off count, and USB history cut all said |
| T55-2 | fixed | checkup "Why" says +N more past 8 |
| T56-3 | fixed | time pins: big files read to the newest pins; a failed read retries and never erases the file |
| T57-1 | fixed | usage per network: "+N more" row adds up the rest |
| T57-2 | fixed | Learn packets card says "the first 30" |
| T57-3 | fixed | ISP report path draws all 24 hops kept |
| T58-3 | fixed | speed test servers: provider header from the whole group |
| T58-4 | fixed | delay by network: consecutive stretches, so A > B > A isn't merged |
| T58-5 | fixed | money game: the panic ghost's new money stays out until the buy-back |
| T59-2 | fixed | site checks: sites past 10 are said |
| T59-3 | fixed | story: no router time = provider gap grey, not green |
| T59-4 | fixed | story: Follow while a trip runs doesn't rewrite the story |
| T60-3 | fixed | story: picking an app with no conversation clears the old target |
| T60-4 | fixed | certificate files: certificates past 10 are said (PEM and PFX) |
| T61-2 | fixed | journey: ICMP errors grouped by sender and MTU too |
| T61-3 | fixed | story: every port of a host is listed, not the first |
| T61-4 | fixed | settings self-test checks each section has a summary |
| T61-5 | fixed | perf self-test fails on a renamed heavy tool instead of skipping it |
| T62-4 | fixed | redirects: same port too (http->https on usual ports allowed) - a key header never reaches another service |
| T62-5 | fixed | real packets header says "40 OF N" |
| T63-2 | fixed | outage log: a failed read isn't cached as the answer |
| T63-3 | fixed | topics self-test counts the Example click |
| T63-4 | fixed | Teams TCP verdict says the total rate can't tell whose traffic it is |
| T63-5 | fixed | HttpSmall: one deadline across every redirect hop |
| T64-2 | fixed | same as T63-3 |
| T64-3 | fixed | bug report scrub: short names taken out as whole words only |
| T65-2 | fixed | shell caps self-test: the worker keeps its own list, stops when the test gives up, and is joined |
| T66-2 | fixed | game compare: runs ordered by their own time - a pasted older run isn't "latest" |
| T66-3 | fixed | pcap: a first fragment's partial payload isn't decoded as the whole datagram |
| T66-4 | fixed | therapy story: ties broken on purpose and said as shared |
| T67-3 | fixed | LAN devices: parts that didn't finish keep the last complete answer, and are said |
| T67-5 | fixed | lab points: a missing list is retried for two minutes, not three quick looks |
| T67-6 | fixed | LAN names: empty answers aren't kept; late names still land |
| T67-7 | fixed | group policy: a failed answer isn't cached for 5 minutes |
| T68-1 | fixed | freeze card: a failed build doesn't block the next one |
| T68-2 | fixed | waiting reports open whole in Notepad (copy removed when they're deleted) |
| T69-2 | fixed | phone file: allowed as the session ends - staging file dropped, nothing registered |
| T69-3 | fixed | phone file: never sends past the announced size; a shrunk file stops with a message (5 languages) |
| T70-4 | fixed | xargs: quotes are plain characters with -I, -d, -0 |
| T70-5 | fixed | airtime lab: neighbours seeded once the scan is in, unless you changed it |
| T70-6 | fixed | DNS lab: the real walk shows only for the name picked now |
| T70-7 | fixed | lab full screen: another lab replaces the open one |
| T70-8 | fixed | top: -n5 / -d1 joined forms work |
| T71-1 | fixed | freeze card: a generation number - a stale thread never registers a second card |
| T72-2 | fixed | flow editor: back to 0.5 s once the script is small again |
| T72-3 | fixed | pins: the newest pin stays, the oldest gives way |
| T72-4 | fixed | VLSM / IPv6 split: prefix read as at most 3 digits - no overflow |
| T73-2 | fixed | outages cold paths honour "That was me" made meanwhile |
| T74-3 | fixed | support card: only a left click acts |
| T75-1 | fixed | game editor: an edit clears the old test result; late answers for old values dropped |
| T75-2 | fixed | Outlook place chip forgets the old forecast and asks for the new one |
| T75-3 | fixed | game editor reset asks first (5 languages) |
| T76-2 | fixed | Toronto line compares the close too (5 languages) |
| T76-3 | fixed | price key dialog: key and service locked while it's checked |
| T73-3 | fixed | world drawing isn't saved under the old network if it changed during the trace |
| T74-4 | fixed | Terminal: man/help/tree take every operand (dirname already did) |
| T76-4 | fixed | right-click menu: a second open doesn't stack a second filter |
| T77-1 | fixed | Toolbox: editing an input after a result says the result is for the old inputs (5 languages) |
| T77-2 | fixed | stream overlay repaints when the router line goes stale |
| T77-3 | fixed | navigation "Reset to default" asks first (5 languages) |
| T78-2 | fixed | closing the window removes every popup filter |
| T78-3 | fixed | the language sheet counts as a popup |
| T78-4 | fixed | a new network asks Windows at once even while the old ask is out |
| T79-1 | fixed | a kept tool result comes back with its own inputs in the boxes |
| T80-2 | fixed | page change and Ctrl+K close every popup |
| T80-3 | fixed | firewall picture shows an outgoing block rule (5 languages) |
| T80-4 | fixed | RAM ceiling says when it's the rated speed, not the running one |
| T81-3 | fixed | compare only between runs with the same secrets (salted fingerprint, never the secret) |
| T81-4 | fixed | Terminal copy/save log leave out the ticking status row |
| T81-5 | fixed | LAN map: one router node, a second entry for its address drawn as a device |
| T82-2 | fixed | trade loss tile: 1 of 30 reads 3.3%, not 0% |
| T82-3 | fixed | commodity converter refuses negative amounts |
| T83-2 | fixed | map card sized for the country list before it's drawn |
| T83-3 | fixed | a site in your own country: "you and the destination" (5 languages) |
| T83-4 | fixed | world chain second-level count leaves out your provider |
| T83-5 | fixed | commodity units matched as whole units - "millilitre" isn't "litre" |
| T84-3 | fixed | address conflicts / DHCP trouble: "5 or more" when the read cap is hit |
| T84-4 | fixed | printer supplies: 0.9% isn't 0% |
| T85-2 | fixed | fluid ounces refused, not read as troy ounces |
| T85-3 | fixed | DHCP lease: the lease length isn't shown as "time left" |
| T85-4 | fixed | speed graph starts again after a sleep gap |
| T86-3 | fixed | adapter errors: a burst since the last check is amber even after a clean month |
| T83-6 | fixed | Lab page: empty read retried in 1.5 s (up to 5), and re-read when the window is activated |
| T86-4 | fixed | "is it down": a host starting with "http" (httpbin.org) gets https:// - scheme needs "://" |
| T87-3 | fixed | memory picture draws as many lanes as Channels (to 8), sticks dealt round them, "+N" past two |
| T87-4 | fixed | processor pictures: "+N more" past 32 cores; PC map draws up to 64 threads |
| T87-5 | fixed | "Open as script": a pasted URL or host:port becomes the bare name |
| T87-6 | fixed | interfaces: amber only for errors that grew since the last run; first look is grey "since it started" |
| T88-2 | fixed | Traffic Lab off by IT is grey "nothing was sent", not red |
| T88-3 | fixed | pinned-site certificate keeps its fraction - hours left/ago are right |
| T88-4 | fixed | certificate card says "not valid yet" for a future start date |
| T89-3 | fixed | Wi-Fi advisor: speed, adapter errors and signal cost more the further past the line |
| T89-4 | fixed | trading line check: CPU pinned at 97%+ costs 25, not 8 |
| T89-5 | fixed | key-pair picture says "+N more" past four recipients |
| T89-6 | fixed | two-column picture's "+N more" counts the rows capped before it too |
| T90-2 | fixed | replay step buttons move by clock time; a gap says "No recording at" |
| T90-3 | fixed | data use hours: "3h30m" / "1 h 30 min" summed (self-test added) |
| T90-4 | kept | real awk (gawk, mawk, BWK) prints only "a" - awk's printf doesn't reuse the format (that's the shell printf); checked with mawk |
| T90-5 | fixed | phone page: dropping several files says "one at a time - none sent", never sends one and drops the rest silently |
| T90-6 | fixed | data cap forecast: "cap reached on day 21", no "21th" |
| T91-3 | fixed | badges and group counts leave out tools that earn no points |
| T91-4 | fixed | strongest neighbours and neighbour wars say "12 / 40" when capped |
| T91-5 | fixed | path MTU 1477-1499 is "a few bytes under full size", not "heavily wrapped" |
| T91-6 | fixed | record-route: "only N of 9 slots filled" when the routers stop writing, not "all 9 filled" |
| T91-7 | fixed | IPv4 vs IPv6: IPv4 30+ ms slower is amber too |
| T91-8 | fixed | story app chips: the picked app isn't counted in "+N more" |
| T92-2 | fixed | mtr "little loss to the end" needs every later hop under 3% |
| T92-3 | fixed | load sharing: "8 or more routers" when the list cap was hit, "..." past four |
| T92-4 | fixed | lab page names cut at 80 end with "…" |
| T93-2 | fixed | case chart places minutes by their time and breaks the line across gaps over 3 minutes |
| T93-3 | fixed | speed server picker taller than the screen is capped and scrolls (wheel, keyboard follows the highlight) |
| T93-4 | fixed | lab "already open in your browser": asking again doesn't restart the 30 minutes |
| T93-5 | fixed | Wi-Fi tip: "a little quieter - too small to change" instead of "already the quietest" |
| T93-6 | fixed | neighbour wars crowding: a day not recorded is a dash, not a calm bar |
| T94-2 | fixed | Sports view gets its own colour and icon; corner line already said Sports |
| T94-3 | fixed | Points "how to earn": replay is +2, as paid |
| T94-4 | fixed | a question answered wrong first time leaves the badge count; Learn home counts it as answered |
| T94-5 | fixed | program connections: "+N more ports" for listeners, TCP "and more" counts the drawn grouping, UDP counts ports |
| T94-6 | fixed | deep test repeat: 12+ new threads is "GROWS - possible leak" |
| T94-7 | fixed | full check stopped part-way says "N not checked (stopped)", never "all N fine" (self-test added) |
| T95-2 | fixed | stream test chart placed by time; a stall is as wide as it lasted |
| T95-3 | fixed | buddy sheet voice hover uses the scroll offset, like clicks |
| T95-4 | fixed | deep test repeat says how many runs actually ran |
| T95-5 | fixed | blue screens / sudden restarts: "+N more, the oldest on ..." past the shown rows |
| T96-1 | fixed | lines import: duplicates counted in one line; the card lists the lines you'd add |
| T96-2 | fixed | live capture DHCP warning: the real count ("Two"/"3"/"More than 16"), "and more" past the 16 kept |
| T96-3 | fixed | blue-screen verdict says "at least ... (the newest 200 events were read)" when the read was capped |
| T96-4 | fixed | event search says "at least N - only the newest 400 a log were read (since HH:mm)" when capped |
| T96-5 | fixed | smart things: "+N more" past four names per kind |
| T96-6 | fixed | printers: the one the verdict names is always listed; "N in all" when capped |
| T96-7 | fixed | network sign-in: a count row (Wi-Fi / wired, first one), up to 50 read, newest 10 listed |
| T97-2 | fixed | lab world with two places: the one that didn't resolve is still said |
| T97-3 | fixed | capture watchdog waits for dumpcap to die, and says the recording was cut |
| T97-4 | fixed | a second press while the lab is opening says "Already opening the lab" |
| T97-5 | fixed | My PC verdict names unread parts alongside a finding too |
| T98-1 | fixed | "felt slow" chart places readings by their Seconds (right edge = the press), breaks across gaps |
| T99-3 | fixed | 802.1X decoder: "at least N (only the newest 40 of a kind...)" and "+N events before these" |
| T99-4 | fixed | what changed: updates read to 200 and drivers to 100, "at least" when even that is capped |
| T99-5 | fixed | crashes: "+N more programs" past eight, with names |
| T99-6 | fixed | doctor result carries Capped; My PC says "at least N" changes |
| T99-7 | fixed | Wi-Fi drops read to 100 and DHCP to 50; the Link page draws 12 and says "+N more · N in all" |
