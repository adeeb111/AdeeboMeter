# AdeeboMeter for Raspberry Pi (beta)

Watches your Pi and your network all day, and remembers. Needs a 64-bit system (Raspberry Pi OS 64-bit, or another ARM64 Linux with systemd).

Install, or upgrade (your history and settings stay):

    sudo ./install.sh

Ask it:

    adeebometer status
    adeebometer outages
    adeebometer device
    adeebometer sensors

To let another user ask, then sign in again: `sudo usermod -aG adeebometer <user>`

An AI assistant can ask too: run `adeebometer mcp` (MCP over stdin and stdout).
Temperature, humidity and CO2 sensors are found by themselves. Those on the Pi's pins need I2C or 1-Wire switched on: `sudo raspi-config`, Interface Options.
It can also gather your other computers in one place: `adeebometer machines` (home network only, off until you switch it on; only then does it open a port).
Settings: `/etc/adeebometer.conf`

Remove: `sudo ./uninstall.sh` (add `--purge` to remove the history too).

Source and license (GNU GPL v3): https://github.com/adeeb111/AdeeboMeter
