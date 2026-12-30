#!/bin/sh
# AdeeboMeter for Linux - install or upgrade: sudo ./install.sh [path-to-binary]
# An upgrade keeps the history and the settings; if the new one doesn't start, the old one is put back.
# To let another user (MindBot) ask: sudo usermod -aG adeebometer <user>
set -eu
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/bin:$PATH; export PATH; umask 022   # "su" may leave out sbin; a strict umask would close our folders to users

here=$(cd "$(dirname "$0")" && pwd)
new=${1:-$here/adeebometer}
bin=/usr/local/bin/adeebometer
unit=/etc/systemd/system/adeebometer.service
conf=/etc/adeebometer.conf
sock=/run/adeebometer/door.sock

fail() { echo "install: $*" >&2; exit 1; }

[ $# -le 1 ] || fail "one binary at most: sudo ./install.sh [path-to-binary]"
[ "$(id -u)" = 0 ] || fail "run it as root: sudo ./install.sh"
# one lock for the whole of it: install-desktop.sh holds it already when it calls this
[ "${AB_LOCKED:-}" = 1 ] || { exec 9>/run/adeebometer-install.lock; flock -n 9 || fail "another install is running"; }
command -v systemctl >/dev/null 2>&1 || fail "this system has no systemd"
[ -f "$new" ] || fail "there is no program at $new"
for f in adeebometer.service adeebometer.conf; do [ -f "$here/$f" ] || fail "$f is missing beside install.sh"; done

# made for this machine? (the ELF header: 64-bit, little-endian, and which processor)
[ "$(od -An -tx1 -N6 "$new" | tr -d ' \n')" = 7f454c460201 ] || fail "$new isn't a 64-bit Linux program"
case "$(od -An -tx1 -j18 -N2 "$new" | tr -d ' \n')" in
    3e00) for_arch=x86_64 ;; b700) for_arch=aarch64 ;; *) for_arch=another ;;
esac
[ "$(getconf LONG_BIT 2>/dev/null || echo 64)" = 64 ] || fail "this system is the 32-bit one; AdeeboMeter needs the 64-bit system"
[ "$for_arch" = "$(uname -m)" ] || fail "this program is for $for_arch, this machine is $(uname -m)"

work=$(mktemp -d); cp "$new" "$work/try"; chmod 0755 "$work/try"; if ! "$work/try" version >/dev/null 2>&1; then rm -rf "$work"; mkdir -p /usr/local/bin; install -m 0755 "$new" "$bin.new"; if ! "$bin.new" version >/dev/null; then rm -f "$bin.new"; fail "the program doesn't run on this machine; nothing was changed"; fi; fi; rm -rf "$work"   # /tmp may forbid programs: then once more where it will live
getent group adeebometer >/dev/null || groupadd --system adeebometer
getent passwd adeebometer >/dev/null || useradd --system --gid adeebometer --home-dir /var/lib/adeebometer --no-create-home --shell /usr/sbin/nologin adeebometer
# a Pi's power readings (/dev/vcio_gencmd, before June 2026 /dev/vcio) belong to the group video
if getent group video >/dev/null; then usermod -aG video adeebometer; fi
# sensors on a Pi's pins (/dev/i2c-1)
if getent group i2c >/dev/null; then usermod -aG i2c adeebometer; fi

# files that root left in the history (the engine run by hand once) would stop the service from writing it
if [ -d /var/lib/adeebometer ]; then chown -hR adeebometer:adeebometer /var/lib/adeebometer; fi

# the new files beside the old ones first, then swapped in one step each
trap 'rm -f "$bin.new" "$unit.new"' EXIT
mkdir -p /usr/local/bin
install -m 0755 "$new" "$bin.new"
"$bin.new" version >/dev/null || fail "the program doesn't run on this machine; nothing was changed"
install -m 0644 "$here/adeebometer.service" "$unit.new"
had=no
if [ -f "$bin" ]; then had=yes; cp -p "$bin" "$bin.old"; fi
if [ -f "$unit" ]; then cp -p "$unit" "$unit.old"; else rm -f "$unit.old"; fi
sync
mv -f "$bin.new" "$bin"
mv -f "$unit.new" "$unit"
# a background service may not ask for a Wi-Fi scan unless someone says so: this one thing, for this one user
if [ -d /etc/polkit-1/rules.d ]; then
    cat > /etc/polkit-1/rules.d/50-adeebometer.rules <<'RULE'
// AdeeboMeter's engine may ask NetworkManager to look for Wi-Fi networks (its tool wifi_nearby), and nothing else
polkit.addRule(function(action, subject) {
    if (action.id == "org.freedesktop.NetworkManager.wifi.scan" && subject.user == "adeebometer") { return polkit.Result.YES; }
});
RULE
    chmod 0644 /etc/polkit-1/rules.d/50-adeebometer.rules
fi
[ -e "$conf" ] || install -m 0644 "$here/adeebometer.conf" "$conf"

# up to 90 seconds for the door to answer, each try up to 25: on a slow or busy Pi the program alone needs seconds to start
answers() {
    end=$(($(date +%s) + 90)); n=0
    while [ $n -lt 90 ] && [ "$(date +%s)" -lt $end ]; do   # n: the clock may be set back meanwhile
        if [ -S "$sock" ] && systemctl is-active --quiet adeebometer && timeout 25 "$bin" health >/dev/null 2>&1; then return 0; fi
        n=$((n + 1)); sleep 1
    done
    return 1
}
start() { systemctl daemon-reload && systemctl enable adeebometer >/dev/null 2>&1 && timeout 70 systemctl restart adeebometer; }

if start && answers; then
    rm -f "$bin.old" "$unit.old"
    echo "AdeeboMeter is installed and watching."
    timeout 20 "$bin" status || true
    echo "To let another user ask: sudo usermod -aG adeebometer <user>"
    exit 0
fi

echo "install: the new version didn't start. Its last lines:" >&2
journalctl -u adeebometer -n 15 --no-pager >&2 2>/dev/null || true
if [ "$had" = yes ]; then
    mv -f "$bin.old" "$bin"
    [ ! -f "$unit.old" ] || mv -f "$unit.old" "$unit"
    if start && answers; then echo "install: the old version is back and running. History and settings are as they were." >&2
    else echo "install: the old version was put back, but it doesn't answer either: journalctl -u adeebometer" >&2; fi
else
    systemctl disable --now adeebometer >/dev/null 2>&1 || true
    rm -f "$bin" "$unit" /etc/polkit-1/rules.d/50-adeebometer.rules; systemctl daemon-reload || true   # or the next install would take it for an old version that worked
    echo "install: it was stopped and taken out again. Once that is fixed, run install.sh again." >&2
fi
exit 1
