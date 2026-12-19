# AdeeboMeter — The Theory of Everything

*How every part of AdeeboMeter works, in plain words. Version 1.1.8.*

---

## 1. The idea in one breath

When the internet feels slow, most people open Task Manager, then a command prompt, then `ping`, then guess.
AdeeboMeter does all of that for you — quietly, every second — and tells you in one sentence **whether the problem is you or the network**, and what to do about it.

It lives in two places:

- **The corner widget** — a small, faded card in the bottom-right corner of your screen. You glance at it; you never click it.
- **The engineer view** — a full-screen window you open from the tray icon (or Ctrl+Alt+A) when something is actually wrong.

Everything else in this document is detail behind those two.

---

## 2. Five promises the whole design follows

| Promise | What it means in the code |
|---|---|
| **A penny app** | The background work is a few dozen tiny jobs a minute. Anything heavy (capture, traces, the process guide) runs only while you are looking at it, and stops by itself. |
| **No cloud. No telemetry. Never listens.** | There is no server and no account. The one check for a new version is off until you turn it on. AdeeboMeter never opens a listening port — and checks that about itself every time it starts. Every packet it sends is listed in *About*, and each can be switched off. |
| **No admin rights** | Everything comes from what Windows already shows a normal user. If Windows says no, that part simply doesn't show. |
| **Readable source** | Plain C# in `src/`, one file per part, built by the compiler that already ships inside Windows. Nothing to install, nothing hidden. |
| **A companion, not a robot** | Every message has two versions: a friendly one ("Good morning boss, your PC looks cooked") and a plain one (*Serious* mode). The fix always comes right after the joke. |

---

## 3. The big picture

```
                 ┌──────────────────────── Windows ─────────────────────────┐
                 │ CPU/memory/disk counters · adapter stats · TCP/UDP tables │
                 │ netsh / Wi-Fi API · event logs · DNS · ping · ARP table   │
                 └───────────────┬──────────────────────────────────────────┘
                                 │  read only
              ┌──────────────────▼──────────────────┐
              │              Monitor                │  two background threads
              │  Sampler (1 s)     Probe (2-30 s)   │
              │  counters, verdict  pings, Wi-Fi,   │
              │  every 10 s         apps, conns     │
              └──────────────────┬──────────────────┘
                                 │  a fresh "Snap" (snapshot) every second
            ┌────────────────────┼─────────────────────┐
            ▼                                          ▼
   Corner widget (AppCtx)                    Engineer view (FullView)
   draws the Snap as an image,               seven sections: Overview, Monitor,
   faded, click-through                      Investigate, Toolbox, Network
                                             story, History, Learn
                                             (+ Settings, About)
```

The rule that keeps it light: **the Monitor is the only thing that always runs**. The widget just paints the latest snapshot. The engineer view adds its own work only while it's open.

---

## 4. The life of AdeeboMeter

1. **Start** (`Program.Main`). Windows starts `AdeeboMeter.exe` (by you, or at sign-in if *Start with Windows* is on).
   - It makes sure only one copy runs (`Single`). A second start just tells the first one to open the engineer view.
   - It loads settings from `AdeeboMeter.settings` next to the exe - or in `%LOCALAPPDATA%\AdeeboMeter` when the exe's folder can't be written (Program Files, a Store install) - (and carries over an old `AdeboMeter.settings` from before the rename).
   - It checks it isn't listening on any port. If it ever were, it would refuse to run.
2. **Run.** The Monitor's two threads start. The tray icon appears. The widget appears in the corner.
3. **Open the engineer view** — tray click or Ctrl+Alt+A. The Monitor switches to a faster pace while it's open.
4. **Back to the corner** — Esc, minimise, the X, or *Back to corner*. The view closes and **gives all its memory back**. The widget keeps watching.
5. **Exit** — right-click the tray icon → *Exit*. Every helper process (tshark, dumpcap, netsh) belongs to a Windows *job object* that is killed with the app, so nothing is left behind. Temporary captures are deleted.

---

## 5. The parts, one by one

Each part below follows the same pattern: **what it is · how it works · why it's there · what happens without it.**

### 5.1 `Program` — the front door
- **What:** where Windows starts the app. Reads command-line switches (`--selftest`, `--check <host>`, `--light`, `--dark`, …), sets up the log file and the capture folder.
- **How:** a few lines that hand over to `AppCtx` (the running app) or to `SelfTest`.
- **Why:** one place that decides *how* the app runs.
- **Without it:** nothing starts.
- **Also here:** `SafeCapturePath` — every file path for captures is checked to stay inside AdeeboMeter's own folder (no path tricks), and the log keeps itself under 256 KB and never records window titles or traffic content.

### 5.2 `Cfg` — your settings
- **What:** every choice you can make in *Settings*: how often to ping the router, check the internet, read Wi-Fi, scan apps; call detection; history; widget fade; saved destinations.
- **How:** plain `key=value` lines in `AdeeboMeter.settings`. Every value is checked against a short list of allowed values when it's read, so a broken file can't do harm. Saving writes a temporary file and swaps it in, so a power cut can't leave half a file.
- **Presets:** *Penny* (~8 checks a minute: router every 30 s, internet every 5 min), *Balanced* (~67, the default: router every 2 s, internet every 15 s, Wi-Fi every 30 s; it took over Engineer, which had the same timings) and *Gamer* (the same, with Wi-Fi every 10 s, plus up to 16 game servers and the best regions every 10 s). The DNS lookup runs at most once a minute. These counts are on top of the once-a-second counter read the widget always does.

