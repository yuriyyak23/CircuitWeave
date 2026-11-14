from __future__ import annotations

import hashlib
import json
from pathlib import Path


ROOT = Path(__file__).resolve().parents[1]
ARTIFACTS = ROOT / "artifacts" / "processor-20261114"
SOURCE_MATRIX = ARTIFACTS / "stage-matrix-v41.json"
OUTPUT_MATRIX = ARTIFACTS / "stage-matrix-v42.json"
SOURCE_HEAD = "1bfe41a49cf11c80fa6c6aee87accb54b78b331f"
SOURCE_HASHES = {
    "MemoryCycleController.cs": "6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551",
    "PhysicalMemoryBankBinding.cs": "5d8135c290565068cfabe9ecaecfa31d73a4a66aad134ab64877fb31be7101f7",
    "CPU_Core.PipelineExecution.StageFlow.cs": "672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e",
}


def sha(path: Path) -> str:
    return hashlib.sha256(path.read_bytes()).hexdigest()


matrix = json.loads(SOURCE_MATRIX.read_text(encoding="utf-8"))
if matrix.get("symbolCount") != 3202 or len(matrix.get("symbols", [])) != 3202:
    raise SystemExit("v41 must preserve all 3,202 active source inventory rows")
if sha(SOURCE_MATRIX) != "05f45ba94c166dd0af37a4c3c1a937ad4b1cd1fdccdeca365b69121445a2016c":
    raise SystemExit("Unexpected v41 matrix bytes")

run = ARTIFACTS / "memory-pipeline-step-candidate-v1"
publication = ARTIFACTS / "memory-pipeline-step-publication-v1"
consumer = ARTIFACTS / "memory-pipeline-step-consumer-v1"
manifest = publication / "studio.project.json"
receipt = run / "pipeline-memory-step-rtl-run.json"
consumer_result = consumer / "consumer-result.json"
with receipt.open("r", encoding="utf-8") as f:
    run_record = json.load(f)
with consumer_result.open("r", encoding="utf-8") as f:
    consumer_record = json.load(f)

if run_record.get("status") != "candidate-rtl-simulated-unqualified" or run_record.get("vectors") != 400:
    raise SystemExit("Pipeline-step RTL run receipt is not a complete 400-vector pass")
if consumer_record.get("status") != "PASS" or consumer_record.get("sourceSymbols") != 3202:
    raise SystemExit("Studio consumer result did not import the full inventory")
for file_name, expected in SOURCE_HASHES.items():
    if run_record["source"].get(
        {"MemoryCycleController.cs": "controllerSha256",
         "PhysicalMemoryBankBinding.cs": "bindingSha256",
         "CPU_Core.PipelineExecution.StageFlow.cs": "stageFlowSha256"}[file_name]
    ) != expected:
        raise SystemExit(f"Run receipt source hash mismatch: {file_name}")

inventory_rows = matrix["symbols"]
member_ids = {member for row in inventory_rows for member in row.get("memberIds", [])}
stage_member = "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.ExecuteUnparkedPipelineCycle"
outer_member = "M:YAKSys_Hybrid_CPU.Processor.CPU_Core.ExecutePipelineCycle"
if stage_member not in member_ids or outer_member not in member_ids:
    raise SystemExit("Exact pipeline-cycle member IDs missing from active inventory")

