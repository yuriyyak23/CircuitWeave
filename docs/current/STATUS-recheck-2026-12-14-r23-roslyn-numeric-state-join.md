# R47 Roslyn-derived numeric state transition across a CFG join — 2026-12-14

## Scope and repository state

- Core HEAD: `b6040c78300279ca1a3e96d56e6e572499612f63`; worktree contains unrelated and prior uncommitted changes. SDK `11.0.101`; `global.json` disables roll-forward.
- Diagnostic-only extension composing R44 typed state bindings, R45 Add/Convert bindings, R46 exact numeric ref-state source projection, and the existing predecessor-indexed value/state join validator/evaluator.
- No production BIR/HWIR schema, reader, writer, or admission behavior changed.

## Slice

The exact non-8080 `Fixture.Step(ref ushort state, byte delta, bool useDelta)` has two paths. The `useDelta` arm performs unchecked `ushort→byte` truncate, two `byte→int` zero-extends, `int Add`, `int→ushort` truncate, then `WriteState@v0→v1`. The other arm increments `ushort` state, writes `v0→v1`, explicitly reads state at v1, increments again, and writes `v1→v2`.

The Roslyn projector pins the method symbol and complete method syntax hash, exact ref/input types and roles, both arm operation trees, built-in conversions/Add, and the explicit post-write state read. Its CFG gate requires one direct Boolean branch, no helper calls, exactly three assignments to the bound ref target, every CFG block reachable, true/false edge reachability to their respective write blocks, and exactly one merge block with the final Add-write and second-increment-write blocks as its two predecessors. It maps those predecessor paths into a typed value phi and state phi: the Add arm supplies value/version 1, the repeated-write arm supplies value/version 2, and the joined state version is 3. This is a fixture-bound projection; Roslyn CFG does not provide production SSA or establish a general CFG→BIR builder.

Compiled C# and an independent formula agree over all `65,536 ushort × 5 boundary deltas {0,1,127,254,255} × 2 paths = 655,360` combinations. The Add sum remains bounded to 0..510. Refusals cover swapped phi values, swapped state versions, missing/extra predecessor edges, wrong joined version, missing/wrong-target/wrong-type state phi, wrong conversion opcode, stale repeated-write input, reordered compute/write operations, and pinned source mutations. A same-type changed Add operand remains structurally valid and is caught by the independent oracle.

## Commands and results

Run from `C:\Users\Yuriy\Desktop\CircuitWeave-main`:

```powershell
dotnet build tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --project tests\CircuitWeave.CWINT06.BehavioralMultiResultPrototype\CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-build --no-restore
```

Release build exited `0` with zero warnings/errors; full target runner exited `0`. R47 marker reports 655,360 comparisons, exact predecessor versions `1/2→3`, and cross-edge mutation refusals. Log: `TempEnv/current-head-r47-runner.log`, 15,134 bytes, SHA-256 `DCE46C986D76C8BD78F35DC88BA478FE2AE4DF15C72663B7DD73E6927E8DD3E9`.

## Pins and disposition

- `RoslynNumericRefStateJoinProjection.cs`: 23,829 bytes, SHA-256 `FFCB3BDB093C64367E5C7A41EC2AC8BBE9FD7BA345700B2687B0134794528C18`.
- `BehavioralEffectNumericStateJoinChecks.cs`: 17,828 bytes, SHA-256 `64DE0913CCDA24863A4A405164B4D687789B31A6D174EF3775B65331B3A22982`.
- Fixture method semantic SHA-256: `e55d489e7bcb78d7478960a98217202aa9788297f73fe3ba17d469c8dab077fa`.

`DiagnosticOnly`; production admission `NotAdmitted`, canonical HWIR/RTL `NotRun`. This receipt records only local test evidence and does not imply owner approval, timing/commit semantics, or actual ADC equivalence.
