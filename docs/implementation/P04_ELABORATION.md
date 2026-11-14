# P04 — Deterministic explicit-context component elaboration (candidate only)

## Scope and status

Owner: `src/CircuitWeave.Components/**`, `tests/CircuitWeave.P04.Elaboration/**`, this document, and the dedicated `cw-p04-elaboration.yml` workflow. Independent branch `feat/cw-p04-component-elaboration` from `main`. Neither `HWIR` nor shared project/solution/CI files are changed.

**GO (bounded):** static unsigned two-state combinational input/output, literal (ulong), wrap add/sub/and/or, mux, equal-width bitcast, low-zero truncating slice, unsigned zero extension, single-driver assign, input-to-output connect, and named previously sealed submodule instances with complete typed port bindings. The explicit `HwBuildContext` produces deterministic ID-ordered readonly node/instance collections and a structural-only `HwDesign` candidate.

**NO-GO:** clock/reset, registers/Next, memory, channels, assertions, signed source conversions, nonzero-offset slices, ambiguous generic instance construction, temporal or CPU-wide semantics. Each refuses with a typed `CWP04xx` diagnostic. No generated Verilog, no accepted RTL, no equivalence proof.

## Security/semantic boundaries

- No AsyncLocal, current builder, ambient state, tick executor, implicit scheduling, or undeclared clocks. `Hw.Const<T>(value)` / `Hw.Module(name, ...)` legacy forms refuse; use the overload with explicit builder/context.
- A typed expression is valid only if its reference-identity token was minted and registered by the owning builder. Public record constructors and `with` clones cannot inject foreign or dangling node identifiers. Source and sink ports have exact direction/type/owner checks. Width markers `IHwBits` are treated as unsigned; no implicit signed casts.
- Instance composition requires a child `HwModule` sealed in the **same** context; each child port must be bound once with exact width/type and parent output single-driver ownership. Parent outputs are currently only endpoints of an instance output; chaining intermediate instance outputs requires a separate, verified adapter.
- `Seal` checks all outputs driven, token/port/instance identity, dangling operands, local acyclic combinational dependencies, static instance closure, node budget, and freezes graph/maps in read-only copies. Node IDs use deterministic zero-padded `$nNNNNNNNN` sequence; no clock-time generation.
- `HwBuildContext.CreateCandidate` always invokes the **current** `HardwareIrStructuralPreflight` without changing HWIR files; it returns no `HwValidatedDesign`/proof evidence.
- `HardwareElaborator.Elaborate` invokes **current** `ScalarCombinationalHardwareIrValidator` and refuses when semantic admission is missing. Current validator requires primary source identity and a single scalar module and does not admit mux/instances. No fake source origin, tool hash, evidence, verification result or accepted RTL is invented.

## Requirement → implementation → tests → gate

| Requirement / methods | Implementation | Dedicated tests | Gate |
|---|---|---|---|
| `CreateModule`, `Hw.Module(context,...)`, `Seal` | explicit builder ownership; unique identifiers; frozen HWIR module | independent composition replay ×30, wrong-context Seal, post-Seal mutation, duplicate name | deterministic bytes, no mutable graph |
| `Input/Output/Read` | typed owner+direction+token identity; explicit `HwPortContract` | cross-context leak, forged `with`, duplicate port, invalid identifier | any invalid ownership refuses |
| `Const/Add/Sub/And/Or` | finite 2-state bits; wrap op nodes with typed operands, stable IDs | arithmetic/mixed expression positive, constant-width and budget negatives | exact bit-width/operand order |
| `Mux/Bitcast/Slice/ZeroExtend` | existing `HwMuxNode`, equal-width bitcast, `trunc` only when low=0, `zext` | typed combinational graph, nonzero slice refused | no invented HWIR offset/signedness |
| `Connect/Assign` | direction checks; output exactly one drive | direct connect, undriven output, duplicate driver | one driver per parent output |
| `Instance(name,child)`, `BindInput/BindOutput` | same-context sealed child; complete bindings, frozen sorted map | nested instance, incomplete mappings, invalid port direction, mutated map | structural validator passes |
| `Clock/Reset/Reg/Next/Memory/Channel/Assert/SignExtend/Instance<T>` | stable typed refusals; no fake state nodes | temporal, unbound clock/reset, signed-extension negatives | NO-GO until temporal/semantics specified |
| `CreateCandidate`, `HardwareElaborator.Elaborate` | structural preflight vs real scalar semantic validator, fail closed | nested candidate passes structural but rejects scalar admission; Elaborate refuses | candidate is never accepted RTL |

