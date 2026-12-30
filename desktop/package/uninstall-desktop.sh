#!/bin/sh
# AdeeboMeter for the Linux desktop - remove the window: sudo ./uninstall-desktop.sh [--all | --purge]
#   nothing    only the window goes; the engine keeps watching
#   --all      the engine too; its history and settings stay
#   --purge    the engine's history and settings too. What each user chose in the window is theirs and stays
#   --mine     run it without sudo: removes your own choices, the widget's autostart and the window's unpacked libraries
set -eu
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/bin:$PATH; export PATH; umask 022   # "su" may leave out sbin; a strict umask would close our folders to users
here=$(cd "$(dirname "$0")" && pwd)
case "${1:-}" in ""|--all|--purge|--mine) ;; *) echo "usage: sudo ./uninstall-desktop.sh [--all | --purge], or without sudo: ./uninstall-desktop.sh --mine" >&2; exit 2 ;; esac
if [ "${1:-}" = --mine ]; then
    [ "$(id -u)" != 0 ] || { echo "uninstall-desktop: --mine is for your own files: run it without sudo" >&2; exit 1; }
    [ -n "${HOME:-}" ] && [ -d "$HOME" ] || { echo "uninstall-desktop: there is no home folder" >&2; exit 1; }
    conf=${XDG_CONFIG_HOME:-$HOME/.config}; rm -rf "$conf/adeebometer" "${XDG_DATA_HOME:-$HOME/.local/share}/AdeeboMeter"; rm -f "$conf/autostart/adeebometer-corner.desktop"; for d in "$HOME"/.net/adeebometer*; do [ ! -d "$d" ] || rm -rf "$d"; done
    echo "Your own choices, the widget's autostart and the unpacked libraries are removed. Reports and drawings in your Documents (AdeeboMeter) stay: they are yours."; exit 0
fi
[ "$(id -u)" = 0 ] || { echo "uninstall-desktop: run it as root: sudo ./uninstall-desktop.sh" >&2; exit 1; }
exec 9>/run/adeebometer-install.lock; flock -n 9 || { echo "uninstall-desktop: an install is running" >&2; exit 1; }
share=/usr/local/share
rm -rf /usr/local/lib/adeebometer; rm -f /usr/local/bin/adeebometer-window "$share/applications/adeebometer.desktop" "$share/icons/hicolor/256x256/apps/adeebometer.png"
if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q "$share/applications" 2>/dev/null || true; fi
if command -v gtk-update-icon-cache >/dev/null 2>&1 && [ -d "$share/icons/hicolor" ]; then gtk-update-icon-cache -q -t -f "$share/icons/hicolor" 2>/dev/null || true; fi
case "${1:-}" in
    --all) AB_LOCKED=1 sh "$here/uninstall.sh" ;;
    --purge) AB_LOCKED=1 sh "$here/uninstall.sh" --purge ;;
    *) echo "The window is removed. The engine keeps watching (sudo ./uninstall-desktop.sh --all removes it too)." ;;
esac
echo "What each user chose in the window stays with them; each can remove it, without sudo: ./uninstall-desktop.sh --mine"
