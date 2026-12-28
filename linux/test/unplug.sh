#!/bin/bash
# AdeeboMeter for Linux - the unplugging test: the router, then the provider's line, and everything that looks like it.
#   sudo linux/test/unplug.sh <adeebometer> [scenario numbers]     e.g. unplug.sh ./adeebometer 2 4
# Needs iproute2, nftables, dnsmasq-base, python3. AB_JOBS=n: how many at a time. AB_WORK=folder: where the logs go.
# The machine's own network is never touched: everything happens in namespaces that are gone afterwards.
set -u
[ $# -ge 1 ] || { sed -n '3,4p' "$0"; exit 2; }
EXE=$(realpath "$1"); shift
. "$(dirname "$(realpath "$0")")/lib.sh"
need ip nft dnsmasq python3 setpriv sysctl
run 720 unplug.py "$@"
