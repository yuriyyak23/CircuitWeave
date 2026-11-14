# P09 — Deterministic bounded module pass execution

## Scope (candidate-only)

This patch adds a module-local pass worker protocol, deterministic fixed-size wave
batches (default maximum concurrency **1**, configurable **1–64**), a wave commit
barrier, defensive module/child clones, stable diagnostics, replay audits, and an
**opt-in** content-addressed cache interface. The existing
`DeterministicHardwarePassPlanner` chooses the fully-parallel, bottom-up, or serial
waves. There is no change to HWIR semantics, CIRCT, accepted RTL, the orchestration
coordinator, bindings, or the independent verification authority.

No optimization of source C# or real RTL is claimed. The fixture consists of
synthetic empty-logic HWIR modules with internal instances and metadata tags.
`FrontendBehavioralModule` (HIR) and lower-level LIR are not invented: portable
HWIR remains the only exposed IR here; future internal adapters are a separate
integration gate.

## What the runtime enforces

- Each pass has an immutable identifier, version, 64-character lowercase options
  digest, a typed bitmask of read-own/read-children/write-own/shared-mutation effects,
  and a matching existing planner declaration.
- Read-children is bottom-up only; shared mutation is serial-only and requires an
  explicit run with replay disabled. Mutable shared-state behavior is **not
  statically provable** by this API and is **not qualified** for GO.
- Workers receive isolated clones, and result module ID, duplicate identities,
  module hierarchy, mutation of input/child clones, and read-only write claims are
  checked before publication. A returned replacement can only change its own
  module payload; it cannot silently introduce new dependencies.
- A failed worker cancels its batch, blocks all later batches/waves, and no result
  or cache entry from the failed wave is committed. Already successful preceding
  waves cannot be rolled back if a worker used external shared side effects;
  such side effects are forbidden outside explicit serial mode.
- Each pure worker is re-executed from fresh clones by default and structurally
  compared. These JSON snapshots are mutation/replay guards **only**; they are
  not canonical HWIR serialization, not proof of pass purity or equivalence.
- Worker count is bounded, cancellation is cooperative. Optional time budgets
  refuse on timeout, but an uncooperative in-process callback cannot be forcibly
  killed. A future isolated worker/process host is a qualification dependency.

## Cache contract and current gate

Production cache is **off by default**. To opt in, a caller must supply
`HardwarePassCacheConfiguration` with a qualified module canonical codec,
its pinned qualification digest, pinned target and toolchain SHA-256, and a
content store. No qualified **module-local** codec is supplied by this package. P03
subsequently implemented the whole-design `CanonicalHwirSerializer`, but no
separate qualified adapter binds that serializer to P09 module-local keys.
See [P09 post-merge audit](P09_PostMerge_Audit_2026-11-10.md) for the
failed merged-head CI and corrected acceptance gates.

The key uses length-prefixed SHA-256 fields with domain
`CircuitWeave/P09/module-pass-cache/v1`: schema ID, canonicalizer
qualification, HWIR schema/top, module ID, canonical module input digest,
pass ID/version/options/effects, target and toolchain digests, actual HWIR
toolchain metadata, and canonical child-result digests for child-reading
passes. Cache entries recheck input/output digests, module ID, and
result ownership. The in-memory store caps entry count (default 128) and
evicts lexically, but this is not a qualified disk or cross-process cache.

**Test-only qualification:** the dedicated fixture codec refuses any ports,
nodes, contracts or source origins. Its hard-coded qualification SHA is a
synthetic fixture identifier, **not a genuine independent qualification**.
Until P03's serializer is externally validated and source/target/feature
specialization keys audited, production cache use is **NO-GO**. Cache entries
cannot become evidence of RTL equivalence.

## Requirement → implementation → tests → acceptance

