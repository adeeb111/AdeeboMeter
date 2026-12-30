# AdeeboMeter engine for Raspberry Pi and other ARM64 Linux (64-bit, systemd)

Test build 2.1.0-linux.1 from branch `dev-2.1`, commit 0532482f. Not a release.

    sha256sum -c SHA256SUMS
    sudo ./install.sh                       # also upgrades: history and settings stay
    sudo usermod -aG adeebometer <user>     # who may ask, e.g. the user MindBot runs as; then sign in again
    adeebometer status

For an assistant: run `adeebometer mcp` (MCP over stdin and stdout, one JSON line each).
All read only: status, outages, events_since, health, device, and new in this build: vitals, trend, moment, programs, sensors, around.
A temperature, humidity or CO2 sensor is found by itself. Those on a Pi's pins need I2C or 1-Wire switched on (`sudo raspi-config`, Interface Options).
Remove: `sudo ./uninstall.sh` (add `--purge` for the history too).
