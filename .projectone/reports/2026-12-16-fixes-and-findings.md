# AdeeboMeter - ProjectONE's fixes and findings, 16 Dec 2026

Branch `claude/p1-fixes-2026-12-16`, made from dev-1.1.9 at `1012d5ec`, ready to merge into dev-1.1.9.
The agents checked the first 40 reports of hunt 19 (`.projectone/intake`): 39 hold at least one real bug, 1 doesn't.
Most reports hold several bugs and a fix takes one, so the rest is listed below as open.
316 reports are still waiting for their check.

## 1. Fixed on this branch (17 bugs, 2 self-test repairs)

Each fix has a self-test. On the agents' own base that test fails without the fix and passes with it, and a second
agent reviewed the change. 4 had to be merged by hand because dev had changed the same lines (marked *).

| Finding | Fixed | Commit | Task | Review |
|---|---|---|---|---|
| H1-41 | AI assistants: an ask you refused is no longer listed under "Last asked" * | `2f85e2c8` | c1f83bed | Sonnet |
| H6-15 | Tray tip is cut without splitting an emoji | `c0af1f20` | 9b7ee6c8 | Sonnet |
| H10-19 | Microsoft 365: config.teams and config.office are named as settings, not signalling | `83c57b15` | fe8ebd1d | Sonnet |
| T10-5 | Where's the break?: a likely verdict says what it is based on * | `38670d6c` | f4451b26 | Sonnet |
| - | Provider report's CSV opens with the right letters in Excel | `f977bd22` | 7be2921f | Sonnet |
| H3-19 | Policy reset also clears `phone_remote` | `b9fc30e4` | 60d7a75a | Sonnet |
| - | "Checks a minute" counts the PC checks too | `ea004afd` | 8e04c98f | Opus |
| - | Ctrl+K: a result opens only on a left click that began on it | `b7bcb80a` | ffcb10cc | Opus |
| - | 9.96 shows as 10, not 10.0, in four places | `9116be95` | 04ebf897 | Opus |
| T5-13 | Sports reminder still comes if the PC slept through kick-off, up to 15 minutes late * | `a34b8bea` | 69852bfa | Opus |
| T6-7 | Closing a view no longer waits for a knowledge pack to unpack | `5ba3f03e` | 961c457b | Opus |
| - | widget-trace.txt starts over at 256 KB | `92dab4a1` | 46c41fa5 | Sonnet |
| - | Text sent to the phone is cut without splitting an emoji * | `3d208909` | 259d4f71 | Sonnet |
| - | Device kinds match whole words: a Panasonic is no longer a NAS | `874df281` | 54ceb464 | Opus |
| T16-7 | Time pins: yesterday's last minute is no longer "now" after midnight | `d8fa7d02` | 8a1f83df | Opus |
| T17-9 | Kept tool answers work again after one failed start | `0e983c8e` | 9dcea895 | Sonnet |
| T18-11 | IPv6 ping that is stopped early counts only what was sent | `ecfa1298` | fecf1b34 | Sonnet |

Self-test repairs: the idle check no longer fails because the PC is busy (`debc176e`); a looked-up hop is no longer
lost when two lookups run side by side (`e1d7faad`).

Tested 16 Dec on Windows 11: this branch builds and its self-test says ALL PASSED (233 checks); plain dev at `1012d5ec`
passes 217. `tools/ci_checks.py` is clean. Not done: a look at the changed pages by eye.

## 2. Already fixed in dev, nothing to do

| Finding | What |
|---|---|
| M-1 | Security verdict counts the parts it couldn't check |
| M-2 | An outage answer without its list no longer replaces the kept map |
| M-4 | An install date is no longer called proof of the fix |
| M-6 | Refused reports are kept, whatever their age |
| Ask | Drops older than 2 hours count; a typo keeps its first letter; "not slow" isn't read as slow |

## 3. Real and still open