| Requirement | Method / implementation | Positive test | Negative / mutation test | Gate |
|---|---|---|---|---|
| Deterministic scheduling | `RunAsync`, planner-provided lexical waves | 48 serial/2/4-worker replay runs | hierarchy cycle, duplicate module IDs | GO for synthetic fixture after green CI |
| Typed pass effects | `CheckDeclaration` and `ValidateOutput` | read own/write own and bottom-up child read | read-only pass writes, parallel child read, parallel shared mutation | Structural only |
| Ownership and purity checks | `InvokeAsync`, `Clone`, `Snapshot`, `ValidateOutput` | isolated own/child copies, prior evidence cleared | own/child input mutation, wrong module ID, duplicate nodes, hierarchy mutation | Structural only |
| Worker failure and wave barrier | `RunAsync` batch outcomes, stage then commit | 1/2/4 workers and peak in-flight counter | worker fault and zero partial cache entries | GO after stress |
| Replay nondeterminism | `InvokeAsync` twice on pure passes | 48 identical byte-exact fixture runs | counter-driven nondeterministic callback | Fixture-specific; not semantic proof |
| Cache key provenance | `PassContentCache.ComputeKey` | warm key hits, identical fixture bytes | stale source/child/tool/target/pass version/options | NO-GO for production until trusted canonical HWIR |
| Cache entry integrity | `ExecuteOneAsync`, `BoundedHardwarePassMemoryCache` | cold/warm hits, bounded count | unqualified codec, corrupted output digest, serial shared mutation | NO-GO for external/untrusted cache |
| Timeout and resource bounds | `HardwarePassRunOptions`, `InvokeAsync` | max worker count 1/2/4 | max concurrency 65 refusal | Cooperative-only, no kill guarantee |

## Reproducible commands

Run in the repository root after checking out the PR head:

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj
dotnet build tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P09.PassExecution/CircuitWeave.P09.PassExecution.csproj -c Release --no-build
dotnet run --project tests/CircuitWeave.PassPlanning.Smoke/CircuitWeave.PassPlanning.Smoke.csproj -c Release
```

## Run log and integration gates

- Main baseline was checked through GitHub API on 2026-11-10:
  `4119439cbab0836d0452a81becd530c663b81887`; no open PRs
  returned at branch creation.
- GitHub branch: `feat/cw-p09-deterministic-pass-execution`, forked from
  that exact main commit.
- Local `git fetch` and SDK commands: **NOT RUN** in the authoring
  sandbox: GitHub DNS resolution and the `dotnet` command are unavailable.
- Initial successful GitHub Actions run: [cw-p09-pass-execution #42748934988](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748934988),
  against PR head `53e0e4ccc95d00521e3eaaa9d76912cd40b39133`, 2026-11-10.
  Actual SDK `11.0.100-rc.2.26504.105` (MSBuild `18.12.0-1.26504.105`,
  Linux x64). Workflow executed `dotnet restore`, `dotnet build -c Release
  --no-restore` and `dotnet run -c Release --no-build` on the dedicated
  P09 project; dedicated smoke printed ALL SMOKE PASS, 48 identical fixture
  replays and expected error codes. Existing pass planner regression PASS.
  Release build had 0 errors and 752 compiler warnings from the transitive
  project build (including missing XML summaries in new P09 public APIs);
  warnings are not being represented as a clean analyzer baseline.
- Subsequent additions test source/child cache invalidation, stale-evidence
  stripping, serial shared-state cache refusal, in-flight worker limits and
  child-input mutation. Their GitHub CI status must be checked on the
  **final** PR head; initial green does not validate later commits.
  CI results are **not** independent hardware equivalence.
- P03 canonical codec integration: **BLOCKED** / separately qualified serial
  integration. Do not update P03 HWIR files from P09.
- Production pass admissibility/effects and toolchain/target qualification:
  **BLOCKED** until a separate independent verification/evidence gate.
- Full Golden HybridCPU-v2 / candidate-to-accepted RTL: **NOT RUN** and
  **NO-GO**; neither this patch nor planner smoke is a hardware proof.
- No LiveHD performance or speedup claim; no CIRCT replacement; no auto-merge.

## Diagnostic codes

`P09E001` invalid execution limits; `P09E002` invalid planner graph;
`P09E003` invalid effects/declarations; `P09E004` mutated input or
read-only pass write; `P09E005` deterministic replay mismatch;
`P09E006` worker exception; `P09E007` untrusted/missing canonical
cache information; `P09E008` corrupted cache entry;
`P09E009` cancellation/timeout; `P09E010` invalid output ownership,
IDs or module dependency graph.