### 5.3 `Single` and `Job` — good manners
- **`Single`** uses a named mutex so only one AdeeboMeter runs, plus named events so a second start can ask the first to open its window.
- **`Job`** runs Windows tools **by their full path, with no shell** (netsh and ipconfig from System32; tshark and dumpcap from Wireshark's own folder under Program Files), with a timeout, inside a job object that dies with the app. This is why AdeeboMeter can't be tricked into running something else, and can't leave a stray process behind.

### 5.4 `Voice` — the companion
- Every message is written twice: `Voice.P("friendly", "plain")`. *Serious* mode picks the plain one. `Greet()` gives "Good morning / afternoon / evening, boss."

### 5.5 `Native` — talking to Windows
- The list of Windows functions AdeeboMeter calls directly: CPU times, memory status, TCP/UDP tables, DNS queries, ping helpers, window positions, the hotkey, dark title bars, process paths. All are loaded **only from System32** (a defence against DLL planting).

### 5.6 `Ring`, `Timeline`, `Snap` — memory with a size limit
- **`Ring`** keeps the last N values of something (e.g. 120 CPU readings). It never grows — old values fall off the end. This is a big part of why memory stays flat.
- **`Timeline`** is the *What changed* diary: the last 2 hours or 300 events, whichever is smaller, with duplicates within 2 minutes dropped.
- **`Snap`** is one finished snapshot for the screen: the verdict, the headline, the five path dots, the numbers. The UI only ever reads snapshots, never the Monitor's live data — so painting can never slow the Monitor down.

### 5.7 `Monitor` — the heart
Two background threads:

**Sampler — every second**
- Reads CPU (`GetSystemTimes`), memory (`GlobalMemoryStatusEx`), disk (performance counters), network bytes (adapter statistics), and TCP/IP health (retransmits, resets, failed connections, ICMP unreachable, UDP drops).
- Every 10 seconds it **judges**: it looks at everything and writes the verdict (OK / Busy / Act) and one sentence.
- Once a minute it writes one small line to today's history file (history is on by default, kept 3 days).

**Probe — every 2 to 10 seconds** (the pace comes from Settings; the open view and Teams calls get the fast pace)
- **Router ping** — is the local link healthy?
- **Internet + DNS check** — one ping to 1.1.1.1 (or 8.8.8.8) and one name lookup that skips the cache.
- **Adapters** — every 10 s: Wi-Fi or cable, IP address, gateway, VPN, DNS server, packet size (MTU). Any change becomes a *What changed* event.
- **Gateway spoof watch** — the router's hardware (MAC) address should never change while you stay on the same network. If it does, that's a classic sign of ARP spoofing, and you get a red event.
- **Provider name** — once per network: a 6-hop trace toward 1.1.1.1 and one reverse-DNS lookup on the first public router. Its name (e.g. `…rogers.com`) gives the ISP dot its label.
- **Wi-Fi** — `netsh wlan show interfaces`: signal, channel, access point, link rate. Roams, drops, channel changes and signal falls become events. After a drop, it asks Windows' own log *why*.
- **Apps and connections** — the process list (who uses CPU and memory) and the connection table (bursts of new connections, connections stuck knocking).
- **Teams calls** — Teams uses UDP ports 50000–50059 only during calls; when they appear, AdeeboMeter watches more closely.

**How the verdict is found** (`Judge`)
It walks the path from you outwards — *PC → Wi-Fi/LAN → ISP/VPN → DNS → Internet* — and the **first dot that isn't green is where the trouble starts**. Everything after it is a victim, not a cause. On top of that it adds **cause hints**: e.g. *"TCP retransmits (12/s) started when Wi-Fi signal fell to 40%."* — it lines up *when* things happened.

### 5.8 `Tables` — who is talking to whom
- Reads Windows' TCP and UDP tables (IPv4 and IPv6) with the owning process of every socket.
- Windows sometimes reports undocumented state numbers (0) for sockets that are only waiting; AdeeboMeter treats those as *bound* (idle) and hides them by default.
- `OwnListener()` is the self-check behind *never listens*.

### 5.9 `Theme` and `Draw` — the look
- **`Theme`** holds every colour as a token, with a light set and a dark set, switched live (the sun/moon switch, or *Follow Windows*).
- **`Draw`** creates fonts **once** (Segoe UI Variable and Cascadia Mono on Windows 11; Segoe UI and Consolas on Windows 10) and paints the widget images and the path strip.
- Every pen and brush is created and disposed inside `using` blocks — no handle leaks.

### 5.10 The corner widget (`AppCtx` + `LayeredForm`)
- **What:** a small card that is **painted as an image** and shown with per-pixel transparency (`UpdateLayeredWindow`).
- **Never takes clicks:** the window is marked *transparent* to the mouse, so whatever is underneath keeps working - clicks, right-clicks (press and release), the wheel and finger taps. Opening AdeeboMeter is the tray icon's job (or Ctrl+Alt+A).
- **30% faded** until the mouse rests on it for the *Hover wait* (0.8 s by default; 0.45 or 1.2 in Settings › Widget). Then it brightens and shows one hint line at its foot, which stays the same for the whole hover.
- **Moving is on purpose:** after 2.5 s of rest (or tray › Move widget) the widget unlocks and takes the mouse for a moment - drag to move it, click or tap to open AdeeboMeter. Only a real button release counts as a click; a press made elsewhere, the wheel or a lost capture just ends the drag. It locks again by itself. The keyboard is never watched (an earlier "hold Ctrl" made Windows Defender's machine-learning check flag the build).
- **Folds away** when a window covers the corner — into a tiny chip. Rest the mouse on the chip for the same Hover wait and the card comes back.
- **Light on the CPU:** it checks the mouse 20×/s only when the mouse is near the corner, 4×/s otherwise, and 2×/s when hidden. It repaints only when the snapshot actually changed.

### 5.11 The engineer view (`FullView`)
A full-screen window, built only when you open it and destroyed when you leave.

- **Header:** the logo, the **View** button, Search (Ctrl+K), the light/dark switch, the buddy's face, Settings, the ⋯ menu and *Back to corner*; the verdict sits on the line below with the five path dots.
- **Sections** (a view decides which show): **Home** (Today, What's wrong?, Connections, Your Wi-Fi / cable, What's running, Live capture, Health) · **Streaming** · **Markets** · **Sports** · **Gamer** · **Toolbox** · **History** (Replay, What changed) · **Learn** (Topics, Inside Windows) · **Network story** · **Security** · **Check a destination**. **Ctrl+K** jumps to anything.
- **Details** shows raw values, sources and the exact time each was read, on every page that has them.
- **The path strip:** five dots. **Click a dot** to jump to the page that explains it (PC → What's running, Wi-Fi/LAN → Your Wi-Fi, the rest → Check a destination).
- **Side panel:** TCP/IP health, CPU/memory/disk/download bars, top apps by memory and CPU. It shows fewer rows on small screens instead of cutting them off.
- **Hover explanations:** wherever the mouse turns into a **?** cursor, a card explains it — 407 terms and 72 programs. Each page records "hot spots" while it paints; the mouse just looks them up.
- **Small screens / high scaling:** page buttons switch to short names, extra filter chips hide, and the side panel shrinks to 30% of the width.
- **Footer:** AdeeboMeter's own CPU and memory, against its 64 MB target (99 MB maximum).

### 5.12 Connections (`ConnList`)
- A custom-drawn list of every connection, refreshed every 2 s while visible. New rows flash in; closed rows fade out.
- Filter by app or text; *Bound / listening* shows idle sockets.
- **Sniff** on a row records just that conversation for 30 s and opens it in Wireshark (with Live capture running, it also takes what the ring buffer already holds, plus 15 s more).

### 5.13 Your Wi-Fi / Your cable (`LinkInfo`, `WlanApi`, `EvLog`, `Arp`, `DriverInfo`)
Collected only while the page is open, every 10 seconds:
- **Radio:** network name, exact access point, band (2.4/5/6 GHz), channel, **channel width** (20–160 MHz), Wi-Fi generation, signal in % and dBm, link speeds, security, **roaming help** (802.11k/v/r).
  - Channel width and roaming support are read from the access point's own announcements (beacon *information elements*) through Windows' Wi-Fi API.
- **Interference:** how many access points share or overlap your channel, and how busy the air is (if the access point reports it), with a **channel map**.
- **Cable:** adapter and negotiated speed (100 Mb/s instead of 1 Gb/s is a classic bad-cable sign), and **Find my switch port**: Wireshark's engine listens for up to 65 s for the switch's own LLDP/CDP announcement — switch name, port, VLAN, model. Nothing is sent.
- **Windows' diary:** every Wi-Fi drop in the last 24 h with **the reason Windows recorded**, and DHCP trouble — read from the event log through `wevtapi.dll`. Event data is read with simple patterns, not an XML parser.
- **Devices on your network:** the ARP table (devices your PC has already talked to — nothing is scanned), with names from your router's DNS. Random (privacy) MAC addresses are marked.
- **Driver age:** from the registry; older than 3 years is flagged.
- **Link to your router:** latency, jitter and loss from the pings already running.
- **Windows 11 catch:** newer Windows hides Wi-Fi details until *location* is allowed for desktop apps. AdeeboMeter detects that and says exactly which switch to flip.

### 5.14 What's running (`Explain`)
- Every program on the PC, grouped (your apps, company/IT tools, security, Windows helpers, Windows core), with memory and CPU.
- Click one for the story: **what it does · how it works · why you need it · what happens without it · can I close it?** (green = safe, amber = leave it, red = Windows needs it, purple = managed by IT).
- Programs that aren't in the guide are described from the program file itself (description, publisher, folder). AdeeboMeter **only explains — it never closes anything.**

### 5.15 Check a destination (`DestCheck`)
Type a name, IP or URL. Input is validated strictly before anything runs. Then, step by step:

1. **DNS** — real lookups (IPv4 and IPv6), skipping the cache. A **second opinion** asks 1.1.1.1 the same question: if your DNS says "no such name" but the public one finds it, a filter (e.g. AdGuard, a company filter, the VPN's DNS) is blocking it.
2. **Route** — which adapter Windows would use (found by "connecting" a UDP socket — nothing is sent).
3. **Ping** — four echoes.
4. **TCP** — the three-way handshake to your port, timed.
5. **TLS** — **TLS 1.2 or 1.3 only**, with Windows' own certificate validation. If the certificate isn't trusted, the check stops and **nothing is sent** to that server.
6. **HTTP** — one `HEAD` request; only the status line and time to first byte are read.
7. **Path MTU** — "don't fragment" pings narrowed down to the biggest packet that fits.
8. **Path** — an MTR-style trace: 3 rounds per hop, all hops at once.

Then **the path story**: the hops are grouped by who runs them, using each router's reverse-DNS name — *Your PC → Your network → Rogers (Toronto?) → NTT → GitHub*. Where the owner changes, your traffic crossed between networks — that's where BGP decides your route. Findings below it explain:
- NAT, double NAT, carrier-grade NAT (100.64.x.x)
- tunnels (from the packet size: 1492 = PPPoE, smaller = VPN/LTE/satellite)
- silent routers (normal)
- load-balanced hops (ECMP)
- where the delay jumps
- the return path (from the reply's TTL)
- **firewalls**: a refusal that comes back faster than the server is far away means something in between said no; ping works but the port is silent means a firewall is dropping it.

If a check fails, a **sign-in page check** asks the same test page Windows uses (`msftconnecttest.com`) to catch hotel and airport Wi-Fi portals.
**Pin** up to 5 destinations and **Run all** checks them in parallel.

### 5.16 Health check (`HealthCheck`)
One click: uptime, pending reboot, disk space, adapter errors, Wi-Fi neighbourhood, proxy, VPN, DNS, memory, power — each with what to do.

### 5.17 What changed (`Timeline`, `History`)
- The diary of the last 2 hours: roams, drops, DNS changes, VPN flaps, app bursts, verdict changes.
- **History** (on by default, kept 3 days; 1–90 in Settings): one line a minute (worst level, averages and peaks) plus every event, one file per day in your profile; finished days are compressed (~15 KB a day) and the oldest are deleted every night. *What changed* shows day buttons and **the day at a glance** — the verdict as a coloured band, router delay and Wi-Fi signal as lines.
- **The week:** 7 × 24 squares, each the worst moment of that hour; click one to replay that hour.
- Also here: data usage per network (with an optional monthly cap), what's normal on this network, latency under load, after-call summaries, suggestions and new devices.

### 5.17b Overview, Investigate and evidence (`Investigate`, `Evidence`)
- **Overview** is the start page: the verdict, router / internet / DNS / traffic right now, what needs attention, today, and where everything lives.
- **What's wrong?** is for when you can't name it: this PC → the link → your router → the internet → names → the way in, stopping at the first broken layer. It reuses what Monitor already measured and re-tests only what is stale (a few pings, TCP when ping is blocked, one DNS question, Windows' own connectivity page). A layer that works but is weak is named, never "all clear"; events from around then are listed as things that happened, not causes.
- **Investigate a problem** starts from what people say: *the internet is slow*, *a website or app won't open*, *calls freeze*, *I keep disconnecting*, *works at home but not on VPN / at work*, *my PC is slow*. Each chains checks AdeeboMeter already has and answers **Finding · What I observed · Not established · Next test**, with a button to the page that helps.
- **Evidence labels** on every finding: *measured* (AdeeboMeter timed it), *Windows-reported*, *seen in packets*, *inferred* (a conclusion from the others) and *unavailable* (this PC doesn't let us see it).

### 5.17c Network story (`FullView.Story`, `Routes`, `M365`, `Packets`)
One picture, ready when you open it: the busiest app is picked (or type a site) and followed through seven boxes — App → Windows → Wi-Fi / Cable → Router → Provider → Internet → Server. Click a box for two lines and what's behind it: the routing table under *Router*, Teams & Office roles under *App*, packet sizes under *Wi-Fi*, the path under *Internet*, the certificate under *Server*, the PC's background chatter under *Windows*. *Time each step* runs the destination check and draws name · connect · lock · first byte as one bar; with Wireshark, the real handshake packets follow, each explainable layer by layer. Drawing the picture sends nothing.

### 5.17d History: Replay (`History`)
Drag through any day of history: the five dots at that minute, the numbers against the day's middle value (the PC's disk delay and memory read back from disk too — "it was the disk, not the Wi-Fi"), and what changed 15 minutes either side; step a minute, ten, or to the next problem.

### 5.17e Watching smarter (`Brain`, `Baseline`, `Alerts`, `Watch`, `Usage`, `Calls`, `Devices`, `WifiAdvisor`)
- **Slower than usual**: learns what's normal for each network (told apart by the router's hardware address, so it works with location off).
- **Alerts** only when there's something to do; quiet hours; silent while you present or play full screen.
- **Watch and suggest**: first-time internet use, programs in Downloads / Temp or without a publisher, night-time connections, big unexpected uploads — with how to block it. It never blocks.
- **Wi-Fi without location**: a health score from the router link, link speed, adapter errors and drops; Wi-Fi power-saving advice; the walk test. The channel and band advisor, the sticky access point and look-alike networks need the Wi-Fi scan, which Windows only gives with location on.
- **Meeting replay**: one sentence after each Teams call; numbers in memory only, nothing about the call is saved.
- **New devices** come from the ARP table (nothing is scanned) and are listed in *What changed*. A new device is never announced with a pop-up — phones' private addresses change and office networks are full of other people's devices — it's simply listed. After a ping sweep, what it found is learned quietly. The gateway's hardware address is checked with the adapters (every 10 s with the window open, 30 s otherwise, 60 s on Penny): one change is noted plainly, repeated flipping is flagged as possible ARP spoofing — once, then at most every 30 minutes with a count. Frozen windows, slow leaks and disk delay are watched on a separate low-priority thread.
- **HTTPS inspection**: says when a certificate was re-signed by a root that isn't on Microsoft's public list.

### 5.17f Learn and the knowledge pack (`Knowledge`)
The explanations (72 programs, 407 terms, 102 topics) are plain text in `knowledge/`, packed **gzip-compressed inside the exe** and unpacked only while the engineer view needs them. Every Learn topic is two lines, a picture (a step-by-step ladder) and one "if it goes wrong" line — from *the layers, in plain words* to *svchost*. **Inside Windows** shows who started whom, the boot chain, inside each svchost, and what starts with Windows.

### 5.17g The Toolbox (`FullView.Toolbox`, `PathTools`, `WhyFails`, `Toolkit`, `Protocols`, `RoutingTools`, `SysTools`, `WinEvidence`, `PcHealth`)
253 tools an engineer reaches for, in six sections (Network · Devices · Traffic Lab · Engineer · Hardware nerds · Windows), by question or as one list, each with a made-up Example to look at first, each one a click and at most four boxes, each with a label that stays while you type and the time it takes. **Nothing runs until you press Run, and Stop always works.**
- **Finding a tool:** six sections — **Network**, **Devices**, **Traffic Lab**, **Engineer**, **Hardware nerds** and **Windows** — each opening on a home page with a card per group and the tools you used last (this session only). **Quick buttons** on every Toolbox page go straight to SNMP, switch ports, MTR, port test, dig, HTTP & TLS, iperf3 and ping sweep. One search covers every section and ranks its results (*wifi* opens Wi-Fi roams, *nslookup* opens dig, *traceroute* opens MTR); the arrows, Enter, F1 (explains anything), Ctrl+C (copy the result) and Esc work from the keyboard. **SNMP is one tool with view buttons** (Overview · Interfaces · Traffic · CPU & memory · Neighbours · Sensors · Walk · MIBs, Ctrl+PageDown steps through them), and the device you typed carries across. The PC checks (memory, disk, crashes, leaks, battery…) moved to **Investigate › Health**, under *Look deeper*. They're grouped by the question you're asking:
  - **Path & routing:** MTU per hop (don't-fragment pings with rising TTL, a binary search per hop, *Next hop* searches only below the hop before; it names PPPoE, GRE, VPN and silent black holes), MTR (loss and delay per hop over minutes, with load sharing, reroutes, hidden tunnel hops and delay jumps flagged), the way back (reply-TTL per hop, Record Route, the command to run from the far end), which route Windows picks, your gateway (VRRP / HSRP / GLBP virtual address, takeovers on the timeline, a slow plug-in that points at spanning tree), IPv6 routers (rogue router advertisements), routing protocols on your segment (with Wireshark: OSPF, EIGRP, RIP, IS-IS, PIM, LDP, BFD, VRRP / HSRP, extra DHCP servers, spanning-tree changes, LLDP / CDP, DTP), who announces itself (mDNS, SSDP / UPnP, LLMNR, NetBIOS — and why LLMNR is a risk), IPv6 ping and trace with the path MTU Windows learned, IPv6 vs IPv4, overlapping networks, who carries my traffic (online lookups).
  - **Is it reachable?** port test (refused vs. silently dropped), TCP ping, HTTP and TLS inspector (every header, security headers explained, the whole chain with keys and signatures, revocation only when you press it), HTTP timing repeated (name · connect · lock · first byte · download), which proxy a URL uses, Teams UDP and NAT type, SSH banner, mail server (greeting, STARTTLS, certificate — never logs in), RADIUS Status-Server (the secret signs the request, is masked and never kept), TACACS+.
  - **Speed & quality:** an iperf3 client to your own server (direction and seconds in plain words, iperf3's own options under Advanced), latency under load (bufferbloat, graded A+ to F), sustained ping with a loss timeline, DSCP-marked ping (marked and unmarked in turn), TWAMP-light to your own reflector (loss and jitter each way), nearest cloud.
  - **Names & time:** dig (any record including HTTPS / SVCB, DS, DNSKEY, TLSA and SSHFP, IPv6 reverse names, over DoH, or the delegation from the root down), encrypted DNS (DoH / DoT), hosts file, DNS hijack and the VPN's name rules, NTP, clock check, where the PC gets its time.
  - **Network devices:** neighbours (the ARP table), the DHCP lease (T1, T2, expiry, options) and IPv6 lifetimes, Wi-Fi roams and drops in 24 hours, a syslog test message, your own router (public address, CGNAT, hairpin), ping sweep (a tick-box on a company network), Wake-on-LAN, subnet calculator.
  - **Windows:** its own evidence (address conflicts, profile, adapter, DHCP), why 802.1X sign-in failed, domain controllers and their ports, Group Policy, certificates that expire soon, firewall rules for an app, what's listening, the event log explained, and the PC (memory pressure, disk, heat, drivers, frozen windows, slow leaks, crashes, background jobs, graphics card per app, what changed, battery, where the space went).
  - **Compare & watch:** before / after snapshot (what changed when you switched VPN, dock or Wi-Fi), compare two saved results (two PCs), My sites (your pinned sites: name, port, certificate days), DNS answer compare. Also under Is it reachable?: HTTP request builder (method, headers, body; redirects shown, not followed), STUN (your public address and whether NAT kept the port), many ports for one service, every IP behind a name, Remote Desktop reachable? (the RDP negotiation, no sign-in), Active Directory / LDAP reachable? (the rootDSE, read anonymously, with the clock difference).
  - **Traffic Lab:** test traffic you build yourself — ICMP builder (size, don't-fragment, TTL, gap; IPv4 and IPv6), UDP and TCP senders (text or hex), ARP who-has, DHCP options from the server (an information request through Windows - your lease isn't touched), SNMP test trap (send only), NetFlow v5 test record, Wake-on-LAN with SecureOn, syslog with facility.severity, iperf3, bufferbloat and DSCP ping. One target, at most 10 packets a second and 1,000 in all; on a company domain or VPN nothing is sent without a deliberate tick; Stop works; every send is logged.
  - **Devices:** name of a device (NetBIOS, LLMNR, mDNS, PTR), shared folders on a PC or NAS (as your account sees them), and a remote access page: Windows' own ssh / scp / sftp / ssh-keyscan / ssh-keygen, curl and Test-NetConnection, filled in with your host, user and port — click to copy, nothing runs from AdeeboMeter, no password is typed here.
  - **Certificates & files:** inspect a certificate or chain, check a PFX (in memory only; the key is never exported, the password not kept), decode a CSR, convert PEM ⇄ DER (a new file next to it; files with a private key are refused), hash a file and compare with the published hash, decode Base64 or a JWT, and a certutil / PowerShell / openssl commands page. Plus services that failed to start (7 days of the System log).
  - **Quick tidy** (in Health): old temp files, the Recycle Bin, disk space, startup programs, frozen or memory-hungry apps, recent installs — each with a button that opens the Windows screen. It deletes, ends and changes nothing.
- **One target:** a host typed into one tool is waiting in the next one that looks at a destination.
- **Compare with the last run:** run a tool again with the same inputs and every row shows what it said before (memory only).
- **Copy as text / Save...:** any result, ready for a ticket — as text, or .csv for a spreadsheet (cells can't become formulas); made when you press it, saved only where you choose, never with a secret in it.
  - **SNMP (read-only):** v2c and v3 (no auth, MD5 / SHA-1 / SHA-256, AES-128 privacy; keys localised as RFC 3414 says - MD5 and SHA-1 checked against its test vectors, SHA-256 against an independent computation). Views that answer questions — what is this device, interfaces with problems first, traffic per port, CPU and memory, LLDP neighbours, sensors — and a GETBULK walk of any OID or MIB name (2,000 values at most, paced), rebuilt into tables joined by index with the useful columns first. Your own MIB folder is read by a strict local parser (names, tables, enumerations, descriptions — nothing in a MIB is run) into a small index, rebuilt only when the folder changes; search it and walk a table in one click. Never SET, never traps, never listens.
- AdeeboMeter is always the client: it **never becomes a server** (iperf3 and TWAMP need yours), never logs in anywhere, and never sends a routing protocol packet.

### 5.17h2 Security (`Security`, `FullView.Security`)
One **Security checkup** button and a scorecard — risky · worth a look · good · info / can't tell — problems first; click any check to run it again; Copy as text. **42 checks, no admin:**
- **This PC (27):** antivirus on and up to date, the firewall per network type (or another firewall that is actually on), BitLocker, Secure Boot, UAC, Windows Update age and a pending restart, whether this Windows version still gets security fixes (Microsoft's dates, built in; newer builds say "can't tell"), SMBv1, SMB signing, Remote Desktop and NLA, Remote Assistance, LLMNR / NetBIOS / mDNS, WPAD, ports open to the network, root certificates added just for you (interception tools named), the hosts file sending big sites elsewhere, a proxy (per user or machine-wide), unsigned startup programs, scheduled tasks running from Temp or Downloads, LSA protection and Credential Guard, memory integrity, SmartScreen, AutoPlay, an everyday admin account, screen lock, saved open Wi-Fi that joins by itself, the PowerShell script policy.
- **Your network (11):** this Wi-Fi's security, DNS honesty (does a name that doesn't exist get an answer?), encrypted traffic inspected on the way, ARP spoofing signs, a second DHCP server, router UPnP, the router's admin page over plain http, router Telnet / FTP / TR-069, a public IPv6 address, a DNS leak while on VPN, new devices.
- **Your sites (4):** certificate expiry, old TLS still accepted, security headers, SPF / DKIM / DMARC — for the site you type and the ones you pinned.
- **Defensive only:** it reads settings. It never tries a password, never looks you up in a breach database, never scans beyond your own router, and changes nothing — every fix opens the Windows screen (or your router's page) where you act. The two checks that ask the internet on their own (DNS vs an encrypted resolver, TLS interception) run only with online lookups on.

### 5.17h Online lookups (`Online`) — opt-in, timed
Off by default. Switched on in Settings (or from the tool that needs it) for 5 minutes to 3 hours, 30 by default; a header chip shows the time left and turns them off, and switching off clears what was looked up. They send **public IP addresses and prefixes only** — never private ones or names you typed — over HTTPS to RIPEstat and PeeringDB, and give: the network (AS) and owner of every hop, handovers and internet exchanges, the destination's prefix and RPKI, recent route changes, and how the internet reaches you.

### 5.18 Live capture (`LiveCapture`)
Only if Wireshark (tshark + Npcap) is installed, and **only while you press Start**. It stops by itself after 15 minutes (Settings), and when you leave the tab or close the view.
- tshark decodes your PC's own traffic into fields; AdeeboMeter adds up:
  - **protocol hierarchy** (what your traffic is made of)
  - **top conversations**, named from the TLS server name or DNS answers in the traffic itself
  - **Wireshark's expert warnings** (retransmissions, duplicate ACKs, zero window…)
  - **bytes per app** (each packet's local port matched to the app that owns it)
  - **call quality** — RTP sequence numbers give loss; arrival time vs. RTP timestamp gives jitter (RFC 3550); the ITU-T E-model turns them into a MOS score. Encrypted audio stays encrypted; only headers are read.
  - **rogue DHCP** — two DHCP servers answering on one network.
- A small ring buffer (5 × 20 MB) lets *Sniff* include what happened *before* you clicked.
- tshark is restarted if it ever grows past 300 MB. If your Wireshark is too old for the extra fields, it restarts without them instead of failing.

### 5.19 Settings and About
- **Settings** shows the cost of every background job and what you lose by turning it off.
- **About** tells this whole story in short, and lists **live** exactly what leaves your PC with your current settings.

### 5.20 `SelfTest` — proof, not promises
`AdeeboMeter.exe --selftest` runs about 240 checks and writes `AdeeboMeter-selftest.txt`. Among them:
- the counters, socket tables and DNS reading work
- **never listens**
- input validation rejects bad destinations
- the engineer view opens in under 2 seconds
- **no handle leaks over 30 open/close cycles** — and, if one appears, it re-runs page by page to name the culprit
- every label has an explanation
- the parsers (Wi-Fi lists, Wi-Fi information elements, LLDP/CDP, event logs, RTP call quality, the path story) give the right answers on known samples
- memory stays under the 99 MB maximum
- DLLs load only from System32

`AdeeboMeter.exe --deeptest` is the hardening run (`FullView.DeepTest`, writes `AdeeboMeter-deeptest.txt`, at low priority with a 20-minute cap; `--local` keeps it off the internet): every tool gets 15 hostile inputs in every box (empty, 5,000 characters, injection strings, impossible addresses, emoji, null characters) and must answer without throwing or hanging; the safe tools run for real; the tools that grew run 15 times in a row and must give memory and handles back; and the Toolbox is stressed — every tool opened twice without new window objects, search, folding, a 600-row result, every section three times. The tools that need your own gear are on a by-hand list.

---

## 6. What leaves your PC (and what never does)

| What | When | Where to |
|---|---|---|
| Router ping | every 2–30 s (Settings; 30 s on Penny) | your own router |
| Internet + DNS check | every 15–60 s or off | 1.1.1.1 / 8.8.8.8 and your DNS server |
| Provider name | once per network (if the internet check is on) | a 6-hop trace toward 1.1.1.1, one reverse-DNS lookup |
| Wi-Fi details | Settings | nothing leaves — Windows is asked locally |
| Checks you start | when you press Check, Investigate or Time each step | where you asked, plus one DNS question to 1.1.1.1 |
| DNS speed test | when you press it | about 40 questions to 1.1.1.1, 8.8.8.8, 9.9.9.9 and your DNS |
| Pinned destination | opt-in, every 30 s | the destination you pinned |
| Check for updates | when you click it in About | opens the website in your browser - the app itself never checks |
| Sign-in page check | only if your check fails (can be off) | `msftconnecttest.com`, the page Windows itself uses |
| Live capture | only while you press Start | nothing leaves — it listens to your own adapter |
| Toolbox | only when you press Run | the address you typed (or the one the tool names on screen: your gateway, Microsoft's Teams relay for STUN, time.windows.com, Cloudflare / Google for encrypted DNS, the root DNS servers for a trace) |
| What's wrong? | when you press it | only what's stale: a few pings to your router and 1.1.1.1, TCP 443 when ping is blocked, one DNS question, Windows' own connectivity page |
| Security checkup | when you press it | your own router (a few ports, one UPnP question), your DHCP server, your DNS server; the sites you list; with online lookups on: www.microsoft.com and Cloudflare's DNS |
| Traffic Lab | when you press Run | the one target you typed, capped at 10 packets a second and 1,000 in all; Wake-on-LAN to your own network |
| Online lookups | opt-in, 5 min–3 h, then off by themselves | public IP addresses only, to RIPEstat and PeeringDB (HTTPS) |
| Streaming | only while something plays (can be off) | a timed TCP connection (no data) to the stream's own server, to tell its slowdowns from yours |
| Broker watch | opt-in, market hours (or 24/7 for crypto) | a timed TCP connection (no data, no sign-in) to the broker you named |
| Bank of Canada numbers | when the Trading page or the evening summary needs newer ones | one request for the day's rates, about weekly one for the commodity index, to bankofcanada.ca |
| Weather | opt-in; about every 2 days (every 6 h on Better) | only the coordinates of the place you typed, to api.open-meteo.com; finding the place sends its name once |
| Reports you send | only when you press Send, after seeing what goes | AdeeboMeter's relay, which files it for Adeeb - no account, user and PC names removed |

**Never:** cloud, account, telemetry, auto-updates, ads, crash reports sent, listening ports.

---

## 7. Security, in short

- **No system shell, ever.** Tools are started by full System32 path with fixed arguments; user input is validated before it reaches anything. The Terminal (13.2) is AdeeboMeter's own interpreter: it never starts cmd, PowerShell or any other program (the one exception is File Explorer on AdeeboMeter's own folder, `open /data`), and it changes files only inside `/data`.
- **Paths are fenced.** Capture files can only be written inside AdeeboMeter's own folder.
- **No risky parsing.** No binary serializers, no XML parser (event data is read with simple patterns), no secrets in the code, no home-made crypto.
- **TLS done right.** Only TLS 1.2/1.3; Windows validates certificates; nothing is sent over an untrusted connection.
- **DLLs only from System32** — for Windows calls, and for the whole process once it starts, so a DLL planted next to the exe (in Downloads) is never loaded.
- **Only the server you asked can answer.** UDP tools connect their socket to the server (or check the transaction ID and sender), and every reply is parsed with its lengths checked first, nesting limited and handshakes on a deadline — a hostile device on the network can't make a tool lie, hang or crash the app.
- **Child programs start in their own folder**, never in the one AdeeboMeter runs from.
- **Secrets stay put.** The RADIUS secret box is masked; the secret signs one request and is never logged, saved or kept for *compare*.
- **A provable build.** Releases are built by GitHub Actions from this source with every action pinned to an exact commit; the build job can only read the repository, and a separate release job — which never runs the build script — is the only one that can sign provenance and attach files; each file carries SHA-256 and GitHub build provenance (`gh attestation verify <file> -R adeeb111/AdeeboMeter`). No updater exists, so there is no update channel to hijack.
- **Static analysis:** the code builds clean against Microsoft's .NET security and quality analyzers with every rule switched on (`tools/analyze.sh` runs them; any finding fails it).

---

## 8. Staying light: the budget

- **Widget only:** about 0.5% of one CPU core (measured in a test VM including its own overhead), ~40 MB.
- **Engineer view open:** about 2–3% of one core, back to zero the moment you leave.
- **Memory stays flat:** fixed-size rings, capped lists (300 events, 3,000 conversations), history that deletes its oldest day every night, caches that clear themselves.
- **Nothing leaks:** windows, timers, bitmaps and helper processes are released on close — and the self-test proves it.

---

## 9. What Windows doesn't let us do (honest limits)

- **AS numbers / BGP data** need an internet service — only through the opt-in, timed online lookups. Without them, router names tell the "who carries my traffic" story.
- **MPLS labels** from traceroute replies aren't handed to apps by Windows' ping API; hidden tunnel hops are inferred from reply TTLs instead.
- **Routing protocols** are only visible from a PC if they leak onto your segment, and then only with packet capture.
- **TCP/UDP traceroute** needs admin rights (raw sockets) — traces use ICMP.
- **Per-connection RTT and retransmits** need admin to switch on — per-app traffic comes from live capture instead.
- **The DNS cache is admin-only on some Windows builds** — then names come from live capture.
- **Speed tests** run only when you press them (Cloudflare's nearest, a Vultr or OVHcloud city, or your own file; capped in MB); iperf3 and TWAMP-light measure against a server or reflector you run — AdeeboMeter never listens.
- **Inside a VPN tunnel or inside your ISP** can only be inferred, never seen.

---

## 10. Files AdeeboMeter writes

| File | Where | What |
|---|---|---|
| `AdeeboMeter.settings` | next to the exe (or `%LOCALAPPDATA%\AdeeboMeter` if that folder can't be written) | your choices |
| `AdeeboMeter.log` | next to the exe | start/stop and errors, max 256 KB, no window titles or traffic |
| `AdeeboMeter-selftest.txt`, `-deeptest.txt`, `-perf.txt` | next to the exe | only when you run `--selftest`, `--deeptest` or `--perf` |
| `captures\` | `%LOCALAPPDATA%\AdeeboMeter` | live-capture ring and sniffs — deleted when capture stops, at the next start and at logoff (*Keep this capture* copies the newest where you choose) |
| `mibs\`, `mib-index.txt` | `%LOCALAPPDATA%\AdeeboMeter` | MIB files you put there yourself, and the small index of their names (rebuilt only when the folder changes) |
| `history\` | `%LOCALAPPDATA%\AdeeboMeter` | one line a minute, kept 3 days by default (Settings 1–90), or cleared with one click |
| `usage.txt`, `baselines.txt`, `seen-apps.txt`, `devices.txt`, `space.txt` | `%LOCALAPPDATA%\AdeeboMeter` | daily data use, what's normal per network, programs and devices already seen, free disk space once a day |
| `AdeeboMeter-crash.txt` | next to the exe | only after a crash; nothing is sent until you press *Send* in the report box (you see every line first) |
| `fx.txt`, `bcpi.txt` | `%LOCALAPPDATA%\AdeeboMeter` | the last Bank of Canada rates and commodity index, so Trading opens without asking again |
| `weather.txt` | `%LOCALAPPDATA%\AdeeboMeter` | only with weather on: the last day and the coming ones, about 2 KB - Remove deletes it |
| `moments.txt`, `points.txt` | `%LOCALAPPDATA%\AdeeboMeter` | your best speed (for the "new record" moment) and your Points |
| `scripts\` | `%LOCALAPPDATA%\AdeeboMeter` (the Terminal's `/data/scripts`) | the ready-made scripts (written once - `.written` remembers them, so one you delete stays deleted) and your own |
| `alltools.out.txt` | next to the exe | only after `alltools` in the Terminal: the whole transcript |
| `Terminal-session-<time>.txt` | Documents | only when you press *Save log* (or type `save`) in the Terminal; never over an earlier one |
| `ISP-report-*.html/.csv`, `Letter-*.txt`, `Roast-*.png`, `Six-months-*.html` | `%LOCALAPPDATA%\AdeeboMeter` | only when you make that report |

---

## 11. Build, install and release

You need nothing but Windows (10 or 11, .NET Framework 4.8 is built in). Double-click **`build_exe.cmd`**: it compiles
`AdeeboMeter.exe` (with its icon), prints its SHA256 and runs the self-test.

**The exe installs itself** (`Setup`, `SetupWindow`). A copy started for the first time from a folder where it has never
run offers three choices: *Install*, *Just run it from here*, or — if a version is already installed — *Update* / *Open*.
Install copies the exe to `%LOCALAPPDATA%\Programs\AdeeboMeter\<version>`, brings your settings along, adds a Start
menu entry and an entry in Settings > Apps (per user, `HKCU`), asks a running copy to step aside (a named event; older
versions are stopped), then removes older versions. No administrator rights, no shell. *Uninstall* (Settings > Apps or
the tray menu) reverses every step; because a running exe can't delete its own folder, a copy in `%TEMP%` waits for it
to exit and removes the folder — it only ever removes `%LOCALAPPDATA%\Programs\AdeeboMeter`.

**A release** follows one pattern every time:

1. Change `Program.Version` in `src/Program.cs` (for example `1.1`) and add a `## 1.1 (date)` section to `CHANGELOG.md`.
2. Push, then publish a GitHub release tagged `v1.1`.
3. GitHub Actions runs `release.ps1` on a clean Windows machine and attaches `AdeeboMeter-<version>-win64.zip`
   (the exe, READ ME, the Theory of Everything PDF, SHA256SUMS), `AdeeboMeter.exe`, the source zip and `SHA256SUMS`;
   the release notes are the CHANGELOG section. The website's download button always points at the latest release.
4. The **Microsoft Store** listing (9PFGXJPL9CLJ) gets the same version as a signed package; the website and README link it first.

---

## 12. What 1.1.5 added, part by part

```
            ┌──────────── the corner ────────────┐        ┌──────────────── the engineer view ────────────────┐
            │ widget  ·  buddy face  ·  weather  │        │ View ▾ · Search · theme · face · ⚙ · ⋯             │
            │ moments (12 s) · weather (2.5 min) │        │ Home · Streaming · Markets · Gamer · Toolbox ·     │
            └────────────────┬───────────────────┘        │ History · Learn · More                        │
                             │ Cfg.Corner                 └──────────────┬─────────────────────────────────────┘
          Quiet ── Quiet + moments ── Follows my view                    │ Views.cs: what each view shows
```

### 12.1 Views (`Views`, `FullView.View`)
A view is a saved set of choices: which sections show, the widget style, background checks, details. Nine are built in
(Everyday, Gamer, Streamer, Trader, Engineer, Everything and three pairs) and you can save your own. Each view keeps your
own changes; switching shows a short card with a line from your buddy and never loses work - if anything fails, the old
view is put back.

### 12.2 The corner: Quiet, moments and weather (`Moments`, `Weather`)
- **Quiet** - the corner never changes by itself, exactly like before 1.1.5.
- **Quiet + moments** - when something good happens (a clean game session, a stream with no dips, a new speed record, a
  steady broker day, the internet back) the buddy's face changes for 12 seconds. Each kind at most once a day, never during
  a call or a problem.
- **Weather** (opt-in) - you type a place; Open-Meteo answers with three days hour by hour. Hot, cold, rain, snow or storm
  shows on the face for 2.5 minutes at :12, :32 and :52. Normal asks again only when less than a day is left; Better every
  6 hours. Only coordinates leave the PC; only the coming days are kept.

### 12.3 Streaming, Trading and the Gamer Zone
Streams are recognised by their servers' names (never your tabs or titles); each one is recorded with its dips and whose
fault they were - your Wi-Fi, your provider or the service. Trading watches the line to your broker in market hours
(holidays and half days known) and shows the Bank of Canada's daily currencies and weekly commodity index. Home's
**Your week** puts all three together: what went wrong, whose fault it was, and the Learn topic that explains it.

### 12.4 Reports without an account (`Relay`, `BugReport`)
A bug, an idea or a Hall of Fame card goes to a small relay that files it for Adeeb - nobody needs a GitHub login. Before
anything is sent you see it all; user and PC names, folders, IP and MAC addresses and e-mails are removed first. Offline,
a report waits (three at most, seven days) and goes when the internet is back.

### 12.5 Pictures for tools and calculators (`FullView.Visuals`, `FullView.CalcVisuals`, `FullView.CalcForm`)

```
   before Run: HOW IT WORKS ──▶ Example: EXAMPLE ──▶ after Run: YOUR RESULT
   (from the boxes)             (made-up data)        (from the result rows)
```

Fourteen tools draw what they do (packet stack, encrypt, ping, dig, HTTP/TLS, speed test, subnet, MTR, MTU, port test,
Wi-Fi). Every calculator has a form - one value per box, units as chips, counts with - and +, lists with + add - that
writes the same text the calculator always read, and works it out as you type. Its picture repaints only its own
rectangle; the moving ones (a radio sending lanes of parcels, a train of E1 timeslots, a plan filling up) run only while
the window is in front and never when Windows' animations are off.

### 12.6 Money, commodities and Learn › Money & investing
New calculators: currency (Bank of Canada rate and a bank's markup), profit and break-even with fees, position size from
risk, average cost, compound growth, a fall and the rise to get back, trade latency, commodity units, futures contract
value and tick, price per unit in Canadian dollars, and game ticks. Learn adds ten money topics (bull and bear markets,
recession, inflation, compound growth, making money work, dips, emergency fund, 50/30/20, spreading risk, fees) and two
games - *Ten years of money* and *Bull or bear?*. All learning: made-up numbers, never advice.

### 12.7 Reading comfort (`Draw.ViewScale`, `FullView.Zoom`, `FullView.BuddySheet`)
Ctrl + and Ctrl - (or Ctrl + wheel, or right-click > Zoom) scale the whole window from 80% to 175% and remember it. Small
text uses Segoe UI with ClearType. The buddy sheet holds the face, the mood, the voice and *Words of comfort* - a line a day
from your faith, or *Common to all* when none is chosen.

---

*Created by Adeeb Khan. AdeeboMeter — is it me or the network?*

---

## 13. What 1.1.6 added, part by part

```
   ┌ header: VIEW · 🌐 language · search · theme · phone · buddy · ⚙ · ⋯ ┐
   │ sidebar ── Home · Toolbox · Streaming · Sports · Markets · Gamer · History · Learn
   │            MORE: Network story · Security · Check a destination · Calculators · Network Lab · Terminal · Your phone
   │ footer  ── AdeeboMeter's own CPU and memory · or "⠹ waiting on …" (Busy)
   └ every page reachable by keyboard: Tab, arrows (SpatialMove / DB.Hop), Enter
```

### 13.1 Five languages (`L`, `knowledge/lang-xx.txt`, `FullView.Lang`)
Every text the app shows goes through `L.T("English")`. Each language is a plain table in `knowledge/lang-fr.txt` (`-es`,
`-ar`, `-bn`): the English, a TAB, the translation; a missing line stays in English. `tools/langcheck.py fr` lists what a
table still needs and writes the `#coverage` line shown on the language card (it counts the screens' own text; Learn
content reached through variables is not counted, and French still has some of it in English). Arabic text reads right
to left; the window's layout itself is not mirrored. The switch happens at once; a restart finishes the screens that were already built.
Engineering text that names commands and programs (the Terminal's hints, the "waiting on" note) stays English on purpose.

### 13.2 Terminal, formerly AdeeboShell (`FullView.Shell`, `FullView.ShellSys`, `ShellAwk`, `TermView`, `TermEditor`)
A Linux-style shell written inside AdeeboMeter - not a wrapper round cmd or PowerShell.

```
 TermView (draws the text, scrollback, selection, Copy/Save buttons, scroll bar, the passing status line)
     │ keys
     ▼
 ShSubmit ─▶ parser (words, quotes, $( ), $(( )), pipes, redirects, if/for/while/case, functions, arrays)
     │
     ▼
 Dispatch ─▶ functions · builtins (ls cd cat grep sed awk sort … df du ps lsblk) · scripts (./x.sh) · every Toolbox tool (RunTool)
     │                                    │
     ▼                                    ▼
 virtual folders: / pages tools data home mnt proc          writes: only if InData(real path)
```

- **The folders are a map, not the disk.** `Real()` turns `/data` into AdeeboMeter's data folder, `/home` into your Windows
  folder, `/mnt/c` into `C:\`; `/pages`, `/tools` and `/proc` exist only in the app. Root names match in any case (`/DATA`).
  The shell starts at `/`, AdeeboMeter's own folders.
- **The /data fence (`InData`).** Every command that changes a file - `>` and `>>`, `tee`, `touch`, `mkdir`, `rmdir`, `rm`,
  `cp`/`mv` (both ends for `mv`), `sed -i`, the editor's save - asks `InData` first. It passes only when the real full path
  is inside the data folder **and** no part of the way ends in a dot or a space (Windows drops those when it opens a name, so
  `".. "` could otherwise climb out), no part of the way is a junction or symlink, and the file isn't a hard link (writing
  one changes the same file under its other name). `rm -r` and `mv` of a folder refuse when a link is inside it. `ls -l`
  and `test -w` give the same answer as the fence.
- **Nothing else starts.** There is no command that runs a program; `open` goes to pages and, for `/data` only, opens File
  Explorer on that folder.
- **Consent can't be scripted.** The test-traffic tools need `--yes` typed at the prompt (`YesTyped`); a script, a pipe or
  `alltools` from a script never counts as typed.
- **Scripts.** `/data/scripts` gets ready-made checks on first run (network, system, destinations, Wi-Fi, a call, ISP
  evidence, security, health, every tool); each is written once and remembered in `.written`, so a deleted one stays
  deleted. Scripts run with `./name.sh` or `source`, with `$1…`, functions with `local` (arrays too, gaps kept), `readonly`
  enforced, `$(( ))` capped at 400 levels, `$( )` at 40, functions at 100 deep, 16 MB of output per command (8 million characters), and 200 MB for everything the shell holds at once.
- **Seeing what's happening.** A command that goes quiet for 1.5 s gets a passing status line (what runs, seconds, Ctrl+C
  stops) that disappears when output comes; `alltools` shows `[n/N]`, each tool's output as it comes, and the time per
  tool. After a `cd` typed at the prompt, one dim line says where you are and what to type next.
- **Scrollback.** 8,000 lines kept; a scroll bar; while you're scrolled up, new output, a shrinking live table or a
  resize keeps the same line in view (`anchorLine`), and the view only follows again when you type or scroll to the end.

### 13.3 Network Lab, formerly AdeeboLab (`docs/lab.html`, `LabLink`, `LabViews`, `BrowserStore`, `FullView.LabPage`)
The lab is one HTML page (`tools/lab/lab.src.html` + `glyphs.json`, built by `tools/lab/build.py` into `docs/lab.html`; the
app ships the same file and the website serves it). `LabLink` opens it in its own Microsoft Edge window; `LabViews` hands
over what AdeeboMeter measured (your LAN, your path, Wi-Fi around you, phone vs PC, VPN split) as a drawing.

- **A drawing is data, never code.** Every drawing that arrives (a file, a link, the browser's own storage) goes through
  `valid()`: known fields only, lengths and counts capped (300 devices, 600 links), text cleaned - nothing in a file can
  run in the lab window.
- **Editing.** Drag to move (the device follows the pointer exactly and snaps to a 10 px grid on release; Shift places it
  freely). Panning and the wheel move only the picture's transform (no full redraw) and the dot grid moves with it.
  Rename is two quick presses on the same thing (the page holds the pointer during a drag, so the browser's own dblclick
  can't be relied on) or F2. Devices carry a size (`sc`, 0.5–3×), text a font size (`fs`, 9–72) and areas a width and
  height, each changed with the blue corner handle; all are kept in the file.
- **Break it** replays the packet against one chosen fault and shows where it stops.

### 13.4 Your phone (`Relay`, `FullView.Phone`)
A phone links by QR code to adeebometer.com/app for 30 minutes; nothing happens until you press Allow on the PC. Messages
are sealed end to end between the PC and the phone; the relay only passes on what it can't read. One phone at a time;
a remembered phone comes back with Face ID or a fingerprint instead of a code.

### 13.5 Newspaper pages, the Gamer HUD and Home (`Paper`, `FullView.Markets`, `FullView.SportsPage`, `FullView.Gamer`)
Markets, Sports and Outlook are drawn as newspaper pages by `Paper` (masthead, laurels, columns). The masthead's side
blocks appear only when they fit between the page edge and the laurels, the last item moving to its own line before
giving up. The Gamer HUD shows ping as a gauge with its grade and the last minute with spikes and losses. Home is one
verdict with the path, four live numbers and big tiles; a NOW line (router, internet, Wi-Fi, PC load) sits on
Streaming and Markets; Gamer has its own HUD instead.

### 13.6 Saying what it's waiting on (`Busy` in `Program.cs`)
`Busy.Begin("what")` marks work in progress and `End()` removes it. Every Windows program AdeeboMeter starts (`Job.Run`:
netsh, Wireshark, the event log, PowerShell, ping, tracert), the WMI queries and the long page jobs (a Toolbox tool, the
health check, the security checkup, routes, connections, Wi-Fi) are marked. The footer shows the oldest one that has
taken 5 seconds or more, with a spinner, the seconds and "+N more", and goes back to normal when it ends.

### 13.7 Keyboard everywhere (`FullView.WireKeys`, `DB.ArrowStep`, `DB.Hop`, `FullView.SpatialMove`)
Every painted page registers its buttons and tiles (`Act`); Tab walks them in reading order, the arrow keys move to the
nearest one in that direction, Enter or Space presses. When a page has nothing further that way, `DB.Hop` hands the arrow to
`SpatialMove`, which picks the nearest focusable control on that side of the window - the sidebar, the tab row, the header -
by edge distance first and the middle of where you are second. Text boxes and the shell keep their own arrows.

### 13.8 Smaller things
- **At logon** the first 45 seconds while Windows joins the network show "waiting for Windows to join" in grey instead of
  "Not connected", and no false outage is logged.
- **Judging needs data.** The roast, the letter to your provider and the six-month review wait for a day of history.
- **Windows' evidence** reads the DHCP lease's real end time from the registry, like the DHCP tool.
- **lsblk** reads partitions from Windows' Storage view when the older disk links fail (Intel RST RAID).
- **Every window** that can reach the taskbar carries the AdeeboMeter icon.

- **Companies and three price services** (`MarketData`, `FullView.Markets`). A Companies desk on Markets › Overview and a
  picker with groups of big names and a search; *Follow* keeps a company on the page, *Add to widget* puts up to four on the
  Markets widget, and private companies are marked. Quotes come from your own key at Financial Modeling Prep, Finnhub or
  Twelve Data (`AskQuoteKey` checks a key on AAPL before saving it, encrypted with DPAPI); `FetchList` tries them in turn,
  so if one can't answer the next one does. "Open" counts only the market's open hours, not a lunch break.
- **A new ISP report** (`IspReport`, `IspReport.Visual`): the answer and the five stops on page one, what was ruled out,
  the message to paste, then the path hop by hop with lost probes marked stop by stop, the hours and the week.
- **Night and day** (`Weather.DayAt`): the sun's height at the forecast's place decides; after sunset the weather glyph is a moon.
- **One pop-up style** (`Kit.Polish`): every question box gets the card colours, a dark title bar in dark themes, flat
  buttons and one blue OK; long questions wrap and the box grows to fit.
- **The language button** is calm: outlined, with a line globe, like the website's.

### 13.9 Testing 1.1.6
`--selftest` (the CI gate; now also the /data fence and the shell's dot-and-space case),
`--deeptest`, `--perf`, and the RC check (`rc-walk.ps1`, `rc-leak.ps1`, `rc-local.ps1` in the test kit; `.github/workflows/rc.yml`
on the `rc-check` branch): every page in five languages with memory, handles, GDI objects and idle CPU per page, and a
10-minute page-cycling run to catch leaks. On a tester's own PC, `tools\test\Run-AdeeboMeterTests.ps1` runs it all in one go:
Windows Defender's scan of the exe, the self-test, every widget style at 100-200% in both themes, a sample ISP report, and
a live run of the widget (hover, unlock, drag with the mouse and a finger, tap, tray › Move widget, right-click and wheel
passed on), plus the website's pictures.

## 14. What 1.1.7 added, part by part

The goal of 1.1.7 was to make the app simpler. Every new feature sits behind a grouped sidebar, and nothing new was added to the first screen a new user sees.

```
   sidebar ── Home · Check · My PC · History · Learn        (groups: what people look for)
              Toolbox · Terminal · Lab · Gamer · Streaming · Markets · Sports · Outlook   (their own entries)
   My PC   ── PC Care · Network Doctor · Hardware & health · What's running · Connections · Wi-Fi · Live capture · Security
   Home    ── verdict · plain words under each number · Check my PC · Check my connection · Check a website · Report for my ISP
```

### 14.1 Plain names and a grouped sidebar (`FullView.Nav`, `FullView.NavSet`, `FullView.SetHome`)
AdeeboShell is now Terminal, AdeeboLab is the Network Lab ("Lab" on the bar), Adeebo Points is Points and Time machine is History. Web addresses and file names stay the same. The Terminal and the Lab are their own entries on the bar, after the Toolbox; a saved bar gets each of them once (`navshell`, `navlab`). A saved sidebar from an older version keeps working: each old entry maps to its group. Search finds a page by the words people type (*hardware*, *battery*, *terminal*) and says which group the page is in. New installs get four welcome cards after setup (`Welcome`); upgrades don't. Learn starts with four *Using AdeeboMeter* lessons (`use-*` in `knowledge/learn.txt`, also on the website).

### 14.2 PC Care and Check my PC (`FullView.Care`, `CareFix`, `PcInside`)
PC Care has eight cards. Each card is a Toolbox tool, run one after another when the page opens. Nothing runs in the background. The results are kept for 10 minutes, and only the card that changed is redrawn. The quick fixes need no admin rights:
- Old temp files are cleaned only after asking, and only inside the temp folder. The cleanup never follows a link, and files in use are left alone.
- The DNS cache can be flushed, Explorer and the Store cache reset, and Windows' own pages opened.
- Startup entries are changed only with Windows' own switches, because a program that changes them itself is behaving like malware.

The adware card looks for lookalike search domains, browser extensions (each counted once) and programs that install other programs. Check my PC is the used-laptop check turned to your own PC: verdict first, and each row opens the tool that digs deeper. A check that fails is never shown as "fine".

### 14.3 Network Doctor (`Doctor`, `UpdateBreak`, `FullView.Doctor`)
Once a day, at low priority, the Doctor takes a small snapshot ("Windows Git"): adapters, routers, DNS, proxy, the hosts file, firewall profiles, installed apps, services, startup items and scheduled task names. It needs no admin rights and no extra library. The snapshots are kept for 30 days, and only while History is on.

The Doctor lines these up with Windows updates, drivers, new hardware, and restarts and crashes from the event log. It names a suspect with `UpdateBreak`'s rule: the change after which things got worse from the next day on. It says "a suspect, not proof". If there is no suspect, it says so, or that the problem looks like the line, or that there isn't enough history yet. Link-speed wobble is not counted as a change.

### 14.4 Flow (`FullView.Flow`)
Flow is the Terminal's second tab. You build a check from blocks: Tool, Say, Wait, Repeat, For each, If it works, Set and Note. The script beside the blocks changes with every block change, and typing in the script rebuilds the blocks; a line Flow doesn't know becomes a command block, kept as written. Run saves the flow to `/data/flows` and runs it through the Terminal's own runner and fence, so Flow adds no new way to run anything. The self-test checks that every ready-made script survives the trip script → blocks → script.

### 14.5 The Terminal, deeper (`FullView.Shell*`, `ShellAwk`)
The Terminal adds:
- more options for `sort`, `find`, `xargs` and `grep`
- `tac`, `paste`, `column`, `fold`, `comm`, `diff`, `split`, `expr`, `bc`, `numfmt`, `xxd`, `od`, `file`, `cal` and a small `jq`
- brace expansion, `[[ ]]` with `=~` and `BASH_REMATCH`, and here-documents

The QA round added limits:
- caps on nesting depth
- timeouts on regular expressions
- temporary files only inside `/data`, refused when they are a link
- a check for Ctrl+C and the 200 MB guard while awk reads a long input

### 14.6 Network Lab additions (`docs/lab.html`, `LabLink`)
Break it has eight faults: DNS, loss, gateway, MTU, loop, busy Wi-Fi, and the new firewall rule and duplex mismatch. Each fault says what you'd notice and which AdeeboMeter tool catches it. `LabLink.Faults` must match the page's own `FAULTS` list (the self-test reads it from the copy inside the exe).

Learn's Labs tick needs all eight faults. A person who had all six of 1.1.6 when 1.1.7 first ran keeps the tick (`Points.KeepNetLab` writes `kept.rule8` and `kept.netlab`, both worth 0). Six faults watched later on 1.1.7 still need the other two.

The lab also has 8 scored Challenges, a Multicast theater and a Cellular scene. On the website, the Lab and the Terminal playground carry the site bar at the top. The app opens the same `lab.html` from its data folder (`file://`) in its own Edge window; the bar is written only when the page comes over http(s), so there the page stays bare and loads nothing from outside.

### 14.7 Your market (`MyMarket`, `MarketData`, `Markets`)
Sixteen markets are built in, and Custom market covers every other country. Your market is picked from the Windows region and changed on the Markets page or in Settings. Your market decides:
- the currency every rate is shown in. Two Bank of Canada series are crossed day by day; open.er-api.com gives the currencies the Bank doesn't publish, and the screen says so.
- the exchange's hours and holidays. Holidays come from a rule where there is one (Easter, substitute days, Midsummer Eve) or from a published table. Past the table's end the page says "holidays not checked".
- the index shown first, the widget's tiles and the football leagues.

Prices come from your own key at Financial Modeling Prep, Finnhub or Twelve Data, and the code asks each one in turn. The company picker has local groups for India, Brazil, Australia and Sweden; these hold only tickers seen at Financial Modeling Prep. FMP's free plan prices only US shares, and the screen and these notes say so rather than promise more. Sports is its own view. A team removed with × keeps its row with an Undo link for six seconds, and only that row repaints.

### 14.8 Lighter and sharper
- The Classic tab row is one window (`NavStrip` in `Controls.cs`) instead of 8-12 buttons.
- Countdowns, the live cards on Markets, Streaming, Gamer and Outlook, and the Sports and phone pages repaint only what changed.
- Timers are disposed. Private bytes are read directly, and a quiet trim keeps the app under the 99 MB maximum (the target is 64 MB).
- The app follows each screen's scale itself (per-monitor v2), so text stays sharp after a scale change.
- Dates and times follow the Windows region (`Draw.Loc`). Files, logs and parsing keep the invariant format.

### 14.9 Testing 1.1.7
1.1.7 was tested in three ways:
- **The QA round.** A code-only bug hunt by ten hunters found 244 findings. Eight fixers checked each finding in the code and fixed it, or said why not, each in their own branch.
- **New self-test checks.** Each area has its own file (`src/SelfTest.<Area>.cs`) with regression checks for the fixes, for example: every Break it fault earns points, the kept Network Lab tick, holiday calendars, the Flow round trip and the shell's depth caps.
- **The usual gates.** These are `--selftest`, `--deeptest`, `--perf`, langcheck at 100 % in all five languages, and the site's source checks (`tools/ci_checks.py`).

## 15. What 1.1.8 added, part by part

1.1.8 started as a test of 1.1.7 on a real Windows PC. Every finding from that test was fixed in its own branch and
checked by the self-test before it was merged. The theme is the same as 1.1.7's: fewer surprises.

```
   start ── settings file judged ──┬─ good ─────────────► use it
                                   ├─ damaged, .bak good ► write the .bak back, keep the bad one as .damaged
                                   └─ both damaged ──────► defaults, both kept for a look
   network ── sample ── same network? ── offline? router down? DNS? ── one rule each, each with its own test
   window  ── measure every piece of the top line first ── then place it ── nothing overlaps
```

### 15.1 Settings that survive a bad day (`SafeFile`, `Single`)
A settings file is good only when at least one line is a known setting (`Cfg.Known`) and at least a third of its lines
are. A file of junk, a half-written file or a file from another program no longer counts as "settings". When the main
file is damaged and the `.bak` is good, the `.bak`'s text is written back to the main file, so the next start doesn't
recover again; the damaged file is kept beside it as `.damaged`. Settings are written at once on quit and when Windows
ends the session. A byte-order mark and the U+FFFD replacement character are read as damage, not as text. The points
file is handled the same way. The single-start lock takes over a lock left behind by a copy that crashed, so the app
never says "already running" when it isn't.

### 15.2 Network rules as small, tested functions (`Monitor`, `WinNet`)
The verdict's rules are pure functions that take a sample and return an answer: `Offline`, `RouterDown` (only for a
home router), `NeverLevel`, `DnsLevel` and `Unconfirmed`. A new network (`NetId`, `SameNet`, `StillSameNet`) resets
what was learned about the old one, and `WinNet.Forget()` drops the cached answers. A VPN and a cable that's physically
up are read separately (`VpnSet`, `PhysUp`). Each rule has its own self-test ("network rules 1.1.8").

### 15.3 PC Care says the same thing twice (`FullView.Care`, `CareRunState`)
The count and the bar always agree ("n of 8"). Each card's state (waiting, running, done, failed) has one colour, and
the tile lines are translated. The drivers check stops at its time limit and asks Windows only for the fields it uses.
Temp clean-up deletes exactly the files it counted and showed, and only inside `%LOCALAPPDATA%\Temp`.

### 15.4 A top line that fits (`FullView.Top`, `TopPlan`)
The top line is planned from measured widths before anything moves. When space runs out, the pieces give way in a
fixed order: the search box shrinks to its icon, the language shows its short code, the search goes, Restart goes (a
language switch applies without it), and only then is the view's name cut. Page headers and tiles wrap a long second
line instead of cutting it, a wrapping tab row is exactly as tall as its rows, and the Esc tip waits until setup and the
welcome are done. The self-test checks the top line in every language at 100, 125 and 150 %.

### 15.5 Languages, closer to complete (`L`, `knowledge/lang-*.txt`)
The status chips, the greeting, "Waking up", the window title and the search hint are translated. In Arabic, Latin names
inside a sentence are wrapped in left-to-right marks (`L.Iso`, `L.F`) so they don't jump to the wrong end, and the
headline is drawn right to left. Numbers in a key must survive in its translation (the self-test checks every line).
`tools/langcheck.py` now also finds texts passed through `L.F` and `L.N`.

### 15.6 Lighter (`ProcSnap`, `Cost`)
The process list comes from one Windows call (`NtQuerySystemInformation`) instead of one call per process. Every ten
minutes the log gets one line saying which jobs used the CPU (`Cost`), so a slow PC can be explained from its log.
Live numbers no longer redraw the status strip, and the gateway and certificate work moved off the first Home paint.
Timing checks in the self-test say SKIP, not FAIL, when the PC is busy with something else.

### 15.7 Testing 1.1.8
On the test PC the self-test runs 204 checks and all pass (191 when this part was first written). The corner widget alone used 7.9 s of CPU in 10 minutes at
about 42 MB; GDI and USER handles came back down after the full window closed.

### 15.8 My Internet and the world map (`MyNet`, `FullView.Break`)
My Internet watches who this PC talks to - apps, countries, encrypted and IPv6 shares, the busiest addresses - and puts
it on the same world map the Lab uses for your path (undersea cables, your provider's neighbours, the VPN exit,
satellite links drawn as dish, satellite and far end). Where's the break? checks every layer from the PC to the
internet; Check a destination shows what TCP, TLS and HTTP each saw. A country is where an address is registered, not
where the server stands.

### 15.9 How sure an answer is (`BreakCheck`: `Sure`, `Basis`)
Every network verdict carries Confirmed or Likely and the facts it rests on. Confirmed needs a direct measurement of
the broken layer; anything inferred from the layers around it is Likely.

### 15.10 Is this PC secure? (`PcSecure`, `SecChecks`)
Windows' locks, missing Windows fixes, apps on CISA's actively-exploited list and certificate reminders. It never says
"secure": it says nothing risky was found, or which parts weren't checked.

### 15.11 AI assistants (`Mcp`)
`AdeeboMeter.exe --mcp` is a small MCP server on standard input and output with no window. It passes each question to
the running app over the named pipe `AdeeboMeter.mcp.<user SID>`. The pipe's rules (`PipeRules`) allow only this
Windows user, refuse anyone arriving over the network, and allow extra listeners so a second question is answered while
a long check runs; the helper checks the pipe's server runs as the same user before it trusts an answer. Four levels in
Settings - Off (default), Look, Look and run checks, Act - and Act asks first (`Approve`): in the window, a pop-up, or
not at all if you choose so. A settings import never raises the level. Limits: 30 questions a minute, 3 heavy checks
per 10 minutes, one check at a time, 6 minutes per check.

### 15.12 Type per script and per scale (`Draw.Use`, `SwapFonts`)
Font sets are kept per screen scale and per type: Barlow, Windows' Segoe UI (Settings > Text), or the script's own face
for Arabic, Bengali and Chinese. A language change moves every control's font to the same role in the new set, so
going back to English puts Barlow back everywhere. The self-test goes through the window's own language picker.
