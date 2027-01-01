#!/bin/bash
# AdeeboMeter for Linux - the real service on a machine with systemd: install, crash, hang, upgrade, stop and start, uninstall.
#   sudo linux/test/service.sh <adeebometer>       AB_MINUTES=n: how long it is watched for memory and CPU (3). AB_WORK=folder: the logs
# For a throw-away machine (GitHub's runner). It stops at once where AdeeboMeter is installed already or has a history.
set -u
[ $# -ge 1 ] || { sed -n '3,4p' "$0"; exit 2; }
[ "$(id -u)" = 0 ] || { echo "run it as root (sudo)"; exit 2; }
EXE=$(realpath "$1"); [ -x "$EXE" ] || { echo "not a program: $1"; exit 2; }
HERE=$(dirname "$(realpath "$0")"); SVC=$(realpath "$HERE/../service"); WORK=${AB_WORK:-$(mktemp -d /tmp/adeebometer-test.XXXXXX)}; mkdir -p "$WORK"
MIN=${AB_MINUTES:-3}; BIN=/usr/local/bin/adeebometer; U=adeebometer; DATA=/var/lib/adeebometer; DROP=/etc/systemd/system/$U.service.d; MATE=abtestmate; BAD=0
[ -d /run/systemd/system ] || { echo "NOT RUN: this machine isn't running systemd"; exit 3; }
for c in python3 ss runuser useradd journalctl; do command -v $c >/dev/null || { echo "missing: $c"; exit 2; }; done
for f in $BIN $DATA /etc/adeebometer.conf /etc/systemd/system/$U.service; do [ ! -e $f ] || { echo "$f is there already: this test installs and purges, so it only runs on a machine without AdeeboMeter"; exit 2; }; done
for f in $DROP /run/systemd/system/abtest-*.service; do [ ! -e "$f" ] || { echo "$f is there already: not a machine for this test"; exit 2; }; done
if getent passwd $MATE >/dev/null; then echo "there is a user $MATE already: this test would delete it"; exit 2; fi

clean() {
  trap - EXIT INT TERM; journalctl -u $U --no-pager -o short-iso > "$WORK/journal.txt" 2>/dev/null; cp -r $DATA "$WORK/data" 2>/dev/null
  rm -rf $DROP; "$SVC/uninstall.sh" --purge >/dev/null 2>&1; userdel -r $MATE >/dev/null 2>&1; systemctl daemon-reload
  if [ $BAD = 0 ] && [ -z "${AB_WORK:-}" ]; then rm -rf "$WORK"; else echo "logs: $WORK"; fi
}
trap 'clean' EXIT; trap 'exit 130' INT TERM
say() { if [ "$1" = 0 ]; then printf 'PASS  %s\n' "$2"; else BAD=$((BAD + 1)); printf 'FAIL  %s\n      %s\n' "$2" "${3:-}" | cut -c1-900; journalctl -u $U -n 4 --no-pager -o cat | sed 's/^/      log: /'; fi; }
pid() { systemctl show -p MainPID --value $U; }
answers() { timeout 10 $BIN ask status >/dev/null 2>&1; }
within() { local end=$(($(date +%s) + $1)); shift; while ! "$@"; do [ "$(date +%s)" -lt $end ] || return 1; sleep 0.5; done; }
other() { local p; p=$(pid); [ "$p" != 0 ] && [ "$p" != "$1" ] && answers; }   # another process than this one, and it answers
# every line so far, as "number time kind what"; the numbers must go up
lines() { python3 - "$BIN" <<'P'
import json, subprocess, sys
after, last = 0, 0
while True:
    v = json.loads(subprocess.run([sys.argv[1], "ask", "events_since", json.dumps({"after": after, "limit": 100})], stdout=subprocess.PIPE, timeout=15, check=True).stdout)
    for e in v["events"]:
        if e["id"] <= last: sys.exit("numbers go back: %s after %s" % (e["id"], last))
        last = e["id"]; print(int(e["id"]), e["time"], e["kind"], e["what"])
    if not v["events"] or last <= after: break
    after = last
P
}
kept() { # what was known before is all still there: kept <file> <what happened>
  lines > "$WORK/now.txt" 2>"$WORK/err.txt"; local rc=$? gone; gone=$(grep -vxFf "$WORK/now.txt" "$1" | head -3)
  [ $rc = 0 ] && [ -s "$1" ] && [ -z "$gone" ]; say $? "history intact after $2 ($(wc -l < "$1") lines before, $(wc -l < "$WORK/now.txt") now)" "gone: $gone $(cat "$WORK/err.txt")"
}

# ---------- install
"$SVC/install.sh" "$EXE" > "$WORK/install.txt" 2>&1; say $? "install.sh" "$(tail -5 "$WORK/install.txt")"
within 20 answers; say $? "it answers as root" "$($BIN ask status 2>&1)"
[ "$(systemctl is-active $U)/$(systemctl is-enabled $U)" = active/enabled ]; say $? "active, and starts by itself at boot" "$(systemctl is-active $U)/$(systemctl is-enabled $U)"
[ "$(ps -o user= -p "$(pid)")" = $U ]; say $? "runs as its own user, not root" "$(ps -o user= -p "$(pid)")"
CAP=$(awk '/CapEff/{print $2}' "/proc/$(pid)/status"); [ "$((16#$CAP))" = "$((1 << 13))" ]; say $? "it may only ping (CAP_NET_RAW), nothing else" "CapEff $CAP"
useradd -m $MATE; usermod -aG $U $MATE; O=$(runuser -u $MATE -- $BIN ask status 2>&1); say $? "a member of the group is answered" "$O"
O=$(runuser -u nobody -- $BIN ask status 2>&1); [ $? != 0 ] && [ -z "$(grep '"state"' <<<"$O")" ]; say $? "nobody is refused: $(head -c 120 <<<"$O")" "$O"
runuser -u nobody -- ls $DATA >/dev/null 2>&1; [ $? != 0 ]; say $? "nobody can't read the history folder"
within 90 sh -c "$BIN ask status | grep -Eq '\"state\": *\"(ok|slow)\"'"; say $? "this machine's own network: $($BIN ask status | python3 -c 'import json,sys; d=json.load(sys.stdin); print(d["state"], "-", d["verdict"])')" "expected ok or slow"

# --- the tools, inside the service's own walls, asked by a member of the group
tool() { runuser -u $MATE -- timeout 70 $BIN ask "$1" "${2:-{\}}" > "$WORK/tool.json" 2>&1; }
sum() { python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); print(d["summary"], "-", d["took_seconds"], "s")' "$WORK/tool.json" 2>/dev/null || head -c 300 "$WORK/tool.json"; }
has() { python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); sys.exit(not (d["finished"] and eval(sys.argv[2])))' "$WORK/tool.json" "$1" 2>/dev/null; }
tool ping '{"host":"127.0.0.1"}'; has 'd["lost"]==0'; say $? "tool ping: $(sum)" "$(head -c 500 "$WORK/tool.json")"
tool website '{"host":"cloudflare.com"}'; has 'd["code"]<400 and d["certificate_days"]>0'; say $? "tool website: $(sum)" "$(head -c 700 "$WORK/tool.json")"
tool journey '{"host":"cloudflare.com"}'; has 'len(d["steps"])>5 and d["connect_ms"]>0 and d["certificate_days"]>0 and len(d["not_seen"])==3'; say $? "tool journey: $(sum)" "$(head -c 900 "$WORK/tool.json")"
runuser -u $MATE -- $BIN ask status | python3 -c 'import json,sys; sys.exit(json.load(sys.stdin)["starts_with_system"]["on"] is not True)'; say $? "status says it starts with the system"
tool addresses; has 'len(d["rows"])>2'; say $? "tool addresses: $(sum)" "$(head -c 500 "$WORK/tool.json")"
tool speed_test; has 'd["download_mbps"]>1 and d["upload_mbps"]>1'; say $? "tool speed_test: $(sum)" "$(head -c 900 "$WORK/tool.json")"; echo "::notice::speed_test on this machine: $(sum)"
tool speed_test; grep -q "ran a moment ago" "$WORK/tool.json"; say $? "a second speed test at once is refused" "$(head -c 300 "$WORK/tool.json")"
[ -z "$(pgrep -P "$(pid)")" ]; say $? "no test is left running" "$(pgrep -aP "$(pid)")"

# ---------- what the machine needs: a service that fails, one that starts again and again, the drives, the updates, seen from inside the service's own walls
printf '[Unit]\nDescription=Pretend backup\n[Service]\nType=oneshot\nExecStart=/bin/false\n' > /run/systemd/system/abtest-fails.service
printf '[Unit]\nDescription=Pretend web\nStartLimitIntervalSec=0\n[Service]\nExecStart=/bin/sleep 4\nRestart=always\nRestartSec=6\n' > /run/systemd/system/abtest-loops.service
systemctl daemon-reload; systemctl start abtest-fails.service 2>/dev/null; systemctl start abtest-loops.service
needs() { $BIN ask device > "$WORK/device.json" 2>/dev/null && python3 - "$WORK/device.json" "$1" <<'P'
import json, sys
d = json.load(open(sys.argv[1])); s = d["services"]; ok = lambda l, n: any(u["service"] == n for u in s[l])
sys.exit(0 if {"fails": lambda: ok("failed", "abtest-fails.service"), "loops": lambda: ok("restarting", "abtest-loops.service"), "gone": lambda: s["known"] and not ok("failed", "abtest-fails.service"),
  "drives": lambda: any(m["mount"] == "/" and m["size_gb"] > 1 and not m["read_only"] for m in d["storage"]), "updates": lambda: d["updates"]["known"] and d["updates"]["waiting"] >= d["updates"]["security"] >= 0, "started": lambda: d["started"]["at"] and d["started"]["kernel"]}[sys.argv[2]]() else 1)
P
}
within 150 needs fails; say $? "a failed service is named" "$(head -c 700 "$WORK/device.json")"
within 240 needs loops; say $? "a service that starts again and again is named" "$(head -c 700 "$WORK/device.json")"
needs drives; say $? "the drives, with the state of the drive itself" "$(cat "$WORK/device.json")"
if command -v apt-get >/dev/null; then within 180 needs updates; say $? "updates: $(python3 -c 'import json,sys; u=json.load(open(sys.argv[1]))["updates"]; print(u["waiting"], "waiting,", u["security"], "for security, restart needed:", u["restart_needed"])' "$WORK/device.json")" "$(head -c 900 "$WORK/device.json")"; fi
needs started; say $? "when it started, and its kernel" "$(cat "$WORK/device.json")"
N=$($BIN events | grep -c "Pretend backup"); [ "$N" = 1 ]; say $? "the failure is written once" "$N times"
systemctl stop abtest-loops.service; systemctl reset-failed abtest-fails.service; rm -f /run/systemd/system/abtest-*.service; systemctl daemon-reload; within 90 needs gone; say $? "and it is over when it is over" "$(head -c 700 "$WORK/device.json")"
$BIN device

# ---------- crash
lines > "$WORK/before.txt"; P=$(pid); T=$(date +%s); kill -KILL "$P"; within 10 other "$P"; say $? "kill -9: back after $(($(date +%s) - T)) s" "not back within 10 s"; kept "$WORK/before.txt" "kill -9"
grep -q "without a word" "$WORK/now.txt"; say $? "it says it was stopped and started again" "$(tail -3 "$WORK/now.txt")"

# ---------- hang: the watchdog (shortened)
mkdir -p $DROP; printf '[Service]\nWatchdogSec=25\nTimeoutStopSec=5\n' > $DROP/test.conf; systemctl daemon-reload; systemctl restart $U; within 20 answers
P=$(pid); sleep 35; [ "$(pid)" = "$P" ]; say $? "a healthy engine isn't restarted by a 25 s watchdog"
lines > "$WORK/before.txt"; T=$(date +%s); kill -STOP "$P"; within 75 other "$P"; say $? "stopped dead (SIGSTOP): restarted after $(($(date +%s) - T)) s" "still hanging after 75 s"; kill -KILL "$P" 2>/dev/null; within 15 answers; kept "$WORK/before.txt" "a hang"
rm -rf $DROP; systemctl daemon-reload; systemctl restart $U; within 20 answers

# ---------- upgrade in place, a broken upgrade, stop and start
echo "# mine" >> /etc/adeebometer.conf; lines > "$WORK/before.txt"; P=$(pid); "$SVC/install.sh" "$EXE" > "$WORK/upgrade.txt" 2>&1; say $? "upgrade in place" "$(tail -5 "$WORK/upgrade.txt")"; [ "$(pid)" != "$P" ]; say $? "the new one is running"; kept "$WORK/before.txt" "an upgrade"; grep -q "^# mine" /etc/adeebometer.conf; say $? "the settings are kept"
P=$(pid); ! "$SVC/install.sh" /bin/false > "$WORK/broken.txt" 2>&1; say $? "a program that doesn't work is refused" "$(tail -3 "$WORK/broken.txt")"; answers && [ "$(pid)" = "$P" ]; say $? "and the old one goes on"
lines > "$WORK/before.txt"; systemctl stop $U; ! answers; say $? "stopped, nothing answers"; N=$(date '+%Y-%m-%d %H:%M:%S'); sleep 3; systemctl start $U; within 15 answers; say $? "stop and start, as a reboot does"; kept "$WORK/before.txt" "stop and start"
! awk -v n="$N" '$2 " " $3 >= n' "$WORK/now.txt" | grep -Eq "without a word|lost its power"; say $? "a clean stop isn't called a crash" "$(tail -3 "$WORK/now.txt")"

# ---------- quiet and light
P=$(pid); sleep 30; ticks() { python3 -c 'import sys; f=open("/proc/%s/stat"%sys.argv[1]).read().rsplit(")",1)[1].split(); print(int(f[11])+int(f[12]))' "$P"; }
F0=$(ls "/proc/$P/fd" | wc -l); T0=$(ticks); S0=$(date +%s); OPEN=""
for _ in $(seq $((MIN * 6))); do sleep 10; OPEN+=$(ss -Hlntup | grep "pid=$P,"); done
CPU=$(python3 -c "print(round(($(ticks) - $T0) / $(getconf CLK_TCK) / ($(date +%s) - $S0) * 100, 2))"); for _ in $(seq 60); do $BIN ask status >/dev/null; done; sleep 5
RSS=$(awk '/VmRSS/{print int($2 / 1024)}' "/proc/$P/status"); PEAK=$(awk '/VmHWM/{print int($2 / 1024)}' "/proc/$P/status"); F1=$(ls "/proc/$P/fd" | wc -l); TH=$(awk '/Threads/{print $2}' "/proc/$P/status")
[ "$P" = "$(pid)" ] && [ -n "$RSS" ]; say $? "the same process all along"
[ -z "$OPEN" ]; say $? "no open network port" "$OPEN"
[ "${RSS:-999}" -lt 100 ]; say $? "memory after $MIN min and 60 questions: $RSS MB (highest $PEAK MB, $TH threads)" "100 MB is the most"
python3 -c "import sys; sys.exit(not $CPU < 2)"; say $? "CPU over $MIN min: $CPU% of one core" "2% is the most"
[ "$F1" -le $((F0 + 4)) ]; say $? "open files: $F0, then $F1" "they grow"

# ---------- remove
lines > "$WORK/before.txt"; "$SVC/uninstall.sh" > "$WORK/uninstall.txt" 2>&1; say $? "uninstall.sh" "$(tail -3 "$WORK/uninstall.txt")"; [ ! -e $BIN ] && ! systemctl is-active -q $U && ls $DATA/ledger/events-* >/dev/null 2>&1; say $? "gone, the history stays" "$(ls -R $DATA 2>&1 | head -5)"
"$SVC/install.sh" "$EXE" > "$WORK/again.txt" 2>&1; say $? "installed again" "$(tail -3 "$WORK/again.txt")"; kept "$WORK/before.txt" "uninstall and install"
"$SVC/uninstall.sh" --purge > "$WORK/purge.txt" 2>&1; [ ! -e $DATA ] && [ ! -e $BIN ] && [ ! -e /etc/adeebometer.conf ] && ! getent passwd $U >/dev/null; say $? "--purge removes the history, the settings and the user" "$(ls -d $DATA /etc/adeebometer.conf 2>/dev/null)"
[ $BAD = 0 ] && echo "PASS: the service" || echo "FAIL: $BAD of the service's checks"
[ $BAD = 0 ]
