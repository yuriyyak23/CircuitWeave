# P09 post-merge audit — 2026-11-10

## Baseline and evidence (observed, not inferred)

- Original independent draft PR: [#25](https://github.com/yuriyyak23/CircuitWeave/pull/25), merged as commit `0d1002feb8d359a1c8b67bec653370b54a6b1e5e`.
- Initial PR head `53e0e4ccc95d00521e3eaaa9d76912cd40b39133`: [P09 CI run 42748934988](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748934988) succeeded on .NET SDK 11.0.100-rc.2.26504.105 (48 serial/2/4-worker fixture replays). It is **not** a valid acceptance signal for subsequent changes.
- Final merged PR head `42d74ba175be3bc54011b0ef2b54ba1058b61caf`: [P09 CI run 42749378950](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749378950) **FAILED**; restore and Release build passed, P09 smoke threw at Program.cs line 166 with `changed leaf output invalidates dependency-sensitive parent cache entries`. The legacy planner step was skipped. The PR should not have been considered accepted based on its earlier green commit.
- This isolated fix branch started at then-current main `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e` (not the old P09 base), after P03 and other independent PRs reached main.

## Root-cause and correction

The original fixture's `bottom` pass records only the sorted **names** of children. A change in `leaf` changes its own output digest, so `left` must be evaluated; however `left` emits the **same content** as before, so `top`'s cache key based on the canonical **output** of `left` remains identical. This is correct minimal content-addressed invalidation, not a compiler failure. The old test incorrectly demanded a `top` miss.

The repaired test now explicitly checks (1) direct parent recomputation **with** an unchanged grandparent cache hit, and (2) a separate content-propagating pass in which the modified leaf changes left's output and therefore forces a real transitive miss at `top`. The unchanged sibling still hits.

P03 extended `HwModule` with `ClockDomains` (`IReadOnlyList<HwClockDomain>?`). The old P09 `Clone` shallow-copied this array and `Snapshot` omitted it. A worker could mutate a clock-domain entry through an aliased array, or produce replay-varying clock metadata, without P09's mutation/replay checks observing it. The new clone detaches the array; snapshot includes clock domains. Positive and negative tests cover preservation, alias isolation, input mutation, and nondeterministic clock metadata.

Other audit defects:
- A pass could disable `ReplayPurePasses` while running fully parallel or bottom-up workers and could opt into cache without replay. This implementation now refuses no-replay for non-serial modes and refuses cache whenever replay is off. Serial shared-state mutation remains explicitly serial and non-cached; its external effects are **not** proven.
- Cancellation of a sibling following a worker fault could be misclassified as a second independent `P09E006` error, making the reported failing module depend on scheduling. Peer cancellations are now `P09E009`, preserving an actual worker fault as the selected diagnostic.
- Null HWIR collections could throw `NullReferenceException` inside planning/cloning instead of returning stable `P09E002`. Simple collection-shape preflight now refuses before worker launch.
- A caller-supplied cache codec could mutate passed module data or emit inconsistent bytes across calls without detection. Cache encoding is now performed on detached module copies, checked for mutation and repeated byte identity, and refuses with `P09E007`. This **does not** independently certify codec completeness/canonical semantics.
- The public executor accepts injected `IHardwarePassPlanner`, previously allowing a caller-supplied plan to omit or duplicate waves while still returning a candidate result. It now computes a reference deterministic plan on a frozen input snapshot and requires exact wave and ordered module-ID parity; an injected incompatible plan refuses with `P09E002`. Caller-owned module arrays and the descriptor list are frozen before scheduling so a concurrent external update cannot change the working graph.

## Requirement → method → positive test → negative/mutation → acceptance gate

| Requirement | Implementation method | Positive tests | Negative/mutation tests | Gate |
|---|---|---|---|---|
| Correct dependency invalidation | `PassContentCache.ComputeKey` and `ExecuteOneAsync` | unchanged intermediate → top hit; changed intermediate → top miss | source leaf mutation, sibling unchanged, tool/target/options/version invalidation | Synthetic fixture only |
| P03 clock metadata isolation | `Clone`, `Snapshot`, `InvokeAsync` | preserved clock domains, detached result | worker mutates input clock array; divergent clock-domain replay | Structural candidate-only |
| Replay protection | `CheckDeclaration`, `RunAsync`, `ExecuteOneAsync` | 48 1/2/4-worker replays, serial shared state only with explicit exception | parallel no-replay, cache no-replay, nondeterministic metadata | No independent effects proof |
| Fault cause / cancellation | `RunAsync` worker outcome reducer | stable sorted records and bounded concurrency | injected fault with canceled lexically earlier peers; failed wave and empty cache | Fail-stop for cooperative workers only |
| Shape refusal | `RunAsync` preflight | valid fixture graphs | null node collection, cycles, duplicate IDs | Stable diagnostics; not full HWIR admission |
| Frozen graph and planner parity | `RunAsync`, `EquivalentPlan` | pre-run detached snapshot, reference planner | custom planner drops wave, caller array mutation, invalid instance map | Required for deterministic wave authority |
| Cache extension-point hygiene | `CanonicalBytes`, `ModuleDigest`, `ComputeKey` | repeatable explicit fixture codec hits | unstable codec, mutating codec, clocked fixture refusal, unqualified codec, corrupted digest | NO-GO for production cache |
| Existing output ownership | `ValidateOutput`, `CloneNode`, `CopyMap` | pass-local outputs | wrong module ID, duplicate node IDs, changed instance graph, mutated child clone | Structural only |
| Resource limits | `HardwarePassRunOptions`, `InvokeAsync` | peak worker count bound by 1/2/4 | concurrency > 64 refusal | In-process callbacks cannot be killed |

### Integration and limitations

- **P03 canonical HWIR serializer is now implemented in main**, unlike the old P09 documentation baseline, but P09 still has **no separately qualified module-local codec adapter**. Do not silently accept a whole-design digest as a per-module canonical key. A serial integration gate must vet module specialization, clock domains, source identity, target/toolchain and child-output dependencies.
- The in-process timeout API requests cooperative cancellation, but cannot terminate arbitrary uncooperative .NET delegates. No bounded *process* / fully rollback-safe execution claim.
- Failure during external cache store writes is not an atomic transaction across an arbitrary `IHardwarePassContentCache` implementation. Failed worker waves stage cache writes; a later store exception may still require a serial transactional store adapter. No independent cache-store durability guarantee.
- Replay sampling is a local determinism regression check, not a formal proof that a pass is pure, non-interfering, functionally equivalent or deterministic for every input. Optimizing transformations need an independent equivalence gate.
- Portable HWIR is unchanged; no modification to `HardwareCompilationCoordinator.cs`, other PXX-owned assemblies, CIRCT, Golden, or Studio. Candidate IR ≠ accepted RTL.

### Reproducible commands and run status

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj
dotnet build tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj --no-build -c Release
dotnet run --project tests/CircuitWeave.PassPlanning.Smoke/CircuitWeave.PassPlanning.Smoke.csproj -c Release
```

The old head's real failed CI is linked above. New isolated PR head restore/build/run and legacy planner regression: **PENDING** until GitHub Actions provides verified run logs and commit SHA. Local runner has no `dotnet` or GitHub DNS; local commands **NOT RUN**. Do not represent pending jobs as green. Dedicated workflow `cw-p09-pass-execution.yml` already exists and is unchanged.

**External CI blocker observed during follow-up review:** [net11-scaffold run 42806727673](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806727673) on an intermediate fix head failed full-solution build because `tests/CircuitWeave.StudioPublication.Smoke/Program.cs:163` references missing `UnqualifiedStudioMappingVerifier` (`CS0246`). This is an unrelated Studio/P13-owned path **outside P09 allowlist**. It is not fixed here and must be repaired by its owner or a separate serial integration PR; overall solution CI is NO-GO until addressed. Dedicated P09 checks must report their own actual status independently.

**Go / No-Go:** no merge until this fix's actual head CI is green and its diff remains inside P09 allowlist. Candidate-only structural execution is the scope; production caching and optimizing pass equivalence remain **NO-GO**.
