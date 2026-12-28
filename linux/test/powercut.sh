#!/bin/bash
# AdeeboMeter for Linux - the pulled plug: what is still there after a power cut, a crash, a damaged card, a full or read-only disk.
#   sudo linux/test/powercut.sh <adeebometer> [cuts-a cuts-b cuts-c cuts-d kills damage full ro-start]
# Needs what unplug.sh needs, and e2fsprogs. AB_CUTS=n: pulled plugs a disk (5, on four disks). AB_WORK=folder: where the logs go.
set -u
[ $# -ge 1 ] || { sed -n '3,4p' "$0"; exit 2; }
EXE=$(realpath "$1"); shift
. "$(dirname "$(realpath "$0")")/lib.sh"
need ip nft dnsmasq python3 mkfs.ext4 e2fsck losetup mount findmnt
run 840 powercut.py "$@"
