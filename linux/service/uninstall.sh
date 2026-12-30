#!/bin/sh
# AdeeboMeter for Linux - remove it: sudo ./uninstall.sh [--purge]
# The history (/var/lib/adeebometer) and the settings stay, unless --purge.
set -eu
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/bin:$PATH; export PATH; umask 022   # "su" may leave out sbin; a strict umask would close our folders to users
purge=no
case "${1:-}" in "") ;; --purge) purge=yes ;; *) echo "usage: sudo ./uninstall.sh [--purge]" >&2; exit 2 ;; esac
[ "$(id -u)" = 0 ] || { echo "uninstall: run it as root: sudo ./uninstall.sh" >&2; exit 1; }
[ "${AB_LOCKED:-}" = 1 ] || { exec 9>/run/adeebometer-install.lock; flock -n 9 || { echo "uninstall: an install is running" >&2; exit 1; }; }

systemctl disable --now adeebometer >/dev/null 2>&1 || true
case "$(systemctl is-active adeebometer 2>/dev/null || true)" in
    active|activating|deactivating|reloading) echo "uninstall: AdeeboMeter doesn't stop, so nothing was removed. Look: systemctl status adeebometer" >&2; exit 1 ;;
esac
rm -f /etc/systemd/system/adeebometer.service /etc/systemd/system/adeebometer.service.old /usr/local/bin/adeebometer /usr/local/bin/adeebometer.old /etc/polkit-1/rules.d/50-adeebometer.rules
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
