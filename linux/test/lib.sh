# AdeeboMeter for Linux - what unplug.sh and powercut.sh share: root, tools, a work folder, and cleaning up whatever happens.
HERE=$(dirname "$(realpath "${BASH_SOURCE[0]}")")
[ "$(id -u)" = 0 ] || { echo "run it as root (sudo)"; exit 2; }
[ -x "$EXE" ] || { echo "not a program: $EXE"; exit 2; }
need() { local c; for c in "$@"; do command -v "$c" >/dev/null || { echo "missing: $c"; exit 2; }; done; }
export AB_PREFIX="ab$$" PYTHONDONTWRITEBYTECODE=1
WORK=${AB_WORK:-$(mktemp -d /tmp/adeebometer-test.XXXXXX)}; mkdir -p "$WORK"; WORK=$(realpath "$WORK"); PY=""
clean() {
  local ns p m l; trap - EXIT INT TERM
  [ -n "$PY" ] && { kill -KILL -- "-$PY" || kill -KILL "$PY"; } 2>/dev/null   # "timeout" and its python are one group
  # only the namespaces of this run, and only what runs inside them
  for ns in $(ip netns list 2>/dev/null | awk '{print $1}' | grep "^$AB_PREFIX-"); do
    for p in $(ip netns pids "$ns" 2>/dev/null); do kill -KILL "$p" 2>/dev/null; done
    ip netns del "$ns" 2>/dev/null; rm -rf "/etc/netns/$ns"
  done
  rmdir /etc/netns 2>/dev/null
  for m in $(awk -v w="$WORK/" 'index($2, w) == 1 {print $2}' /proc/mounts | sort -r); do umount "$m" 2>/dev/null || umount -l "$m"; done
  for l in $(losetup -nO NAME,BACK-FILE 2>/dev/null | awk -v w="$WORK/" 'index($2, w) == 1 {print $1}'); do losetup -d "$l"; done
  return 0
}
trap clean EXIT; trap 'exit 130' INT TERM
run() {   # seconds, script, arguments
  local t=$1 s=$2 rc; shift 2
  timeout -k 15 "$t" python3 "$HERE/$s" "$EXE" "$WORK" "$@" & PY=$!
  wait "$PY"; rc=$?; PY=""
  [ $rc = 124 ] && echo "FAIL: not finished in $t s"
  if [ $rc = 0 ] && [ -z "${AB_WORK:-}" ]; then clean; rm -rf "$WORK"; else echo "data and logs: $WORK"; fi
  exit $rc
}