## Integration gates

**INT-01 (P03 + P04):** coordinate portable canonical serializer, full nested mux/instance semantic admission, snapshot hashing and exact source/target provenance. This PR does not consume an unmerged P03 API. **INT-07/INT-09:** clocked/memory contracts require cycle semantics and independent differential proof; blocked. No modifications to Golden HybridCPU-v2 or CircuitWeave-Studio.

## Reproducible local commands

```bash
git fetch origin main
git switch -c feat/cw-p04-component-elaboration origin/main
dotnet --info
dotnet restore tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj
dotnet build tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj -c Release --no-build
git diff --name-only origin/main...HEAD
```

## Run log / evidence

- Main at branch start: `4119439cbab0836d0452a81becd530c663b81887`; branch created through GitHub connector from that exact SHA (equivalent to fetch+branch; shell `git fetch/switch` **NOT RUN**).
- Local `dotnet --info`, restore, build, executable tests, full solution build: **NOT RUN** (SDK not installed in execution environment). Dedicated GitHub Actions job will exercise real .NET SDK; check its actual status before GO beyond structural design.
- GitHub Actions actual SDK: `11.0.100-rc.2.26504.105`, MSBuild `18.12.0-1.26504.105+820230c38`, Ubuntu 26.04 (job logs).
- [P04 run 42748686886](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748686886) at `5266a66d`: restore/build **PASS (0 errors)**; positive/negative/mutation and 30 replay smoke **PASS twice**; digest `d61fdb60ae2699fb0097e8c2e57e19659c31f5fbd2e751a0bcc21a7c135e0197`; workflow **FAIL** only at ownership guard because shallow checkout had no merge base.
- Earlier [P04 run 42748464746](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748464746) at `3e9219fd`: restore/build **PASS**, smoke **FAIL** on expected diagnostic precedence; corrected expected `CWP0406` for undriven parent output. Shallow-checkout bug fixed by `fetch-depth: 0` in dedicated workflow, without touching shared workflows.
- [P04 run 42749037582](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749037582) at `b9ff3d88`: **PASS**, all steps green. Real SDK `11.0.100-rc.2.26504.105`; dedicated restore and Release build **PASS, 0 errors**; two executable positive/negative/mutation runs **PASS**, 30 independent deterministic replays each, equal SHA-256 `d61fdb60ae2699fb0097e8c2e57e19659c31f5fbd2e751a0bcc21a7c135e0197`; exclusive path guard **PASS** after full history checkout. Includes the new rejected-budget transactional-driver mutation test. Candidate/smoke is never source↔RTL equivalence or formal proof.

## Post-merge audit of PR #18 (2026-11-10) — corrective PR

