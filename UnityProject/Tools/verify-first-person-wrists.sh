#!/bin/zsh
set -euo pipefail
if (( $# != 2 )); then
  print -u2 'Usage: zsh verify-first-person-wrists.sh /path/IRONFRONT.app /path/evidence-root'
  exit 2
fi
app_path="$1"
evidence_root="$2"
mkdir -p "$evidence_root"
run_dir="$(mktemp -d "$evidence_root/wrist-run.XXXXXX")"
"$app_path/Contents/MacOS/IRONFRONT Unity Prototype" \
  -ironfrontWristProbe "$run_dir" -wristFull \
  -screen-width 1280 -screen-height 800 -screen-fullscreen 0 \
  -logFile "$run_dir/player.log"
rg -q '^PASS$' "$run_dir/regression.txt"
rg -q '^CAPTURE_COMPLETE$' "$run_dir/complete.txt"
cat "$run_dir/regression.txt"
print "Evidence: $run_dir"
