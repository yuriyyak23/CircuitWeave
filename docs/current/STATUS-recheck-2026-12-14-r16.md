# Core status recheck r16 · source-derived whole-array alias transition · 2026-12-14

## Snapshot and scope

Core HEAD at the R40 verification was `382efc8b50260febffb60c2268a5a707753dfc19`; before this receipt the worktree had 33 dirty paths (22 code/test and eleven documentation). SDK pin and active SDK were `11.0.101`. This receipt adds one documentation path; the current worktree has 34 dirty paths (22 code/test and twelve documentation).

R40 adds a test-only Roslyn operation projection for the exact body shape of `Fixture.ExchangeAlias(byte[] left, byte[] right, int readIndex, int writeIndex, byte value)`: read `left[readIndex]`, write `right[writeIndex] = value`, then read `left[readIndex]`. The normalized body SHA-256 is `b08ced9aaf88044eac3c752e8b74fa3b857a212ee657406a7847ceae3e43913e`. Roslyn binds the two receiver expressions to distinct formal symbols and preserves ordered memory effects. It does not infer a runtime alias relation from the arrays' types.

The fixture supplies exactly two whole-array relations, each with extent four: `MustAlias`, where both C# parameters reference the same four-byte array, and `ProvenDisjoint`, where they reference separate arrays/regions. No partial-overlap window, offset view, or dynamic alias analysis is covered. For all 8,192 combinations (two relations × four read indexes × four write indexes × 256 values), the emitted C# method, explicit typed model, and independent array transition agree on return value, final array bytes, pre-write SSA, versions and ordered trace. `MustAlias` advances the left view to version 1 after the right-view write; `ProvenDisjoint` leaves the left view at version 0 while the right advances to version 1. Caller-provided model images remain unchanged.

Eight boundary cases cover both relations, read/write access, and indexes `-1`/`4`. They compare the compiled `IndexOutOfRangeException` with the model's fault target, ordered partial trace, preserved pre-write read SSA when the write faults, unchanged memory and version 0. Source-shape refusals include a method missing the indexed write and a mutation that redirects the write from the right formal receiver to the left.

This establishes only a fixture-supplied whole-array `MustAlias` or `ProvenDisjoint` premise for one exact source shape. It does not prove arbitrary runtime aliasing, partial overlap, provenance, array length, initialization, CFG memory phis, physical timing, general memory effects or admission. The slice remains `DiagnosticOnly`; ADR-0020 memory admission is `Blocked`, canonical HWIR and RTL are `NotRun`.

## Verification

The exact scoped command sequence ran from the Core root on SDK `11.0.101`; restore/build/full runner exited `0/0/0`. Release build reported zero warnings and zero errors.

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

The final runner reports `validCases=8192`, `aliasRelations=MustAlias,ProvenDisjoint`, `boundaryFaultCases=8`, `aliasInferredFromType=false`, and `DiagnosticOnly/Blocked`. The complete runner log, including terminal exit, is [r40-cwint06-runner-final.log](../../TempEnv/r40-cwint06-runner-final.log), 13,755 B / SHA-256 `79A1483F5CA25F1569BDCB91B1E5F37984C712B644BB1925428E48985CDC6D71` (`terminal_runner_exit=0`).

Source and binary pins:

- `Experimental/RoslynByteArrayAliasProjection.cs`: 5,608 B, SHA-256 `1EE02701B8AB3FBA57F1CB9DAB51BAB5BAB900DBE4973A0207AE6CECB2601DE1`.
- `BehavioralEffectTransitionPrototypeChecks.cs`: 92,750 B, SHA-256 `BCFA195B84D5DB060B208864F1506832836F72DF3A50E6526D3627C30BB0AEB7`.
- Release runner DLL: 949,760 B, SHA-256 `255BB30B224A86C7C87424A77A14DF4D8C598F7C15775F1E3B79719B350A7F61`.

No shared/general alias-proof admission, production memory contract, scheduling/composition, canonical HWIR, RTL, publication, or UI integration follows from R40. R38/R39 receipts remain historical and are preserved.
