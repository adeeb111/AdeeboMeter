#!/bin/bash
# The verdict replay under Mono: tools/replay/run.sh <source tree> <output file> [first seed] [last seed]
# Compare the output of the code before a change with the code after it: cmp before.txt after.txt
set -e
HERE=$(cd "$(dirname "$0")" && pwd); SRC=$(cd "$1" && pwd); OUT=$(realpath -m "$2"); W=$(mktemp -d)
D=$(dotnet --list-sdks | tail -1 | sed 's/^\([^ ]*\) \[\(.*\)\]$/\2\/\1/'); M=/usr/lib/mono/4.8-api; cd "$SRC"
dotnet exec "$D/Roslyn/bincore/csc.dll" -nologo -noconfig -nostdlib -langversion:5 -nowarn:1591,0169,0414,0649 -main:AdeeboMeter.VerdictReplay -target:exe -out:"$W/replay.exe" \
  $(for r in mscorlib System System.Core System.Management System.Security System.Numerics System.IO.Compression System.Drawing System.Windows.Forms; do echo -r:$M/$r.dll; done) \
  -recurse:'src/*.cs' "$HERE/Replay.cs" | grep -E "error" && exit 1
cd "$W" && HOME="$W" timeout 550 mono replay.exe "$OUT" "${3:-1}" "${4:-60}" "$W/data" > "$W/log" 2>&1 || { head -c 1500 "$W/log"; exit 1; }; echo "$(wc -l < "$OUT") lines, $(sha256sum "$OUT" | cut -c1-16)"
