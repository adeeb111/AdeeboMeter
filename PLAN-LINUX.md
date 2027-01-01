# AdeeboMeter for Linux (Buddy) - plan and handover

Branch `linux`, cut from `dev-2.0` (2.0.0 code). Never mixed into dev-1.1.9. Status on 28 Dec 2026: the code has been read and
the design below decided. **Built (28 Dec 2026): `linux/` and `src/Core/`; not yet run on a real Pi.**

## What it is
Buddy is MindBot on a Raspberry Pi (ARM64). He needs a small engine with no windows and no widget. It watches the network and
the Pi all day and answers when MindBot asks. It stays local: no open network port.

| Buddy asks | The engine answers |
|---|---|
| How is the network now? | OK, slow, no internet or no router, plus the reason |
| What happened last night? | Outages with start, end and cause |
| What's new since event 4812? | Events by number (the ledger) |
| How are you feeling? | Pi heat, power, memory and disk |

Left out: the widget, all pages, Gamer, Streaming, Markets, My Security, capture, the phone remote, the other 200+ tools. Since 29 Dec 2026 the engine has eleven tools of its own
(`linux/Tools/`): ping, trace, lookup, port, website, journey, speed_test, wifi_nearby, addresses, neighbours, subnet.

**Done when:** the router is unplugged, then the provider's line, and it names the right one each time; the outages are still
there after the Pi's plug is pulled.

## The product (decided 28 Dec 2026)
Linux is its own product on the shared core (`src/Core`), not a smaller copy of the Windows app, with its own version and releases.
Windows stays as it is; nothing here is merged into it for a Linux release.

Two packages, one engine:

| Package | What's in it | For |
|---|---|---|
| `engine` | the service, history, all checks, the commands, the assistant door | a Pi, a server, Buddy |
| `desktop` | installs the engine and adds the window | a Linux PC, or a Pi with a screen |

- **No Pi edition.** Heat, power and SD card checks are in the engine and switch themselves on where the hardware is there.
- The window is a program of its own that asks the engine. No window, no memory used for it; if it crashes, the watching goes on.
- The window looks the same as the Windows app: same layout, side bar, colours, fonts and words. No mockup needed.
- **Languages:** the engine, and so the Pi, speaks plain English only. The window is translated like the Windows app (French,
  Spanish, Arabic, Bengali, Chinese, from the same `knowledge/lang-*.txt`); tool output stays English there too.
- **Branches:** since 28 Dec 2026 the engine lives in `engine/` and `linux/` on `dev-2.1`; the window is built there too. `linux` is the state the
  hunters saw and the test build was made from: a fix goes into `dev-2.1`.
- 29 Dec 2026 (Adeeb): the desktop gets the full power of the Windows app, the Pi stays small. First step done: 119 of its tools run on Linux from the same source
  (`desktop/tools/`). 30 Dec (Adeeb): the menu follows Windows - Home, My Internet, My PC, My Apps, My Security, Toolbox, History - with Services and updates and the System log as Linux's own; the Pi gets only the useful few.
  30 Dec: Terminal, Network Lab, Learn with its games, what fills a drive, guided checks, Replay, the report for the provider, one app and one program,
  updates by dnf and pacman, Privacy, World, Gaming, Streaming, Trading, AI & Agents and the corner widget are in. The window asks the engine for a day
  with the plain word "day yyyy-mm-dd". Not on Linux: Outlook, Sports, and Learn's command-line games (escape room, thief, packet detective).
- A Linux release must never be marked "latest" on GitHub: the Windows app's update check and the website's download buttons use that.

Order: (1) `device` in the engine: services, drives, updates, why it started again. (2) try it on a real Pi. (3) the window.
Later, because they need more rights on the machine: logins, containers.

