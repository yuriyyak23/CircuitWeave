# Processor traceability checkpoint — 2026-11-14

Full Processor integration is **not complete**. No CPU top, clocked scheduler,
memory system, pipeline, retire, trap/replay or independent cycle equivalence is
claimed. `Verified` was not granted. Existing local changes were retained.

## Inputs and reproducibility

SDK actually selected: 11.0.100, MSBuild 18.12.2. Producer and model request
11.0.100-rc.2.26504.105 with latestPatch; that request must not be confused with
the executing SDK. Root inventory configuration is Debug, net11.0, recorded
defines including TESTING. `artifacts/processor-20261114/environment.json` records
ISE HEAD 1bfe41a49cf11c80fa6c6aee87accb54b78b331f and dirty status; HEAD is not a
claim that these bytes are the clean commit. Producer is an unpacked tree without
root Git metadata. All source capture entries have exact SHA-256 and lengths.

Pinned Golden 6946ccab9d888f7dae0a4d8e18480f436138acd9 was absent in ISE and
was fetched into a separate TEMP bare repository. Raw `git cat-file blob` bytes
match the producer fixture: blob c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc,
SHA-256 f1726c298722496f1218aeee41de7c8f75c79c26a36c0e606cae7e8b5123c5fe.
`git archive` applies CRLF export attributes here; those bytes were correctly
refused with HWG0601. Do not substitute archive output for the raw blob.

Fresh evaluation captures 1,135 root Compile files and five ProjectReferences.
The older HardwareBridge semantic report observes 2,353 types but does not execute
generators. Current replay v10 traverses all active named type forms and observes
3,202 types / 3,617 declarations, including 739 enums, 12 delegates, 98 interfaces
and 96 Processor partial declarations. Ten root generators emitted 50 source
files with 17 captured global options; per-analyzer replay attributed every output
to System.Text.Json.SourceGeneration.dll and matched all 50 prior output hashes.
Namespace/nested-symbol completeness reports no missing symbols, declaration
mismatches or compilation errors within the replayed inputs. This is not a final
MSBuild Csc invocation: per-file analyzer config and the full compiler command
line are not captured. The earlier class/struct-only collector is superseded.

Machine-readable evidence is in `artifacts/processor-20261114/`:

- `source-bytes.json`, `project-graph.json`, `msbuild-imports.json`;
- `roslyn-completeness-replay-v10.json` and `roslyn-completeness-summary-v10.json`;
- `semantic-inventory-v12-derived.json`, the exact capture manifests under
  `generator-replay-inputs-v1/`, and reproducible exporter
  `tools/ProjectReferenceAudit/ExportReplayInventory.py`;
- `stage-matrix-v2.json`: automatically projected per-symbol unresolved hardware
  stages, declarations, members, attributes and dependencies. Roles remain
  unclassified; path observations are not architectural authority;
- `repeat-inventory-publication-result.json`: actual RTL/testbench/tool hashes,
  comparison scope and absence of waveform;
- `targeted-final-tests.json`, `test-results-built.json`, consumer logs.

## Implemented and checked slices

ProjectReferenceAudit now independently checks active class/struct/interface/record/enum/delegate inventory
against namespace/nested-symbol traversal and rejects omitted partial parts.
Declaration provenance distinguishes original byte hashes from generated UTF-8
text hashes. Its self-test includes nested records, enums, delegates, conditional declarations,
generated partials and negative omissions.

The producer capture script writes only under producer/TEMP, checks evaluation
and bytes twice, and refuses existing/linked outputs. PrepareInventoryPublication
builds fresh compact consumer projections with input/output digest receipts.
Existing InventoryEvidenceValidator accepted the entire fresh projection,
including 86,438 observed member dependencies. Source inventory remains separate
from elaborated HWIR.

Actual pinned Golden smoke passed 8,292 oracle/HWIR vectors per operation for
AddWord/SubWord/MultiplyWord. The path is CLI -> CandidateCliWorkflow ->
BridgeHwirAddWordCompiler -> GoldenAddWordCandidateCompiler -> bounded semantic
validator -> StudioSnapshotPublisher. This is separate from general
StudioCompilationPublicationService, which publishes a returned validated design
from its coordinator and cannot itself elaborate Processor. No CPU frontend was
implemented by this checkpoint.

Repeat admission generated real CIRCT RTL and passed 12,000 Icarus composition
cases (9,600 accepted, 2,400 rejected, 3,000 duplicate VT, 1,200 suppression and
1,200 retry). Ranking/fairness child references are reused; this is not an
independent full scheduler oracle. RTL remains in the recorded run directory;
the structural publication does not advertise it or a nonexistent waveform.

## Consumer behavior

Stable publications are `artifacts/processor-20261114/golden-publication/studio.project.json`
and `artifacts/processor-20261114/repeat-publication/studio.project.json`.
The latter is a byte-preserving copy of the recorded TEMP publication and keeps
its immutable content-addressed snapshots. It contains 17 modules, 22 instances,
4,674 nodes, 12,170 edges, 2,353 inventory types and 3,170 captured excerpts.

The local interop harness copies and pins current Studio source into TEMP before
compiling. Actual loader, graph hierarchy/pagination/paths, inventory search,
partial/member identity and captured-source resolution passed. Missing/invalid
manifest, missing artifact, stale SHA and malformed HWIR were refused. Legacy
AddWord and fresh pinned AddWord both load. This does not establish UI behavior.
Separately, the existing WinUI binary opened the fresh repeat publication;
module selection, captured source excerpt, source-map pagination controls and
explorer transition from nodes 1–75 to 76–150 were observed. The displayed trust
is STRUCTURAL ONLY / NOT RUN. Inventory search was tested through current source
APIs, not interactively in that existing binary.

## Immediate ALU dispatch continuation

The active captured `ScalarAluOps.cs` and generated opcode enum were rechecked
against their pinned byte hashes. The producer built a new, immutable
45-opcode partial immediate-dispatch publication at
`artifacts/processor-20261114/dispatch-verified-candidate-publication/studio.project.json`.
The `candidateOnly` stage status is intentional: unsupported opcodes remain
unsupported, and the result does not elaborate `Processor`.

The independent source-AST oracle and CIRCT/Icarus path used the active C#
`Compute` implementation to generate and compare 197,280 supported immediate
dispatch vectors against emitted RTL. Admission checks covered 131,072
supported/unsupported opcode cases; additional passing checks covered 3,072
shift boundaries, 2,048 `SLLI_UW` boundaries, 6,144 word-immediate boundaries,
8,192 bit-operation boundaries, and 256 min/max boundaries. The source AST
resolved ADDW=302, SUBW=303 and MULW=310; the oracle reports that the `uint`
opcode is truncated to `ushort`. The publication snapshots include candidate
RTL, VCD, vectors and an import receipt with hashes. The consumer-source harness
accepted the publication and reported 40 modules, 39 instances, 618 nodes,
1,347 edges, 2,353 source symbols and 500 captured excerpts. It classified trust
as `StructuralOnly`.

This is finite combinational evidence for this dispatch slice, not a complete
formal or Golden-equivalence result and not a stateful CPU trace. It does not
remove any scheduler, RAM contract, pipeline, retire, trap/replay or CPU-top
blocker below. The oracle is
`tests/CircuitWeave.Golden.AddWord.Smoke/WindowsWordDispatchOracle.ps1` with
`-IncludeDirect -IncludeShifts -IncludeExtensions -IncludeNarrow -IncludeAddress
-IncludeLogic -IncludeImmediate` and the source/tool paths recorded in the
receipt and run log.

## Retire trace consumer compatibility

The current Studio reader strictly allows the v1 nine-field retire event. The
verification model now also carries typed `Lane`, `Destination` and ordered
memory effects, which previously made the trace artifact fail import while
project loading continued with a diagnostic. The producer codec now emits only
the consumer's recognized fields and retains the extra architectural facts in
`registerWrite` and `memoryEffects` strings, marked
`cwstudio.retire-extended/v1` and `cwstudio.ordered-memory-effects/v1`. Typed
comparison still occurs before this presentation projection. Studio v1 receives
the trace and can display the data, though it has no typed lane/destination
columns.

The codec also matches the reader's hard limits: 100,000 events, 16 MiB total
JSONL and 32,768 UTF-8 bytes per physical line. P13 exercised exactly 100,000
events, exactly 16 MiB and an under-limit escaped-Unicode line as accepted;
100,001 events, 16 MiB plus one byte, and an oversized escaped-Unicode line
were refused. Cycle JSONL keeps its separate larger producer bound because
Studio v1 does not load it as a retire trace.

P13 Release produced and hashed a rich two-event publication. The read-only
current Studio source harness loaded one retire document and both events,
including one extended event, with no dropped-trace mismatch; trust stayed
`StructuralOnly`. Reproduce with
`dotnet run --project tests/CircuitWeave.P13.StudioPublisher -c Release --
--preserve-root "$env:TEMP/cw-p13-rich-retire"` followed by
`./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot
'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest
@("$env:TEMP/cw-p13-rich-retire/studio.project.json")`.

The retained fixture is
`artifacts/processor-20261114/retire-trace-interop-bounded/studio.project.json`;
its consumer result is
`artifacts/processor-20261114/retire-trace-interop-bounded/consumer-result.json`.

## Current stateful contract audit

Read-only inspection used the dirty active ISE worktree at
`1bfe41a49cf11c80fa6c6aee87accb54b78b331f`. Nomination software calls establish
four ports, accepted VT range, null/already-issued rejection, reference-identity
withdrawal and ready=`valid && non-null`; they do not establish simultaneous
clear/nominate/withdraw priority, a physical clock edge, or a hardware identity
token. FSP SCHED1/SCHED2 captures and rechecks managed object references and
fingerprints, also without a qualified reset/stall encoding.

`MemoryCycleController` exposes a useful **logical** two-edge completion
sequence: service requests into a next-completion queue, publish prior
completions on the following logical edge. Existing ISE tests cover dedup,
capacity and exactly-once take, but this is not a physical RAM interface.
Register files mutate synchronously through software methods; there are no
qualified physical read/write ports, read latency, collision behavior, reset or
stall contract. These stateful blocks remain blocked from RTL until those
contracts are explicit and independent cycle traces exist. See the
`statefulContractAudit` entry in `hybridcpu-processor-traceability-coverage.json`.

An attempted isolated Rf102 build was stopped before tests completed after the
build log showed `ProjectReference` targets writing outside the requested
`--artifacts-path`. Known destinations include
`HybridCPU ISE/artifacts/shadow-frontend/lib-bin/ShadowFrontend.dll` and
`HybridCPU Compilers/{HybridCPU_Platform.Contracts,HybridCPU_RuntimeKernel,HybridCPU_ManagedRuntime}/bin/Debug/testsupport`.
No source files were intentionally edited; generated-output pre-run hashes were
not captured, so no speculative cleanup or restoration was attempted. This run
is not test evidence. Do not repeat it until outputs are isolated by a verified
copy or redirect for every referenced project.

## Remaining hardware blockers and resolution conditions

- `Processor` and all unmapped hardware symbols in `stage-matrix-v2.json`:
  source inventory only. Resolve roles/reachability, source-to-instance HWIR
  mappings and architectural interfaces before claiming CPU elaboration.
- `MicroOpScheduler.GlobalCycleCounter`, scheduler/scoreboards/nomination state:
  provide source-authorized clock edge, reset polarity/kind/priority, enable,
  stalls, allocation/ownership and transition contracts. Managed mutation alone
  does not authorize an RTL reset policy.
- `PackBundleIntraCoreSmt`: recompute legality/outer gates after actual certificate,
  metadata, boundary, capacity and projected memory state mutations per attempt.
  Current composition supplies these gates externally; repeat suppression does
  not resolve this requirement.
- `GetCreditRankedOrder`: valid owner produces three ranks; caller reads four
  stackalloc entries. Resolve rank-count/validity or preserve an explicitly
  unconstrained tail. Do not silently inject owner/zero. Current candidate exposes
  `unwritten_tail`.
- Register files, LSU/cache/translation, DMA/MatrixTile, vector and system paths:
  source inventory is not hardware support. Define RAM ports/latency/collisions,
  handshakes, arbitration and state ownership; elaborate each active block.
- Pipeline/retire/trap/replay/CPU top: supply independent reset/stall/cycle,
  retire, memory and trap traces against the selected real model and Golden;
  run actual RTL comparison before any verification promotion.

4 SMT and typed slots ALU 0–3, LSU 4–5, DMA/MatrixTile 6, Branch/System 7 were
confirmed in current bytes. DMA hard pin and MatrixTile stream lane are 6.
Software nomination/ranking is not an RTL schedule.

## Checks and commands

Release solution build passed (final incremental build: zero errors/warnings).
Targeted HWIR, frontend identity/closure/effects, contracts, CLI, publication and
source completeness tests passed. Architecture/ToolBridge tests were updated for
the implemented validator and explicit NotRun stages. P08 fixture portability
and canonical digest expectation were corrected without relaxing trust gates.
The initial test-project sweep exposed failures. EXT02's stale SSA names,
EXT13's malformed JSON fixture, EXT14's mutated-buffer ordering and EXT15's local
function compile errors were corrected. EXT03 now explicitly checks unsupported
host refusal and labels its 35 Linux fixtures SKIP on Windows. EXT01, EXT16,
P06 and P10 require Linux; P07/EXT05 lack registered native proof execution.
P00's Linux workspace contract refuses Windows; no Windows CIRCT equivalence
is inferred. WSL Ubuntu exists but has no Linux .NET SDK. The final reproducible
host-applicable run is recorded in `final-suite/results.json`; a passing harness
never upgrades native NotRun/Blocked stages. Final result: 37 PassedHarness,
7 Blocked, zero Failed. EXT15 reports its explicit safe
scope, not independent E2E success. See raw logs in the result JSON. The synthetic
clock-enable test emitted 8,197 reference cycles; it does not qualify HybridCPU.

Run from producer root, using new output paths for captures:

```powershell
./eng/Capture-HybridCpuSourceBytes.ps1 -Output "$env:TEMP/new-source-bytes.json"
./eng/Test-ProcessorIntegration.ps1 -OutputDirectory "$env:TEMP/new-processor-tests"
dotnet run --project tools/ProjectReferenceAudit -- --self-test-inventory
dotnet run --project src/CircuitWeave.Cli -- studio publish-addword --golden-source "$env:TEMP/cw-golden-addword-exact-20261114/ScalarAluOps.raw.cs" --manifest "$PWD/samples/HybridCPU/bindings.v0.2.json" --output "$PWD/artifacts/processor-20261114/golden-publication"
python tools/PrepareInventoryPublication.py artifacts/processor-20261114 "$env:TEMP/new-publication-inputs"
./tests/CircuitWeave.Golden.AddWord.Smoke/Run-OrderedAdmissionCandidate.ps1 -IncludeRepeat -InventoryDirectory "$env:TEMP/new-publication-inputs"
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest @("$PWD/artifacts/processor-20261114/golden-publication/studio.project.json", "$PWD/artifacts/processor-20261114/repeat-publication/studio.project.json")
```

To open without rebuilding Studio, execute the existing
`CircuitWeave-Studio-main/src/CircuitWeave.Studio.WinUI/bin/x64/Debug/net11.0-windows10.0.22621.0/win-x64/CircuitWeave.Studio.WinUI.exe`
with the absolute manifest path as its argument. The normal cmd launcher builds
in Studio and must not be used under this read-only boundary.

## Build-output boundary incident

The pre-existing HardwareBridge Directory.Build.props redirected bin/obj into
Studio `eng/HardwareBridgeBuild`. The initial build updated generated build
artifacts there before that redirect was discovered. Studio source was not
edited. HardwareBridge outputs now stay under its own `.artifacts`; old generated
bytes cannot safely be reconstructed without an initial baseline, so no rollback
or assertion of byte-identical Studio build outputs is made. ISE was not built
in place and its source capture was rechecked.

## Explicit scalar-load logical-event slice

Added `BridgeHwirExplicitScalarLoadLogicalEvent` in the permitted HardwareBridge
tree and a producer smoke entry point at
`tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke`. It is a combinational
transition candidate over eight serialized outstanding slots (Queued/Next/
Published), a 4096-event horizon, source-observed u64 request IDs, and externally
supplied exact backend-result identity. It projects the explicit-packet scalar
load wrapper only. Source hashes and Roslyn guards bind its phase ordering to
the selected current ISE bytes. Physical RAM, a hardware clock/reset, stall,
arbitration between simultaneous callers, and CPU/memory equivalence are not
modeled.

The first runtime invocation exposed two defects missed by compilation: the
carrier was a `record struct`, and the HWIR validator requires each node origin
to match its module origin. Both were fixed. Runtime validation then accepted
1207 nodes and rejected a mutated controller byte. Common-subexpression sharing
reduced the candidate to 1110 nodes; canonical output SHA-256 is
`6d055541179677ab75965690395494a6501e32aed4e70052a4a2f318afc5a76e` at
`artifacts/processor-20261114/memory-logical-event/logical-event-optimized.hwir.json`.
The lowerer previously rejected this otherwise-valid module at 1024 nodes,
while HWIR's own structural and semantic bounds allow at most 2048. The
producer's hierarchical CIRCT lowerer now uses the same 2048-node module bound.
The real 1110-node candidate lowers, and a regression fixture lowers at 2048
while HWIR refuses 2049 before backend lowering. CIRCT firtool-1.160.0 emitted
one SystemVerilog module. A separately implemented eight-slot logical-event
reference and Icarus 12.0 matched all defined outputs for 400 deterministic
transitions; payload in Empty slots is excluded because the source contract
leaves it unspecified. This is combinational next-state simulation, not a
physical cycle, reset, stall, RAM-timing, or Golden-equivalence result.

