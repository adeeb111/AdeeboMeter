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