## Steps (the engine, done)
1. Split: move the judging out of `Monitor.cs` into a core both Windows and Linux use. Prove the verdicts are the same first.
2. A .NET project for that core, ARM64 Linux.
3. Linux readings: router, internet, DNS; Wi-Fi name and signal; Pi heat, CPU, memory, disk, undervoltage.
4. History, outages and the ledger.
5. MindBot's local door.
6. A background service: starts at boot, restarts after a crash, keeps its history through a power cut.
7. Independent testers who wrote none of it try to break it; fix and repeat until they find nothing.

## What the code looks like today
- `src/Brain/Situation.cs` is already a pure judge (`Situation.Judge(In)`), no Windows calls. Use it unchanged. `Near` = the
  router, `Down` = the line or provider, `Cut` = can't tell which, `Offline`, `NoAddress`, `Quiet`, `SignIn`, ...
- `src/Brain/SituationNow.cs`: `Of(Monitor)` fills the judge's inputs. The network part and the PC part (drives, `PcRecord`,
  memory, `SpeedTest`) are in one method. `Rings`, `Same`, `Lookups` and most texts are pure.
- `src/Monitor.cs`: the network rules are already out of the probe loop so the self-test can drive them: `GwSample`,
  `NetSample`, `OtherSample`, `OtherAnswers`, `LooksWrong`, `LookTwice`, `SecondLook`, `NewNetwork`, `SameNet`,
  `RouterSilentNow`, `HomeRouter`, `NamesSample` and the other `Names*`, `StoodStill`, `WakeStep`, `Resumed`. `Judge()` and
  `HeadFor()` mix network and PC. `JudgeForTest(out head)` runs a verdict without threads.