The targeted `Rf102ExplicitPacketScalarLoadMemoryCycleTests` ran from a sibling
copy under `%TEMP%`; 6/6 passed. The safe build needed a temporary-only exclusion
of nested audit `Program.cs` files from the copied `HybridCPU_Compiler.csproj`
because that project otherwise globs standalone audit utilities as multiple
top-level programs. The source copy omitted generated outputs, and all reported
build outputs landed in TEMP. VMX projection lineage was disabled; this does not
attest the exact original-project build. Reproduction is recorded in
`$env:TEMP\cw-processor-safe-copy-20261114\rf102-test4.log`. Runtime HWIR command:

```powershell
$snap = 'artifacts/processor-20261114/full-inventory-immediate-dispatch-publication-v2/snapshots/81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a'
$out = 'artifacts/processor-20261114/memory-event-reproduction'
New-Item -ItemType Directory -Path $out | Out-Null
dotnet run --project tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke --configuration Release --verbosity quiet --artifacts-path artifacts/processor-20261114/memory-event-build -- 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Subsystem/PhysicalMemoryBankBinding.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f (Resolve-Path $out).Path "$snap/source-inventory.json" "$snap/captured-sources.json" "$snap/source-dependencies.json"
```

The candidate was checked with both the independent HWIR evaluator and emitted
RTL against the separately implemented eight-slot model: 400 deterministic
transitions (seed `0x4d454d32`) matched, including queue capacity/backpressure,
advance/take, cancellation, phase transitions, exact backend-result identity,
and invalid size. Empty-slot payload is the only deliberately unchecked output
because active source does not define it.

The earlier source-only publication remains at
`artifacts/processor-20261114/memory-logical-event-publication-full/studio.project.json`.
It carries immutable snapshot `94898395ac595981b81595872a25c4bf966e12b0c81c043a7cb8665f2d16ff2b`,
source inventory, captured sources, dependencies, source map, HWIR, and candidate
provenance. The consumer harness opened it as StructuralOnly: 1 module, 1310 graph
nodes, 3674 edges, 2353 inventory symbols, and 1111 captured excerpts. Missing,
stale, and invalid HWIR input checks passed. The read-only Studio UI loaded the
manifest, showed the candidate and artifact statuses, paginated the 1111-entry
source map, searched for `TryAcceptExplicitPacketScalarLoad`, selected its source
type, and displayed the captured source excerpt and source hash. That UI session
did not produce hardware proof; verification remained NOT RUN / NO PROOF. A new immutable
publication at
`artifacts/processor-20261114/memory-logical-event-rtl-publication-v1/studio.project.json`
contains the hash-checked candidate SV, MLIR, run receipt and simulation log.
The read-only current-source consumer passed missing, stale and digest-matched
invalid HWIR checks; it reported 1 module, 1310 graph nodes, 3674 edges, 3202
source inventory symbols and 1111 captured excerpts. Interactive UI behavior
for this revision was not checked. The earlier 1024-node lowerer blocker is
closed for this combinational candidate; physical stateful semantics and CPU
equivalence remain unproven. The 2048/2049 lowerer boundary check and stale-RTL
receipt rejection are recorded in `artifacts/processor-20261114/memory-logical-event-rtl-candidate-v1/lowerer-boundary-test.log`
and `stale-receipt-negative.log`.

## Active `PowerControlCsr` combinational slice

Added a HardwareBridge HWIR compiler for the active `YAKSys_Hybrid_CPU.Arch.PowerControlCsr` helpers and the nested `Processor.CPU_Core.CorePowerState` enum plus two CSR constants. The compiler pins all three exact source files by SHA-256 and refuses changed bytes or changed enum/address values. Its 40-node, 2-state combinational module maps `IsPerformanceState`, `ResolveTargetCsr`, `EncodeState`, `DecodePowerState`, and `DecodePerformanceLevel` to explicit typed HWIR; it is a system-interface helper and is not connected to a Processor top.

The verification boundary is deliberately narrow. A separately coded bit-vector expectation model, derived from the pinned source expressions, checked 315,559 input vectors. CIRCT `circt-opt` from the verified firtool-1.160.0 archive (archive SHA-256 `1dd7ecc0b24706c77da9f09a0578ccfd9385773271e83321737d255f2d86c823`, executable SHA-256 `187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e`) emitted one SystemVerilog module. Icarus 12.0, executable SHA-256 `a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631`, passed the same 315,559 vectors. The expectation code does not execute the active or Golden C# assembly; this is finite candidate simulation, not Golden equivalence or `Verified`. No waveform was produced.

Published at `artifacts/processor-20261114/power-control-csr-publication-v2/studio.project.json`, immutable snapshot `5c8764b3fa9218dd4a98a7e6961151e876330e9903e9eee83340ba75bb50e573`. The current-source Studio consumer loaded it as StructuralOnly (1 module, 48 graph nodes, 97 edges, 2,353 source inventory types, 41 captured excerpts). Missing HWIR, stale hash, and digest-matched invalid HWIR were rejected. Read-only WinUI loaded the manifest and showed the architecture, 14 hash-matched artifacts, partial 41-entry source map, and captured source excerpt; RTL mappings remained `unmapped (UNQUALIFIED)` and proof `NOT RUN / NO PROOF`.

Run from the producer root (the three ISE inputs are read-only):

```powershell
$run = 'artifacts/processor-20261114/power-control-candidate-run4'
dotnet build tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.csproj --configuration Release --no-restore -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/power-control-build
dotnet 'artifacts/processor-20261114/power-control-build/bin/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/release/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.dll' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/Arch/PowerControlCsr.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/State/Pipeline/CPU_Core.FSM.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/Arch/CsrAddresses.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f $run
$snap = 'artifacts/processor-20261114/power-control-csr-publication-v2/snapshots/5c8764b3fa9218dd4a98a7e6961151e876330e9903e9eee83340ba75bb50e573'
# The run directory also contains the hash-checked tool logs and power-control-csr-run.json receipt.
wsl.exe -e bash -lc 'd=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate-run4; b=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin; "$b/circt-opt" --export-verilog "$d/power-control-csr.mlir" -o /dev/null > "$d/power-control-csr.sv"; iverilog -g2012 -s power_control_csr_tb -o "$d/power-control-csr.vvp" "$d/power-control-csr.sv" /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/PowerControlCsrVectors.sv; cd "$d"; vvp ./power-control-csr.vvp'
dotnet 'artifacts/processor-20261114/power-control-build/bin/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/release/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.dll' --publish 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/Arch/PowerControlCsr.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/State/Pipeline/CPU_Core.FSM.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/Arch/CsrAddresses.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f $run "$snap/source-inventory.json" "$snap/captured-sources.json" "$snap/source-dependencies.json" "$run/power-control-csr-run.json" 'artifacts/processor-20261114/power-control-csr-publication-v2'
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/artifacts/processor-20261114/power-control-csr-publication-v2/studio.project.json" -OutputDirectory 'artifacts/processor-20261114/power-control-csr-consumer-v2'
```

## Active CSR privilege-check slice

Added a separate source-pinned projection of `CsrFile.CheckReadAccess` and
`CheckWriteAccess`, plus the active `CsrAccessPolicy` and `PrivilegeLevel`
enum definitions. Inputs retain the full signed 32-bit enum representation.
This preserves the source's behavior for unnamed and negative enum values,
including the unconditional Machine-mode read allow, write restrictions for
ReadOnly/HardwareUpdated, and the Supervisor threshold. The candidate returns a
fault bit and required privilege level; it does not model the CSR address table,
unknown-address exception, reservation callback, exception object, or register
storage.

The source files were SHA-pinned (`CsrFile.cs`
`2dc2c172d8248ad2fed0a3832b39008b0449f302e75280b8fef46b2d499ad470`,
`CsrAccessPolicy.cs`
`4d899b1daa5442738b89730ff00d856cca381a81a7b7b1df65da008d78cc93d5`). The
34-node HWIR candidate was lowered with CIRCT firtool-1.160.0 and simulated by
Icarus 12.0 across 105,808 raw-enum expectation vectors. These separately coded
expectations do not execute the active or Golden assembly; no equivalence or
`Verified` claim follows. No waveform was produced.

Published first from the focused harness, then through the actual producer CLI
as a new immutable snapshot at
`artifacts/processor-20261114/csr-access-publication-cli-v2/studio.project.json`,
snapshot `a062f9665d2a1a7e7bf051d40cf29492388a3e94a19c8beebbdfcf69701fc633`.
The current-source Studio consumer passed with one module, 40 graph nodes, 97
edges, 2,353 inventory symbols and 35 captured excerpts; missing, stale and
digest-matched invalid HWIR were refused. The read-only WinUI loaded the
manifest, displayed the architecture, CSR source origin/excerpt and hash-checked
artifacts. The RTL remained `unmapped (UNQUALIFIED)` and proof remained
`NOT RUN / NO PROOF`; the captured excerpt is presented with source association
unverified.

A stale-source negative check appended a byte to a TEMP copy of `CsrFile.cs`;
the pinned-source compiler refused it before candidate generation. Studio's
missing/stale/invalid HWIR checks also passed through the current-source harness.

The actual producer CLI command is `studio publish-csr-access`. It rechecks the
pinned source bytes, captured-source/inventory/dependency identities, candidate
HWIR/MLIR/RTL/vector/log hashes, testbench hash and the FIRRTL/iverilog tool
identities before calling the existing `StudioSnapshotPublisher`. It refuses a
mutated source; a TEMP-copy negative case passed. Its output remains
StructuralOnly and cannot promote evidence. The publication also carries the
exact canonical `csr-access.hwir.json` run bytes as the pinned
`csr-access-run-hwir` candidate-provenance artifact. This lets Studio verify
`hwirArtifactSha256` against the receipt's actual run file while keeping the
separately serialized `hwir-preview.json` digest distinct. It does not add an
independent attestation that arbitrary preview bytes were derived from this
run artifact.

Reproduction sequence from the producer root:

```powershell
$run = 'artifacts/processor-20261114/csr-access-candidate-v2'
$snap = 'artifacts/processor-20261114/power-control-csr-publication-v2/snapshots/5c8764b3fa9218dd4a98a7e6961151e876330e9903e9eee83340ba75bb50e573'
dotnet build tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.csproj --configuration Release --no-restore -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/csr-access-build
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj --configuration Release --no-restore -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/csr-access-cli-build
dotnet 'artifacts/processor-20261114/csr-access-build/bin/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/release/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.dll' --csr-access 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f $run
wsl.exe -e bash -lc 'd=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/csr-access-candidate-v2; b=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin; { "$b/circt-opt" --version; "$b/circt-opt" --export-verilog "$d/csr-access.mlir" -o /dev/null > "$d/csr-access.sv"; } > "$d/circt.log" 2>&1; { iverilog -V; iverilog -g2012 -s csr_access_tb -o "$d/csr-access.vvp" "$d/csr-access.sv" /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/CsrAccessVectors.sv; } > "$d/iverilog.log" 2>&1; cd "$d"; vvp ./csr-access.vvp > simulation.log'
dotnet 'artifacts/processor-20261114/csr-access-build/bin/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/release/CircuitWeave.HybridCPU.PowerControlCsr.Smoke.dll' --publish-csr-access 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f $run "$snap/source-inventory.json" "$snap/captured-sources.json" "$snap/source-dependencies.json" artifacts/processor-20261114/csr-access-helper-publication
New-Item -ItemType Directory -Path artifacts/processor-20261114/csr-access-publication-repro -Force | Out-Null
dotnet 'artifacts/processor-20261114/csr-access-cli-build/bin/CircuitWeave.Cli/release/CircuitWeave.Cli.dll' studio publish-csr-access --csr-file 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrFile.cs' --policy-file 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Architecture/Registers/CSR/CsrAccessPolicy.cs' --base-commit 1bfe41a49cf11c80fa6c6aee87accb54b78b331f --candidate-run 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/csr-access-candidate-v2' --source-inventory "$snap/source-inventory.json" --captured-sources "$snap/captured-sources.json" --source-dependencies "$snap/source-dependencies.json" --testbench 'C:/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.HybridCPU.PowerControlCsr.Smoke/CsrAccessVectors.sv' --output 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/csr-access-publication-repro'
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/artifacts/processor-20261114/csr-access-publication-repro/studio.project.json" -OutputDirectory artifacts/processor-20261114/csr-access-consumer-repro
```

The existing read-only Studio can be opened with the manifest path as its argument. All build and publication outputs above stay under the producer tree; do not run a build in ISE or Studio.


## Inventory correction and generator replay closure

An audit found that the prior stage matrix projected only class and struct declarations. The replay collector and completeness check now include class, struct, interface, record, enum and delegate symbols. Current replay v10 observes 3,202 named types and 3,617 declarations, including 739 enums, 12 delegates, 98 interfaces and 96 `Processor` partial declarations. Namespace/nested-symbol completeness within the replayed compilations reports no missing symbols or declaration mismatches.

The previous generator gap is closed for this replay: with the current source capture/graph, per-project framework references, root analyzer discovery and 17 captured global options, 10 root generators emitted 50 source files. Their source text is embedded with SHA provenance; all output `(hintName, SHA)` pairs match the previous replay. Root and referenced project diagnostics are empty. This is still not a final MSBuild `Csc` invocation: per-file analyzer config and the complete compiler command line are not captured. The evidence therefore qualifies inventory completeness within the replayed inputs, not full target-time compiler equivalence.

Evidence: `artifacts/processor-20261114/roslyn-completeness-replay-v10.json`, summary `roslyn-completeness-summary-v10.json`, derived inventory `semantic-inventory-v12-derived.json`, and matrix `stage-matrix-v2.json`. Replay manifests are under `artifacts/processor-20261114/generator-replay-inputs-v1/`. `tools/ProjectReferenceAudit/ExportReplayInventory.py` exports declarations, exact member IDs, dependencies, attributes and provenance from the replay. The inventory regression command is `dotnet run --project tools/ProjectReferenceAudit --no-restore -- --self-test-inventory`.

No CPU top or stateful RTL has been established by this inventory improvement. Existing structural CSR candidate remains unqualified for Golden equivalence; independent reset/stall/replay cycle traces, hardware elaboration, complete publication and full applied suite remain open.


The full source inventory was then passed through `PrepareInventoryPublication.py`, the HardwareBridge model-inventory validator and the actual producer CLI `studio publish-working-word-dispatch` with `--include-immediate true`. The new immutable snapshot `81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a` contains 3,202 source symbols and is explicitly `candidateOnly` / StructuralOnly: its 45 selected scalar opcodes are still a partial component, and no RTL or independent proof was published. The current-source Studio harness passed with 40 modules, 39 instances, 618 nodes, 1,347 edges, 3,202 source symbols and 500 graph-node source-map mappings; the inventory separately retains all 3,202 symbols and 1,221 captured source files. The 500 mappings are the graph source-map provider's node-origin projection, not a truncation of the source inventory; inventory search and pagination are separately exposed and exercised by the harness. Missing, stale and digest-matched invalid HWIR negatives were refused. The P14 inventory smoke now covers class, struct, interface, enum and delegate source kinds. Interactive WinUI opening of this exact snapshot was not established; the automation lost its Studio window during the open attempt, and no matching Windows crash event was found.

## Reproduce the full source inventory snapshot

From the producer root (the captured ISE tree remains read-only):

```powershell
$inventory = 'artifacts/processor-20261114/semantic-inventory-v13-derived.json'
$input = 'artifacts/processor-20261114/replay-v13-publication-input'
$prepared = 'artifacts/processor-20261114/replay-v13-publication-inputs'
python tools/ProjectReferenceAudit/ExportReplayInventory.py artifacts/processor-20261114/roslyn-completeness-replay-v10.json artifacts/processor-20261114/source-bytes.json $inventory
New-Item -ItemType Directory -Path $input | Out-Null
Copy-Item $inventory "$input/semantic-inventory.json"
Copy-Item artifacts/processor-20261114/source-bytes.json "$input/source-bytes.json"
Copy-Item artifacts/processor-20261114/project-graph.json "$input/project-graph.json"
Copy-Item artifacts/processor-20261114/msbuild-imports.json "$input/msbuild-imports.json"
python tools/PrepareInventoryPublication.py $input $prepared
dotnet run --project tests/CircuitWeave.P14.Cli --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/hwir-inventory-validation-build
$pub = 'artifacts/processor-20261114/full-inventory-publication-next'
New-Item -ItemType Directory -Path $pub | Out-Null
dotnet artifacts/processor-20261114/hwir-inventory-validation-build/bin/CircuitWeave.Cli/release/CircuitWeave.Cli.dll studio publish-working-word-dispatch --working-source 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs' --enum-source 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/NonRTL/Arch/Generated/GeneratedIsaOpcodeValues.g.cs' --git-root 'C:/Users/Yuriy/Desktop/HybridCPU ISE' --manifest samples/HybridCPU/bindings.v0.2.json --output (Resolve-Path $pub).Path --source-inventory "$prepared/hybridcpu-debug-source-coverage-index-v40.json" --inventory-report $inventory --source-capture artifacts/processor-20261114/source-bytes.json --project-graph artifacts/processor-20261114/project-graph.json --dependency-index "$prepared/hybridcpu-debug-dependency-index-v2.json" --msbuild-imports artifacts/processor-20261114/msbuild-imports.json --include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/$pub/studio.project.json" -OutputDirectory artifacts/processor-20261114/full-inventory-consumer-next
```

The CLI output is a partial scalar dispatch snapshot with 45 selected opcodes, not a Processor implementation. It publishes no RTL/proof unless a future independently qualified run is supplied. The consumer harness checks structural import and missing/stale/invalid HWIR refusals. Use fresh output paths on repeat runs.

## Reproduce the bounded memory-event RTL candidate

Run from the producer root. The ISE sources and captured full inventory are
read-only inputs; every build, run, publication and simulation output below is
inside the producer checkout. Use new directories on repeat runs.

