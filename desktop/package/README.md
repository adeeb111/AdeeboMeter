# AdeeboMeter for Linux (beta)

The full window, the corner widget and the engine that watches in the background. Needs 64-bit Linux with a desktop and systemd.

Install, or upgrade (your history and settings stay):

    sudo ./install-desktop.sh

Sign out and in once. Then open AdeeboMeter from your menu.

Only the engine, without a window: `sudo ./install.sh`
Remove: `sudo ./uninstall-desktop.sh --all` (`--purge` removes the history too).
It opens no network port unless you switch on My Machines and let this computer collect.

Source and license (GNU GPL v3): https://github.com/adeeb111/AdeeboMeter
