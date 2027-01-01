#!/bin/bash
# The desktop package on a throwaway machine with systemd: install, a real window for an ordinary user, a second start, uninstall.
# sudo linux/test/desktop.sh <engine> <window> <tools>
set -u
ENG=$(realpath "$1"); WIN=$(realpath "$2"); TOOLS=$(realpath "$3"); HERE=$(cd "$(dirname "$0")/../.." && pwd); WORK=${AB_WORK:-/tmp/ab-desktop}; mkdir -p "$WORK"; WORK=$(realpath "$WORK")
[ "$(id -u)" = 0 ] || { echo "run it as root"; exit 2; }
U=abdesk; P=$(mktemp -d); chmod 755 "$P"; ok=0; bad=0; XV=
say() { if [ "$1" = 0 ]; then ok=$((ok + 1)); echo "ok    $2"; else bad=$((bad + 1)); echo "FAIL  $2 - ${3:-}"; fi; }
clean() { pkill -u $U 2>/dev/null; [ -z "$XV" ] || kill "$XV" 2>/dev/null; "$P/uninstall-desktop.sh" --purge >/dev/null 2>&1; userdel -r $U >/dev/null 2>&1; rm -rf "$P"; }
trap clean EXIT
cp "$ENG" "$P/adeebometer"; cp "$WIN" "$P/adeebometer-window"; cp "$TOOLS" "$P/adeebometer-tools"; cp "$HERE/desktop/tools/am" "$P/"; cp "$HERE"/linux/service/* "$P/"; cp "$HERE"/desktop/package/* "$P/"; useradd -m $U
desktop-file-validate "$P/adeebometer.desktop" > "$WORK/entry.txt" 2>&1; say $? "the menu entry is valid" "$(cat "$WORK/entry.txt")"
SUDO_USER=$U "$P/install-desktop.sh" > "$WORK/install.txt" 2>&1; say $? "install-desktop.sh" "$(tail -5 "$WORK/install.txt")"
# a window that doesn't run here: the engine isn't touched either, and nothing half-done is left
E0=$(sha256sum < /usr/local/bin/adeebometer); W0=$(sha256sum < /usr/local/bin/adeebometer-window); mkdir "$P/bad"; cp -r "$P"/adeebometer* "$P"/am "$P"/*.sh "$P/bad/"; printf 'x' >> "$P/bad/adeebometer"; head -c 5000 "$P/adeebometer-window" > "$P/bad/adeebometer-window"
! "$P/bad/install-desktop.sh" > "$WORK/bad.txt" 2>&1 && grep -q "nothing was changed" "$WORK/bad.txt" && [ "$E0" = "$(sha256sum < /usr/local/bin/adeebometer)" ] && [ "$W0" = "$(sha256sum < /usr/local/bin/adeebometer-window)" ] && [ -z "$(ls -d /usr/local/lib/.adeebometer.* /usr/local/bin/*.new /usr/local/lib/adeebometer/*.new 2>/dev/null)" ]; say $? "a window that doesn't run changes nothing at all" "$(cat "$WORK/bad.txt")"
( flock 9; sleep 4 ) 9>/run/adeebometer-install.lock & sleep 1; ! "$P/install-desktop.sh" > "$WORK/two.txt" 2>&1 && grep -q "another install is running" "$WORK/two.txt"; say $? "two installs at once: the second waits outside" "$(cat "$WORK/two.txt")"; wait $! 2>/dev/null
[ -x /usr/local/bin/adeebometer-window ] && [ -s /usr/local/share/applications/adeebometer.desktop ] && [ -s /usr/local/share/icons/hicolor/256x256/apps/adeebometer.png ]; say $? "program, menu entry and icon are in"
id -nG $U | grep -qw adeebometer; say $? "who installed it may ask the engine"
Xvfb :78 -screen 0 1200x860x24 >/dev/null 2>&1 & XV=$!; sleep 2
as() { runuser -u $U -- env HOME=/home/$U DISPLAY=:78 "$@"; }
as adeebometer-window --verbose > "$WORK/window.txt" 2>&1 & sleep 12
W=$(pgrep -u $U -x adeebometer-win | head -1); [ -n "$W" ]; say $? "the window is open" "$(tail -5 "$WORK/window.txt")"
as timeout 20 adeebometer status > "$WORK/status.txt" 2>&1; say $? "an ordinary user gets an answer" "$(cat "$WORK/status.txt")"
M=/usr/local/lib/adeebometer/adeebometer-tools
tool() { as env AB_TRACE=1 timeout 90 $M run "$1" <<<"$2" > "$WORK/tool-$1.txt" 2>&1; grep -q "$3" "$WORK/tool-$1.txt" && ! grep -q "didn't work\|^WINDOWS" "$WORK/tool-$1.txt"; say $? "tool $1" "$(head -c 600 "$WORK/tool-$1.txt")"; }
as /usr/local/lib/adeebometer/am subnet 10.0.0.0/24 > "$WORK/am.txt" 2>&1; grep -q "10.0.0.255" "$WORK/am.txt"; say $? "am, in a terminal" "$(tail -3 "$WORK/am.txt")"
as $M lab path /home/$U/Documents/AdeeboMeter/lab.html </dev/null > "$WORK/lab.txt" 2>&1; as grep -q '"path":{' /home/$U/Documents/AdeeboMeter/lab.html; say $? "Network Lab's page with the path in it" "$(cat "$WORK/lab.txt")"
as $M selftest > "$WORK/tools-test.txt" 2>&1; say $? "the tools program's own test" "$(grep -v ^PASS "$WORK/tools-test.txt" | head -5)"
# the whole journey: for the window, in a terminal, for an assistant (it reuses the check), and every check at once
tool dest '["cloudflare.com","journey"]' '"!journey"'; as env AB_TRACE=1 timeout 90 /usr/local/lib/adeebometer/am journey cloudflare.com > "$WORK/journey.txt" 2>&1 && grep -q TTL "$WORK/journey.txt" && ! grep -q "Windows\|^WINDOWS" "$WORK/journey.txt"; say $? "am journey" "$(head -20 "$WORK/journey.txt")"
as timeout 90 /usr/local/lib/adeebometer/am journey cloudflare.com L3 --bits --json 2>&1 | python3 -c 'import json,sys; d=json.load(sys.stdin); sys.exit(not d)'; say $? "am journey, one layer in bits, as JSON"
printf '%s\n' '{"jsonrpc":"2.0","id":1,"method":"tools/list"}' '{"jsonrpc":"2.0","id":2,"method":"tools/call","params":{"name":"packet_journey","arguments":{"target":"cloudflare.com","step":"L2"}}}' '{"jsonrpc":"2.0","id":3,"method":"tools/call","params":{"name":"all_checks","arguments":{}}}' | as timeout 90 adeebometer mcp > "$WORK/mcp.txt" 2>&1
python3 - "$WORK/mcp.txt" <<'P'
import json, sys
a = {d["id"]: d["result"] for d in map(json.loads, open(sys.argv[1]))}; n = [t["name"] for t in a[1]["tools"]]
sys.exit(not (n[-2:] == ["packet_journey", "all_checks"] and "status" in n and not a[2]["isError"] and json.loads(a[2]["content"][0]["text"]) and "checks" in json.loads(a[3]["content"][0]["text"])))
P
say $? "an assistant is told the journey and the checks" "$(cut -c1-400 "$WORK/mcp.txt")"
as /usr/local/lib/adeebometer/am allchecks start > "$WORK/all.txt" 2>&1; for i in $(seq 40); do sleep 3; as /usr/local/lib/adeebometer/am allchecks --json > "$WORK/all.json" 2>&1; python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); sys.exit(d["running"] or not any(c["level"]<3 for c in d["checks"]))' "$WORK/all.json" 2>/dev/null && break; done; [ "$i" -lt 40 ]; say $? "every check at once comes to its end" "$(cat "$WORK/all.txt") $(head -c 600 "$WORK/all.json")"
tool dest '["cloudflare.com"]' "is reachable"; tool subnet '["10.1.2.3/20"]' 10.1.15.255; tool dig '["cloudflare.com","A"]' NOERROR; tool https '["cloudflare.com"]' "good padlock"; tool gateway '[]' "Your gateway"; tool ping '["127.0.0.1","10","50"]' "0 of 10"; tool manyports '["cloudflare.com","web"]' "443 HTTPS"
as timeout 60 adeebometer-window services; say $? "a second start hands over to the first" "runtime ${XDG_RUNTIME_DIR:-none}, settings ${XDG_CONFIG_HOME:-none}, $(as env | grep XDG | tr '\n' ' ')"; [ "$(pgrep -u $U -xc adeebometer-win)" = 1 ]; say $? "still one window"
M=$(awk '/VmRSS/{print int($2/1024)}' "/proc/$W/status" 2>/dev/null || echo 999); a=$(awk '{print $14+$15}' "/proc/$W/stat"); sleep 20; b=$(awk '{print $14+$15}' "/proc/$W/stat"); echo "      memory $M MB, processor $(((b - a) * 5)) hundredths of a percent"
[ "${M:-999}" -le 99 ]; say $? "under 99 MB" "$M MB"; [ $((b - a)) -le 60 ]; say $? "under 3% of one core while it shows the live page" "$((b - a)) ticks in 20 s"
systemctl stop adeebometer; sleep 5; kill -0 "$W" 2>/dev/null; say $? "the engine stops: the window stays"; systemctl start adeebometer
chmod 755 "$P" "$P/uninstall-desktop.sh"; runuser -u $U -- env -u XDG_CONFIG_HOME -u XDG_DATA_HOME HOME=/home/$U sh -c 'mkdir -p ~/.config/autostart ~/.config/adeebometer; touch ~/.config/autostart/adeebometer-corner.desktop; "$0" --mine' "$P/uninstall-desktop.sh" > "$WORK/mine.txt" 2>&1 && [ ! -e /home/$U/.config/adeebometer ] && [ ! -e /home/$U/.config/autostart/adeebometer-corner.desktop ] && [ -x /usr/local/bin/adeebometer-window ]; say $? "--mine removes only the user's own files" "$(cat "$WORK/mine.txt")"
"$P/uninstall-desktop.sh" > "$WORK/un.txt" 2>&1 && [ ! -e /usr/local/bin/adeebometer-window ] && [ ! -e $M ] && [ ! -e /usr/local/share/applications/adeebometer.desktop ] && systemctl is-active --quiet adeebometer; say $? "without the window the engine keeps watching" "$(cat "$WORK/un.txt")"
"$P/uninstall-desktop.sh" --purge > "$WORK/purge.txt" 2>&1 && [ ! -e /usr/local/bin/adeebometer ] && [ ! -e /var/lib/adeebometer ]; say $? "--purge leaves nothing" "$(cat "$WORK/purge.txt")"
echo "$ok passed, $bad failed"; [ $bad = 0 ]