```powershell
$snap = 'artifacts/processor-20261114/full-inventory-immediate-dispatch-publication-v2/snapshots/81de539a3f09ca22248fbffcc03a59d695bae9652b585b848a9ef14aa62c3e8a'
$run = 'artifacts/processor-20261114/memory-logical-event-rtl-candidate-next'
$publication = 'artifacts/processor-20261114/memory-logical-event-rtl-publication-next'
New-Item -ItemType Directory -Path $run | Out-Null
New-Item -ItemType Directory -Path $publication | Out-Null
dotnet run --project tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/memory-logical-event-rtl-build -- 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Subsystem/PhysicalMemoryBankBinding.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f (Resolve-Path $run).Path "$snap/source-inventory.json" "$snap/captured-sources.json" "$snap/source-dependencies.json"
wsl.exe -e bash -lc 'bash /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke/Run-LogicalEventRtl.sh /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/memory-logical-event-rtl-candidate-next /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt'
dotnet run --project tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke --configuration Release --no-restore -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/memory-logical-event-rtl-build -- 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Timing/MemoryCycleController.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Memory/Subsystem/PhysicalMemoryBankBinding.cs' 1bfe41a49cf11c80fa6c6aee87accb54b78b331f (Resolve-Path $publication).Path "$snap/source-inventory.json" "$snap/captured-sources.json" "$snap/source-dependencies.json" (Resolve-Path $run).Path
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/$publication/studio.project.json" -OutputDirectory artifacts/processor-20261114/memory-logical-event-rtl-consumer-next
```

The run receipt pins CIRCT, Icarus, MLIR, RTL, vectors, testbench, source
identities and simulation log. It qualifies only 400 bounded combinational
transitions; no waveform is emitted because this candidate has no physical
clock.

## Scheduler global-cycle counter candidate

The current source-bound scheduler counter candidate represents only the
`GlobalCycleCounter` field and the `PackBundleIntraCoreSmt` call prefix. The
source field initializes to zero; the method returns before increment for a
null or non-eight-slot bundle, then increments once before decoding the
64-call TDM phase. The bridge fixes the selected source hashes and checks the
guard, increment order, 4 SMT ways and period 64. HWIR uses an initialized
64-bit register with no runtime reset. The call edge is an explicit modeling
assumption for one method invocation; physical clock mapping and target
power-up initialization are not qualified.

The generated RTL was simulated independently with Icarus 12.0 for 1,028
attempts: 736 valid calls advanced the counter, invalid shapes held state, and
11 post-increment TDM boundaries were observed. The source AST projection also
passed invalid-shape hold, unchecked wraparound and 32,768 generated reference
vectors. Evidence and hashes are in
`artifacts/processor-20261114/scheduler-cycle-counter-evidence.json`; the full
per-symbol matrix with this incremental result is
`artifacts/processor-20261114/stage-matrix-v9.json`.

Reproduce the builder and RTL simulation from the producer root with fresh
output paths:

```powershell
$out = 'artifacts/processor-20261114/scheduler-cycle-rtl-next'
New-Item -ItemType Directory -Path $out | Out-Null
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r3 -- --scheduler-cycle-rtl 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' (Join-Path (Resolve-Path $out).Path 'scheduler_counter.sv')
wsl.exe -e bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/scheduler-cycle-rtl-next && iverilog -g2012 -s tb_scheduler_counter -o scheduler_counter.vvp scheduler_counter.sv tb_scheduler_counter.sv && vvp scheduler_counter.vvp'
```

The candidate omits TDM and `forceTdm` outputs, fairness and other scheduler
state, so it does not establish full scheduler or Processor equivalence. No
Studio publication was made for this new stateful candidate.

## Scheduler post-increment TDM phase candidate

The next slice adds post-increment `isTdmSlot`, `forceTdm`, and the effective
legacy-rotation predicate. Source audit confirmed the counter increments after
the non-null/eight-slot guard. TDM decode occurs only after the SCHED2/SCHED1
pipeline branches do not return and the boundary guard remains open. The
`tdm_decode_valid` input represents those per-call outer conditions and must be
recomputed from current state; the module does not elaborate them. Likewise,
`background_ready` must come from the current normalized nomination state,
including eligibility plus valid/non-null SMT ports. `forceTdm` affects legacy
rank order only when credit fairness is disabled. It does not represent
credit-based nomination or admission.

The narrow `hwp-clocked-init-enable-phase-output-v1` profile permits output
logic only when its dependency graph reaches the initialized counter register;
the ordinary initialized-counter profile remains direct-register-output only.
The candidate has a rising call clock, no runtime reset, II=1/latency=1, and
post-edge phase outputs. Platform initialization and physical clock mapping
are still unqualified.

The candidate also emits four two-bit legacy scan ranks. Source-bound admission
checks pin `GetRankedVirtualThread` and the call-site branch: unforced order is
`[0,1,2,3]`; forced order is `[1,2,3,0]`. The rank outputs describe only the
legacy branch. `GetCreditRankedOrder` and credit state remain outside this
module, so these outputs do not describe the selected order when credit
fairness is enabled.

Icarus 12.0 passed an independent reference test over 1,028 invocation attempts:
736 valid calls, 8 phase boundaries reached with `tdm_decode_valid`, 5 with
background readiness, and 3 effective legacy rotations. The builder pins the
active `GetRankedVirtualThread` source bytes and the call-site branch. Icarus
checked the exact two-bit orders `[0,1,2,3]` and `[1,2,3,0]` when credit fairness
is disabled; source mutation of the rank formula and a HWIR output bypassing
the counter register are both rejected. The credit-ranked order is not part of
this module.
The snapshot was published as `CandidateOnly` and imported by the current
read-only Studio consumer as `StructuralOnly`; its import covered 1 module, 50
nodes, 96 edges, 3,202 inventory symbols and 36 captured source excerpts. The
consumer exercised source search, Processor symbol selection, child pagination,
graph paths, source excerpt lookup, and missing/stale/invalid HWIR refusal. An
early attempt to reuse unrelated bridge provenance was rejected; the final
publication instead carries the matching full inventory, captured-source and
dependency artifacts, with the TDM method mapped to its actual Roslyn symbol.
No interactive WinUI check was run. Evidence is recorded in
`artifacts/processor-20261114/scheduler-tdm-legacy-rank-evidence.json` and the
updated full inventory matrix is `artifacts/processor-20261114/stage-matrix-v14.json`.

Reproduce from the producer root with unused output paths:

```powershell
$run = 'artifacts/processor-20261114/scheduler-tdm-rank-candidate-run'
$publication = 'artifacts/processor-20261114/scheduler-tdm-rank-publication-next'
$consumer = 'artifacts/processor-20261114/scheduler-tdm-rank-consumer-next'
New-Item -ItemType Directory -Path $run | Out-Null
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r4 -- --scheduler-tdm-rtl 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' (Join-Path (Resolve-Path $run).Path 'scheduler_tdm.sv')
Copy-Item artifacts/processor-20261114/scheduler-tdm-rank-next/tb_scheduler_tdm_ranks.sv (Join-Path (Resolve-Path $run).Path 'tb_scheduler_tdm_ranks.sv')
wsl.exe -e bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/scheduler-tdm-rank-candidate-run && iverilog -g2012 -s tb_scheduler_tdm_ranks -o scheduler_tdm_ranks.vvp scheduler_tdm.sv tb_scheduler_tdm_ranks.sv && vvp scheduler_tdm_ranks.vvp | tee simulation.log'
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r4 -- --scheduler-tdm-publish 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' (Resolve-Path $run).Path (Join-Path $PWD $publication) 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/full-inventory-immediate-dispatch-publication-v2/studio.project.json'
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/$publication/studio.project.json" -OutputDirectory $consumer
```

The next scheduler slice must connect the live outer gates and normalized
readiness inputs, then join this legacy path with credit ranking and admission.
Full Processor state and independent Golden cycle/retire/memory/trap traces
remain open.


## Scheduler outer-gate follow-up (2026-11-14)

The TDM phase candidate now computes phase decode eligibility from the actual
source-checked `PipelinedFspEnabled` branch and an explicit current
`boundary_guard_blocked` decision. Both `SCHED1` and `SCHED2` branches in
`PackBundleIntraCoreSmt` return before the phase path; the candidate therefore
closes phase decode whenever FSP pipelining is enabled. The boundary evaluator
and legality/replay inputs still execute upstream and are not represented as
HWIR. Readiness and current valid-port normalization also remain external.

The refreshed Icarus run passed 1,028 attempts, 736 accepted calls, 6 phase
hits, 1 forced hit, 1 legacy rotation, and final counter 736. Producer
publication is `CandidateOnly`; the read-only Studio source consumer passed
with 1 module, 54 nodes, 104 edges, 3,202 source symbols, and 39 excerpts;
trust remains `StructuralOnly`. This does not establish source-to-RTL or
Processor equivalence. Matrix: `artifacts/processor-20261114/stage-matrix-v15.json`.


## Visible SMT ready-mask follow-up (2026-11-14)

Replaced the prior boolean `background_ready` HWIR input with a typed four-bit
`visible_ready_mask`. The validated graph now computes
`(visible_ready_mask & 0b1110) != 0`, matching
`SmtNominationState.HasReadyBackgroundCandidates` and excluding owner VT bit 0.
The HardwareBridge pins `MicroOpScheduler.SmtEligibility.cs`, verifies the
normalization and live-port/eligibility intersection structure, and checks the
background predicate in the active scheduler source. Mutation of that predicate
is refused. This ties the consuming predicate to selected source bytes, while
the live `_smtPortValid` / `_smtPorts` and runnable mask construction still
remain external to HWIR.

Icarus again passed 1,028 attempts / 736 accepted calls (6 phase, 1 force, 1
legacy rotation, final count 736). The candidate was published as
`CandidateOnly`; read-only Studio consumer passed with 1 module, 59 nodes, 114
edges, 3,202 source symbols and 44 source excerpts, with `StructuralOnly` trust.
This is not Processor equivalence. Updated matrix:
`artifacts/processor-20261114/stage-matrix-v16.json`.

Reproduce the visible-mask slice (use fresh output directories):

```powershell
$run = 'artifacts/processor-20261114/scheduler-tdm-ready-mask-repro'
$publication = 'artifacts/processor-20261114/scheduler-tdm-ready-mask-publication-repro'
$consumer = 'artifacts/processor-20261114/scheduler-tdm-ready-mask-consumer-repro'
New-Item -ItemType Directory -Path $run | Out-Null
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r6 -- --scheduler-tdm-rtl 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SmtEligibility.cs' (Join-Path (Resolve-Path $run).Path 'scheduler_tdm.sv')
Copy-Item artifacts/processor-20261114/scheduler-tdm-ready-mask-next3/tb_scheduler_tdm_ranks.sv (Join-Path (Resolve-Path $run).Path 'tb_scheduler_tdm_ranks.sv')
wsl.exe -e bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/scheduler-tdm-ready-mask-repro && iverilog -g2012 -s tb_scheduler_tdm_ranks -o scheduler_tdm_ranks.vvp scheduler_tdm.sv tb_scheduler_tdm_ranks.sv && vvp scheduler_tdm_ranks.vvp | tee simulation.log'
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r6 -- --scheduler-tdm-publish 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SmtEligibility.cs' (Resolve-Path $run).Path (Join-Path $PWD $publication) 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/full-inventory-immediate-dispatch-publication-v2/studio.project.json'
./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/$publication/studio.project.json" -OutputDirectory $consumer
```


## Runnable-mask and ready-port intersection (2026-11-14)

Moved mask normalization and intersection into the source-bound TDM HWIR. The
module now accepts an eight-bit FSM runnable mask and an eight-bit ready-port
mask, masks runnable ways to the pinned `SMT_WAYS=4`, intersects the masks,
and computes background readiness from bits 1 through 3. The source audit
pins `AllEligibleVirtualThreadMask`, `NormalizeEligibleVirtualThreadMask`,
the `_smtPortValid[vt] && _smtPorts[vt] is not null` test, both mask-bit
assignments, the `SmtNominationState(visibleReadyMask)` construction, and the
`HasReadyBackgroundCandidates` predicate.

The independent RTL test exhaustively checked all 65,536 pairs of eight-bit
runnable and ready-port masks, then passed the 1,028 scheduler call scenarios
(736 accepted, 6 phase hits, 1 forced hit, 1 legacy rotation, counter 736).
The Studio consumer accepted the immutable publication with 63 nodes, 122
edges, 3,202 source symbols, and 47 captured excerpts; trust is
`StructuralOnly`. The ready-port mask still needs a runtime mapping from each
port's valid/non-null state and the runnable mask still comes from the FSM caller.
No CPU equivalence is claimed. Matrix: `artifacts/processor-20261114/stage-matrix-v17.json`.


## Port validity/nullness mask integration (2026-11-14)

Split ready_port_mask into two explicit eight-bit HWIR inputs corresponding
to _smtPortValid[vt] and _smtPorts[vt] is not null; the module ANDs them,
normalizes the eight-bit FSM eligibility input to four active SMT ways, takes
the visible-ready intersection, and computes background readiness from bits
1..3. Bridge validation pins and checks the source loop bound, VT bit formation,
valid/non-null condition, mask accumulation, eligibility normalization,
SmtNominationState construction and background-ready predicate.

Icarus exhaustively checked all 65,536 valid/non-null mask pairs and all
65,536 ready/runnable mask pairs, then passed the 1,028 scheduler call cases
(736 accepted, 6 phase hits, 1 forced hit, 1 legacy rotation; count 736). The
read-only Studio consumer passed with 65 graph nodes, 126 edges, 3,202 source
symbols and 48 excerpts. Publication remains CandidateOnly and consumer trust
StructuralOnly. Runtime wiring from the C# arrays and FSM values to these
ports is still absent, as are legality/replay and credit/state integration.
Updated matrix: artifacts/processor-20261114/stage-matrix-v18.json.

Current source-mask reproduction commands (use fresh output directories):

    $run = 'artifacts/processor-20261114/scheduler-tdm-port-state-repro'
    $publication = 'artifacts/processor-20261114/scheduler-tdm-port-state-publication-repro'
    $consumer = 'artifacts/processor-20261114/scheduler-tdm-port-state-consumer-repro'
    New-Item -ItemType Directory -Path $run | Out-Null
    dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r7 -- --scheduler-tdm-rtl 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SmtEligibility.cs' (Join-Path (Resolve-Path $run).Path 'scheduler_tdm.sv')
    Copy-Item artifacts/processor-20261114/scheduler-tdm-source-mask-next2/tb_scheduler_tdm_ranks.sv (Join-Path (Resolve-Path $run).Path 'tb_scheduler_tdm_ranks.sv')
    wsl.exe -e bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/scheduler-tdm-port-state-repro && iverilog -g2012 -s tb_scheduler_tdm_ranks -o scheduler_tdm_ranks.vvp scheduler_tdm.sv tb_scheduler_tdm_ranks.sv && vvp scheduler_tdm_ranks.vvp | tee simulation.log'
    dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke --configuration Release -p:NoWarn=1591 --verbosity quiet --artifacts-path artifacts/processor-20261114/bridge-counter-build-r7 -- --scheduler-tdm-publish 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs' 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SmtEligibility.cs' (Resolve-Path $run).Path (Join-Path $PWD $publication) 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/full-inventory-immediate-dispatch-publication-v2/studio.project.json'
    ./tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest "$PWD/$publication/studio.project.json" -OutputDirectory $consumer


## Refreshed port-mask publication (2026-11-14)

The port-state follow-up has been republished after updating its provenance
summary to describe the three raw masks and HWIR-derived equations. The current
immutable publication is scheduler-tdm-port-state-publication-v2; the read-only
Studio consumer passed with 65 nodes, 126 edges, 3,202 source symbols, 48
excerpts and StructuralOnly trust. The simulation artifact exhaustively checked
65,536 valid/non-null pairs and 65,536 ready/runnable pairs, plus the 1,028
scheduler invocation scenarios. Matrix: artifacts/processor-20261114/stage-matrix-v19.json.

Selected ISE source revision for the latest slice was rechecked as
1bfe41a49cf11c80fa6c6aee87accb54b78b331f. The four scheduler input files
match the byte hashes recorded in stage-matrix-v19.json. The pinned Golden
commit 6946ccab9d888f7dae0a4d8e18480f436138acd9 remains absent from the local
ISE object database; no substitute revision was used.


## Credit ranking and fairness update audit (2026-11-14)

The current source already has composable ranked-admission and fairness-update
HWIR builders. Re-ran them against the selected ISE inputs in StructuralOnly
mode. The credit-ranking RTL passed 12,000 observations from a separately
compiled copy of the exact GetCreditRankedOrder method, including signed
credit extremes, owner values outside 0..3, and varied initialized tail values.
The model sorts all four VTs if the owner is invalid. For a valid owner it sorts
the three non-owner VTs and takes rank[3] from an explicit unwritten_tail
input because the source method leaves that stackalloc slot untouched. This is
not a deterministic C# cycle contract and is not assigned an inferred value.

The fairness-update RTL passed 20,000 observations from the captured exact
AccumulateFairnessCredits method, including enabled/disabled cases, credit
limits and event-delta behavior. In both candidates the read-only Studio
consumer API passed: ranking graph 15 modules / 20 instances / 3,980 nodes /
10,560 edges; fairness graph 17 modules / 22 instances / 4,508 nodes /
11,705 edges. Both are StructuralOnly with no captured source inventory and
no hardware equivalence claim. The credit and starvation registers, their
clock/reset/enable, post-admission flags and runtime stack tail remain outside
these combinational candidates.

An attempted full-inventory publication refused stale runtime metadata bytes:
HardwareBridge.SemanticInventory.dll in the read-only Studio eng output has
captured SHA 38e8a92d86aadab693963840aa2527a5a1611f28d0ed91f6d1bfcc2214d3b362,
current SHA aa6e7d18df98c5e6e32101b2dbf2f6ffe1d980e657d25c20589fcf4ce0fd93d1.
Its recorded modification time predates this run. No Studio files were changed.
The next full-inventory publication needs a fresh toolchain/runtime capture in
an allowed directory. Matrix: artifacts/processor-20261114/stage-matrix-v20.json.