Confirmed by an agent reading the code at `260d5690`; the code named was then looked up in dev `1012d5ec` and is still
there. Places are given by name because line numbers move. "Tried" means a fix was made and didn't pass.

### False all-clear or wrong verdict (do these first)

| Finding | Where | What happens |
|---|---|---|
| T15-17 (tried) | `BreakCheck.Verdict` | Behind a proxy with failed DNS it still says "No break", green and sure |
| T15-16 (tried) | `PathTools.MtrVerdict` | Silent destination and 1-3% loss at the last router: "No real loss" |
| T22-3 (tried) | `FullView.Break` LayerSummary | A layer that couldn't be checked counts as fine: "all 8 layers fine" |
| T22-4 | `HwTools` memory | Unknown channels or no ceiling still give a green verdict |
| T22-5 | `HwTools` disk | Unidentified disk is judged against 550 MB/s and called fine |
| T25-3 | `HwTools.Hidden` | Says "an SSD with room" when the disk or its free space couldn't be read |
| T25-5 | `HwTools` graphics | Amber "In use now" and "Link" rows never reach the verdict |
| T25-8 | `HwTools.Map` | "Parts are balanced" with nothing measured |
| T34-2 | `PcHealth.Changes` | "Nothing installed or updated" when the registry or event log couldn't be read |
| - | `PcHealth.Gpu` | No GPU counter is shown as "nothing is using it" |
| - | `Investigate.Drops` | "No drops in 24 hours" when the day has no records |
| - | `Guided` lag verdict | Server red and home amber: says your connection is clean |
| - | `Guided` USB verdict | Unknown power saving still gives "working"; nothing plugged in is green |
| - | `DestCheck` DNS second opinion | Public DNS says "no such name" and the card is green |
| - | `FullView.DestMore.CardVerdict` | Slow DNS or a failed route gets no amber: the level is only read from a third column |
| T18-9 | `CertTools.Verdict` | Weak key and SHA-1 certificate: "Nothing to do" (dates only) |
| T18-10 | `Sectors3` uptime | One check that answered is "100% up", last 7 days |
| T3-13 | `HealthCheck` | One unreadable drive hides the drives after it; a discard storm reads as clean |
| T9-13 | `Replay` ICMP | "None in this capture" also when only the first 50,000 packets were read |
| - | `UpdateBreak.NothingLevel` | Manual update service counts as proof it wasn't Windows Update |
| 7c7a451f (tried) | `Ask.Answer` | A value that wasn't measured (level 3) is told as a warning: "Packets are getting lost" |
| 0a1b9a8f (tried) | `Outages.CauseOf` | An outage isn't counted if the PC changes network within 12 hours after it |
| H3-20 | `StreamCheck` | A DNS timeout is called "the name doesn't exist" |

### Waiting shown as fine

| Finding | Where | What happens |
|---|---|---|
| T33-1 | `FullView.Nav` meter, `SpeedWidget` dot | Green dot beside "Checking" |
| T33-2 | `WidgetPlus` verdict tile | Green text while checking |
| - | `Theme.EngineerCard` | "OK" pill while checking |
| - | `Remote.SendLive` | The phone gets level 0 and no waiting flag: happy face, green needle |
| - | `Monitor.BuildSnap` | The evening or view chip replaces "Checking" |
| - | `FullView.Overview` gauge | Green while waiting, and for a problem you hid |
| - | `FullView.Shell` banner and `status` | Green while waiting |
| T31-2 | `FullView.Ready` | "Fine" stays in words under a live problem |
| - | `FullView.Ready` chip text | A red chip gets green text inside a green card |
| T16-4 | `BuddyReact.ToolDone` | Happy face after a run that could check nothing |
| - | `FullView.Replay` levels | Green for parts that weren't measured |
| - | `FullView.Gateway.PathLv` | An unknown path counts as fine |
| T14-5 | `FullView.Gateway` | No adapter shows "Cable", green |
| - | `FullView.Wifi` advice | "Location off" in the green of "All good" |
| T12-21 | `FullView.Visuals3.RaceCard` | A server that timed out disappears from the race |

