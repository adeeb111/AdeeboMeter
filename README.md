# AdeeboMeter engine for Raspberry Pi and other ARM64 Linux (64-bit, systemd)

Test build 2.0.0-linux.1 from branch `linux`, commit bc853cc6. Not a release.

    sha256sum -c SHA256SUMS
    sudo ./install.sh
    sudo usermod -aG adeebometer <user>     # who may ask, e.g. the user MindBot runs as; then sign in again
    adeebometer status

For an assistant: run `adeebometer mcp` (MCP over stdin and stdout, one JSON line each).
Tools, all read only: status, outages, events_since, health, device.
Remove: `sudo ./uninstall.sh` (add `--purge` for the history too).
