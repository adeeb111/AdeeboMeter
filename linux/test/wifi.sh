#!/bin/bash
# The tool wifi_nearby on radios the kernel pretends to have (mac80211_hwsim): one is an access point, the other looks around - as root through the
# kernel, and as the engine's own user through NetworkManager, which is how it goes on a Raspberry Pi. sudo linux/test/wifi.sh <program>
set -u
EXE=$(realpath "$1"); HERE=$(cd "$(dirname "$0")" && pwd); WORK=${AB_WORK:-/tmp/ab-wifi}; mkdir -p "$WORK"; [ "$(id -u)" = 0 ] || { echo "run it as root"; exit 2; }
CONF=/etc/NetworkManager/conf.d/99-ab-test.conf; if command -v nmcli >/dev/null; then mkdir -p "${CONF%/*}"; printf '[keyfile]\nunmanaged-devices=interface-name:wlan0;interface-name:wlan1\n' > $CONF; nmcli general reload conf 2>/dev/null; fi   # else it scans on the radio that is to be the access point
if ! modprobe mac80211_hwsim radios=2 2>"$WORK/mod.txt"; then echo "::notice::wifi test skipped: no pretend radios here ($(uname -r), $(head -c 100 "$WORK/mod.txt"))"; exit 0; fi
BAD=0; say() { if [ "$1" = 0 ]; then echo "PASS  $2"; else BAD=$((BAD + 1)); echo "FAIL  $2 - ${3:-}" | cut -c1-1200; echo "::error::$2 - $(head -c 400 <<<"${3:-}" | tr '\n' ' ')"; fi; }
clean() { "$HERE/../service/uninstall.sh" --purge >/dev/null 2>&1; [ -z "${AP:-}" ] || kill "$AP" 2>/dev/null; modprobe -r mac80211_hwsim 2>/dev/null; rm -f $CONF; }; trap clean EXIT
sleep 2; set -- $(iw dev | awk '/Interface/{print $2}' | sort) - -; A=$1; B=$2; [ "$B" != - ] || { say 1 "two pretend radios" "$(iw dev 2>&1; ip -br link)"; exit 1; }; rfkill unblock wifi 2>/dev/null
command -v nmcli >/dev/null && nmcli device set "$A" managed no 2>/dev/null
printf 'interface=%s\ndriver=nl80211\nssid=Pretend Home\nhw_mode=g\nchannel=6\nwpa=2\nwpa_key_mgmt=WPA-PSK\nrsn_pairwise=CCMP\nwpa_passphrase=not-a-secret\n' "$A" > "$WORK/ap.conf"
for i in 1 2 3; do ip link set "$A" down; hostapd "$WORK/ap.conf" > "$WORK/ap.txt" 2>&1 & AP=$!; sleep 4; grep -q AP-ENABLED "$WORK/ap.txt" && kill -0 $AP 2>/dev/null && break; done; ip link set "$B" up; sleep 1
iw dev "$B" scan > "$WORK/iw.txt" 2>&1; grep -q "SSID: Pretend Home" "$WORK/iw.txt" || { echo "::notice::wifi test skipped: the pretend radios don't hear each other here - $(tail -c 200 "$WORK/ap.txt" | tr '\n' ' ') iw: $(head -c 200 "$WORK/iw.txt" | tr '\n' ' ')"; exit 0; }
seen() { python3 -c 'import json,sys; d=json.load(open(sys.argv[1])); n=[x for x in d["networks"] if x["name"]=="Pretend Home"]; print(d["summary"], n); sys.exit(not (d["fresh"] and n and n[0]["channel"]==6 and n[0]["security"]=="WPA2" and n[0]["band_ghz"]=="2.4"))' "$1" 2>&1; }
"$EXE" wifi_nearby --json > "$WORK/root.json" 2>&1; O=$(seen "$WORK/root.json"); say $? "as root, asked of the kernel: $O" "$(cat "$WORK/root.json" "$WORK/ap.txt" | tail -c 900)"
if command -v nmcli >/dev/null && systemctl is-active -q NetworkManager; then
  printf '[keyfile]\nunmanaged-devices=interface-name:wlan0\n' > $CONF; nmcli general reload conf; sleep 2; nmcli device set "$B" managed yes; sleep 8; nmcli -t device > "$WORK/nm.txt" 2>&1
  "$HERE/../service/install.sh" "$EXE" > "$WORK/install.txt" 2>&1; say $? "installed" "$(tail -3 "$WORK/install.txt")"; [ -f /etc/polkit-1/rules.d/50-adeebometer.rules ]; say $? "the one permission is there"
  sleep 12; /usr/local/bin/adeebometer ask wifi_nearby > "$WORK/engine.json" 2>&1; O=$(seen "$WORK/engine.json"); say $? "as the engine, asked of NetworkManager: $O" "$(cat "$WORK/engine.json" "$WORK/nm.txt" | tail -c 900) $(journalctl -u polkit -n 3 --no-pager -o cat)"
  "$HERE/../service/uninstall.sh" --purge >/dev/null 2>&1; [ ! -e /etc/polkit-1/rules.d/50-adeebometer.rules ]; say $? "and it goes with the program"; echo "::notice::wifi test ran: kernel and NetworkManager, $BAD failed"
else echo "::notice::wifi test ran: kernel only, $BAD failed"; fi
[ $BAD = 0 ]
