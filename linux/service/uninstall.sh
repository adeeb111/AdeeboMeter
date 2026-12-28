#!/bin/sh
# AdeeboMeter for Linux - remove it: sudo ./uninstall.sh [--purge]
# The history (/var/lib/adeebometer) and the settings stay, unless --purge.
set -eu
purge=no
case "${1:-}" in "") ;; --purge) purge=yes ;; *) echo "usage: sudo ./uninstall.sh [--purge]" >&2; exit 2 ;; esac
[ "$(id -u)" = 0 ] || { echo "uninstall: run it as root: sudo ./uninstall.sh" >&2; exit 1; }

systemctl disable --now adeebometer >/dev/null 2>&1 || true
rm -f /etc/systemd/system/adeebometer.service /etc/systemd/system/adeebometer.service.old /usr/local/bin/adeebometer /usr/local/bin/adeebometer.old
systemctl daemon-reload || true
systemctl reset-failed adeebometer >/dev/null 2>&1 || true

if [ "$purge" = yes ]; then
    rm -rf /var/lib/adeebometer
    rm -f /etc/adeebometer.conf
    if getent passwd adeebometer >/dev/null; then userdel adeebometer || true; fi
    if getent group adeebometer >/dev/null; then groupdel adeebometer || true; fi
    if getent passwd adeebometer >/dev/null; then echo "AdeeboMeter is removed, with its history and its settings. Its user (adeebometer) is still in use by something else, so it stays."; else echo "AdeeboMeter is removed, with its history, its settings and its user."; fi
else
    echo "AdeeboMeter is removed. Its history is kept in /var/lib/adeebometer (sudo ./uninstall.sh --purge removes that too)."
fi