## Inventory refresh and stable repeat publication

A later fresh Debug class/struct semantic capture was written under
`artifacts/processor-20261114/inventory-refresh-v1/`. It captured 1,135 active
root Compile files with no missing entries, five ProjectReferences, and
2,353 class/struct symbols with zero compilation errors in the captured
compilations. The graph and import observations were regenerated for these exact
bytes; import capture recorded 136 root/import files plus separate referenced
project evaluations. Fresh coverage and dependency indexes contain 88,824
member dependency observations. `prepared-v1/preparation-receipt.json` binds all
inputs and outputs. This older class/struct-only report intentionally remains a
parallel refresh: it does not replace the generator-aware 3,202-symbol replay
inventory in stage-matrix-v20.

Using the refreshed inputs, repeat-admission RTL was emitted and passed 12,000
Icarus composition cases (9,600 accepted; 2,400 rejected). The byte-identical
stable publication is
`artifacts/processor-20261114/inventory-refresh-v1/repeat-publication-v1/studio.project.json`
(SHA-256 `da015455772fb8f81a8dfb0a1f076ac6e387f0c04f09cb2cdb23a0c197772a9d`).
The current read-only Studio source harness accepted it: 17 modules, 22
instances, 4,674 nodes, 12,170 edges, 2,353 source symbols and 3,170 captured
excerpts. Missing/invalid-manifest and missing/stale/digest-matched-invalid HWIR
checks refused the invalid inputs. Trust is `StructuralOnly`; the publication
contains no retire traces and this harness does not prove interactive UI
behavior or processor hardware correctness. Exact result and pinned Studio source
hashes are under `inventory-refresh-v1/consumer-check-stable-v1/`.

Machine-readable stage projection: `artifacts/processor-20261114/stage-matrix-v21.json`.
It retains the generator-aware 3,202-symbol base matrix and adds `inventoryRefreshV1`
with fresh identities, publication digest, repeat candidate and Studio consumer
result. This refresh does not resolve the stateful scheduler, physical RAM,
pipeline/retire/trap/replay or CPU-top blockers listed above.


## Base scalar shift and compare continuation

The partial scalar dispatch now includes five additional active `Compute` arms:
`SLL`, `SRL`, `SRA`, `SLT` and `SLTU`. Roslyn checks the exact inline expressions,
the active ushort enum symbols and shift-mask binding; inline arms retain their
`Compute` source coordinate and do not invent helper-method provenance.
`ashr64_mask6` was added to bounded HWIR validation and CIRCT lowering as a
low-six-bit masked `comb.shrs`; EXT02 emitted the focused 64-bit masked-shift
MLIR fixture successfully.

The exact source-AST projection produced 219,200 vectors (50 opcode arms, twelve
edge operands per dimension plus 2,048 deterministic random operand pairs, each
with low and high opcode encodings). CIRCT firtool-1.163.0 emitted RTL, and
Icarus passed every vector. The produced VCD and tool/source hashes are pinned in
`artifacts/processor-20261114/dispatch-base-five-publication-v1/snapshots/` and
the TEMP candidate receipt. The current read-only Studio source harness accepted
the stable publication: 45 modules, 44 instances, 680 nodes, 1,481 edges, 2,353
source symbols and 530 captured excerpts; missing/stale/invalid HWIR checks were
refused. Trust remains `StructuralOnly`.

The source dispatcher still selects 50 of 87 active `Compute` arms. It does not
cover division/remainder, high multiply, CLZ/CTZ/CPOP, rotate/bit reversal,
carryless multiply, LUI/AUIPC and remaining immediate operations. It is not wired
into the pipeline or Processor top and has no Golden equivalence claim. The
updated machine-readable projection is
`artifacts/processor-20261114/stage-matrix-v22.json`; all CPU-level and stateful
blockers remain open.

## Scalar ALU rotation continuation

The selected active source projection now includes 54 of 87 `ScalarAluOps.Compute`
switch arms. This slice adds `ROL`, `ROR`, `ROLI` and `RORI`, bound to the active
`RotateLeft64`/`RotateRight64` helpers and their `op2` versus `immediate` inputs.
The helpers' six-bit mask and zero-amount behavior are captured by source-AST
checks; the HWIR leaves use masked left/right shifts, subtraction from 64 and OR.
All four remain combinational operations.

The fresh source-AST projection generated 236,736 rows (4,384 per selected
opcode, including high opcode bits). CIRCT firtool-1.163.0 lowered the hierarchy;
Icarus passed all rows and generated the VCD. The production publisher emitted
`artifacts/processor-20261114/dispatch-base-rotate-publication-v1/studio.project.json`.
The current read-only Studio source harness accepted it with 49 modules, 48
instances, 744 nodes, 1,625 edges, 2,353 source symbols and 582 source excerpts;
missing, stale-hash and digest-matched invalid HWIR were rejected. Studio trust
is StructuralOnly. Result and pinned consumer-source hashes are recorded under
`artifacts/processor-20261114/dispatch-base-rotate-consumer-v1/`.

The machine-readable update is
`artifacts/processor-20261114/stage-matrix-v23.json`. The remaining 33 `Compute`
branches are listed there explicitly. This candidate is still a standalone ALU
slice: no pinned Golden equivalence, pipeline or Processor top, stateful cycle
trace, retire/trap/replay verification or `Verified` promotion has been proved.

## Immediate ALU arithmetic and compare continuation

The partial source-bound scalar dispatch now covers 60 of the 87 active
`ScalarAluOps.Compute` arms. This slice adds `ADDI`, `ANDI`, `ORI`, `XORI`,
`SLTI` and `SLTIU` from their inline expressions. The HWIR exposes `immediate`
as a u64 input; `SLTI` interprets it through the source's unchecked signed
conversion and uses signed `slt64`, while `SLTIU` uses unsigned `ult64`.
Mutation checks distinguish those paths and reject operator or input changes.

The source-AST projection emitted 263,040 vectors (4,384 per selected opcode),
and CIRCT plus Icarus matched every row. The VCD and hashes are attached to the
candidate snapshot at
`artifacts/processor-20261114/dispatch-sixty-publication-v1/studio.project.json`.
The read-only Studio source harness accepted it with 55 modules, 54 instances,
818 nodes, 1,785 edges, 2,353 source symbols and 618 captured excerpts; negative
missing/stale/invalid HWIR checks were refused. Consumer trust remains
StructuralOnly.

The updated matrix is `artifacts/processor-20261114/stage-matrix-v24.json`.
Twenty-seven `Compute` arms remain unelaborated. No pinned Golden equivalence,
pipeline or Processor top, stateful cycle trace, retire/trap/replay verification
or `Verified` promotion has been established.

## Immediate shift and upper-immediate continuation

The selected dispatch now represents 64 of the 87 active `Compute` arms. This
slice adds `SLLI`, `SRLI`, `SRAI` and `LUI`. The shift leaves use the source's
low-six-bit amount; `SRAI` preserves signed right shift. `LUI` follows the exact
source expression by reinterpreting `immediate` as signed 64-bit and shifting
left 12, implemented as multiplication by 4096 modulo 2^64.

The source-AST oracle produced 280,576 vectors and CIRCT/Icarus passed all of
them. A waveform was generated. The production publisher created
`artifacts/processor-20261114/dispatch-sixtyfour-publication-v1/studio.project.json`.
The current read-only Studio harness accepted it: 59 modules, 58 instances,
867 nodes, 1,890 edges, 2,353 source symbols and 642 captured excerpts; all
three missing/stale/invalid HWIR negatives were refused. Trust remains
StructuralOnly. Hashes and consumer pins are in
`artifacts/processor-20261114/stage-matrix-v25.json` and the consumer result.

Twenty-three `Compute` arms remain unelaborated. The candidate has no pinned
Golden equivalence, pipeline/Processor top, stateful cycle trace,
retire/trap/replay verification or `Verified` promotion.

## Selected source revision audit

The ISE checkout currently reports HEAD `1bfe41a49cf11c80fa6c6aee87accb54b78b331f` and a dirty worktree (10,547 porcelain entries: 1,132 modified, 1,086 deleted and 8,329 untracked). The SHA of the captured porcelain listing and the selected ALU/enum byte hashes are recorded in `artifacts/processor-20261114/model-source-revision-audit.json`. Lookup of pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` returned no local Git object (exit 128). Candidate results above bind to the selected exact bytes and dirty checkout base; they do not substitute this HEAD for the absent Golden revision.

## ADDIW and word-shift source binding

The active `Compute` projection now represents 65 of 87 arms. The new branch is
`ADDIW`: `AddWordImmediate` truncates both operands to 32 bits, wraps the sum,
and sign-extends the result. The caller's `signedImmediate` is tied to the
unchecked 64-bit reinterpretation of `immediate`; HWIR reproduces the 32-bit
addition and sign-extension path. Existing `SLLIW`, `SRLIW` and `SRAIW` were
already represented in the previous 64-arm candidate; this pass strengthened
their helper, low-five-bit mask and arithmetic-versus-logical checks.

The source-AST oracle and mutation suite passed 284,960 vectors; Icarus matched
them all and produced a waveform. The production publisher emitted
`artifacts/processor-20261114/dispatch-addiw-publication-v2/studio.project.json`.
The read-only Studio harness accepted the publication with 60 modules, 59
instances, 884 nodes, 1,926 edges, 2,353 symbols and 656 source excerpts. It
refused missing, stale-hash and digest-matched invalid HWIR. Trust remains
StructuralOnly. Hashes are in `artifacts/processor-20261114/stage-matrix-v26.json`.

Twenty-two active `Compute` arms remain unelaborated. The local ISE checkout is
dirty and the pinned Golden commit is absent locally; exact HEAD, dirty-list
fingerprint, and selected source-byte hashes are recorded in
`artifacts/processor-20261114/model-source-revision-audit.json`. No CPU-level or
stateful equivalence is claimed.

## AUIPC source-bound PC input

The partial source dispatch now covers 66 of 87 active `Compute` arms. `AUIPC`
is connected to the source `instructionPc` parameter (Compute parameter index
4), and uses the source's signed immediate reinterpretation shifted left by 12
before adding PC. The HWIR top now exposes `instructionPc: u64`; the independent
vector format includes that input explicitly.

The source-AST oracle exercised 289,344 vectors across 2,054 distinct PC values,
including 286,176 nonzero-PC rows. CIRCT lowering and Icarus passed all rows and
produced a 17,058,958-byte VCD. The candidate was published to
`artifacts/processor-20261114/dispatch-auipc-publication-v1/studio.project.json`.
The read-only Studio consumer accepted 61 modules, 60 instances, 899 nodes,
1,957 edges, 2,353 source symbols and 662 captured excerpts. It rejected missing,
stale-hash and digest-matched invalid HWIR. Trust remains StructuralOnly.

The updated matrix is `artifacts/processor-20261114/stage-matrix-v27.json`.
Twenty-one `Compute` arms remain unelaborated; the candidate still has no pinned
Golden equivalence or CPU-level/stateful proof.

## CLZ, CTZ and population count

The active scalar dispatch now covers 69 of 87 `Compute` arms. `CLZ`, `CTZ`
and `CPOP` are bound to `CountLeadingZeros64`, `CountTrailingZeros64` and
`CountPopulation64`, including the explicit CTZ zero special case. The HWIR
validator defines each operation as one u64 input/result; CIRCT expands them to
combinational networks: six compare/shift stages for leading/trailing zeros and
64 bit extracts plus a sum network for population count.

The source-AST oracle passed 302,496 vectors and confirmed zero results
`CLZ=64`, `CTZ=64`, `CPOP=0`. Icarus matched every vector and generated a
waveform. The production snapshot is
`artifacts/processor-20261114/dispatch-countops-publication-v1/studio.project.json`.
The read-only Studio consumer accepted it with 64 modules, 63 instances, 932
nodes, 2,026 edges, 2,353 source symbols and 689 excerpts; all three negative
HWIR checks were refused. Trust is StructuralOnly. The detailed update is
`artifacts/processor-20261114/stage-matrix-v28.json`.

Eighteen active `Compute` arms remain unsupported. This remains a standalone
combinational ALU slice without pinned Golden, CPU top or stateful equivalence.

## 2026-11-14: scalar bit transforms and raw opcode 52 (stage v29)

This update adds three more source-bound arms to the standalone combinational scalar dispatch. `REV8` binds to `ReverseBytes64(op1)` and `BREV8` to `ReverseBitsInEachByte64(op1)`. `Compute` also contains the numeric case `(InstructionsEnum)52 => ~op1`; it has no named enum member, so the inventory records opcode 52 and raw-case provenance without fabricating a symbol or method coordinates. The RTL uses byte-lane wiring, per-byte bit wiring, and an XOR with 64 one bits respectively.

The active ISE base HEAD remains `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`, with the previously captured dirty working-tree bytes. Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` remains unavailable locally. The working ALU and enum SHA256 values are recorded in `stage-matrix-v29.json`; neither SHA nor the finite oracle establishes Golden equivalence.

The focused source-AST oracle and mutation checks passed for 72 selected arms and emitted 315,648 six-field vectors. Mutations that swapped the reverse helpers, changed the byte or bit mask, changed raw opcode 52 to 53, or changed `~op1` to `~op2` were rejected. Producer CLI HardwareBridge generated the hierarchy MLIR (67 modules, 66 instances); CIRCT 1.163.0 emitted SystemVerilog, and Icarus matched all 315,648 vectors. Icarus produced an 18,396,865-byte VCD. An earlier experiment against the smoke harness's standalone MLIR mismatched at opcode 52 because that MLIR did not contain the newly added Bridge leaves; it was discarded. The passing run below uses the producer CLI's published `hierarchy.mlir`.

The read-only Studio consumer harness passed with 67 modules, 66 instances, 966 nodes, 2,097 edges, 2,353 source symbols, and 713 excerpts. It exercised navigation/search pagination and source excerpts, and rejected missing, stale-digest, and digest-matched-invalid HWIR. This verifies the current Studio source APIs; it is not an interactive GUI check. Publication trust remains `StructuralOnly`.

Artifacts:

- `artifacts/processor-20261114/stage-matrix-v29.json`
- `artifacts/processor-20261114/dispatch-72-publication-v1/studio.project.json`
- `artifacts/processor-20261114/dispatch-72-candidate-run-v1/receipt.json`
- `artifacts/processor-20261114/dispatch-72-candidate-run-v1/dispatch.sv`
- `artifacts/processor-20261114/dispatch-72-candidate-run-v1/dispatch.vcd`
- `artifacts/processor-20261114/dispatch-72-candidate-run-v1/vectors.txt`
- `artifacts/processor-20261114/dispatch-72-consumer-v1/consumer-result.json`

