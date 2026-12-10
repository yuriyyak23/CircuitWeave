#!/usr/bin/env bash
set -euo pipefail

readonly ROOT='/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main'
readonly EVIDENCE="$ROOT/artifacts/csharp-hls/candidate-outputs/20261210-8080-gethigh-toolbridge-r1/r2/run-evidence-r2"
readonly CGROUP_PARENT='/sys/fs/cgroup/cw.slice/cw-hwtool-v2-8080-gethigh-verify'
readonly BWRAP='/usr/bin/bwrap'
readonly LAUNCHER='/usr/bin/dash'
readonly ICARUS='/usr/bin/iverilog'
readonly VVP='/usr/bin/vvp'
readonly TIMEOUT='/usr/bin/timeout'
readonly EMITTED="$ROOT/artifacts/csharp-hls/candidate-outputs/20261210-8080-gethigh-toolbridge-r1/r2/toolbridge-output/GetHigh-firtool-1.165.0-run2"
readonly EMITTED_RTL="$EMITTED/candidate.sv"
readonly EMITTER_RECEIPT="$EMITTED/toolbridge-candidate-receipt.json"

die() { printf 'REFUSED %s\n' "$*" >&2; exit 2; }
[[ $EUID -eq 0 ]] || die 'run this verifier as root in the pinned Ubuntu WSL host'
[[ $# -eq 7 ]] || die 'usage: verify-rtl-bounded.sh <positive|mutant> <rtl-sha256> <testbench-sha256> <vectors-sha256> <emitted-rtl-sha256> <emitter-receipt-sha256> <log-label>'
variant=$1
expected_rtl=$2
expected_tb=$3
expected_vectors=$4
expected_emitted_rtl=$5
expected_emitter_receipt=$6
label=$7
[[ $variant == positive || $variant == mutant ]] || die 'unknown verification variant'
[[ $label =~ ^[a-z0-9-]{1,48}$ ]] || die 'invalid label'
for digest in "$expected_rtl" "$expected_tb" "$expected_vectors" "$expected_emitted_rtl" "$expected_emitter_receipt"; do
    [[ $digest =~ ^[0-9a-f]{64}$ ]] || die 'malformed external SHA-256 pin'
done

case "$variant" in
    positive) input="$EVIDENCE/verification-input-positive" ;;
    mutant) input="$EVIDENCE/verification-input-mutant" ;;
esac
[[ $(readlink -f -- "$input") == "$input" && -d $input ]] || die 'verification input path changed or is not a directory'
[[ -d $ROOT && ! -L $ROOT && $(readlink -f -- "$ROOT") == "$ROOT" ]] || die 'Core root is not the expected non-symlink path'
[[ -d $EVIDENCE && ! -L $EVIDENCE && $(readlink -f -- "$EVIDENCE") == "$EVIDENCE" ]] || die 'evidence root changed or is a symlink'
[[ -d $EMITTED && ! -L $EMITTED && $(readlink -f -- "$EMITTED") == "$EMITTED" ]] || die 'ToolBridge output root changed or is a symlink'
[[ -f $EMITTED_RTL && ! -L $EMITTED_RTL && -f $EMITTER_RECEIPT && ! -L $EMITTER_RECEIPT ]] || die 'ToolBridge output or receipt is missing/symlinked'
[[ $(sha256sum "$EMITTED_RTL" | cut -d ' ' -f1) == "$expected_emitted_rtl" ]] || die 'ToolBridge positive RTL differs from its external pin'
[[ $(sha256sum "$EMITTER_RECEIPT" | cut -d ' ' -f1) == "$expected_emitter_receipt" ]] || die 'ToolBridge receipt differs from its external pin'
before_rtl=$expected_emitted_rtl
before_receipt=$expected_emitter_receipt
for tool in "$BWRAP" "$LAUNCHER" "$ICARUS" "$VVP" "$TIMEOUT"; do
    [[ -x $tool ]] || die "pinned tool is missing: $tool"
