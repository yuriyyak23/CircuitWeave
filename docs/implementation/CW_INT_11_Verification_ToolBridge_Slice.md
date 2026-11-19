# CW-INT-11: ToolBridge-owned verification transport (bounded slice)

**Status: PARTIAL / BLOCKED for native signoff**. Branch based on `CircuitWeave master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (2026-11-19); previous audit baseline was `58a7c44c`. This change is a narrow Core-owned dependency-safe slice, **not** full CW-INT-11 completion, accepted RTL, CPU equivalence, or Physical Design signoff.

## What is connected

- `ToolBridgeSimulationTransport` implements existing `IExternalSimulationTransport` for `IcarusVectorSimulationProvider`. Version and invocation checks, exact clocked/scalar vector parsing, first mismatch and artefact hashing remain owned by EXT03. The transport uses **only** the injected `IHardwareToolBridge`; version transcripts remain independently checked in EXT03.
- `ToolBridgeVerificationAdapter` implements P06 `IIndependentRtlSimulator`/`IIndependentVerificationTool` via exactly the same `IHardwareToolBridge`. It consumes one flat scalar RTL file with an explicit filelist, pins binary bytes/version/argv, requires new output files, retains SHA-256 output pins and ToolBridge audit digest. No shell, `Process`, PATH search or stdin protocol is added to Verification.
- The old `PinnedProcessVerificationAdapter` **no longer starts processes**. Its pre-existing constructor fails with `HWV1100` when called; migrate to the overload accepting approved `IHardwareToolBridge`, logical tool IDs and outputs, or directly to `ToolBridgeVerificationAdapter`. P06 shell fixture tests are now inert embedded-data fixtures and must never be cited as native proof.
- P06 existing `IndependentVerificationRunner` still checks complete ordered Golden↔RTL pairs (exact fixed-width hexadecimal, including two's-complement sign-extension/overflow), first mismatch index, pinned RTL input re-hash before and after, oracle provenance, and `IIndependentStageAttestationGate` for formal/equivalence. A raw `proven` string cannot grant the mandatory stage. No second attestation/evidence authority has been created.

## Material/transport contract

Backward-compatible optional extension to `VerificationMaterial`:
`VectorFileRelativePath` (exact `JsonSerializer.Serialize(material.Vectors)` bytes, pre-existing under `rtlDirectory`, required by the new scalar simulation adapter, named explicitly in `VerificationToolPin.Arguments`). Profile identifier: **cw-int-11/scalar-v1**. A single pinned RTL file must also be named in argv. This is a **consumer-side preflight**, not a new HardwareBridge exporter format or permission to write into Golden sources.

Backward-compatible optional `VerificationToolRun` fields:
`TransportAuditSha256`, `StandardErrorSha256`, `StimulusSha256`. Existing `cw.verification.evidence/v2` remains unchanged. A ToolBridge audit digest records invocation consistency; it is not a cryptographic attestation or independent checker decision.

For new `IIndependentVerificationTool` runs, formal/equivalence stages require one explicit mandatory `VerificationRequirement` with nonempty `Bound` and `CoverageScope`; P06 then requires a **separate** `IIndependentStageAttestationGate` to recheck proof artefacts, properties/witness, bound, netlist coverage and target. The new transport does **not** implement that reviewer, parse SBY/EQY proof artefacts, or assert a solved result. An empty proof / text PASS is not acceptable evidence.

All tool registrations and binaries must be explicitly configured by the host with absolute trusted paths and SHA-256. Missing native runtime or unqualified process isolation is `NotRun/Blocked`, not a fixture fallback.

## How to migrate callers

1. Keep material and oracle creation with the existing `IVerificationMaterialProvider` and P06 qualified oracle-provenance gate. Do not create a second loader/compiler.
2. Under a **CW-INT-14 approved isolated host only**, inject its `IHardwareToolBridge` into `ToolBridgeSimulationTransport` (EXT03) or `ToolBridgeVerificationAdapter` (P06). Pin registered logical tool IDs, actual binary digests, exact argv, and allowed output paths.
3. Supply a fresh workspace with immutable RTL and a pre-existing exact canonical JSON vector file, never the Golden repository tree. Ensure no output path already exists or is a symlink. Version/argv pins must be replayed; stdout alone is not proof. Native tool scripts that require stdin are **not** supported by this adapter: convert to an explicitly reviewed file-based host protocol in another PR.
4. Bind the independent Golden oracle and formal/equivalence checker to source/RTL/target/bound/coverage. No attestation means P06 stages remain blocked; do not promote candidate/snapshot/ReportOnly.

## QA and exact commands

```bash
dotnet --info
dotnet restore tests/CircuitWeave.CWINT11.ToolBridge/CircuitWeave.CWINT11.ToolBridge.csproj
dotnet build tests/CircuitWeave.CWINT11.ToolBridge/CircuitWeave.CWINT11.ToolBridge.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT11.ToolBridge/CircuitWeave.CWINT11.ToolBridge.csproj -c Release --no-build --no-restore
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj -c Release
dotnet run --project tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release -- --unit
```

**Execution in author environment:** `dotnet --info` → exit **127**, `bash: dotnet: command not found`; `iverilog`, `verilator`, `sby`, `eqy`, `yosys` all absent. Therefore .NET build/tests and **all native positive, mutation and formal runs are NOT RUN**, with no output artefact hash claimed. CI unit-only runs must be recorded separately from native receipts; a fixture-returned `PASS` never satisfies the native DoD. Test cases cover fake PASS without output, no ToolBridge audit/zero invocation, wrong executable pin, wrong argv, missing vectors, stale output, tool timeout, cancellation, output truncation, source/RTL mutation, symlink, missing formal scope, and the existing P06 sign-extension mutation.

**Required native release receipts (pending):** exact SDK hash, approved real tool paths/version transcript SHA-256, native stdout/stderr raw byte digests (ToolBridge currently exposes text), run-scoped pins for each RTL/property/assumption/witness/trace, independent property and netlist coverage check, observed counterexample on sign/width/overflow/latency mutations, and immutable Golden source hash before/after.

## Blocking dependencies and known limitations

- **CW-INT-08:** scalar CIRCT candidate emission PR #8 is open; no accepted golden-to-RTL production composition.
- **CW-INT-10:** qualified Golden oracle/material provenance is not supplied as a production end-to-end binding. The P06 unit oracle is a fixture only.
- **CW-INT-14:** approved sandbox with child process budget/network/file isolation and native pin qualification is not merged; a bare `PinnedProcessToolBridge` is a process-control primitive, **not** sufficient isolation by itself. PR #5 is a bounded preflight, not full runtime isolation.
- **SBY/EQY:** raw providers are **not** independent Golden equivalence authorities. SBY engine/solver subprocess containment and proof/witness/assumption/bound reviewer and EQY partition/netlist coverage checker remain **Blocked**. No mock/native substitution; `IIndependentStageAttestationGate` is mandatory.
- **Stateful RTL:** clock/reset/stall/latency contract and retire alignment remain separately scoped pending CW-INT-13. This transport deliberately supports a one-RTL-file scalar protocol. No CPU top, no ASIC/FPGA physical signoff.
- **ToolBridge audit:** validates text-normalized stdout/stderr digests; exact original binary stdout byte retention/OS isolation requires CW-INT-14 follow-up. Do not present these text digests as native byte-for-byte raw output proof.
- **Source immutability:** no Golden files were read or modified via this PR. Actual before/after Golden source byte hashes require an approved source checkout in CI; absence is **NotRun**, not a claim of equality.
