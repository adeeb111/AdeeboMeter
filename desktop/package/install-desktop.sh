#!/bin/sh
# AdeeboMeter for the Linux desktop - install or upgrade: sudo ./install-desktop.sh
# The engine first (its own install.sh, beside this one), then the window: program, menu entry, icon, and you in the group that may ask the engine.
# If the window can't go in, the engine stays and keeps watching.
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

sh "$here/install.sh" "$here/adeebometer"

# not in /tmp: a hardened system lets nothing run from there, and the window unpacks its libraries first
work=$(mktemp -d /usr/local/lib/.adeebometer.XXXXXX); trap 'rm -rf "$work"; rm -f "$bin.new"' EXIT
install -m 0755 "$new" "$bin.new"
# it paints its icon and one page before it replaces anything
HOME=$work XDG_CONFIG_HOME=$work timeout 120 "$bin.new" --icon "$work/icon.png" >/dev/null && [ -s "$work/icon.png" ] || fail "the window doesn't run on this machine; the engine is in and watching"
mv -f "$bin.new" "$bin"
# the many tools of its Toolbox: only the window starts them
mkdir -p "$tools"; chmod 0755 "$tools"; install -m 0755 "$here/adeebometer-tools" "$tools/adeebometer-tools.new"; mv -f "$tools/adeebometer-tools.new" "$tools/adeebometer-tools"; install -m 0755 "$here/am" "$tools/am"
mkdir -p "$share/applications" "$share/icons/hicolor/256x256/apps"
install -m 0644 "$here/adeebometer.desktop" "$share/applications/adeebometer.desktop"
install -m 0644 "$work/icon.png" "$share/icons/hicolor/256x256/apps/adeebometer.png"
if command -v update-desktop-database >/dev/null 2>&1; then update-desktop-database -q "$share/applications" 2>/dev/null || true; fi
if command -v gtk-update-icon-cache >/dev/null 2>&1; then gtk-update-icon-cache -q -t -f "$share/icons/hicolor" 2>/dev/null || true; fi

who=${SUDO_USER:-}
if [ -n "$who" ] && [ "$who" != root ]; then usermod -aG adeebometer "$who"; echo "The window is in your menu: AdeeboMeter. Or start it here: adeebometer-window"
else echo "The window is in the menu: AdeeboMeter. Who uses it must be in its group: sudo usermod -aG adeebometer <user>"; fi
