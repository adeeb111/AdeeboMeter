#!/bin/sh
# AdeeboMeter for the Linux desktop - install or upgrade: sudo ./install-desktop.sh
# The window and its tools are tried first, then the engine goes in (its own install.sh, beside this one), then the window: so there are never two versions side by side.
# If one of them doesn't run here, nothing is changed. The engine alone: sudo ./install.sh
set -eu
PATH=/usr/sbin:/usr/bin:/sbin:/bin:/usr/local/bin:$PATH; export PATH; umask 022   # "su" may leave out sbin; a strict umask would close our folders to users
here=$(cd "$(dirname "$0")" && pwd)
new=$here/adeebometer-window
bin=/usr/local/bin/adeebometer-window
share=/usr/local/share
tools=/usr/local/lib/adeebometer

fail() { echo "install-desktop: $*" >&2; exit 1; }

[ $# = 0 ] || fail "it takes no options: sudo ./install-desktop.sh"
[ "$(id -u)" = 0 ] || fail "run it as root: sudo ./install-desktop.sh"
exec 9>/run/adeebometer-install.lock; flock -n 9 || fail "another install is running"   # held to the very end
for f in adeebometer-window adeebometer-tools am adeebometer.desktop adeebometer install.sh; do [ -f "$here/$f" ] || fail "$f is missing beside install-desktop.sh"; done
kind() { od -An -tx1 -N20 "$1" | tr -d ' \n' | cut -c1-12,37-40; }
for f in adeebometer-window adeebometer-tools; do [ "$(kind "$here/$f")" = "$(kind "$here/adeebometer")" ] || fail "$f and the engine aren't for the same kind of machine"; done

# what the window draws and shows with; every desktop has it, a small system may not
lost=
for l in libfontconfig.so.1 libX11.so.6 libXext.so.6 libXi.so.6 libXrandr.so.2 libXcursor.so.1 libXfixes.so.3 libICE.so.6 libSM.so.6; do
    ldconfig -p 2>/dev/null | grep -q "$l" || lost="$lost $l"
done
if [ -n "$lost" ]; then
    echo "install-desktop: missing:$lost" >&2
    fail "nothing was changed. On Debian, Ubuntu and Raspberry Pi OS: sudo apt install libfontconfig1 libx11-6 libxext6 libxi6 libxrandr2 libxcursor1 libxfixes3 libice6 libsm6"
fi

# not in /tmp: a hardened system lets nothing run from there, and the window unpacks its libraries first
mkdir -p /usr/local/bin /usr/local/lib "$tools"; chmod 0755 "$tools"
work=$(mktemp -d /usr/local/lib/.adeebometer.XXXXXX); trap 'rm -rf "$work"; rm -f "$bin.new" "$tools/adeebometer-tools.new" "$tools/am.new"; rmdir "$tools" 2>/dev/null || true' EXIT
# all three lie ready on the right disk, and have shown that they run, before the first one is changed
install -m 0755 "$new" "$bin.new"; install -m 0755 "$here/adeebometer-tools" "$tools/adeebometer-tools.new"; install -m 0755 "$here/am" "$tools/am.new"
HOME=$work XDG_CONFIG_HOME=$work timeout 120 "$bin.new" --icon "$work/icon.png" >/dev/null && [ -s "$work/icon.png" ] || fail "the window doesn't run on this machine; nothing was changed. The engine alone: sudo ./install.sh"
HOME=$work XDG_CONFIG_HOME=$work XDG_DATA_HOME=$work timeout 120 "$tools/adeebometer-tools.new" list >/dev/null || fail "the tools don't run on this machine; nothing was changed. The engine alone: sudo ./install.sh"

# the engine puts its old version back by itself when the new one doesn't start; then the window stays the old one too
AB_LOCKED=1 sh "$here/install.sh" "$here/adeebometer" || fail "the engine couldn't be renewed, so the window wasn't either"
mv -f "$bin.new" "$bin"; mv -f "$tools/adeebometer-tools.new" "$tools/adeebometer-tools"; mv -f "$tools/am.new" "$tools/am"
mkdir -p "$share/applications" "$share/icons/hicolor/256x256/apps"
install -m 0644 "$here/adeebometer.desktop" "$share/applications/adeebometer.desktop"
install -m 0644 "$work/icon.png" "$share/icons/hicolor/256x256/apps/adeebometer.png"
if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q "$share/applications" 2>/dev/null || true; fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then gtk-update-icon-cache -q -t -f "$share/icons/hicolor" 2>/dev/null || true; fi

who=${SUDO_USER:-}
if [ -n "$who" ] && [ "$who" != root ]; then usermod -aG adeebometer "$who"; echo "The window is in your menu: AdeeboMeter. Or start it here: adeebometer-window"
else echo "The window is in the menu: AdeeboMeter. Who uses it must be in its group: sudo usermod -aG adeebometer <user>"; fi
