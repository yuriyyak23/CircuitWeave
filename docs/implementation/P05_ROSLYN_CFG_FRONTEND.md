# P05 — Roslyn CFG admission and exact AddWord candidate frontend

**Base:** `4119439cbab0836d0452a81becd530c663b81887` (verified GitHub main, 2026-11-10). **Branch:** `feat/cw-p05-roslyn-cfg-frontend`. **Allowed writes:** `src/CircuitWeave.Frontend.Roslyn/**`, `tests/CircuitWeave.P05.RoslynCfg/**`, `.github/workflows/cw-p05-roslyn-cfg.yml`, `docs/implementation/P05_*.md`.

## Implemented and explicit hardware-language profile

- `RoslynHardwareBodyInspector.AnalyzeBody` now checks single source-owned static non-generic methods, IOperation scalar-only effects, whole-compilation errors, Roslyn CFG construction, reachable unconditional return, unreachable executable blocks, CFG block budget, C# control-flow termination and definite-assignment analysis. The pre-existing `RoslynScalarEffectPreflight` rejects checked arithmetic/conversions, metadata-only/virtual/external calls, heap, async, throw and unsupported operations. A branch/loop is **not** admitted: no sound phi, loop unroll or differential interpreter is implemented. This is a stricter policy, not loop support.
- `GoldenAddWordCandidateCompiler.Compile` uses the CFG gate for **both** owned methods after verifying exact source blob, exact symbol, and owned helper closure. It can now compile against a provided immutable metadata reference **image** rather than trusting only a filename.
- `RoslynHardwareFrontend.Extract` has a real bounded route for the fixed pinned Golden `AddWord` + `SignExtendWord` AST projection. The constructor receives copied original source bytes and metadata assembly bytes; request root selector, both helper selectors, original path, compiler-input fingerprint, metadata SHA-256 and Roslyn version must match. The existing Golden blob hash/commit and exact closure are checked by the compiler. Default `Extract` without evidence refuses. No source file path is read from the request.
- `PinnedGoldenRoslynInputs` owns defensive byte copies and produces a digest of the **specific** projection compiler settings and toolchain identity. Only one recognized metadata reference (the active .NET runtime core library) is accepted and compiled by `CreateFromImage`. This is **not** a replay of all original Golden compilation inputs.
- Successful extraction returns a **candidate** `HwDesign` validated by the existing `ScalarCombinationalHardwareIrValidator`, not accepted RTL. No other C# method, branch/loop, memory, clock, float, exception, reflection, or implicit state can produce candidate HWIR in P05.

## Requirement / implementation / test / gate

| Requirement and changed method | Implementation | Positive | Negative / mutation | Acceptance |
| --- | --- | --- | --- | --- |
| CFG reachable return / ownership, `AnalyzeBody` | re-derived owned CFG, IOperation preflight, C# control/data flow, deterministic HWR05 diagnostics | straight-line scalar `Run`, expression-bodied helper | conditional branch, constant unreachable return, loop, throw, async, heap | No-Go when any unsupported CFG/effect encountered |
| C# checked/unchecked & calls, `AnalyzeBody` | preflight HWR0400–0407 + compilation errors; no speculative call effect | unchecked AddWord/helper form | checked add/cast, external Math.Abs, recursion via closure analyzer | Fail closed on any diagnostic |
| Metadata/source fingerprint, `PinnedGoldenRoslynInputs` & `Extract` | copied raw original bytes, copied reference image, SHA-256 compiler-input digest and selectors, actual runtime corelib image comparison | pinned inputs fixture when available | stale input fingerprint, path-only, missing helper, wrong metadata, byte mutation | Only exact immutable candidate route |
| Lowering, `GoldenAddWordCandidateCompiler.Compile` | existing typed operation lowering remains unchanged, now gated by CFG; reference image used by Roslyn | golden node sequence `trunc,trunc,add,bitcast,sext,bitcast` | changed original byte -> HWG0601; changed status -> HWG0602 | HWIR validator accepted *candidate* only |
| Determinism, `Extract` | canonical existing scalar validator digest and closure fingerprint | serial replay equal digest | original/source/reference mutation and fixed stable diagnostic codes | Reproducibility is necessary, never a formal proof |

## Diagnostics

- `HWR0501` unowned or non-static method/semantic-model mismatch.
- `HWR0502` C# compilation errors.
- `HWR0503` missing or inconsistent CFG.
- `HWR0504` unreachable executable block.
- `HWR0505` unproven return, branch or loop.
- `HWR0506` failed definite-assignment analysis.
- `HWR0507` CFG budget exceeded.
- `HWR0510` no original+reference bytes or wrong metadata image.
- `HWR0511` request/compiler fingerprint/selector mismatch.
- `HWR0512` reserved for future lowering-specific refusal.
- Original `HWR0400–0407`, `HWC0301–0307`, and `HWG0601–0615` continue to express sub-gate failure.

## Run log and reproducibility

Local execution environment was inspected: `git` available, but `dotnet` **not installed**; git CLI could not resolve `github.com`. GitHub repository state and edits were read/written through the GitHub connector. Thus this session does **not** claim local restore, compile or test results. Exact CI run results must be populated from GitHub Actions after the draft PR workflow runs.

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj
dotnet build tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-build
# If and ONLY if the ORIGINAL frozen Golden source bytes are independently available:
dotnet run --project tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-build -- /path/to/original/ScalarAluOps.cs samples/HybridCPU/bindings.v0.2.json
```

Local sandbox `dotnet restore/build/run/test` = **NOT RUN**. Prior P05 GitHub Actions smoke ([run 42748763973](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42748763973)) = **PASS** for synthetic tests using .NET SDK `11.0.100-rc.2.26504.105` (Release build: 0 errors; existing doc-related warnings). The new pinned-Golden workflow and HEAD status must be read from the live PR checks, not inferred from this earlier run. Full `CircuitWeave.slnx` locally = **NOT RUN**, CIRCT/Icarus/Verilator/formal = **NOT RUN**. No test runner project is introduced; the dedicated test is an executable smoke project. The dedicated workflow runs BOTH synthetic deterministic positive/negative/mutation checks and a read-only checkout of frozen Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9`, verifies original blob SHA-1 `c375dd8f9388fb09bf0cb8c4c09a06f3a25403bc`, then runs the P05 pinned-source extraction plus 4177 arithmetic differential vectors and targeted sign-extension source mutation. A local developer can supply the exact original source file using the final command above. This tests candidate arithmetic, not a full Golden assembly build.

## Integration, authority and Go/No-Go

**Limited GO conditional on green dedicated CI** for owned, straight-line, no-effects scalar method admission and pinned AddWord candidate projection. **NO-GO** for full Golden source-assembly provenance, accepted RTL, independent equivalence, arbitrary C# extraction, branches/loops, or full HybridCPU. In particular, full compiler inputs, dependency assembly hashes/options and independently replayed Golden PE are absent. This exact source projection cannot be promoted to a complete assembly claim even if its HWIR validator passes.

Deferred integration: **INT-03** P05+P03+P02 must agree on typed HWIR and exact binding authority in a later serialized PR; do not modify their files here. **EXT-GOLD-01** needs a separately authorized reproducible Golden full-assembly environment. No auto-merge.
