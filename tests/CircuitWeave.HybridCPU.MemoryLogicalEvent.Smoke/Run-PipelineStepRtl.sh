#!/usr/bin/env bash
set -euo pipefail

if [[ $# -ne 2 ]]; then
  echo "usage: Run-PipelineStepRtl.sh <candidate-dir> <circt-opt>" >&2
  exit 2
fi

dir=$(realpath "$1")
circt=$(realpath "$2")
mlir="$dir/pipeline-memory-step.mlir"
tb="$dir/pipeline-memory-step.tb.sv"
vectors="$dir/pipeline-memory-step-vectors.txt"
evaluator="$dir/pipeline-memory-step-independent-evaluator.json"
raw="$dir/circt-export-stdout.txt"
rtl="$dir/pipeline-memory-step-rtl.sv"
vvp="$dir/pipeline-memory-step.vvp"

for file in "$mlir" "$tb" "$vectors" "$evaluator" "$circt"; do
  [[ -f "$file" ]] || { echo "missing input: $file" >&2; exit 3; }
done

"$circt" --export-verilog "$mlir" > "$raw" 2> "$dir/circt-opt.log"
awk '/^module \{$/ { exit } { print }' "$raw" > "$rtl"
modules=$(grep -c '^module ' "$rtl")
[[ "$modules" -eq 3 ]] || { echo "expected 3 hierarchy modules, saw $modules" >&2; exit 4; }
iverilog -g2012 -s memory_logical_event_tb -o "$vvp" "$rtl" "$tb" > "$dir/iverilog.log" 2>&1
(cd "$dir" && vvp ./pipeline-memory-step.vvp) > "$dir/simulation.log" 2>&1
grep -q '^PASS pipeline-step memory logical-event RTL vectors: 400$' "$dir/simulation.log"
grep -q '"result": "PASS"' "$evaluator"
grep -q '"staleQueuedHeadSkippedChecks": 1' "$evaluator"
grep -q '"canceledInServiceCompletionSuppressedChecks": 1' "$evaluator"
grep -q '"canceledPublishedCompletionUnavailableToTakeChecks": 1' "$evaluator"

circt_sha=$(sha256sum "$circt" | cut -d ' ' -f1)
iverilog_sha=$(sha256sum "$(command -v iverilog)" | cut -d ' ' -f1)
vvp_sha=$(sha256sum "$(command -v vvp)" | cut -d ' ' -f1)
rtl_sha=$(sha256sum "$rtl" | cut -d ' ' -f1)
raw_sha=$(sha256sum "$raw" | cut -d ' ' -f1)
mlir_sha=$(sha256sum "$mlir" | cut -d ' ' -f1)
tb_sha=$(sha256sum "$tb" | cut -d ' ' -f1)
vectors_sha=$(sha256sum "$vectors" | cut -d ' ' -f1)
evaluator_sha=$(sha256sum "$evaluator" | cut -d ' ' -f1)
sim_sha=$(sha256sum "$dir/simulation.log" | cut -d ' ' -f1)
script_sha=$(sha256sum "$0" | cut -d ' ' -f1)
circt_version=$("$circt" --version 2>&1 | tr '\n' ' ' | sed 's/[[:space:]]*$//')
iverilog_version=$(iverilog -V 2>&1 | sed -n '1p')
vvp_version=$(vvp -V 2>&1 | sed -n '1p')
hwir_sha=$(sed -n 's/^.*canonical-hwir-sha256: //p' "$mlir" | head -n 1 | tr -d '\r')
[[ "$hwir_sha" =~ ^[0-9a-f]{64}$ ]] || { echo "missing canonical HWIR digest in MLIR" >&2; exit 5; }

cat > "$dir/pipeline-memory-step-rtl-run.json" <<EOF
{
  "schema": "circuitweave.hybridcpu.pipeline-memory-step-rtl-run/v1",
  "status": "candidate-rtl-simulated-unqualified",
  "source": {
    "repository": "https://github.com/yuriyyak23/HybridCPU-v2",
    "commit": "1bfe41a49cf11c80fa6c6aee87accb54b78b331f",
    "controllerPath": "HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs",
    "controllerSha256": "6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551",
    "bindingPath": "HybridCPU_ISE/CloseToHSL/Memory/Subsystem/PhysicalMemoryBankBinding.cs",
    "bindingSha256": "5d8135c290565068cfabe9ecaecfa31d73a4a66aad134ab64877fb31be7101f7",
    "stageFlowPath": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs",
    "stageFlowSha256": "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e"
  },
  "hwirSha256": "$hwir_sha",
  "mlirSha256": "$mlir_sha",
  "rtlSha256": "$rtl_sha",
  "rawExportSha256": "$raw_sha",
  "modules": $modules,
  "vectorsSha256": "$vectors_sha",
  "independentEvaluatorSha256": "$evaluator_sha",
  "testbenchSha256": "$tb_sha",
  "simulationLogSha256": "$sim_sha",
  "vectors": 400,
  "coverage": {"pipelineDisabledHolds": true, "enabledWithPostEdgeStallAdvances": true, "completionPublishesAtSecondEnabledControllerEdge": true, "canceledQueuedHeadSkipped": true, "canceledInServiceCompletionSuppressed": true, "canceledPublishedCompletionUnavailableToTake": true},
  "independentReference": "separate C# state-transition model derived from the exact admitted logical-event candidate; gate is independently derived from ExecuteUnparkedPipelineCycle source order",
  "tools": {
    "circtOptVersion": "$circt_version",
    "circtOptSha256": "$circt_sha",
    "iverilogVersion": "$iverilog_version",
    "iverilogSha256": "$iverilog_sha",
    "vvpVersion": "$vvp_version",
    "vvpSha256": "$vvp_sha"
  },
  "runnerSha256": "$script_sha",
  "limitations": ["abstract enabled pipeline invocation event", "one already-admitted core invocation", "no physical clock/reset/RAM ports/timing/collisions", "secure pipeline admission unmodeled", "shared-core CWT dedup/rebase unmodeled", "no CPU, trap, retire, or Golden equivalence", "StructuralOnly"]
}
EOF

sha256sum "$dir/pipeline-memory-step-rtl-run.json"
cat "$dir/simulation.log"