- `src/Model.cs`: `Ring`, `Timeline` (its `Add` calls `History.Event`, `Alerts`, `Calls`, `Notes.Log`). `src/Program.cs`: `Clock`.
- `src/Brain/Brain.cs`: `Baseline` (what's usual here) and `Bloat`; the minute row is built in `Brain.Second` / `Flush`.
- `src/Brain/Outages.cs`: Windows-only parts are `Application.MessageLoop` and the event-log reads (`UserTurnedWifiOff`, ...).
- `src/Brain/Ledger.cs`: numbered events and incidents, `Since(after, sev, limit, out newest)`. Leans on `Notes`, `Recorder`,
  `IncNotes`, `Store`, `Report`, `Agents`, `AppTrack`, `AgentTimeline`, `Keep`, `Passport`: no-op stand-ins on Linux.
- `src/History.cs`: `AppendOrWait` uses `File.AppendAllText`, which is **not flushed to disk**. A power cut can lose or zero it.
- `src/ClockGuard.cs`: a Pi has no clock battery, so the date can be wrong until NTP answers. This matters.
- `src/Mcp.cs`: `Handle(line, ask)` is the protocol, already pure. The pipe and the caller check are Windows.
- `build_exe.cmd` compiles `/recurse:src\*.cs`: Linux-only files must live **outside `src/`** (use `linux/`), shared ones in
  `src/Core/`, in C# 5.

## Design
**Core.** `src/Core/NetWatch.cs`: a base class holding the rings, the network state and the rules above, moved word for word;
`sealed class Monitor : NetWatch, IDisposable`, so every name the app and about 70 self-test files use still works. Nothing uses
reflection on `Monitor`. Windows bits become virtual hooks: `PingMs`, `GamePing.TcpMs`, the sign-in look, `WinNet`, the cable
timing in `GwSample` (`Primary`, `ethUp`), wake. `Judge()` calls two shared steps: offline / joining / unconfirmed before, and
decide / path after. `HeadFor` splits into network cases (shared) and PC cases (Windows). `SituationNow` becomes partial: a
shared `Net(NetWatch)` and the PC part. `Ring`, `Clock`, `Timeline`, `Baseline`, `Bloat`, `Json` (from `src/Checks/Online.cs`)
get core files; `Timeline` gets a hook for alerts, calls and notes.

**Linux.** `linux/`: net10.0, links the shared files, no NuGet packages, small stand-ins with the same names (`Cfg`, `L`, `Voice`,
`Program`, `Draw.Loc`, `Notes` -> `Ledger.Record`, ...), English only. The stand-in `L.T` says "this device", never "this PC" or
"Windows".

**Readings** (`linux/Read/`). An optional path prefix lets tests use a fake `/proc` and `/sys`. Unreadable is unknown, never 0.
- Links: `/proc/net/route`, `ipv6_route`, `arp`, `/sys/class/net`; lowest metric wins; never docker, veth or bridges. DNS from
  `resolv.conf`, or systemd-resolved's real upstream when it says 127.0.0.53.
- Ping: own ICMP, raw then datagram socket. "Not allowed to ping" must never read as "router dead".
- DNS: own UDP query with a random id, skipping caches; NXDOMAIN means the server works.
- Wi-Fi: nl80211, then `/proc/net/wireless`. Percent = 2 x (dBm + 100), as Windows does.
- Pi: `thermal_zone`, `/proc/stat`, `MemAvailable`, the disk holding the history (also: turned read-only), power from the
  firmware's `get_throttled`, then the `rpi_volt` hwmon, then `/dev/vcio`. Bits 0-3 now, 16-19 since boot. Not a Pi: not known.

**Door** (`linux/Door.cs`). A Unix socket, never TCP. Callers checked with SO_PEERCRED: root, the engine's own user, the group
`adeebometer`. Same MCP protocol as `Mcp.Handle`. At most 8 callers, 64 KB a line; a stuck caller never blocks the others. A stale
socket is replaced, a live one is never stolen, a file that isn't a socket is never deleted. `adeebometer mcp` bridges stdin and
stdout to it, for MindBot.

**Service.** systemd: `Type=notify` with a watchdog, `Restart=always`, no start limit, doesn't wait for the network, own user,
only `CAP_NET_RAW`, state in `/var/lib/adeebometer`. `install.sh` and `uninstall.sh`; an upgrade keeps the history.

**Power cut.** History and ledger lines are flushed to disk (batch the minute rows; an outage's start and end at once, to spare the
SD card). A half-written or zeroed tail is skipped, never fatal. An outage open when the plug went is closed honestly on the next
start: its end isn't known.

## Proof
- **Same verdicts.** Before moving anything, write a replay that feeds seeded random samples (good, slow, lossy, router dead, line
  dead, DNS dead, network changes, wakes) through the rules and dumps every judge input, finding, path, headline and event. Run
  it on the code before the split, after it, and on Linux; the first two must match exactly, the third on every network finding.
  The rules use 3 to 10 minute windows, so `Clock` needs a test-only skip, added to the before-copy too. Keep it off the real
  data folder and fix `WinNet.Internet` to one answer. The full Windows self-test must pass as well.
- **Real Linux.** GitHub runners `ubuntu-24.04` and `ubuntu-24.04-arm` (real ARM64) in `.github/workflows/linux.yml`, on pushes to
  `linux`, every action pinned to an exact commit as in `build.yml`. `build.yml` doesn't run on this branch, so the Windows build
  and self-test need a job there too.
- **Unplugging.** Network namespaces: device - router - provider - internet. Take the router down, then the provider; check the
  named cause, start and end. Also loss, slow DNS, no DHCP, ping blocked.
- **Plug pulled.** The data folder on a loop-mounted ext4 image, copied mid-write and mounted again; and `kill -9`.
- **Service.** Real install, start, crash, restart, upgrade, uninstall. A longer run for memory, CPU and open files.
- Only a real Pi can confirm the heat and power readings. Say so; test them with fake files here.

## Rules
`CLAUDE.md` holds the house rules. The ones that matter most here: C# 5 in `src/`; no `//` comment after code (run
`tools/ci_checks.py` once before committing); changed English in `L.T` changes in all five language files; no force-push; `main`,
releases, the website and repository settings stay untouched; never run `tools/site.sh` or `tools/learnsite.py`; no keys or personal
data in the repository; commits keep the owner's GitHub no-reply address. MindBot's own code is fixed in its own repository, never here.