### Wrong numbers or kept data

| Finding | Where | What happens |
|---|---|---|
| T11-11 | `MarketData.FetchList` | After a key change a running fetch still writes the old key's prices |
| - | `Calc3.P` | "1e3" is read as 1, without a warning |
| - | `GamerTools.BestTime`, `Tonight` | One good ping is enough to be "smoothest right now"; unknown loss scores 0 |
| d08b2c36 #2 (tried) | `GameStat.Jitter` | Replies on both sides of a lost one count as neighbours: jitter too low |
| - | `StreamOverlay` headline | Green at 50% loss |
| - | `LineHours.SameSlot` | A game at 23:00 leaves out the hours after midnight |
| 17ef2a30 | `PcHealth` disk idle | Windows gives over 100% under load; the self-test then fails |
| - | `WorldPath.Compare`, `Log` | The self-test's made-up places push out the oldest real path when the list is full |
| T32-2 | `FullView.DemoTour` | The demo tour runs srvchange, sixmonths and beforeafter for real and writes to the user's history |
| - | `FullView.DemoTour` gates | Tools refused by their tick box are recorded as run |
| - | Baseline, `Brain.LearnNetwork` | Two networks with the same router address can share one "usual" |
| - | Baseline, `Brain.Flush` | The minute of a network change is saved under the new network |
| - | Baseline, `Usual` | Router-only minutes count towards the 120, so one bad internet minute becomes "normal" |
| - | `History.Write` | A minute is lost if the day file is being read at that moment |
| - | `History.Event` | Event just before midnight lands at 00:00 of the wrong day (two clock reads) |
| T6-5 | Baseline list | Networks are never removed from it |
| - | `Brain.Reset`, `Flush` | Disk sums read and cleared without their lock |
| - | Future-dated files: `MyMarket`, `Trading.IdxStale`, `MarketData`, `Markets.CvCurrent`, `Sports`, `docs/home.js` (T20-6) | A file dated ahead never counts as old |
| - | `Guided` recent devices | A removal dated ahead stays "recent" |
| H1-40 | `Mcp.Status` | Old readings are stamped with the time of asking |
| de18de5b (tried) | `Ask.Answer` memory | Amber from 85%, the rest of the app from 80% |
| e797817c | `Ask.Pct` | 9.96 shows as "10.0%" |
| - | `FullView.ShellMore` ping | Same rounding in the Terminal's ping summary |
| - | `MyNet.Publish` | App and port are picked separately and may not belong together |

### Something doesn't work or isn't said