done
[[ $(sha256sum "$BWRAP" | cut -d ' ' -f1) == 523da3e7399044be5163aee6f57a77a6bef7454376e28f0a0627920bae1b76b6 ]] || die 'bubblewrap SHA mismatch'
[[ $(sha256sum "$LAUNCHER" | cut -d ' ' -f1) == c626229526bb58ec2d0f585f3c3ae1412e6f973b4353385042d11c38d8426917 ]] || die 'dash SHA mismatch'
[[ $(sha256sum "$ICARUS" | cut -d ' ' -f1) == a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631 ]] || die 'iverilog SHA mismatch'
[[ $(sha256sum "$VVP" | cut -d ' ' -f1) == e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d ]] || die 'vvp SHA mismatch'
[[ $(sha256sum "$TIMEOUT" | cut -d ' ' -f1) == f84e76ea4da1e0c4e92254bd0d7dccdabe2c8b3098e734f27997dae3ee5d8e02 ]] || die 'timeout SHA mismatch'

for file in candidate.sv testbench.sv expected.hex; do
    [[ -f $input/$file && ! -L $input/$file ]] || die "$file is missing or a symlink"
done

run="/run/cw-gethigh-verify-$label-$$"
leaf="$CGROUP_PARENT/job-$label-$$"
input_stage="$run/input"
output_stage="$run/output"
[[ -d /run && ! -L /run && $(readlink -f /run) == /run && $(stat -c '%u' /run) == 0 ]] || die '/run is not the expected root-owned path'

parent_created=0
cleanup() {
    set +e
    if [[ -d $leaf ]]; then
        if [[ $(awk '$1=="populated"{print $2}' "$leaf/cgroup.events" 2>/dev/null) != 0 ]]; then
            [[ -f $leaf/cgroup.kill ]] && printf 1 > "$leaf/cgroup.kill"
        fi
        for _ in {1..50}; do
            [[ $(awk '$1=="populated"{print $2}' "$leaf/cgroup.events" 2>/dev/null) == 0 ]] && break
            sleep 0.1
        done
        rmdir "$leaf" 2>/dev/null
    fi
    mountpoint -q "$output_stage" && umount "$output_stage"
    rm -f -- "$input_stage/candidate.sv" "$input_stage/testbench.sv" "$input_stage/expected.hex" "$output_stage/sim.vvp"
    rmdir "$input_stage" "$output_stage" "$run" 2>/dev/null
    if [[ $parent_created == 1 ]]; then rmdir "$CGROUP_PARENT" 2>/dev/null; fi
}
trap cleanup EXIT

if [[ ! -d $CGROUP_PARENT ]]; then
    mkdir "$CGROUP_PARENT" || die 'cannot create dedicated verifier cgroup parent'
    parent_created=1
    printf '+cpu +memory +pids' > /sys/fs/cgroup/cw.slice/cgroup.subtree_control || die 'required controllers cannot be delegated'
    printf '+cpu +memory +pids' > "$CGROUP_PARENT/cgroup.subtree_control" || die 'verifier cgroup controllers cannot be delegated'
fi
for controller in cpu memory pids; do
    grep -qw "$controller" "$CGROUP_PARENT/cgroup.controllers" || die "missing $controller controller"
    grep -qw "$controller" "$CGROUP_PARENT/cgroup.subtree_control" || die "$controller controller is not delegated"
done
[[ -d $CGROUP_PARENT && ! -L $CGROUP_PARENT && $(readlink -f -- "$CGROUP_PARENT") == "$CGROUP_PARENT" && $(stat -c '%u' "$CGROUP_PARENT") == 0 ]] || die 'cgroup parent is not the expected root-owned path'

mkdir -m 700 "$run"
[[ $(readlink -f "$run") == "$run" && $(stat -c '%u' "$run") == 0 ]] || die 'temporary verifier root changed or is not root-owned'
mkdir -m 700 "$input_stage" "$output_stage"
for file in candidate.sv testbench.sv expected.hex; do
    cp -- "$input/$file" "$input_stage/$file"
    chmod 444 "$input_stage/$file"
