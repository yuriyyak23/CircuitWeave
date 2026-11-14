# P06 — Independent verification ladder (Wave A)

**Branch:** `feat/cw-p06-verification-ladder` (directly from `main` 4119439cbab0836d0452a81becd530c663b81887).  
**Ownership:** `VerificationContracts.cs`, `IndependentLadder/**`, dedicated P06 tests/workflow/implementation document only.  
**Hardware profile:** validated `hwp-scalar-v1` two-state combinational candidates. Clocked/retire comparators are independent primitives, not an admitted clocked lowering or CPU-wide proof.

## What is implemented

- `HardwareVerificationLadder.RunAsync` invokes `IndependentVerificationRunner`; missing DI providers or mandatory stages produce **Blocked**, never an artificial PASS. All eleven stages appear exactly once as `NotRun/Blocked/Failed/Passed`; mandatory failure dominates terminal status, otherwise a missing mandatory stage blocks.
- `VerificationMaterial` is an explicit, pinned dependency-injected run snapshot. Source file SHA must equal binding source digest; manifest and resolved source closure are replayed by the existing `HardwareBindingLockCodec.RequireCurrent`. The exact canonical lock is hashed and revalidated against target and toolchain. HWIR origin and *current scalar validator digest* are rechecked; canonical payload file SHA must match. RTL files are confined to the workspace and checked by content SHA. Tool binary SHA is rechecked before and after execution.
- `ImmutableVerificationEvidence` creates stable per-stage SHA-256 IDs, source/lock/HWIR/RTL/toolchain/target/oracle/input/output hashes, actual executable SHA-256, exact argv encoded as a JSON string array, tool version, artifact hash, exit code, reason and diagnostic. JSON is deterministic (no timestamps); `PublishNew` writes through a same-directory staging file and refuses overwriting immutable evidence. SHA-256 is **integrity**, not cryptographic signature or trustworthy oracle attribution.
- `PinnedProcessVerificationAdapter` uses `ProcessStartInfo.ArgumentList` with `UseShellExecute=false`, canonical pinned argv, bounded output/timeout, unique regenerated file outputs and nonempty payloads; *exit code zero alone never proves equivalence*. Oracle values are produced via injected `IGoldenHardwareOracle`; simulator output JSON is reparsed, required to pair each input in original order with every output, and compared to the Golden values.
- Optional `IIndependentVerificationTool` supports **separately pinned** formal/RTL-equivalence/synthesis/timing tools. Formal/equivalence require scoped `proven` claim from the pinned tool protocol; synthesis/PPA require `completed`, never imply equivalence. Missing formal is always **Blocked** by default; P07 supplies real formal adapter. The tool binary and fixture protocol must themselves be qualified by the integration owner; *any JSON produced by an arbitrary script is not proof*.
- `OrderedRetireTraceComparator`: exact event order, increasing sequence, context, PC, instruction, slot, lane, destination, register effects, trap, ordered typed memory effects, bounded at 100k. `ClockedCycleTraceComparator`: separate domain/cycle order and full signal maps; no VLIW software scheduling equivalence inference.
- Existing external contracts and consumer interfaces are kept. P02 remains the **sole** binding-evidence promotion authority. No `Verification/Formal/**` or non-owned files changed.

## Diagnostic contract

| Code | Meaning |
|---|---|
| HWV0600 | Missing provider, unknown or malformed required stage |
| HWV0601 | Missing/empty/oversize/reparse-point pinned file |
| HWV0602 | Unconfined, duplicate or stale RTL/output artifact |
| HWV0603 | Source/manifest/lock/target/closure identity or freshness mismatch |
| HWV0604 | Scalar semantic admission unavailable/mismatch |
| HWV0605 | Canonical HWIR bytes absent or digest mismatch |
| HWV0606 | Pinned RTL file set unavailable |
| HWV0607 | Independent Golden source, vectors or outputs absent |
| HWV0608 | Simulator/tool executable, process, command or payload unqualified |
| HWV0609 | Tool claim mismatches stage, scope or pinned evidence |
| HWV0610 | Simulation input/output vector coverage incomplete |
| HWV0611 | RTL vs Golden output mismatch (Failed) |
| HWV0612–0613 | Retire trace malformed/mismatched |
| HWV0614–0615 | Clock trace malformed/mismatched |
| HWV0616 | Mandatory stage not executed |
| HWV0617 | Forged/modified evidence ID or comparator output |
| HWV0618 | Source, lock, HWIR, RTL or Golden oracle changed during execution |