Reproduce the final Studio publication from the workspace root:

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
$prepared = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1\prepared-v1'
$inv = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1'
$src = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
dotnet run --no-build -c Release --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- studio publish-working-word-dispatch --working-source $src --enum-source $enum --git-root 'C:\Users\Yuriy\Desktop\HybridCPU ISE' --manifest (Join-Path $root 'samples\HybridCPU\bindings.v0.2.json') --output (Join-Path $root 'artifacts\processor-20261114\dispatch-72-publication-v1') --source-inventory (Join-Path $prepared 'hybridcpu-debug-source-coverage-index-v40.json') --inventory-report (Join-Path $inv 'semantic-report.json') --source-capture (Join-Path $prepared 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prepared 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $prepared 'hybridcpu-debug-dependency-index-v2.json') --msbuild-imports (Join-Path $prepared 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run (Join-Path $root 'artifacts\processor-20261114\dispatch-72-candidate-run-v1') --include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/dispatch-72-publication-v1/studio.project.json -OutputDirectory artifacts/processor-20261114/dispatch-72-consumer-v1
```

Eleven active `Compute` arms remain inventory-only after P17: `DIV`, raw enum 45 (`Math.Sqrt`), `MULH`, `MULHU`, `MULHSU`, `DIVU`, `REM`, `REMU`, `CLMUL`, `CLMULH`, and `CLMULR`. Full processor integration remains open: no stateful register/counter/scheduler/memory-to-pipeline/retire/trap/replay/CPU-top path or independent cycle-level traces have been established.

## 2026-11-14: refreshed active source inventory and re-publication (stage v30)

The prior coverage artifacts were pinned to a semantic report assembled with the inventory tool's runtime metadata references and older graph serialization. I rebuilt `HardwareBridge.SemanticInventory` into the allowed `HybridCPU_Compiler/HardwareBridge/.artifacts` output, then reran `ProjectReferenceAudit` with newly captured root and per-project `ResolveReferences` probes, current analyzer probes, the recorded global options, and the current source/project graph. The project graph JSON differs byte-for-byte from the previous copy but its parsed project/property/source/reference contents are identical; the re-bound analyzer probe records that new graph SHA. All five project framework sets matched the root; the captured graph root source SHA and project SHA values were rechecked.

The fresh independent replay reports `complete=true` within the recorded source/reference/generator compilation: 3,202 observed named types match 3,202 expected, and all 3,617 declarations match, with no missing/unexpected type or declaration. This includes nested types, enums, delegates, interfaces, generated partial parts, and all 96 `Processor` partial declarations. The root replay and five referenced-project compilations have zero errors. Ten generators reproduced all 50 imported generated texts exactly. The fresh export contains 45,904 members and the regenerated dependency index contains 88,869 observed member-reference edges. Source reachability is still partial: 1,814 reachable types, 67,573 observed traversal edges, and 14,880 unresolved references. These are observations from recorded inputs; they do not prove a final `Csc` invocation or complete dynamic/dataflow closure.

Re-published the 72-op scalar dispatch against the refreshed inventory, coverage index, dependency index, project graph, source capture, and import graph. The resulting snapshot is `d9b32b9a7f8afa9210a02df5272194eecc661e299a04a985db12f813880da0ea`; HWIR identity remains `d0a9b4daee14cc4ee42638b36ac785176ff3179aae7bfcdded0a6dbc40c91208`. Read-only Studio consumer validation now sees all 3,202 source symbols, 67 modules, 66 instances, 966 nodes and 2,097 edges; it passes missing/stale/invalid HWIR refusals and remains `StructuralOnly`.

Fresh inventory inputs and reports are in `artifacts/processor-20261114/inventory-refresh-v1/`: `semantic-inventory-v2-fresh.json`, `roslyn-replay-v2-fresh.json`, `coverage-index-v41-fresh.json`, `dependency-index-v4-fresh.json`, `processor-reachability-v5-fresh.json`, plus refreshed reference probes. The complete current machine-readable matrix is `artifacts/processor-20261114/stage-matrix-v30.json`; its 3,202 symbols each retain source coordinates/provenance, attributes, exact member IDs and observed dependencies, along with prior role/stage/diagnostic classification. In it, `Processor` remains source inventory only; `ScalarAluOps` is marked only as a partial combinational candidate.

The updated publication and consumer check can be rerun with:

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
$inv = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1'
$prepared = Join-Path $inv 'prepared-v1'
$src = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
$out = Join-Path $root ('artifacts\processor-20261114\dispatch-72-publication-replay-' + [guid]::NewGuid().ToString('N'))
$consumerOut = Join-Path $root ('artifacts\processor-20261114\dispatch-72-consumer-replay-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
dotnet run --no-build -c Release --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- studio publish-working-word-dispatch --working-source $src --enum-source $enum --git-root 'C:\Users\Yuriy\Desktop\HybridCPU ISE' --manifest (Join-Path $root 'samples\HybridCPU\bindings.v0.2.json') --output $out --source-inventory (Join-Path $inv 'coverage-index-v41-fresh.json') --inventory-report (Join-Path $inv 'semantic-inventory-v2-fresh.json') --source-capture (Join-Path $prepared 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prepared 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $inv 'dependency-index-v4-fresh.json') --msbuild-imports (Join-Path $prepared 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run (Join-Path $root 'artifacts\processor-20261114\dispatch-72-candidate-run-v1') --include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest (Join-Path $out 'studio.project.json') -OutputDirectory $consumerOut
```

Eleven active `Compute` arms remain unsupported after the four-word div/rem candidate slice; see P17 for exact names and source-byte boundary. No stateful CPU top, cycle-level retire/trap/replay verification, or pinned Golden equivalence has been established.

## P17: source-bounded 32-bit word division/remainder candidate (2026-11-14)

This slice is limited to `DIVW`, `DIVUW`, `REMW`, and `REMUW` in the active ISE `ScalarAluOps.Compute`. It does not nominate `DIV`, `DIVU`, `REM`, or `REMU`. Current selected ISE bytes: `ScalarAluOps.cs` SHA-256 `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62`; generated opcode enum SHA-256 `4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6`. The active source is a dirty working tree snapshot; no clean commit equivalence is asserted.

The source closure was checked in the Roslyn reader against the four exact helper bodies and direct `Compute` call edges. HWIR uses a 32-step combinational restoring divider. Signed operations derive magnitudes from low 32-bit two's complement inputs, then apply quotient sign correction or dividend sign correction for remainder. Results are sign-extended from low 32 bits, including `DIVUW` and `REMUW`, matching the captured helpers. Divide-by-zero muxes encode the observed outputs: quotient `0xffff_ffff` before sign extension, remainder equal to the low-word dividend. Signed `INT_MIN / -1` naturally returns low word `0x80000000`; signed remainder returns 0. These contracts come from the selected C# bodies, not from extrapolation to other opcodes.

The Release CLI and focused smoke projects build. Smoke produced a 76-arm partial dispatcher with 71 modules and 70 instances, and 2,639 HWIR nodes / 6,746 edges. The independent source-AST Compute oracle emitted 333,184 vectors; the four newly selected modules were checked against that separately compiled C# oracle on the edge operand Cartesian product and deterministic random inputs. The edge set includes zero divisors, low-word `INT_MIN`, `-1`, unsigned maxima, and high-bit masking cases. Vector output SHA-256: `4659639c707ae5f196b4a3ff87ed879f9493e262d48b5f12997ecb54f4571990`. This is functional candidate evidence, not pinned-Golden equivalence or formal proof. A temporary `%TEMP%` mutation changing `DivideWord` divisor-zero return from `ulong.MaxValue` to `0UL` was rejected by the Roslyn source reader (`Selected word div/rem helper shape changed: DivideWord`; nonzero process exit).

The producer first published structural HWIR snapshot `971b1d4a32b36371a0d945e1ec3c05abfc9f7bce08de151abeb7fc96499f949b` (HWIR SHA-256 `c0059fc00684ae9b78fa5fa92f4d8fe121672fc7a047f6289c6ffe769e169a96`). HierarchicalCirctMlirLowerer emitted MLIR SHA-256 `d0238b8b7d5659d489ec43717e7d06e83bb2bbfb44bb05f184eec30326b6196a`. CIRCT `circt-opt` firtool-1.160.0 (binary SHA-256 `187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e`) emitted `dispatch.sv` SHA-256 `6a6b460e11b686dcb4f320802b42eb33b75b8e6c4aff0f1f7d5a56b7e3f329bb`. Icarus 12.0 (iverilog SHA-256 `a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631`; vvp SHA-256 `e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d`) passed 333,184 rows across the 76 source-selected opcodes, using the six-column source-AST oracle vectors. Each new div/rem opcode received 4,384 checks (boundary Cartesian inputs plus 2,048 deterministic random pairs, each exercised with low and nonzero high opcode bits). The testbench required `supported=1` and exact result equality for every row. VCD SHA-256 `9085b082189733a9adc8c1ca977a5cbb848337f13f2137416c432da49c4f23f5`; vectors SHA-256 `4659639c707ae5f196b4a3ff87ed879f9493e262d48b5f12997ecb54f4571990`. Run receipt is `artifacts/processor-20261114/word-divrem-rtl-v1/receipt.json` (SHA-256 `087ebf99dd7788954e747e50c273dceda156d8eac8bdcf4d077b70aa181097f0`). The producer imported the run evidence into candidate snapshot `d04f853a2245845a9185bc49cc5172bcb93feaae7e9977546a8953c6039ec0e2`; consumer harness passed: 71 modules, 70 instances, 3,202 symbols, 2,374 excerpts, and missing/stale/invalid HWIR refusals. The manifest was opened in the read-only Studio UI. Architecture showed 71 modules, 2,639 nodes and 6,746 edges; all four word DIV/REM modules appeared in its list. The inspector showed captured-source provenance to `YAKSys_Hybrid_CPU.Core.ScalarAluOps.Compute` for the selected dispatch node, but selecting an individual new module and following its excerpt was not completed. Studio reported `NOT RUN`/`STRUCTURAL ONLY`. The Studio manifest remains `candidateOnly`/StructuralOnly; publisher stage records are not promoted to Verified. This is finite candidate RTL simulation against an independently compiled projection of active source, not pinned-Golden equivalence or formal proof.

Reproduction (from `C:\Users\Yuriy\Desktop\CircuitWeave-main`):

```powershell
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore
dotnet build tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-divrem-vectors 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs' 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs' "$env:TEMP\hybridcpu-word-divrem-vectors.txt"
```

Publish with the existing `studio publish-working-word-dispatch` command and the `inventory-refresh-v1` inputs documented immediately above this section, adding `--include-word-divrem true` and `--candidate-run artifacts/processor-20261114/word-divrem-rtl-v1`. The final immutable candidate snapshot is `artifacts/processor-20261114/dispatch-word-divrem-publication-v2/studio.project.json`. The producer-imported candidate receipt contains the external RTL/VCD/vector hashes; altering its `cases` field from 333184 to 333183 was refused with HWC1403 before publication. Machine-readable run hashes are in `artifacts/processor-20261114/word-divrem-rtl-v1/sha256sums.txt`. Current matrix is v36: `artifacts/processor-20261114/stage-matrix-v36.json` (SHA-256 `332095137b6b6d866ed16d66ba574a32cd7ed99996310a455d1f1844800b2f54`). It is based on v35 (SHA-256 `9fda79d556aff9f2108e3e31884ef91c298b4b37156b70cf81be4ecff2572791`), whose inventory provenance is v34 (SHA-256 `dbde3444f0c51e09d66805dbb930e41a9dc787ac6d1c4a5ed8c1b2ccbee4d0cd`); v36 preserves all v34 classifications and member/path associations, and explicitly associates `scalarAluWordDivRemSlice` with `ScalarAluOps.Compute`. `InstructionsEnum` remains dependency-only with no candidate slice association.

Copy the just-generated vector file into the run directory before simulation, then replay RTL using the real published hierarchy, firtool-1.160.0, Icarus, and the existing source-AST testbench:

```powershell
wsl.exe -e bash -lc 'set -euo pipefail; d=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/word-divrem-rtl-v1; b=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin; "$b/circt-opt" --export-verilog "$d/hierarchy.mlir" -o /dev/null > "$d/dispatch.sv"; iverilog -g2012 -s scalar_immediate_dispatch_golden_tb -o "$d/sim.vvp" "$d/dispatch.sv" "$d/divrem_vectors_tb.sv"; cd "$d"; vvp ./sim.vvp +vectors="$d/vectors.txt" +expected_count=333184 +waveform="$d/dispatch.vcd"'
```

After regenerating the vectors, refresh the run input before replaying the simulation:

```powershell
Copy-Item -LiteralPath "$env:TEMP\hybridcpu-word-divrem-vectors.txt" -Destination 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\word-divrem-rtl-v1\vectors.txt' -Force
```

## P18: source-bounded carryless multiply candidate (2026-11-14)

This incremental slice models only the three active `ScalarAluOps.Compute` arms `CLMUL`, `CLMULH`, and `CLMULR`. The selected dirty source bytes remain pinned to ALU SHA-256 `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62` and generated enum SHA-256 `4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6`. The source reader checks exact low/high/reverse/window helper bodies and Roslyn-bound direct calls and enum values. This establishes this captured `Compute` mapping only; upstream frontend instruction legality is not proven.

`BridgeHwirWordDispatch` emits a 64-step combinational polynomial multiply with paired low/high 64-bit accumulators. The outputs select product windows `[63:0]`, `[127:64]`, or `[126:63]`. No clock or state is present. A first simulation exposed missing top-level selection wiring; after wiring the three exact candidate IDs into the partial-dispatch mux, firtool-generated RTL and the source-AST vectors passed. Each selected opcode received 4,384 cases with low and nonzero upper opcode bits, deterministic edge Cartesian operands, and deterministic random operands. Total: 346,336 vectors; vector SHA-256 `ebcfc9bcb231198990df41dbf9c5ab4f785feab327e0a9275b22b64026a0de07`. CIRCT firtool-1.160.0 and Icarus Verilog 12.0 were used. RTL SHA-256 `e5176bb397922da4112717275403266ad95685baeca90c2457e96fe5276463a`, hierarchy MLIR SHA-256 `b18bcf0fdff16702472757a2ad12b45e4f515a8af19d84d18a4e3cec76cfe73c`, and VCD SHA-256 `29bd3544ac1248fbe6fd4235eff7276bc6ed193081f6fe6d7a79d480ca8a2baa` are in `artifacts/processor-20261114/clmul-candidate-v1/receipt.json`. These are finite candidate simulation results, not Golden equivalence, formal proof, ISA legality proof, or `Verified` status.

Producer publication: `artifacts/processor-20261114/dispatch-carryless-publication-v1/studio.project.json`, snapshot digest `33a1973fef6954d28273e1f5fa0583de4cf7bde7b25d3b4257f541a23f69576a`, HWIR SHA-256 `9396ef172199ee6447eee490c75a19b6d7e84e134e20b6b9bf0bb0c9bb59a1c1`, `candidateOnly` / `StructuralOnly`. The read-only Studio source consumer harness passed with 74 modules, 73 instances, 4,994 nodes, 13,367 edges, 3,202 source symbols and 4,720 excerpts. It refused missing, stale and digest-matched-invalid HWIR. Harness output is `artifacts/processor-20261114/dispatch-carryless-consumer-v2/`.

Stage matrix v37 is `artifacts/processor-20261114/stage-matrix-v37.json`, SHA-256 `bd277735d3ee386c0a95a4405af2d54de6db62f5e7879a75b54585fea1cd16a5`. It retains 3,202 symbol rows and prior classifications, associates the new slice with the exact `ScalarAluOps.Compute` member, and marks `InstructionsEnum` as decode-domain dependency-only. The current active `Compute` inventory still has eight unmodeled arms: `DIV`, numeric enum case 45 (`Math.Sqrt`), `MULH`, `MULHU`, `MULHSU`, `DIVU`, `REM`, and `REMU`. The SQRT case remains excluded from the validated instruction decode path; this ALU slice does not nominate or synthesize SQRT hardware. The overall Processor work remains incomplete.

Reproduce vector and MLIR generation from the producer root using the current selected model bytes:

```powershell
$alu = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
dotnet build tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-carryless-vectors $alu $enum "$env:TEMP\hybridcpu-clmul-vectors.txt"
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-carryless-mlir $alu $enum "$env:TEMP\hybridcpu-clmul-hierarchy.mlir"
```

The recorded external RTL replay is:

```powershell
wsl.exe -e bash -lc 'set -euo pipefail; d=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/clmul-candidate-v1; fir=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt; "$fir" --export-verilog "$d/hierarchy.mlir" -o /dev/null > "$d/dispatch.sv"; iverilog -g2012 -s scalar_immediate_dispatch_golden_tb -o "$d/sim.vvp" "$d/dispatch.sv" "$d/carryless_vectors_tb.sv"; cd "$d"; vvp ./sim.vvp +vectors="$d/vectors.txt" +expected_count=346336 +waveform="$d/dispatch.vcd"'
```

Re-publication uses the inventory-refresh-v1 inputs listed under P17, `--include-word-divrem true --include-carryless true`, and `--candidate-run artifacts/processor-20261114/clmul-candidate-v1`. Consumer replay:

```powershell
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/dispatch-carryless-publication-v1/studio.project.json -OutputDirectory artifacts/processor-20261114/dispatch-carryless-consumer-v2
```

## P19: source-bounded high multiply candidate (2026-11-14)

This slice covers the exact active `ScalarAluOps.Compute` inline arms `MULH`, `MULHU`, and `MULHSU` at captured dirty source SHAs ALU `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62` and generated enum `4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6`. Source reader checks the complete normalized expression and Roslyn operation type for signed/signed `Int128`, unsigned/unsigned `UInt128`, and signed/unsigned `Int128` multiplication. It binds enum constants 220, 221 and 222. These checks prove only the captured Compute arms; frontend decode legality remains unproven.

HWIR computes the unsigned product high half from four 32×32 partial products, carries from their middle-word sum, then applies the exact two's-complement high-half correction modulo 2^64 for signed operands. The design is combinational. FIRTool 1.160.0 lowered the validated hierarchy and Icarus 12.0 passed 359,488 source-AST oracle vectors (4,384 per selected arm), including deterministic full-width boundary Cartesian pairs, random pairs covering all sign-bit combinations, and upper opcode bits. Vectors SHA-256 `3adbdfe0c002e0aa411bd2fd79c4b9a76b52b8467585d5c0998b15c80f2a2f65`; hierarchy MLIR SHA-256 `9d4a113bb70bf855797436e1cd9f2ae6c727491c05616e6927f1043349b491d3`; RTL SHA-256 `f344577d9651093faa0d7b5a9385cdb2c31c24de94f5797734e9c0192318e0fc`; waveform SHA-256 `e5e6749144b51165e222d5e8fc287d9c08ed2bdad38e3a177ccbbd453d566de1`. Receipt is `artifacts/processor-20261114/highmul-candidate-v1/receipt.json` (SHA-256 `31abb4077b0077266c82cc947aaa1e1dc1fc6a92642d38f1e58f705c5bad24e9`). The producer imports source-bound, checksummed run evidence; it does not claim it executed these tools.

Candidate publication: `artifacts/processor-20261114/dispatch-highmul-publication-v2/studio.project.json`, snapshot digest `9fd9d7bba491ec30aefd8ffff25c95276e2361ac7bae42b4c4505d6d4bb281e8`, HWIR SHA-256 `7f003c3177be918f6f8f8629ccf4e1584965f9e0ba27ba46d6f894794847603d`. The consumer harness passed with 77 modules, 76 instances, 5,156 nodes, 13,739 edges, 3,202 source symbols and 4,738 captured excerpts. Missing, stale and digest-matched-invalid HWIR were refused. This is `candidateOnly` / `StructuralOnly`, not Golden equivalence, formal proof or `Verified`.

The producer's bounded candidate-vector input allowance is 36 MiB only when `--include-high-multiply true` is selected (other candidate modes retain 32 MiB); the 34,151,360-byte vector payload is still bounded and receipt case-count/hash checked before import.

Reproduce the source oracle and MLIR from the producer root:

```powershell
$alu = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
dotnet build tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-highmul-vectors $alu $enum "$env:TEMP\hybridcpu-highmul-vectors.txt"
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-highmul-mlir $alu $enum 'C:\Users\Yuriy\Desktop\CircuitWeave-main\artifacts\processor-20261114\highmul-candidate-v1\hierarchy.mlir'
```

RTL replay and consumer harness:

```powershell
wsl.exe -e bash -lc 'set -euo pipefail; d=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/highmul-candidate-v1; fir=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt; "$fir" --export-verilog "$d/hierarchy.mlir" -o /dev/null > "$d/dispatch.sv"; iverilog -g2012 -s scalar_immediate_dispatch_golden_tb -o "$d/sim.vvp" "$d/dispatch.sv" /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/clmul-candidate-v1/carryless_vectors_tb.sv; cd "$d"; vvp ./sim.vvp +vectors="$d/vectors.txt" +expected_count=359488 +waveform="$d/dispatch.vcd"'
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/dispatch-highmul-publication-v2/studio.project.json -OutputDirectory artifacts/processor-20261114/dispatch-highmul-consumer-v1
```

Stage matrix v38 is `artifacts/processor-20261114/stage-matrix-v38.json`, SHA-256 `07a830c79940b3e056f30f11d3090c5157cfbbdd88f33136e41aa827e7374c4b`. It retains 3,202 symbol rows, associates this bounded slice with exact `ScalarAluOps.Compute` member ID, and marks `InstructionsEnum` dependency-only. Five active Compute arms remain unmapped: `DIV`, `DIVU`, `REM`, `REMU`, and raw enum 45 (`Math.Sqrt`). Whole Processor integration remains incomplete.
## P20: source-bounded wide DIV/DIVU/REMU candidate (2026-11-14)

This candidate is intentionally limited to the active inline `ScalarAluOps.Compute` arms `DIV`, `DIVU`, and `REMU`. It captures the dirty ISE source bytes (ALU SHA-256 `83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62`; generated opcode enum SHA-256 `4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6`). Source reader validates expressions, Roslyn operation bindings, and opcode constants. Semantics are exact to this source: `DIV` is unsigned division with zero divisor => 0; `DIVU` is unsigned division with zero divisor => `ulong.MaxValue`; `REMU` is unsigned remainder with zero divisor => dividend. The separate `REM` arm is omitted. Signed `long.MinValue % -1` throws `OverflowException`; `MicroOp.ExecuteScalarOp` invokes `Compute` directly without a local catch, and no source-defined hardware trap mapping has been established. This method-level observation does not prove whole-CPU trap behavior. Raw opcode 45 / `Math.Sqrt` remains decode-excluded inventory.

HWIR implements a combinational 64-step restoring unsigned divider with an implicit 65th remainder carry and opcode-specific zero-divisor results. No clock or state is introduced. An independently constructed source-AST oracle generated 372,640 rows: 4,384 for each of the three arms, including zero divisors, extreme unsigned values, deterministic random full-width pairs, opcode upper-bit variants, and signed-bit patterns. CIRCT firtool 1.160.0 generated RTL; Icarus 12.0 passed all 372,640 vectors. The vectors SHA-256 is `b31a1218fd6f1629c434487d79205103dcc8b7e7b99e84070c3d402bbef02fcb`; MLIR SHA-256 `d312402f8aaf7a708a72d7c1e9749bcfcf838cfdf6cedd8b683af776a36e4a2d`; RTL SHA-256 `8f705a6e5adaa9dbe186f7a2ac9bfcd9ee4d07618cc3e9a7f16dd80e1dd2fe7e`; VCD SHA-256 `765dd56ebfefc7d368f22df72dc61a32cd0049f006f6d85f50ca81483e09a912`. The source-bound candidate receipt is `artifacts/processor-20261114/widedivrem-candidate-v1/receipt.json`; receipt SHA-256 `085e0d8295c11900fcad904a792ebff9e2459fb9fa39b02115200d97830cbc3f`.

Publication is `artifacts/processor-20261114/dispatch-widedivrem-publication-v1/studio.project.json`, snapshot digest `899b66d71484543dc0f5f14cdd90fb8f268fb454023e773f5ad82be481bc9e6e`. The read-only Studio source consumer harness passed: 80 modules, 79 instances, 8,090 nodes, 22,100 edges, 3,202 source symbols and 4,756 excerpts; missing, stale-SHA and digest-matched-invalid HWIR were refused. This remains `candidateOnly` / `StructuralOnly`; no interactive UI, frontend legality, Golden equivalence, or `Verified` result is claimed.

The publication snapshot aggregate cap is now 128 MiB, raised only to admit the real provenance bundle; per supplemental file cap remains 32 MiB. `StudioPublication.Smoke` rejects a five-file 130 MiB aggregate and a single 33 MiB file, while passing ordinary publication checks. Thus the raised bound is explicitly tested in addition to the unchanged per-file bound.

Reproduce source vectors and HWIR (from the CircuitWeave producer root):

```powershell
$alu = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
dotnet build tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-widedivrem-vectors $alu $enum artifacts/processor-20261114/widedivrem-candidate-v1/vectors.txt
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-widedivrem-mlir $alu $enum artifacts/processor-20261114/widedivrem-candidate-v1/hierarchy.mlir
dotnet run -c Release --project tests/CircuitWeave.StudioPublication.Smoke/CircuitWeave.StudioPublication.Smoke.csproj
```

RTL replay and consumer harness:

```powershell
wsl.exe -e bash -lc 'set -euo pipefail; d=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/widedivrem-candidate-v1; fir=/mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt; "$fir" --export-verilog "$d/hierarchy.mlir" -o /dev/null > "$d/dispatch.sv"; iverilog -g2012 -s scalar_immediate_dispatch_golden_tb -o "$d/sim.vvp" "$d/dispatch.sv" /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/clmul-candidate-v1/carryless_vectors_tb.sv; cd "$d"; vvp ./sim.vvp +vectors="$d/vectors.txt" +expected_count=372640 +waveform="$d/dispatch.vcd"'
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/dispatch-widedivrem-publication-v1/studio.project.json -OutputDirectory artifacts/processor-20261114/dispatch-widedivrem-consumer-v1
```

Stage matrix v39 is `artifacts/processor-20261114/stage-matrix-v39.json` (SHA-256 `915de6e45a105b8ef1f540a4015f8c871c391e0e5e920db47c00e3e0df5c5d66`) and preserves all 3,202 inventory rows. It associates the bounded arms with the exact `ScalarAluOps.Compute` member ID. Remaining Compute operations in this neighborhood include the deliberately deferred `REM` and decode-excluded raw enum 45. Whole Processor integration remains incomplete.


The publication can be replayed with the same fresh inventory inputs (choose a new empty output folder):

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
$inv = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1'
$prepared = Join-Path $inv 'prepared-v1'
$src = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
$out = Join-Path $root ('artifacts\processor-20261114\dispatch-widedivrem-replay-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $out | Out-Null
dotnet run --no-build -c Release --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- studio publish-working-word-dispatch --working-source $src --enum-source $enum --git-root 'C:\Users\Yuriy\Desktop\HybridCPU ISE' --manifest (Join-Path $root 'samples\HybridCPU\bindings.v0.2.json') --output $out --source-inventory (Join-Path $inv 'coverage-index-v41-fresh.json') --inventory-report (Join-Path $inv 'semantic-inventory-v2-fresh.json') --source-capture (Join-Path $prepared 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prepared 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $inv 'dependency-index-v4-fresh.json') --msbuild-imports (Join-Path $prepared 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run (Join-Path $root 'artifacts\processor-20261114\widedivrem-candidate-v1') --include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true --include-word-divrem true --include-carryless true --include-high-multiply true --include-wide-divrem true
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest (Join-Path $out 'studio.project.json') -OutputDirectory (Join-Path $root ('artifacts\processor-20261114\dispatch-widedivrem-consumer-replay-' + [guid]::NewGuid().ToString('N')))
```

## P21: scheduler cycle-counter candidate publication (2026-11-14)

The previously inventoried `GlobalCycleCounter` state candidate is now published from the exact current capture. The named field member association remains `F:YAKSys_Hybrid_CPU.Core.MicroOpScheduler.GlobalCycleCounter`; the method guard is source provenance, not a claim that the entire scheduler method is elaborated. The modeling contract is a rising abstract `call_clock` for each `PackBundleIntraCoreSmt` invocation attempt. Enable is `bundle_present && bundle_count == 8`; the 64-bit field initializer is zero and source has no runtime reset. This call event is an explicit abstraction. Physical Processor clock mapping and target power-up initialization remain unqualified.

The candidate keeps only the counter register and shape guard. It omits TDM/`forceTdm` consumers, credit/fairness, complete scheduler state, CPU top and retire/replay. Source and project capture are checked before and after publish. The existing Icarus evidence is receipt-pinned: 1,028 attempts, 736 accepted increments, 11 post-increment TDM boundary hits, final count 736; source projection has 32,768 vectors with wraparound and invalid-shape holds. No waveform was produced, so none is published. Producer RTL emission is `NotRun`; the checksummed external RTL is attached as a candidate artifact. Studio reports `StructuralOnly` and no hardware proof.

Publication: `artifacts/processor-20261114/scheduler-cycle-counter-publication-v1/studio.project.json`, snapshot digest `1fd99e07ff6c0e30fb11826039b1816f43f3eb1347483f7a71ce0891f1b9b799`. HWIR canonical digest `45fca71ba5306cf8baba14a2499954d65cfef5ccb4e145e381b4a3966bda64dc`; published HWIR preview artifact SHA-256 `ce34f8c07ea87d12908041c26d9dadb074c9bbbfd1ffd68797f6ba6522897ddb`; canonical HWIR artifact SHA-256 `3df954d40d933d80b9cdfc9bf51b8998c2b68e3fe17e71dba171ecc076b3998e`. Imported RTL SHA-256 `8bad37fab7d92a2c275507b3c70ad48d5171cce6cb569b7da0aabac06add9797`; vectors SHA-256 `3a8e9d43de43202d8a3e18772422b825f62d4caf1f12a643407bb9ced7dc9643`; receipt SHA-256 `056244a18d2fd440205b74010159c68d0d86df5d9401bc05b5e22571bb44ccf4`. The read-only Studio source consumer passed: 1 module, 0 instances, 12 nodes, 19 edges, 3,202 symbols, 8 excerpts; missing, stale and digest-matched-invalid HWIR were refused. The manifest was also opened in the Studio UI: Architecture showed the one-module counter design (12 nodes, 19 edges), and the selected inspector showed captured source origin `HybridCPU_ISE/CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs:33` with the UI marking the source association unverified. There are no retire traces in this snapshot. Trust remains `StructuralOnly`, `candidateOnly`, not `Verified`.

Stage matrix v40 is `artifacts/processor-20261114/stage-matrix-v40.json`; it preserves 3,202 inventory rows from v39 and records the publication, canonical/preview HWIR hashes, external simulation artifacts, and exact field member association. Matrix SHA-256: `76a65124c09a60007b13a097c5eb7452049bea980f5b266a49fd707b497a9d29`.

Reproduce publication and consumer import from the CircuitWeave producer root using the `inventory-refresh-v1` inputs described in P17/P18:

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
$ise = 'C:\Users\Yuriy\Desktop\HybridCPU ISE'
$inv = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1'
$prepared = Join-Path $inv 'prepared-v1'
$out = Join-Path $root 'artifacts\processor-20261114\scheduler-cycle-counter-publication-v1'
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore
dotnet run --no-build -c Release --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- studio publish-scheduler-cycle-counter --git-root $ise --output $out --source-inventory (Join-Path $inv 'coverage-index-v41-fresh.json') --inventory-report (Join-Path $inv 'semantic-inventory-v2-fresh.json') --source-capture (Join-Path $prepared 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prepared 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $inv 'dependency-index-v4-fresh.json') --msbuild-imports (Join-Path $prepared 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run (Join-Path $root 'artifacts\processor-20261114\scheduler-cycle-counter-run-v1')
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/scheduler-cycle-counter-publication-v1/studio.project.json -OutputDirectory artifacts/processor-20261114/scheduler-cycle-counter-consumer-v1
```

A passing abstract counter simulation does not demonstrate that the software invocation edge is the Processor clock. The publication is an isolated sequential candidate; full scheduler and Processor integration remain open.


## P22: signed REM fatal sideband candidate (2026-11-14)

The new opt-in signed remainder mode extends the preceding word-dispatch selection with active `ScalarAluOps.Compute` arm `REM` (opcode 224). The reader accepts only the normalized source expression `op2 != 0 ? (ulong)((long)op1 % (long)op2) : op1`, bound to the current captured source and enum. Ordinary inputs compute signed remainder; divisor zero returns the dividend. CLR throws `OverflowException` for `long.MinValue % -1`, so the leaf exposes `fatal_valid` and `fatal_code`: only `(op1, op2) = (0x8000000000000000, 0xffffffffffffffff)` asserts fatal and code 7 (`UnknownException` in the verified caller projection). The caller catches a generic exception, classifies `FatalInvariantViolation`, fail-closes single-lane execute, then wraps `InvalidInternalOp`; this is not an architectural trap. No pipeline fatal bridge, flush, trap, or retire mapping is modeled. No localized/runtime exception text is published. This remains candidate-only and StructuralOnly.

The independently compiled source-AST oracle emitted 377,024 rows in the eight-field schema `opcode32 op1 op2 immediate instructionPc result fatal_valid fatal_code`. CIRCT firtool 1.160.0 emitted the 81-module candidate hierarchy; Icarus 12.0 passed all rows. The exceptional operand pair is observed twice because the dispatch truncates `uint` opcodes to `ushort`, so both `0x000000e0` and `0x123400e0` select REM. The testbench asserts both rows have `fatal_valid=1`, code 7, and all other rows have zero sideband. Hashes: RTL `44f5777ef196a2986c5c816e9626600e6b73012fb09d9565868a2595e655cb0c`; MLIR `fd4206b16ccfed131ba507ece47344d7f963eb460b02a9d59c8d295a2b961c05`; vectors `6a49271514ab7fb0df3fcca002d01a9e348c5b30d7e010b81a69ff409bca9b30`; VCD `cdbb60e18ff1e85b036bc94f563218a06e1e6a377e95f4ca7a687434a43d84b7`; receipt `d6e3a2657a5fcb8976181d9dfeaa758b42288049f0a0a272ce3073a00551594f`.

Publication is `artifacts/processor-20261114/dispatch-signedrem-publication-v1/studio.project.json`, snapshot `95c6d87c97403617105285d757155caf0256147942064f5872ab41cdb082747d`, HWIR canonical SHA `4121a0745980a80fd0639ef78f08d93d6853309cc23ecbf559c3bda0dc8cece2`. Consumer source harness PASS: 81 modules, 80 instances, 8,911 nodes, 24,464 edges, 3,202 symbols and 4,769 captured excerpts; missing, stale and digest-matched-invalid HWIR were refused. No retire trace documents/events were present. The consumer reported StructuralOnly and no hardware equivalence.

Studio remains read-only. Its current source consumer imports hierarchy and provenance, but `HwirGraphImport` does not expose clock/enable/nextValue as visual relations. `StudioWorkspaceLoader` skips VCD timeline previews above 16 MiB and RTL previews above 1,000,000 bytes. This candidate's VCD is 21,507,509 bytes, so its waveform timeline exceeds that preview limit. Its RTL is 656,864 bytes and remains below the size limit. Both artifacts are attached in the immutable snapshot and manifest. This is a consumer preview constraint, not a producer or HWIR validation failure.

The v40 scheduler counter receipt remains byte-for-byte frozen. Its phrase “No Studio publication or consumer run for this new RTL candidate” describes the evidence state when that receipt was created; later publication, source consumer, and Studio UI inspection are documented in P21 above. The receipt was not rewritten after those later actions.

Stage matrix v41 is `artifacts/processor-20261114/stage-matrix-v41.json`, SHA-256 `05f45ba94c166dd0af37a4c3c1a937ad4b1cd1fdccdeca365b69121445a2016c`. It binds `M:YAKSys_Hybrid_CPU.Core.ScalarAluOps.Compute(System.UInt32,System.UInt64,System.UInt64,System.UInt64,System.UInt64)` at `ScalarAluOps.cs:341:29`, with the REM arm at line 398. It preserves all 3,202 prior inventory rows, records the exact Compute association and publication, and keeps the non-trap limitation explicit.

Reproduce from the CircuitWeave producer root:

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
$run = Join-Path $root 'artifacts\processor-20261114\rem-candidate-v2'
$alu = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\CloseToHSL\Core\Execution\Scalar\ALU\ScalarAluOps.cs'
$enum = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\NonRTL\Arch\Generated\GeneratedIsaOpcodeValues.g.cs'
dotnet build tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -c Release --no-restore
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-signedrem-vectors $alu $enum (Join-Path $run 'vectors.txt')
dotnet run --no-build -c Release --project tests/CircuitWeave.Golden.AddWord.Smoke/CircuitWeave.Golden.AddWord.Smoke.csproj -- --dispatch-signedrem-mlir $alu $enum (Join-Path $run 'hierarchy.mlir')
wsl.exe -e bash (Join-Path $run 'export.sh')
wsl.exe -e bash (Join-Path $run 'simulate.sh')
& (Join-Path $run 'create-receipt.ps1') -RunDirectory $run -AluSource $alu -EnumSource $enum
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore
$inv = Join-Path $root 'artifacts\processor-20261114\inventory-refresh-v1'
$prep = Join-Path $inv 'prepared-v1'
$out = Join-Path $root 'artifacts\processor-20261114\dispatch-signedrem-publication-v1'
New-Item -ItemType Directory -Path $out | Out-Null
dotnet run --no-build -c Release --project src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -- studio publish-working-word-dispatch --working-source $alu --enum-source $enum --git-root 'C:\Users\Yuriy\Desktop\HybridCPU ISE' --manifest (Join-Path $root 'samples\HybridCPU\bindings.v0.2.json') --output $out --source-inventory (Join-Path $inv 'coverage-index-v41-fresh.json') --inventory-report (Join-Path $inv 'semantic-inventory-v2-fresh.json') --source-capture (Join-Path $prep 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prep 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $inv 'dependency-index-v4-fresh.json') --msbuild-imports (Join-Path $prep 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run $run --include-direct true --include-shifts true --include-extensions true --include-narrow true --include-address true --include-logic true --include-immediate true --include-word-divrem true --include-carryless true --include-high-multiply true --include-wide-divrem true --include-signed-rem true
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest (Join-Path $out 'studio.project.json') -OutputDirectory (Join-Path $root 'artifacts\processor-20261114\dispatch-signedrem-consumer-v2')
```


## P23: pipeline-step gate composed with memory logical event (2026-11-14)

The selected dirty ISE working tree is HEAD `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`; the exact selected source bytes are SHA-256 `6d7a0d7b72f2594701dd49bedb6a5a6d0eb500ea19091d1024c1d98cb556d551` (`MemoryCycleController.cs`), `5d8135c290565068cfabe9ecaecfa31d73a4a66aad134ab64877fb31be7101f7` (`PhysicalMemoryBankBinding.cs`), and `672e9d2523dd04068dc63650a7f52a7df67a904abe57c5639abb3b8b89d2317e` (`CPU_Core.PipelineExecution.StageFlow.cs`). In `ExecuteUnparkedPipelineCycle`, the source first returns when `!pipeCtrl.Enabled`, then increments `pipeCtrl.CycleCount`, calls `AdvanceCoreObservedPlatformEdge`, refreshes memory progress, runs writeback/memory, and only then resolves/checks hazard stall. Therefore an already-admitted invocation with `Enabled=false` produces no logical edge; an enabled invocation that later stalls has already advanced the controller edge. No stall signal was moved ahead of or substituted for the source enable gate.

The new HWIR slice `pipeline_memory_logical_step` source-binds the exact token order and composes the enable gate with the prior explicit scalar-load logical-event model. It is a combinational, abstract call-step candidate for one already-admitted `CPU_Core` invocation. Response success/data remain environment inputs. Secure admission, shared-core `ConditionalWeakTable` dedup/rebase, physical clock/reset/power-up, physical RAM ports/latency/arbitration/collisions, architectural retire/trap/flush/replay, CPU top, and Golden equivalence remain unmodeled. No physical temporal contract is inferred.

CIRCT firtool 1.160.0 plus Icarus 12.0 passed 400 independently generated transition vectors. Assertions cover disabled holds (207 vectors), enabled post-edge-stall advances (28 vectors), and logical read completion at the second enabled controller edge (one directed assertion). RTL SHA-256 `8591e1101a0890e006d450aeb16362feb123103f7419af0485d41835ca5195ec`; MLIR `1bcc46d67b489f325f81d17d0e3b1551d8f6f867578acd47a5f6e32a2254c9a3`; vectors `87c4387cf6071c03f4b403fb6c75064329120835af882dfbb9c4814aebbd2dc3`; run receipt `23189262492d3e54f4b1b0b34fb5aa1ec02d4d369d8436caae13cedea21275f1`. No waveform was produced.

The immutable publication is `artifacts/processor-20261114/memory-pipeline-step-publication-v1/studio.project.json`, snapshot `8605c4bcb0fe1d40c16a44730fecece2812bce273badfb4b2c261fdf0006eb4b`, status candidateOnly/StructuralOnly. Current-source read-only Studio consumer API passed: 3 modules, 2 instances, 1,720 graph nodes, 4,490 edges, 3,202 source symbols and 1,112 excerpts; it refused missing, stale and invalid HWIR. Interactive read-only Studio also opened this manifest: title StructuralOnly, hierarchy 3 modules with nodes 1–75 of 1,720, `pipeline_step_gate` inspector origin `ExecuteUnparkedPipelineCycle` at the selected ISE base HEAD, and all 13 artifacts in the inspector catalog. Verification showed NOT RUN / NO PROOF. The Source Map tab opened but the selected excerpt was not visibly verified. The Waveform pane retained the previous dispatch-addiw VCD path/SHA despite this publication having no VCD; this is a Studio stale-viewer-state blocker and Studio remains read-only. Consumer result: `artifacts/processor-20261114/memory-pipeline-step-consumer-v1/consumer-result.json`.

The exact selected Debug Csc closure is now separately attested in `artifacts/processor-20261114/exact-target-compilation-v1/evidence-index.json` (SHA-256 `4b30ea054117a43d0dde50d01262c04fdd0bd2b5afcf01a9385322d6b4a1b2e3`): SDK 11.0.100, MSBuild 18.12.2.53018, TRACE/TESTING/DEBUG, 181 Csc references, 108 warnings/0 errors, 151 packaged outputs revalidated, and zero watched writes to ISE/Compilers source trees. This is a Debug build fact, not a hardware correctness claim.

Stage matrix v42 is `artifacts/processor-20261114/stage-matrix-v42.json`, SHA-256 `8450a56272c16fca03b82a219069a2c2e845f844f0cac3a0aa107578b3a5efc0`; all 3,202 inventory rows from v41 are preserved. Open Processor, scheduler-state, fourth-rank, state temporal, CPU pipeline/retire/trap/replay, and CSR storage blockers remain. Overall integration is incomplete and no artifact is `Verified`.

Reproduce the RTL simulation and consumer import from CircuitWeave root:

```powershell
$root = 'C:\Users\Yuriy\Desktop\CircuitWeave-main'
wsl.exe -e bash -lc 'bash /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.HybridCPU.MemoryLogicalEvent.Smoke/Run-PipelineStepRtl.sh /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/memory-pipeline-step-candidate-v1 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt'
pwsh -NoProfile -File tests/CircuitWeave.StudioConsumer.Local/Run.ps1 -StudioRoot C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main -Manifest artifacts/processor-20261114/memory-pipeline-step-publication-v1/studio.project.json -OutputDirectory artifacts/processor-20261114/memory-pipeline-step-consumer-v1
```


### P23 UI evidence correction: stage matrix v43

Interactive read-only Studio WinUI did open the pipeline-step manifest. Stage matrix v42 remains unchanged; immutable v43 records the observed 3-module hierarchy (1–75 of 1,720 nodes), `pipeline_step_gate` inspector source origin, 13 artifact entries, StructuralOnly and NOT RUN / NO PROOF. Source Map opened without a visibly verified excerpt. The Waveform pane retained a stale prior dispatch-addiw VCD path/SHA although this manifest contains no VCD. This Studio UI state issue is recorded without changing Studio. Stage matrix v43: `artifacts/processor-20261114/stage-matrix-v43.json`, SHA-256 `5d9542ecab0091634898f4fc08b81aec1989b91c46de6b804a2540fb7c1d5d98`. Coverage points to v43.


## P24: four-attempt SMT outer-gate refresh projection (2026-11-14)

The selected dirty ISE tree remains at HEAD `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`. A new producer-only source projection binds four active files and eight exact scheduler/occupancy helper IDs. The machine-readable receipt is `artifacts/scheduler-outer-gate-refresh/source-projection-receipt.json`; it pins exact source bytes and the generated HWIR, MLIR, RTL and vector artifacts. Four attempts share projected VT outstanding-memory capacity, aggregate/read/write issue budgets, packed per-bank consumption and bundle-local duplicate-store state. Accept/reject and memory class, candidate order, initial occupancy, bank-pending, legality and lane decisions are explicit inputs. The projection refreshes its modeled gates as commits update those projected resources.

Release build of `tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke.csproj` passed with zero warnings/errors. HWIR validation passed; CIRCT firtool 1.160.0 emitted RTL; Icarus/VVP passed all 521 oracle vectors (`PASS 521 four-attempt outer-gate state vectors`). A temporary mutated copy of `MicroOpScheduler.Admission.cs` was refused before projection because its pinned SHA changed. No waveform was produced.

This is a bounded combinational candidate, not the full `PackBundleIntraCoreSmt` or a Processor implementation. Replay-certificate legality, per-attempt `IsBankPendingForVT`, ranking/order, class/lane admission/materialization and initial external state remain open. There is no scheduler clock/reset/stall/replay state, fourth-rank decision, physical memory timing or Golden equivalence. The v44 note captured the state before publication; P25 below records the later Studio publication and checks. The outer-gate RTL remains a single combinational candidate, and class-admission/template behavior is a separate 264-case reference model rather than RTL. Full integration remains incomplete and no artifact is `Verified`.

Reproduce from the producer root with the active ISE bytes:

```powershell
$ise = 'C:/Users/Yuriy/Desktop/HybridCPU ISE/HybridCPU_ISE'
$run = 'artifacts/scheduler-outer-gate-refresh'
dotnet build tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke.csproj -c Release -v:q
dotnet run -c Release --project tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke.csproj -- (Join-Path $ise 'CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs') (Join-Path $ise 'CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs') (Join-Path $ise 'CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs') (Join-Path $ise 'CloseToHSL/Core/Memory/IHardwareOccupancyInput.cs') $run 1bfe41a49cf11c80fa6c6aee87accb54b78b331f
wsl.exe -e bash -lc 'cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/scheduler-outer-gate-refresh && iverilog -g2012 -o sim.vvp design.sv scheduler-outer-gate-refresh.tb.sv && vvp sim.vvp +vectors=scheduler-outer-gate-vectors.hex'
```


## P25: scheduler publication, class-admission reference, and Golden source audit (2026-11-14)

The source-bounded four-attempt scheduler candidate is now published through the dedicated producer CLI command `studio publish-scheduler-outer-gate-refresh`. The publisher reconstructs canonical HWIR, round-trips it byte-identically, validates it through `FailClosedHardwareIrValidator`, checks active source hashes against the Debug source capture, verifies the CIRCT/RTL/vector receipts, attaches the full source inventory/dependencies/captured sources, and publishes immutable StructuralOnly artifacts. Manifest: `artifacts/scheduler-outer-gate-refresh-publication-v1/studio.project.json` (SHA-256 `907507c6ef4cd14317215e102e323ad59d74ef94ffd7acd6ee2ceaffb264feac`); snapshot digest `cece490a52b1f2623bc8e4d2dd75f63c2bf69aa2202178f3149253cf26816d17`; canonical HWIR `78e55c7b258332de54ab2c13533d69bbcd9ae14b9ad6ab6bf92b13c4a7ca1c2d`; clean RTL SHA-256 `68eb51721ff9598dc97550c635071cdeae6d6e16649bcad4f44cef9e65d5a271`. The CLI records HWIR validation, CIRCT emission, and the 521-vector Icarus run as completed for this bounded candidate only; evidence promotion remains NotRun.

The Studio consumer built from the read-only Studio source copy and passed: 1 module, 0 instances, 2,010 graph nodes, 5,587 edges, 3,202 source symbols, 1,856 captured excerpts; it refused missing, stale and digest-matched-invalid HWIR. The interactive read-only Studio opened the same manifest as StructuralOnly / NOT RUN / NO PROOF, showed the one-module hierarchy, paged nodes 1–75 to 76–150 of 2,010, and paged source mappings 1–100 to 101–200 of 1,856. The selected module showed the captured `MicroOpScheduler.SMT.cs` snapshot excerpt; source-to-RTL association remains unverified. The 21 publication artifacts showed SHA-matched integrity status. An unoriginated output port was explicitly unmapped. No retire-trace document/events were present.

The candidate generator now also emits a separate C# class-admission/template transition reference over 264 cases. It models six class counters, lane-6 DMA/MatrixTile and lane-7 Branch/System aliases, replay/domain/template compatibility, A1 fast-budget consumption before later legality/outer/lane rejection, and commit-only live occupancy changes. Directed assertions passed for failed legality consuming template budget, accepted injection exhausting capacity, alias collisions, unclassified bypass and typed-slot-disabled legacy behavior. This reference model is **not composed into the published HWIR/RTL**; `SMT_TYPED_CLASS_ADMISSION_NOT_COMPOSED` remains open. The RTL's `class_capacity_ok`, legality, lane and bank-pending signals remain explicit inputs. The full scheduler and Processor are not implemented.

The pinned Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` was fetched to TEMP and its Git object verified. Exact byte comparison covers the seven distinct scheduler/class-capacity source dependencies in `artifacts/processor-20261114/golden-scheduler-source-comparison-6946ccab.json` (SHA-256 `0355afc5b761588c04e2fcb1a8926e1599e9faefc766a4554ba48d1a5c29d98f`): three files are byte-identical and four differ. This is source comparison only; no C# behavior, RTL, or Processor equivalence is inferred. Active dirty ISE HEAD remains `1bfe41a49cf11c80fa6c6aee87accb54b78b331f`; the tree has local changes.

The publication smoke `tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/PublishCandidate.ps1` passed the positive publication case plus refusal cases for missing artifact, stale artifact, digest-matched-invalid candidate HWIR, and publication into protected ISE. Earlier direct negative runs also confirmed stale simulation receipt mismatch is refused. The exact target Debug Csc build remains the only independently attested ISE compilation; the Rf102 test was not run because recursive output/restore paths for four referenced projects still resolved to source-tree `obj/bin` paths and a fully isolated build could not be proven.

Stage matrix v48 `artifacts/processor-20261114/stage-matrix-v48.json`, SHA-256 `4c65e5b504fb3c3a954d024b8e700fd3ff42f3073e343a0225ae3a635cbae69a`, preserves all 3,202 symbol rows and carries the updated scheduler candidate, source-pinned class/template/lane reference, publication, consumer, Golden-source, and diagnostic evidence. Remaining blockers include unbound source replay legality and per-attempt bank-pending refresh, ranking/fourth-rank contract, class/lane RTL composition, scheduler temporal state, physical memory timing, CSR storage, CPU pipeline/retire/trap/replay, and CPU top. No RTL waveform was produced; no artifact is `Verified`.

Reproduce the candidate, publication, and current Studio source consumer from the producer root:

```powershell
$root = 'C:/Users/Yuriy/Desktop/CircuitWeave-main'
$ise = 'C:/Users/Yuriy/Desktop/HybridCPU ISE'
$run = Join-Path $root 'artifacts/scheduler-outer-gate-refresh-lanes'
$inv = Join-Path $root 'artifacts/processor-20261114/inventory-refresh-v1'
$prep = Join-Path $inv 'prepared-v1'
dotnet build (Join-Path $root 'tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke.csproj') -c Release -v:q
$iseProject = Join-Path $ise 'HybridCPU_ISE'
$smt = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/Smt/MicroOpScheduler.SMT.cs'
$admission = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/Admission/MicroOpScheduler.Admission.cs'
$scheduler = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/MicroOpScheduler.cs'
$occupancy = Join-Path $iseProject 'CloseToHSL/Core/Memory/IHardwareOccupancyInput.cs'
$slotDefinitions = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/SlotLegality/SlotClassDefinitions.cs'
$slotCapacity = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/SlotLegality/SlotClassCapacity.cs'
$replaySubstrate = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Certificates/ReplayPhaseSubstrate.cs'
$laneChooser = Join-Path $iseProject 'CloseToHSL/Core/Pipeline/Scheduling/LaneChoice/DeterministicLaneChooser.cs'
dotnet run -c Release --project (Join-Path $root 'tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke.csproj') -- $smt $admission $scheduler $occupancy $run 1bfe41a49cf11c80fa6c6aee87accb54b78b331f $slotDefinitions $slotCapacity $replaySubstrate $scheduler $admission $smt $laneChooser
pwsh -NoProfile -File (Join-Path $root 'tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/PublishCandidate.ps1') -ProducerRoot $root -IseRoot $ise -CandidateRun $run
$publishOut = Join-Path $root 'artifacts/scheduler-outer-gate-refresh-publication-vNext'
New-Item -ItemType Directory -Force -Path $publishOut | Out-Null
dotnet run --no-build -c Release --project (Join-Path $root 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj') -- studio publish-scheduler-outer-gate-refresh --git-root $ise --output $publishOut --source-inventory (Join-Path $inv 'coverage-index-v41-fresh.json') --inventory-report (Join-Path $inv 'semantic-inventory-v2-fresh.json') --source-capture (Join-Path $prep 'hybridcpu-debug-source-bytes-v3.json') --project-graph (Join-Path $prep 'hybridcpu-debug-project-graph-v3.json') --dependency-index (Join-Path $inv 'dependency-index-v4-fresh.json') --msbuild-imports (Join-Path $prep 'hybridcpu-debug-msbuild-import-graph-v1.json') --candidate-run $run
$consumerOut = Join-Path $root 'artifacts/scheduler-outer-gate-refresh-consumer-vNext'
pwsh -NoProfile -File (Join-Path $root 'tests/CircuitWeave.StudioConsumer.Local/Run.ps1') -StudioRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main' -Manifest (Join-Path $publishOut 'studio.project.json') -OutputDirectory $consumerOut
```

## P26: source-pinned lane transition model (2026-11-14)

The separate class-admission oracle now includes the active W=8 lane-selection rules. Across 264 deterministic scenarios and four ordered attempts, it models HardPinned range/occupancy/permitted-mask checks; ClassFlexible class-mask intersection; opportunistic stable-donor restriction; replay reuse of an available previous lane; lowest-free fallback; and lane occupancy updates only after all modeled admission gates pass. Directed cases cover exact lane 5 hard pin, replay-hint reuse of lane 3, stable-donor restriction to lane 1, the DMA/MatrixTile lane-6 conflict, and the Branch/System lane-7 capacity alias. Active source hashes include `DeterministicLaneChooser.cs` (`7bb9602c10dc8dde50793cbe0c2f49f8cda7dd4779ba3f7757446be5894a4f28`); generator source guards check this chooser and the active `TryMaterializeLane` flow.

This remains a source-pinned C# reference model. It is not composed into the four-attempt HWIR/RTL, which still takes class capacity and lane availability as external inputs. No independent lane RTL simulation or cycle-level template/replay trace is claimed. Publication v2 `artifacts/scheduler-outer-gate-refresh-publication-v2/studio.project.json` has SHA-256 `1f251994eae5428871e718db6a43edbd2c79247c23c46d488248805c09cae999`, snapshot `f3438caa1fff516c6f3299a2e3d45ca6b8d45de1fca489bf3d1859b5404d174f`, and candidateOnly/StructuralOnly status. Its primary HWIR and RTL are unchanged from the prior outer-gate-only publication. The current Studio source API consumer passed with 1 module, 2,010 nodes, 5,587 edges, 3,202 source symbols, 1,856 captured excerpts, and missing/stale/digest-matched-invalid HWIR refusals. An interactive attempt to open v2 left the UI displaying v1 snapshot `cece490a…`; v2 snapshot `f3438caa…` was not confirmed. The visible v1 artifacts remained SHA-matched; v2 artifact status was not observed. Previous successful hierarchy/source-map paging observations apply only to v1.

Stage matrix v48 preserves all 3,202 active symbol rows. `SMT_TYPED_CLASS_ADMISSION_NOT_COMPOSED`, CPU pipeline/retire/trap/replay, and other Processor diagnostics remain open. No full Processor integration or `Verified` artifact is claimed.

## P27: inventory input identity and bounded recheck (2026-11-14)

The producer directory has no `.git`; its HEAD and dirty state cannot be determined here. The active ISE Git HEAD is `1bfe41a49cf11c80fa6c6aee87accb54b78b331f` with 2,359 porcelain status entries, not a clean-tree claim. Installed SDK is 11.0.100 (MSBuild 18.12.2); `global.json` requests 11.0.100-rc.2 with latestPatch roll-forward. Golden remains the distinct commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`.

`InventoryEvidenceValidator` now rejects duplicate root Compile paths, duplicate paths in a reference project, and duplicate project paths while allowing a source shared by distinct projects. The focused synthetic fixture and ProjectReferenceAudit inventory self-test passed, including partial merge and missing-symbol/partial refusals. This does not establish completeness of a different configuration or hardware equivalence.

The four-attempt scheduler candidate regenerated from the active pinned source bytes with canonical HWIR `78e55c7b258332de54ab2c13533d69bbcd9ae14b9ad6ab6bf92b13c4a7ca1c2d`. The previously emitted candidate RTL passed 521 Icarus vectors. Current-source Studio consumer API imported `scheduler-outer-gate-refresh-publication-v2` (1 module, 2,010 nodes, 5,587 edges, 3,202 inventory symbols, 1,856 excerpts), rejecting missing, stale and digest-matched-invalid HWIR. These checks do not establish interactive v2 loading, full scheduler, stateful CPU or Golden equivalence.

Studio remains read-only. Its architecture view lists module and instance definitions rather than expanded instance hierarchy; the importer does not distinctly visualize state node kinds. The previously observed stale waveform and unconfirmed interactive v2 load remain open. Fairness ranking fills only three non-owner entries while the caller reads four; the fourth rank and downstream effects need an evidenced contract. Matrix v49 `artifacts/processor-20261114/stage-matrix-v49.json`, SHA-256 `a97d1f67b2fe98a7b4c96d2e5947508dfe0bd51614e4321a8b3d97ec97bf654f`, preserves the inventory and open diagnostics. Integration remains incomplete.

Recheck the changed inventory logic from producer root:

```powershell
dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -c Release -- --inventory-input-identity-test
dotnet run --project tools/ProjectReferenceAudit -c Release -- --self-test-inventory
```
The scheduler publication smoke was also rerun after the validator change: valid StructuralOnly publication passed, as did missing/stale/invalid artifact and protected source-tree output refusals. Run `pwsh -NoProfile -File tests/CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke/PublishCandidate.ps1 -ProducerRoot 'C:/Users/Yuriy/Desktop/CircuitWeave-main' -IseRoot 'C:/Users/Yuriy/Desktop/HybridCPU ISE' -CandidateRun 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/scheduler-outer-gate-refresh-lanes'` from producer root. The full publication command and input paths are recorded in P25 above; launch Studio with `Run-CircuitWeave-Studio.cmd <absolute studio.project.json>`.
## P28: SMT rank call-site audit (2026-11-14)

The new source trace `artifacts/processor-20261114/smt-rank-callsite-audit-v1.json` pins seven active source files and records the owner guard at each relevant path. FSP normalizes the owner into range; the scalar routing adapter validates the donor VT and its distinction from owner but not owner range; MatrixTile harness forwards `options.OwnerVirtualThreadId`; the public scheduler API has no owner range guard. `GetCreditRankedOrder` still writes three non-owner entries while the fairness caller reads four, and downstream filters invalid ids/owner but does not deduplicate valid duplicate VT entries before admission. Therefore no unique initialized tail invariant is established, and scheduler RTL remains blocked on `SMT_UNWRITTEN_FOURTH_RANK`.

Stage matrix v51 preserves the complete prior symbol inventory and links this audit. Source tracing is not dynamic verification or a hardware claim.

## P29: CSR policy candidate independent rerun receipt (2026-11-14)

The published CSR access-policy RTL and testbench were recompiled with Icarus 12.0 and replayed against the immutable 105,808-row vector file. `artifacts/processor-20261114/csr-access-independent-rerun-v1.json` pins RTL, testbench, vectors and original candidate receipt SHA-256 and records `PASS CsrAccess: 105808 raw-enum expectation vectors`. This is a repeatable combinational policy candidate check only; the input vectors do not decode CSR addresses or model storage, callbacks, clock/reset, latency, or active/Golden equivalence. The CSR test-source coverage artifact links this receipt.

## P30: Vector CSR combinational candidate (2026-11-14)

The HardwareBridge candidate splits packed-priority read and write/next-state projections into two independently source-bound HWIR roots. Both pass the full fail-closed validator and hierarchical CIRCT lowering (2 modules, 35 nodes). CIRCT exported Verilog, and Icarus 12.0 passed 363,584 source-derived vectors. Verification receipt: `artifacts/processor-20261114/vector-pod-csr-candidate-v2/verification-receipt-v2.json`; the candidate remains `StructuralOnly`. The HWIR top pointer is the read projection; writer is a separate root, not a composed CPU top.

Reproduce from `C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge` using a fresh output directory under that tree:

```powershell
dotnet build HWIR/HardwareBridge.Hwir.csproj -c Release
dotnet build Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release
dotnet run --project Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release --no-build -- <fresh-output-directory>
cd <fresh-output-directory>
circt-opt --export-verilog vector-pod-csr.mlir -o /dev/null > vector-pod-csr.sv
iverilog -g2012 -s vector_pod_csr_tb -o vector-pod-csr.vvp vector-pod-csr.sv VectorPodCsrVectors.sv
vvp ./vector-pod-csr.vvp
```

This does not prove full active/Golden equivalence or stateful behavior. Clock/reset/enable/stall/replay, counters, arbitration, CSR composition and CPU top remain unqualified; no waveform was produced. Stage matrix v60 retains all 3,202 inventory rows.

## P31: Vector CSR Studio snapshot import (2026-11-14)

The bounded Vector CSR runner now exposes `--publish <hwir.json> <evidence-directory> <existing-publication-workspace>` and calls the existing `StudioSnapshotPublisher`. It publishes a content-addressed snapshot with a stable `studio.project.json`, graph, HWIR preview, partial source map and hash-checked MLIR/RTL/vector/testbench/run receipts. Reproducible publication command (from the HardwareBridge directory):

```powershell
dotnet build Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release
dotnet run --project Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release --no-build -- --publish 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/vector-pod-csr-candidate-v2/vector-pod-csr.hwir.json' 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/vector-pod-csr-candidate-v2' 'C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/vector-pod-csr-studio-publication-v1'
```

Publisher status is `Blocked`: this bounded runner does not execute BindingAuthorization, SymbolResolution or SourceAdmission, so reporting CandidateOnly would overstate the path. The producer's isolated read-only Studio API harness accepted the manifest: 2 modules, 50 graph nodes, 100 edges, StructuralOnly, and missing/stale/digest-matched-invalid HWIR refusals passed. Source map mappings are present, but no source inventory or captured-source artifact is supplied, so the test observed zero source symbols and zero captured excerpts. Interactive UI remains unverified. Audit: `artifacts/processor-20261114/vector-pod-csr-studio-publication-audit-v1.json`.

## P32: Vector CSR source-owner correction and captured navigation (2026-11-14)

Audit of the Studio source map found that `ReadPackedExceptionPriorities` is a private static member of `YAKSys_Hybrid_CPU.Core.CSRMicroOp`; the earlier v2 candidate had mislabeled its owner as `CPU_Core`. The HardwareBridge builder now checks the syntax owner and emits the correct source symbol. Candidate v3 was regenerated, CIRCT-exported with pinned firtool 1.160.0 and replayed through Icarus 12.0: 363,584 vectors passed. This remains a finite combinational check only.

A partial `circuitweave.source-coverage-index/v1` is projected from the existing 3,202-type Roslyn inventory for exactly two source owners and two files, labeled `incomplete-unqualified`; captured file bytes are checked against both the Roslyn inventory and root source-byte snapshot. The immutable Studio publication includes source map, this inventory and captured-source bundle. The isolated current Studio consumer API loaded it with 2 source symbols and returned 37 captured excerpts; integrity refusal checks passed. Publication trust is StructuralOnly and publisher status remains Blocked because source admission/binding stages were not executed. Interactive Studio and full Processor inventory are still open.

Receipts: `artifacts/processor-20261114/vector-pod-csr-candidate-v3/verification-receipt-v3.json`, `artifacts/processor-20261114/vector-pod-csr-studio-publication-audit-v2.json`. Publication command:

```powershell
dotnet run --project Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release --no-build -- --publish <candidate-hwir.json> <candidate-evidence-directory> <existing-publication-workspace>
```

## P33: Vector retire counter-clear projection (2026-11-14)

Extended the bounded Vector CSR candidate with a source-pinned, per-effect `ApplyRetiredCsrEffect` projection and the `VectorExceptionStatus.ClearExceptionCounters` action. The active and pinned Golden clear bodies, effect factory, and call sites were checked from exact bytes; the software action clears exactly OverflowCount, UnderflowCount, DivByZeroCount, InvalidOpCount, and InexactCount. The generated hierarchy now has four modules, one child instance, 61 HWIR nodes, and four modules lowered by CIRCT. The state transition is valid & clear ? zero : hold and covers 20,036 finite vectors; combined RTL passed Icarus 12.0 for those vectors plus the existing 363,584 Vector CSR vectors.

The projection deliberately excludes canonical-core write reservation, batch effect ordering, physical clock/reset/stall/replay, and all other CSR effects. Active and Golden retire source differ in write-reservation ownership, so this is not an active/Golden retire equivalence result. No sequential RTL or waveform was produced. Publication v3 is immutable and stable-manifest, imports in the read-only Studio source API as 4 modules / 1 instance / 96 graph nodes / 187 edges, and refuses missing/stale/invalid HWIR. Source inventory/captured sources were not included; source symbols and excerpts are zero. Interactive hierarchy, search, pagination, and selected-source navigation remain unverified.

Receipts: `artifacts/processor-20261114/vector-pod-csr-retire-candidate-v4/verification-receipt-v2.json`, `artifacts/processor-20261114/vector-pod-csr-studio-publication-audit-v3.json`. Stage matrix v63 preserves all 3,202 inventory symbols and explicitly retains CPU top, physical state timing, CSR arbitration, full inventory, and independent Golden lifecycle traces as open blockers. Integration remains incomplete.

Reproduce from the permitted HardwareBridge directory:

```powershell
dotnet build Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -c Release
$out = 'C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/.artifacts/vector-pod-csr-run11'
dotnet run --no-build -c Release --project Tests/VectorPodCsr/VectorPodCsr.Runner.csproj -- $out
```

Re-export and replay RTL from WSL (output workspace is under the producer):

```powershell
wsl bash -lc "cd /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/vector-pod-csr-retire-candidate-v4 && /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/power-control-candidate/tool/firtool-1.160.0/bin/circt-opt --export-verilog vector-pod-csr.mlir -o /dev/null > vector-pod-csr.sv && iverilog -g2012 -s vector_pod_csr_tb -o csr_tb vector-pod-csr.sv VectorPodCsrVectors.sv && vvp csr_tb && iverilog -g2012 -s vector_retire_counter_clear_tb -o counter_tb vector-pod-csr.sv VectorRetireCounterClearVectors.sv && vvp counter_tb"
```


## P34: CSR_CLEAR decode-to-retire event projection (2026-11-14)

Added a bounded source-byte-pinned path for canonical CSR_CLEAR opcode 149: decode/classifier, CsrClearMicroOp and CreateRetireEffect, lane effect materialization, prevalidated captured retire batch event, RetireCoordinator.Retire, then five architectural exception counter clears. The event input is explicitly a software application event for a successfully prevalidated batch; it is not a physical clock or handshake. Active and pinned Golden decode/opcode/classifier/micro-op/retire/state bytes are SHA-bound. Retire reservation ownership differs between active and Golden and remains open. No CSR register file, clock/reset, stall, replay, arbitration or sequential implementation is claimed.

Candidate v3 CIRCT export and Icarus replay passed 262,144 CSR_CLEAR decode-to-retire event vectors, alongside 363,584 Vector CSR and 20,036 counter vectors. The hierarchy contains 7 modules / 81 HWIR nodes. Studio publication v3 is immutable with manifest SHA-256 `42b3aaae2314ac3fb598c9d2ccb2a03d77e0215a39fe9aaa9383429a318a2964` and snapshot digest `509a27f9685f04690b0e7963cec424ca9a2d8dbf254d7d2a90fff2b70c7d0c48`; publisher status is Blocked and trust is StructuralOnly. The read-only Studio API consumer accepted 7 modules, 4 instances, 141 nodes, 272 edges, 5 source symbols and 37 captured excerpts; missing/stale/digest-matched-invalid HWIR refusals passed. UI hierarchy/search/pagination/source selection were not verified because no Studio app window was available. The partial source capture has 5 types, 16 members and 5 files, and is not full Processor inventory.

Matrix v64 retains all 3,202 inventory symbols and all 9 diagnostics from v63. Processor integration remains incomplete; open work includes full active closure and CPU top, fourth SMT rank contract, physical state contracts, CSR storage/arbitration, pipeline/trap/replay, and independent Golden cycle/retire/memory traces. Receipts and consumer audit: `artifacts/processor-20261114/csr-clear-retire-path-candidate-v3/verification-receipt-v2.json`, `artifacts/processor-20261114/csr-clear-retire-studio-consumer-audit-v3.json`.


## P35: SMT unwritten-rank consumer audit (2026-11-14)

Rechecked the active four-way rank source and both consumers from exact ISE bytes. `GetCreditRankedOrder` writes three entries for a valid owner; the main caller reads four and later readiness bounds-checks each ID but does not establish uniqueness, while the assist caller reads four and indexes `_smtAssistPortValid` / `_smtAssistPorts` directly. Thus arbitrary rank 3 can repeat a valid VT in main admission or produce an out-of-range exception in assist. The existing rank HWIR's `unwritten_tail` is a correct unconstrained rank-stage input; it is not a complete scheduler/assist model. No deterministic tail value or RTL-safe owner contract was invented.

Static source checks passed six assertions over exact active source hashes. They are not runtime or hardware behavior certification. The open diagnostic now requires a combined main+assist consumer projection, duplicate/index-fault outcomes, source-bound reference/RTL vectors, and confirmation of owner/arbitration/legality contracts. Stage matrix v65 retains all 3,202 inventory symbols and nine diagnostics. Scheduler integration remains unelaborated end-to-end. Audit: `artifacts/processor-20261114/smt-rank-tail-consumer-audit-v1.json`.

## P36 — SMT rank-tail consumer RTL projection and Studio API receipt (2026-11-15)

The v9 candidate now includes a source-pinned projection of both consumers of `GetCreditRankedOrder`'s unwritten fourth stack entry. Source hashes are recorded in `smt-rank-tail-consumer-audit-v1.json` and the candidate source-pins receipt: rank/admission `6cdd37f43a0a58c0b887f9e8bffe9d2d17abb5d404f7ace70fead05db4edbe25`, main SMT consumer `4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d`, assist `8515039c3d770382fd448439d2453c01bd42397f3b525b413d411161bf8035a8`, scheduler guards `c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf`. The independent source-pinned C# reference runner passed 33,554,432 bounded cases; the firtool 1.160.0 / Icarus 12.0 combinational projection passed 131,072 vectors. It leaves rank3 as an arbitrary 32-bit input, exposes repeated valid main-path attempts and the assist rank3 out-of-range condition only if the loop reaches it. The reference is constrained to credits 0..3 and does not cover later scheduler quotas, admission side effects or exception timing.

The immutable Studio publication at `artifacts/processor-20261114/smt-rank-tail-candidate-v9/studio.project.json` loaded via copied, read-only Studio API sources. The consumer check observed 2 modules, 1 instance, 247 nodes and 662 edges; paged root hierarchy reaches the ranking instance, the instance target edge resolves, `InstanceTargetSource` resolves the pinned method and its captured excerpt, and selection/focus API state passes. Trust remains `StructuralOnly`. GUI hierarchy/search/source-selection behavior and missing/stale/invalid-input behavior were not exercised. Receipt: `artifacts/processor-20261114/smt-rank-tail-studio-consumer-audit-v1.json`.

Stage matrix v66 retains all 3,202 inventory symbols and nine diagnostics. `SMT_UNWRITTEN_FOURTH_RANK` remains open: bind full main collector/admission and assist effects, establish call-site owner/fault contract, compose legality/arbitration/quota interactions, and independently compare active and Golden behavior. This projection has no scheduler clock/reset/stall state, no independent Golden comparison and no CPU-level elaboration. Do not treat hashes, source-pinned vectors or the combinational smoke as equivalence evidence. End-to-end Processor integration remains incomplete.

Reproduction (from the producer repo): `pwsh -File artifacts/processor-20261114/Run-SmtRankTailCandidate.ps1 -RunId v9`; Studio API consumer check: `dotnet run -c Release --project artifacts/processor-20261114/smt-rank-tail-consumer-check/SmtRankTailStudioConsumer.csproj -- artifacts/processor-20261114/smt-rank-tail-candidate-v9/studio.project.json`.
