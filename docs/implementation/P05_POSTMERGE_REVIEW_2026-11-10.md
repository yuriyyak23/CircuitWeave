# P05 post-merge audit — CFG admission and pinned Golden candidate safety

Date: 2026-11-10. Original PR: [#21](https://github.com/yuriyyak23/CircuitWeave/pull/21), merged as `0b7ff9b77fac3583759606cca58b5d1a39c49733`. Independent remediation branch was started from then-current `main` `85c45bea27eb79acb1a3bcd1c6e2753e175b6e8e`. This document records findings, not any claimed equivalence.

## Original acceptance evidence reviewed

- [P05 pinned-Golden workflow 42749685086](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42749685086): **success**, pinned commit/blob checkout, .NET restore/build, synthetic CFG/effects tests, and 4177 candidate arithmetic vectors.
- Original merged diff (six files) remained inside `src/CircuitWeave.Frontend.Roslyn/**`, `tests/CircuitWeave.P05.RoslynCfg/**`, `.github/workflows/cw-p05-roslyn-cfg.yml`, `docs/implementation/P05_*.md`.
- These tests qualify a *bounded candidate projection*, not the full Golden PE, accepted RTL, temporal behavior, synthesis, or formal proof.

## Found defects, remediation, and gates

| Finding | Exploit / failure | Fix / method | Regressions | Gate |
| --- | --- | --- | --- | --- |
| P05-A01 (high): subset-of-method `IOperation` could bypass effect admission | Caller passed a nested `IBlockOperation` containing only `return x;` while an outer `checked(x + 1)` executed before it; `AnalyzeBody` inspected effects only on the nested block, but CFG of the *whole* method | `RoslynHardwareBodyInspector.AnalyzeBody` now matches the supplied operation against Roslyn's actual **complete** owned method-body operation (tree, span, kind, syntax kind), before effect checks or CFG | Positive complete AddWord/helper and safe straight-line body; negative nested block with outer checked addition, full body checked overflow | `HWR0501` fail-closed for partial body; no `Admitted` verdict |
| P05-A02 (medium): self-consistent spoofed toolchain labels | `Extract` only checked nonempty SDK/language and a caller-computed SHA; a caller could present an arbitrary version label with a recomputed fingerprint | `RoslynHardwareFrontend.Extract` pins SDK `11.0.100-rc.2.26504.105`, C# `15.0` and already checked Roslyn assembly version for this frozen projection; nonqualified versions are rejected | positive exact manifest pins; negative forged SDK `fake-sdk-0.0.0`, C# `7.0`, each with a matching recomputed request hash | `HWR0511` for fake self-consistent labels; still **not** proof of original full Golden build environment |
| P05-A03 (medium): malformed nested DTO/reference image exceptions | Missing `HardwareBindingEntry` descendants could dereference null; direct `GoldenAddWordCandidateCompiler.Compile` could propagate corrupt PE/metadata failures or excessive inputs | `RoslynHardwareFrontend.Extract` and `RoslynHardwareBodyInspector.AnalyzeBody` issue typed `HWR0511`; direct compiler uses `HWG0602` for malformed binding and `HWG0604` for invalid/budget-exceeding or non-runtime-matching metadata (including valid-but-injected assembly images), `HWG0601` for oversized original source | null policy/source/hardware/evidence; empty/invalid/mutated corelib metadata image including direct compiler calls; direct null source contract; existing exact Golden remains positive | refuse instead of exception or spurious candidate |
| P05-A04 (medium): unrecognized profile could be reported `Admitted` | A pure method body was accepted even with binding profile `hwp-clocked-v1`, explicit clock, or checked-overflow hardware requirement | `AnalyzeBody` now gates `hwp-scalar-v1`, combinational-only kind, no clock/reset, wrap overflow, zero latency/II=1 when explicitly supplied | positive scalar `Run`; negatives clocked binding, unrecognized profile, checked overflow | `HWR0511`; no accidental temporal hardware admission |

## Scope and method traceability

- `AnalyzeBody`: complete-operation identity; exact owned semantic model; original IOperation effect gate; CFG reachability, returns, source-owned transitive helper effects, recursion and definite-assignment preflight. **No** branch, phi, loop, reflection, async, heap, clock, memory or unsupported calls.
- `Extract`: byte-owned source and core library, explicit qualified projection version pins, malformed DTO refusal. Original fixed Golden commit, Git blob and closure are still verified by the existing candidate compiler. Not a reusable compiler for arbitrary C#.
- `GoldenAddWordCandidateCompiler.Compile`: bounded reference image read/parse, defensive copy of explicitly supplied metadata (no hash-to-parse mutation window), byte-hash match to loaded runtime core library, and typed diagnostics before Roslyn compilation.
- `tests/CircuitWeave.P05.RoslynCfg/Program.cs`: all new positive/negative/mutation checks live alongside the previous 4177 pinned-source vectors; `.github/workflows/cw-p05-roslyn-cfg.yml` is the dedicated executable regression gate unchanged by this repair.

## Commands, reproducibility, and evidence

```bash
git fetch origin main
git diff --name-only origin/main...HEAD
dotnet --info
dotnet restore tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj
dotnet build tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-build
dotnet run --project tests/CircuitWeave.P05.RoslynCfg/CircuitWeave.P05.RoslynCfg.csproj -c Release --no-build -- pinned-golden/HybridCPU_ISE/CloseToHSL/Core/Execution/Scalar/ALU/ScalarAluOps.cs samples/HybridCPU/bindings.v0.2.json
```

Sandbox has no installed .NET SDK: local restore/build/run **NOT RUN**. The original PR #21's final P05 workflow is green (URL above). The repair's initial [CI run 42806585568](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42806585568) was **RED** (existing async refusal expected both HWR0501 and HWR0400; short-circuit suppressed HWR0400). The code was corrected to retain original effect-specific diagnostics while still fail-closing partial source roots in commit `4f1dc5a6890003cbb3f482c4e7d4818936c6df69`. The *repair PR's latest* CI must be evaluated against its own HEAD before review. Version, run ID and outcome must be taken from actual new GitHub Actions log, not inferred from the old green result.

## Result and remaining integration gates

**Limited GO only after repair CI is green** for the exact bounded AddWord → typed HWIR candidate route and straight-line scalar CFG/effect admission. **NO-GO** for independent equivalence, accepted RTL, formal, original full Golden assembly provenance, and broader CPU/temporal architecture. Original source is still intentionally untouched; `P03/P02` and `EXT-GOLD-01` require separate authorized serial integration. No auto-merge or changes outside P05-owned paths.