done
for pair in "candidate.sv:$expected_rtl" "testbench.sv:$expected_tb" "expected.hex:$expected_vectors"; do
    file=${pair%%:*}
    digest=${pair#*:}
    [[ -f $input_stage/$file && ! -L $input_stage/$file ]] || die "staged $file is missing or a symlink"
    [[ $(sha256sum "$input_stage/$file" | cut -d ' ' -f1) == "$digest" ]] || die "staged $file SHA differs from external pin"
done

mount -t tmpfs -o 'size=16777216,nr_inodes=32,mode=0700' tmpfs "$output_stage" || die 'bounded output tmpfs mount failed'
mkdir "$leaf"
printf '100000 100000' > "$leaf/cpu.max"
printf '1073741824' > "$leaf/memory.max"
printf '0' > "$leaf/memory.swap.max"
printf '32' > "$leaf/pids.max"
[[ $(cat "$leaf/cpu.max") == '100000 100000' && $(cat "$leaf/memory.max") == '1073741824' && $(cat "$leaf/memory.swap.max") == '0' && $(cat "$leaf/pids.max") == '32' ]] || die 'cgroup budget readback mismatch'

launcher_script='printf "%s\n" "$$" > "$1/cgroup.procs"; shift; exec "$@"'
bwrap_args=(--die-with-parent --new-session --unshare-all --unshare-net --clearenv
    --setenv HOME /tmp --setenv LANG C --setenv LC_ALL C
    --ro-bind /usr /usr --symlink usr/bin /bin --symlink usr/lib /lib --symlink usr/lib64 /lib64
    --ro-bind "$input_stage" /input --bind "$output_stage" /output
    --tmpfs /tmp --proc /proc --dev /dev --chdir /output --)
simulation_script='set +e; /usr/bin/timeout --signal=KILL 20s /usr/bin/iverilog -g2012 -s cw_gethigh_tb -o /output/sim.vvp /input/candidate.sv /input/testbench.sv; compile_exit=$?; printf "CW_IVERILOG_EXIT=%s\n" "$compile_exit"; [ "$compile_exit" -eq 0 ] || exit "$compile_exit"; printf "CW_IVERILOG_PASS\n"; /usr/bin/timeout --signal=KILL 20s /usr/bin/vvp -n /output/sim.vvp; sim_exit=$?; printf "CW_VVP_EXIT=%s\n" "$sim_exit"; exit "$sim_exit"'
set +e
result=$("$LAUNCHER" -c "$launcher_script" -- "$leaf" "$BWRAP" "${bwrap_args[@]}" "$LAUNCHER" -c "$simulation_script" 2>&1)
tool_exit=$?
set -e
printf '%s\n' "$result"
[[ $(awk '$1=="populated"{print $2}' "$leaf/cgroup.events") == 0 ]] || die 'candidate verifier left a live cgroup process'
[[ $(sha256sum "$EMITTED_RTL" | cut -d ' ' -f1) == "$before_rtl" ]] || die 'mutant verification changed the emitted positive RTL artifact'
[[ $(sha256sum "$EMITTER_RECEIPT" | cut -d ' ' -f1) == "$before_receipt" ]] || die 'mutant verification changed the emitter receipt'

if [[ $variant == positive ]]; then
    [[ $tool_exit -eq 0 && $result == *'CW_GETHIGH_RTL_PASS vectors=65536'* ]] || die "positive RTL check failed (exit $tool_exit)"
    printf 'PASS GETHIGH_RTL_BOUNDED vectors=65536 variant=positive cgroup=clean\n'
else
    [[ $tool_exit -ne 0 && $result == *'CW_IVERILOG_EXIT=0'* && $result == *'CW_VVP_EXIT='* && $result == *'mismatch'* && $result != *'CW_GETHIGH_RTL_PASS'* ]] || die "RTL mutation did not fail during simulation (exit $tool_exit)"
    printf 'EXPECTED_MUTATION_REFUSAL GETHIGH_RTL_BOUNDED phase=simulation exit=%s cgroup=clean\n' "$tool_exit"
fi