Audit base: current `main` `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`; original [PR #18](https://github.com/yuriyyak23/CircuitWeave/pull/18) was merged at `583517eb4b6e61f9cc096acdc8242bf1a98a8b46`. Scope remains P04-only; other PXX implementations in latest main are read-only.

### Defects reproduced by new negative/structural tests

| Requirement → affected method | Defect in merged P04 | Correction | Dedicated regression → gate |
|---|---|---|---|
| Exact transitive static topology → `HwBuildContext.CreateCandidate` | A candidate bundled **every** sealed module in the context, including unrelated/orphan modules. Adding an unused module changed module list and byte digest for an unchanged top. | Traverse only instance-referenced modules reachable from the selected top, with sorted deterministic result. Preserve identity-only sealed-module ownership. | Add orphan after top Seal, compare bytes before/after, assert modules `OnlyLeaf`+`OnlyTop` only and HWIR structural preflight PASS. |
| Global MaxNodes → `CreateCandidate` and per-builder `SealInternal` | `MaxNodes` applied individually to each module; deep hierarchies could exceed the intended bounded **design** profile while each instance complied. | Count all **distinct reachable** `HwNode` and `HwInstanceNode` entries with a checked `long` accumulator against `MaxNodes`. | Two-level candidate at budget accepted; three-level candidate with 3 nodes and budget 2 refuses `CWP0410`. |
| Host stack safety → `SealInternal` / `CreateCandidate` | Recursive combinational DFS could be driven deeply by a large caller-provided `MaxNodes`; downstream preflight also recursively checks hierarchies. | Iterative 3-color postorder DFS with memoized longest paths, max combinational depth 512; iterative reachable closure, max hierarchy depth 128 (propagate longest paths in shared DAGs). | >512-op chain, 130 nested modules and a shared DAG with a short+overlong route all explicitly refuse `CWP0410`, no stack exhaustion. |
| Immutable diagnostic evidence → `HwElaborationException` | A supplied mutable `IReadOnlyList<HwDiagnostic>` was retained by alias and could change after refusal. | Clone into read-only snapshot at construction; empty upstream diagnostics fall back to an explicit typed reason. | Mutate original list after refusal; exception diagnostics remain unchanged, reject cast/mutation, and never have an empty code list. |
| Exact width conversions → `Const/Bitcast/ZeroExtend` | Acceptance checks existed but lacked direct adversarial tests in the P04 dedicated project. | Preserve existing fail-closed implementation; add explicit mutation tests. | 8-bit constant 256 → `CWP0404`; unequal bitcast and shrinking zero-extension → `CWP0412`. |

Depth bounds are **compiler resource limits**, not clock timing or hardware pipeline latency. DAGs with shared modules are revisited when reached at greater depths; node budget counts each referenced module only once. Unreferenced sealed modules do not affect the selected top. Neither result grants accepted RTL or an independent verification claim.

### Reproduction and evidence for corrective PR

```bash
git fetch origin main
git switch -c fix/cw-p04-postmerge-closure-budget origin/main
dotnet --info
dotnet restore tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj
dotnet build tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P04.Elaboration/CircuitWeave.P04.Elaboration.csproj -c Release --no-build
git diff --name-only origin/main...HEAD
```

Local dotnet restore/build/test: **NOT RUN** (SDK not installed locally). Corrective PR dedicated CI: **NOT RUN** at drafting; update with actual run URL and SHA after execution. No CIRCT, formal, RTL/source equivalence, Golden, or Studio work was performed.

**GO only for bounded deterministic static elaboration after green dedicated CI. NO-GO for clocked/memory/retire/accepted RTL.** P03 canonical/source-provenance integration remains a separate serial gate; do not modify HWIR/P03/P06 or any shared root config to satisfy this audit.

### Caught corrective-CI regression

- [Run 42806423215](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806423215) at `58eb79f3`: **restore and build PASS (0 errors)**, executable smoke **FAIL**, because iterative 3-color DFS memoized only visited flags: node-ID-ordered traversal visited a leaf before its deepest consumer, so its chain depth was lost and the `CWP0410` depth test exposed the bug. Repaired in `4fd92d8d` with memoized **longest dependency path** computed at DFS exit, not based on traversal-stack depth.
- Added a second shared-DAG hierarchy-depth mutation (short path visited first, longer path through the same subtree), and empty-upstream-diagnostic test. These distinguish semantically sound bounds from a superficial "already visited" rule. Dedicated CI for the latest corrective head must be green before bounded GO.
