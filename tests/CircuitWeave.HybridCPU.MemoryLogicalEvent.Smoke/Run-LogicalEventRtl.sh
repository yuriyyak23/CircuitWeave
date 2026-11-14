#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "usage: Run-LogicalEventRtl.sh <candidate-dir> <circt-opt>" >&2
  exit 2
fi

dir=$(realpath "$1")
circt=$(realpath "$2")
mlir="$dir/memory-logical-event.mlir"
tb="$dir/memory-logical-event.tb.sv"
vectors="$dir/memory-logical-event-vectors.txt"
raw="$dir/circt-export-stdout.txt"
rtl="$dir/memory-logical-event-rtl.sv"
vvp="$dir/memory-logical-event.vvp"

for file in "$mlir" "$tb" "$vectors" "$circt"; do
  [[ -f "$file" ]] || { echo "missing input: $file" >&2; exit 3; }
done

"$circt" --export-verilog "$mlir" > "$raw" 2> "$dir/circt-opt.log"
awk '/^module \{$/ { exit } { print }' "$raw" > "$rtl"
[[ $(grep -c '^module ' "$rtl") -eq 1 ]] || { echo "expected one exported RTL module" >&2; exit 4; }
iverilog -g2012 -s memory_logical_event_tb -o "$vvp" "$rtl" "$tb" > "$dir/iverilog.log" 2>&1
(cd "$dir" && vvp ./memory-logical-event.vvp) > "$dir/simulation.log" 2>&1
grep -q '^PASS independent memory logical-event RTL vectors: 400$' "$dir/simulation.log"

circt_sha=$(sha256sum "$circt" | cut -d ' ' -f1)
iverilog_sha=$(sha256sum "$(command -v iverilog)" | cut -d ' ' -f1)
vvp_sha=$(sha256sum "$(command -v vvp)" | cut -d ' ' -f1)
rtl_sha=$(sha256sum "$rtl" | cut -d ' ' -f1)
raw_sha=$(sha256sum "$raw" | cut -d ' ' -f1)
mlir_sha=$(sha256sum "$mlir" | cut -d ' ' -f1)
tb_sha=$(sha256sum "$tb" | cut -d ' ' -f1)
vectors_sha=$(sha256sum "$vectors" | cut -d ' ' -f1)
sim_sha=$(sha256sum "$dir/simulation.log" | cut -d ' ' -f1)
script_sha=$(sha256sum "$0" | cut -d ' ' -f1)
circt_version=$("$circt" --version 2>&1 | tr '\n' ' ' | sed 's/[[:space:]]*$//')
iverilog_version=$(iverilog -V 2>&1 | sed -n '1p')
vvp_version=$(vvp -V 2>&1 | sed -n '1p')

cat > "$dir/memory-logical-event-rtl-run.json" <<EOF
{
  "schema": "circuitweave.hybridcpu.memory-logical-event-rtl-run/v1",
  "status": "candidate-rtl-simulated-unqualified",
  "source": {
    "repository": "https://github.com/yuriyyak23/HybridCPU-v2",
    "commit": "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
    "controllerPath": "HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs",
    "controllerSha256": "6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551",
    "bindingPath": "HybridCPU_ISE/CloseToHSL/Memory/Subsystem/PhysicalMemoryBankBinding.cs",
    "bindingSha256": "5d8135c290565068cfabe9ecaecfa31d73a4a66aad134ab64877fb31be7101f7"
  },
  "lowering": {"mlirSha256": "$mlir_sha", "canonicalHwirBytesSha256": "6d055541179677ab75965690395494a6501e32aed4e70052a4a2f318afc5a76e"},
  "rtl": {"path": "memory-logical-event-rtl.sv", "sha256": "$rtl_sha", "rawExportSha256": "$raw_sha", "modules": 1},
  "simulation": {
    "testbenchSha256": "$tb_sha",
    "vectorsSha256": "$vectors_sha",
    "result": "PASS",
    "vectors": 400,
    "logSha256": "$sim_sha",
    "independentReference": "separately implemented eight-slot logical event model; don't-care payload excluded for Empty slots",
    "waveform": null
  },
  "tools": {
    "circtOptVersion": "$circt_version",
    "circtOptSha256": "$circt_sha",
    "iverilogVersion": "$iverilog_version",
    "iverilogSha256": "$iverilog_sha",
    "vvpVersion": "$vvp_version",
    "vvpSha256": "$vvp_sha"
  },
  "runnerSha256": "$script_sha",
  "limitations": ["combinational next-state candidate", "serialized logical event order only", "no clock/reset/stall/arbitration/RAM timing", "not Golden equivalence", "StructuralOnly"]
}
EOF

sha256sum "$dir/memory-logical-event-rtl-run.json"
cat "$dir/simulation.log"