## Requirement → method → positive / negative / mutation → gate

| Requirement | Implementation | Dedicated smoke assertion | Acceptance gate |
|---|---|---|---|
| Explicit stage status and fail-closed result | `IndependentVerificationRunner.RunAsync/Finish` | all 11 records, missing formal/RTL equivalence, missing mandatory retire | No missing mandatory status can PASS |
| Source→lock→target closure | `RunAsync` SourceIdentity, `RequireCurrent` | valid hand-built fixture; source/lock/target mutation | All actual SHA and exact binding match |
| Semantic HWIR admission | `ScalarCombinationalHardwareIrValidator.Validate` replay | typed sign-extend AddWord fixture | No unknown semantics or stale validator digest |
| Immutable canonical HWIR / RTL | `ReadPinnedFile/HashFiles` | stable hashes, stale HWIR and RTL | Every byte and workspace path pinned |
| Golden oracle vs simulator input | `IGoldenHardwareOracle`, `IIndependentRtlSimulator`, `SameMap` | two hand-checked vectors, changed sign extension | Same exact inputs and outputs, no sampled proof claim |
| Tool command/version/hashes | `ValidateToolPin/CheckToolRun/PinnedProcessVerificationAdapter` | executed fixture, changed argv/tool, empty or forged success | Nonempty freshly generated artifacts, bounded run and full pins |
| Independent formal/equivalence | `IIndependentVerificationTool` scoped claims | no adapter means Blocked | P07 qualified checker missing: **NO-GO** |
| Retire, SMT, memory effects | `OrderedRetireTraceComparator.Compare` | matching events, ordering/context/lane/memory mutations | Full ordered event identity |
| Clocked cycles | `ClockedCycleTraceComparator.Compare` | equality/domain/order mutations | Exact cycle/domain/signals, not VLIW schedule |
| Deterministic evidence | `ImmutableVerificationEvidence.Serialize/ComputeId` | serial replay byte equality and ID checks | Identical fixture → identical JSON |

## Execution / provenance log

- Local `git fetch origin main`: **NOT RUN** (network unavailable in local container); equivalent GitHub connector branch creation from verified live `main` SHA recorded above.
- `dotnet --version`, local `dotnet restore/build/run`: **NOT RUN** (local container has no `dotnet` executable). Run only the dedicated project via the workflow. Tool execution on Linux is part of the dedicated fixture smoke; it does **not** qualify CIRCT/Icarus/Verilator.
- Reproduce on an eligible Linux .NET 11 RC environment:

```bash
dotnet --info
dotnet restore tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet build tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj --no-build --no-restore -c Release
git diff --name-only origin/main...HEAD
```

- Dedicated GitHub Actions `cw-p06-verification.yml` is the only CI workflow added. Check the PR's actual run for green/red status; never infer proof from checkout, compilation or fixture smoke.

## Unqualified integration gates

- **INT-04 (P00 + P08 + P06):** candidate backend must supply real pinned generated RTL and exact tool target; P06 cannot self-qualify emitted SystemVerilog.
- **INT-05 (P06 + P07 + P02):** formal adapter must establish actual bounded/sequential proof and externally checked authoritative evidence, *then* P02 evidence gate decides binding promotion.
- **INT-07/08/09/10:** clock/reset, scheduler timing, memory RDW/collisions and 4-context/8-lane CPU behavior are not qualified by scalar fixtures. Golden CPU-wide retire source is external `EXT-GOLD-02/03`.
- **P03:** replace the duplicated scalar canonical projection fixture by qualified canonical serializer and widen HWIR admission only after its standalone merge.
- **P11/P12:** target IP qualification/architectural effects require later independent scope-specific checks.

## Go / No-Go

**GO (contract only):** P06 bounded execution, integrity/replay and exact vector/retire/cycle comparison when CI is green.  
**NO-GO (end-to-end acceptance):** no live qualified CIRCT→SV→simulation→formal/RTL-equivalence evidence, no independently checked full Golden CPU retire oracle, no P02 verified binding. A PASS from synthetic shell-script fixtures is **not** independent RTL equivalence and shall never promote candidate to accepted RTL.

## Evidence publication

`ImmutableVerificationEvidence.PublishNew(destination, result)` validates the complete eleven-stage envelope and writes a deterministic UTF-8 JSON file via same-directory temporary file and no-overwrite atomic move, returning the file SHA-256. The P06 fixture reads it back and verifies that a second publication to the same destination is refused without changing bytes. The acceptance authority must still authenticate this result against a separate pinned lock/target and qualified tool identities.
