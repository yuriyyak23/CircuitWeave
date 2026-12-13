#!/bin/bash
# Called by replay.py after local build. The native tools run only through ToolBridge.
set -euo pipefail
umask 077
ulimit -c 0
work=$1
id=$2
[[ $id =~ ^[0-9a-f]{32}$ && $EUID = 0 ]]
root=/root/cw-synthetic-alu
mkdir -p "$root"
[[ -d $root && ! -L $root && $(stat -c '%u:%a' "$root") = 0:700 ]]
runner=$(mktemp -d "$root/runner-XXXXXXXX")
cg=/sys/fs/cgroup/cw.slice/cw-synthetic-alu-simulation
cleanup() {
  if [[ -v owned ]]; then rmdir "$cg"; fi
  if [[ $runner == "$root"/runner-???????? ]]; then rm -rf -- "$runner"; fi
}
trap cleanup EXIT
cp -r "$work/runner/." "$runner"
cd "$runner"
sha256sum --strict -c "$work/runner.sha256" --quiet
chmod 700 CircuitWeave.CWINT06.SyntheticAluRtl
mkdir "$cg"
owned=1
echo "+cpu +memory +pids" > "$cg/cgroup.subtree_control"
./CircuitWeave.CWINT06.SyntheticAluRtl "$work/input" "$id" "$3" "$4"
[[ ! -e /sys/fs/cgroup/cw.slice/cw-hwtool-v2-synthetic-alu ]]
test ! -e "$work/verified"
cp -r "$root/u4-alu-$id.verified" "$work/verified"