| Finding | Where | What happens |
|---|---|---|
| T20-2 (tried) | `FullView.NavSet` | "12 / 7" and "Bar is full" on a new install; the real limit is 12 |
| T21-3 | `FullView.BuddySheet` | Last row is below the sheet with no scroll bar in a narrow window |
| T21-2 | `FullView.LearnHome.LearnDone` | A card is ticked as done without its games |
| T16-8 | `StreamOverlay` picture file | A failed write isn't said or tried again |
| T17-6 | `GameEditor` | Same address with another port is dropped as a double |
| T16-5 | `LinkInfo` router row | All router pings lost isn't judged as a problem |
| T5-14 | `AppCtx.OnPower` | Battery saver and unplugging don't change the background pace |
| T5-12 | `SafeFile` | Settings from a newer version can be judged damaged and moved aside |
| T8-12 | `FullView.View.MakeView` | No message when a view can't be made (empty name, 12 views) |
| T8-11 | Settings, Weather | Shows Off while on without a place |
| T10-7 | Settings, History | "Delete all saved history" is hidden when there is little history |
| T10-9 (tried) | `Evidence.Label` | Rows tagged "h" in the provider report have no label |
| T10-10 | `Lines.Comfort` | Verses can show under "Surprise me" |
| T10-8 | `Checkups.All` | The same check runs twice in one pass |
| T10-12 | `WorldPath` city codes | "ashburn" never matches |
| T11-10 (tried) | `SpeedTest.All` | An edited server list can be ignored |
| T1-12 | `Program` open-file.txt | Stays behind after a stuck start, so the file opens again later |
| T7-9 (tried) | `Snmp` index | Deleted before the new one is in place |
| T9-11 | `MarketData.Search` | Confirmed low; details in the intake file |
| H7-19 | `LinkInfo.Gen` | Any radio text with "be" in it is Wi-Fi 7 |
| H7-21 | `TermEditor` | ^K, ^S, ^K adds to the old cut |
| - | Settings import | `onlinemin` is taken over without asking |
| - | Settings import note | Lost when the window reopens for a new text size |
| - | Settings, Speed rows | Hidden unless speed is the style showing now, unlike the other widget rows |
| - | Settings, Comfort | Changing the faith in Settings doesn't update the one the buddy sheet restores |
| - | `SectionSay.HomePc` | An old problem is shown without its age |
| - | `PhoneHub.Ask` | Allow pressed as the time runs out is answered No |
| - | Valve server list | Doesn't follow the `online_lookups` policy |
| H6-12 | `WidgetPlus.TileChip` | Old words for up to 2 seconds |
| H5-25 | `FullView.MyNet` arcs | No dot for places in your own country |
| - | `Typing.Show` | Half an emoji for a few frames |
| T26-5 | `FullView.LabPage` | Tile titles have no translations |
| - | `WatchKit.BlameName` | Drawn raw in several places, so never translated |
| 612c8f4b (tried) | Terminal `grep -r` | The 20,000 limit counts files that `--include` leaves out |
| - | Terminal `awk`, `printf`, `grep`, `head`, `dirname` | Small differences from the real ones: `\n` in data, `%e`/`%g`, `[[:digit:]]`, several files, `/` |
| 1379d9cf | `Ask.Words` | "wi-fi" with a hyphen isn't understood |
| 21270582, 1ff02524, b6a3826c | `Ask` words | Plurals, contractions and numbers count as unknown words |
| 26ca817f | `Ask` drops | "Yesterday" is answered with today |
| H1-42, H1-43, H1-44 | `Ask.Load`, `Outages`, `Watch.Devices` | Small: no reload of ask.txt, frozen "so far" length, lists over their limit |
| T6-6, T7-8, T9-14 | `Examples`, `Journey`/`Packets`, dead code | Small: memory kept, stderr without a limit, 4 unused members |

### Site, tools and tests (outside what the agents may change)

| Finding | Where | What happens |
|---|---|---|
| - | `tools/destination_tutorial.py` | Fails on a text entry in `subjectOf`; writes the page before it checks the sitemap |
| - | `tools/store_listing.py` | An old tool count in a translated page passes the check |
| - | `tools/version.py` | Goes on when the store listing step failed |
| H9-9 | `tools/langcheck.py` | Leaves out the Chinese home page |
| H8-13 | `build_exe.cmd` | A failed font step goes on with old files |
| H10-18 | `SelfTest.Areas` | The website area has no tests behind it |
| - | `SelfTest.Chain` | Two checks are skipped when lookups are on |
| - | `SelfTest.Perf` | Busy threads keep running if one fails to start |
| T6-8 | `HOW-TO-USE.md` | View names differ from the app's; Sports fan is missing |

### Privacy and link items

Details are in `.projectone/intake`, by id: H7-18, H7-20, T7-7, the remote link's session-key item, `Watch.Allowed`.
All rated low.

## 4. Checked and not real

- H1-46: the JSON depth limit can't be passed this way.
- T7-6: the certificate pattern takes time in line with the text, not its square.