pipeline_slice = {
    "status": "source-bound abstract logical-step candidate",
    "trust": "StructuralOnly",
    "producerStatus": "candidateOnly",
    "verificationStage": "not Verified",
    "sourceHead": SOURCE_HEAD,
    "sourceHashes": SOURCE_HASHES,
    "sourceMembers": [outer_member, stage_member,
                      "M:HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.AdvancePlatformEdge(System.UInt64)",
                      "M:HybridCPU_ISE.CloseToHSL.Memory.Timing.MemoryCycleController.TickOneCycle()"],
    "sourceCoordinates": {
        "stageFlowMethodStartLine": 58,
        "enabledEarlyReturnLine": 60,
        "controllerEdgeCallLine": 68,
        "memoryStageLine": 84,
        "postMemoryHazardDecisionLine": 86,
        "controllerTickMethodLine": 748,
    },
    "sourceOrder": [
        "if (!pipeCtrl.Enabled) return",
        "pipeCtrl.CycleCount++",
        "MemoryCyclePlatformOrchestrator.AdvanceCoreObservedPlatformEdge(controller, CoreID, CycleCount)",
        "RefreshInFlightExplicitMemoryProgress",
        "PipelineStage_WriteBack",
        "PipelineStage_Memory",
        "ResolvePipelineHazardStallDecision",
    ],
    "scope": "One already-admitted CPU_Core invocation; gate composes to the existing serialized explicit-scalar-load logical-event state transition. Response data/success are environment inputs.",
    "hwir": {
        "canonicalDigest": run_record["hwirSha256"],
        "topModule": "pipeline_memory_logical_step",
        "moduleCount": 3,
        "topPortCount": 201,
    },
    "artifacts": {
        "publication": str(manifest.relative_to(ROOT)).replace("\\", "/"),
        "manifestSha256": sha(manifest),
        "snapshotDigest": "8605c4bcb0fe1d40c16a44730fecece2812bce273badfb4b2c261fdf0006eb4b",
        "rtl": {"path": str((run / "pipeline-memory-step-rtl.sv").relative_to(ROOT)).replace("\\", "/"), "sha256": run_record["rtlSha256"]},
        "mlir": {"path": str((run / "pipeline-memory-step.mlir").relative_to(ROOT)).replace("\\", "/"), "sha256": run_record["mlirSha256"]},
        "vectors": {"path": str((run / "pipeline-memory-step-vectors.txt").relative_to(ROOT)).replace("\\", "/"), "sha256": run_record["vectorsSha256"], "count": 400},
        "runReceipt": {"path": str(receipt.relative_to(ROOT)).replace("\\", "/"), "sha256": sha(receipt)},
        "consumerResult": {"path": str(consumer_result.relative_to(ROOT)).replace("\\", "/"), "sha256": sha(consumer_result)},
    },
    "simulation": {
        "tool": "CIRCT firtool 1.160.0 + Icarus 12.0",
        "result": "PASS 400 independent transitions",
        "disabledInvocationHolds": 207,
        "enabledInvocationWithPostEdgeStallAdvances": 28,
        "secondEnabledControllerEdgeCompletionAssertions": 1,
        "waveform": "not produced",
    },
    "consumer": {
        "status": "PASS",
        "modules": consumer_record["modules"],
        "instances": consumer_record["instances"],
        "nodes": consumer_record["nodes"],
        "edges": consumer_record["edges"],
        "sourceSymbols": consumer_record["sourceSymbols"],
        "capturedExcerpts": consumer_record["capturedExcerpts"],
        "retireTraceDocuments": consumer_record["retireTraceDocuments"],
        "negativeChecks": consumer_record["negativeChecks"],
        "interactiveUi": "not opened for this publication",
    },
    "excludedContracts": [
        "physical clock",
        "physical reset/power-up",
        "secure pipeline admission guard",
        "shared-core ConditionalWeakTable dedup/rebase",
        "physical RAM ports, latency, arbitration, collisions and mutation epoch",
        "architectural trap, flush and retire integration",
        "Golden equivalence",
    ],
}
matrix["pipelineMemoryLogicalStepSlice"] = pipeline_slice

exact_build_index = ARTIFACTS / "exact-target-compilation-v1" / "evidence-index.json"
exact_build = json.loads(exact_build_index.read_text(encoding="utf-8"))
if exact_build.get("result") != "PASS" or exact_build.get("buildExitCode") != 0:
    raise SystemExit("Exact target Csc build evidence is not a PASS")
matrix["exactTargetCscBuild"] = {
    "stage": "exact active project Csc closure attested in isolated TEMP outputs",
    "evidenceIndex": str(exact_build_index.relative_to(ROOT)).replace("\\", "/"),
    "evidenceIndexSha256": sha(exact_build_index),
    "receiptSha256": exact_build["copiedItems"][0]["sha256"],
    "sourceHead": exact_build["sourceHead"],
    "sourceTreeDirty": exact_build["sourceTreeDirty"],
    "sdk": exact_build["sdk"],
    "msbuild": exact_build["msbuild"],
    "configuration": exact_build["configuration"],
    "defines": exact_build["defines"],
    "cscCommandCharacters": exact_build["cscLineCharacters"],
    "cscReferences": exact_build["cscReferenceArgumentCount"],
    "projectReferenceGraphInstances": exact_build["referenceGraphInstances"],
    "warnings": exact_build["warnings"],
    "errors": exact_build["errors"],
    "watchedSourceWriteEvents": exact_build["watcher"]["events"],
    "outsideOutputPathProperties": exact_build["outsideGeneratedPathProperties"],
    "targetOutputSha256": exact_build["targetOutputSha256"],
    "scope": "Exact root HybridCPU_ISE.csproj Debug Csc build. Does not qualify non-Debug configurations or prove Processor hardware equivalence.",
}

matrix["limitations"] = [
    limitation for limitation in matrix.get("limitations", [])
    if "Exact target-time references and full generator execution require separate evidence." not in limitation
]
matrix["limitations"].append(
    "Exact selected Debug target Csc closure is attested in exact-target-compilation-v1; other configurations and Processor hardware equivalence remain unqualified."
)
matrix["stageMatrixRefreshV42"] = {
    "updatedAtUtc": "2026-11-14",
    "sourceArtifact": "stage-matrix-v41.json",
    "sourceSha256": sha(SOURCE_MATRIX),
    "update": "Composed a source-bound abstract pipeline-step gate with the explicit scalar-load logical event and attached exact active-target Csc closure evidence; all 3,202 inventory rows preserved.",
}

OUTPUT_MATRIX.write_text(json.dumps(matrix, ensure_ascii=False, separators=(",", ":")) + "\n", encoding="utf-8")
print(f"Wrote {OUTPUT_MATRIX.relative_to(ROOT)}: {matrix['symbolCount']} source rows, sha256={sha(OUTPUT_MATRIX)}")
