#!/bin/sh
# AdeeboMeter for the Linux desktop - remove the window: sudo ./uninstall-desktop.sh [--all | --purge]
#   nothing    only the window goes; the engine keeps watching
#   --all      the engine too; its history and settings stay
#   --purge    everything, history and settings too
set -eu
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/bin:$PATH; export PATH; umask 022   # "su" may leave out sbin; a strict umask would close our folders to users
here=$(cd "$(dirname "$0")" && pwd)
case "${1:-}" in ""|--all|--purge) ;; *) echo "usage: sudo ./uninstall-desktop.sh [--all | --purge]" >&2; exit 2 ;; esac
[ "$(id -u)" = 0 ] || { echo "uninstall-desktop: run it as root: sudo ./uninstall-desktop.sh" >&2; exit 1; }
share=/usr/local/share
rm -rf /usr/local/lib/adeebometer; rm -f /usr/local/bin/adeebometer-window "$share/applications/adeebometer.desktop" "$share/icons/hicolor/256x256/apps/adeebometer.png"
if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q "$share/applications" 2>/dev/null || true; fi
if command -v gtk-update-icon-cache >/dev/null 2>&1 && [ -d "$share/icons/hicolor" ]; then gtk-update-icon-cache -q -t -f "$share/icons/hicolor" 2>/dev/null || true; fi
case "${1:-}" in
    --all) sh "$here/uninstall.sh" ;;
    --purge) sh "$here/uninstall.sh" --purge ;;
    *) echo "The window is removed. Each user's own choices stay in ~/.config/adeebometer, a few libraries in ~/.net/adeebometer-*, and, if the corner widget was to start by itself, ~/.config/autostart/adeebometer-corner.desktop (it does nothing now). The engine keeps watching (sudo ./uninstall-desktop.sh --all removes it too)." ;;
esac
