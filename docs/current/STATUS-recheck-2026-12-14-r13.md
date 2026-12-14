# Core status recheck r13 · Roslyn CFG predicate polarity and path normalization · 2026-12-14

## Snapshot and scope

Core HEAD at the R37 test run was `382efc8b50260febffb60c2268a5a707753dfc19`, with 28 dirty paths (20 code/test and eight documentation); the new r13 receipt makes the current count 29 (20 code/test and nine documentation). SDK pin and active SDK were `11.0.101`. R37 extends the bounded, test-only `BehavioralRoslynCfgPathEnumerator`: callers may bind a Roslyn branch operation to a typed predicate value ID and an inversion bit; traversed paths carry predicate expectations, equal repeated constraints normalize to one entry, and contradictory repeated constraints omit that terminal path. The path cap remains based on terminal paths visited, including contradictory paths.

Polarity recognition is supplied by each caller. The current R37 fixture callbacks bind either a direct Boolean parameter reference or unary built-in `!` applied directly to that parameter. They do not prove equivalence for arbitrary Boolean expressions, casts, user-defined operators, aliases, or logically equivalent predicates. A missing callback binding still refuses. The callback and its SSA/value mapping are trusted inputs to the enumerator, not source-derived proof.

## Verification

Commands run from the Core root on SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore
```

Build and full runner exited `0/0`; the Release build reported zero warnings and zero errors. The R35 explicit-ref test still passes its four source/oracle vectors and its missing-predicate-binding refusal. The R37 held-out path tests cover two source methods over all four Boolean input/state combinations each: each CFG has two feasible normalized paths, contradictory paths are pruned, the same predicate is retained once, compiled C# agrees with the independent truth table for eight comparisons total, and an unbound nested/negated predicate refuses. R24 `ToggleWhenReady` now binds its enumerated Roslyn predicates to typed argument SSA values and maps the three feasible paths into its existing fixture projection; its eight-vector oracle still passes. No broader CFG-shape, arbitrary-expression, or production BIR coverage is claimed.

`TempEnv/r37-cfg-predicate-build.log`: 835 B, SHA-256 `13084B5555696209128677FFB6052AFC1B45E043F890434EC7ED8F0C959E0380`.

`TempEnv/r37-cfg-predicate-run.log`: 12,951 B, SHA-256 `BAEC63302C147D78DDB8AA37F61036EE11ADD453A4D8074E247AA5BC4C2AD611`.

Source and binary pins:

- `Experimental/BehavioralRoslynCfgPathEnumerator.cs`: 6,902 B, SHA-256 `31DBB3A75835F6385D8AC4D803691E41108E6EB9B1D97010D53487F06F577EC8`.
- `BehavioralRoslynCfgPathEnumeratorChecks.cs`: 5,091 B, SHA-256 `9857C7A3077A6CF8AF58AA5C9723A90FBF65CD2F9E68FD552A340DCB67DA1CBC`.
- `BehavioralEffectRefStateWriteChecks.cs` (R35 caller): 20,403 B, SHA-256 `5CDAC02502687DE7437A80EFA374D07B412DEE1A1E9F5B585AA71CCA89E278A1`.
- `BehavioralEffectTransitionPrototypeChecks.cs` (R24 conjunction integration): 68,636 B, SHA-256 `F5E849BF014F5D4DEE84D0848AC7BF6BDA15048C98683767D9B278271548B3B4`.
- `Program.cs` (runner registration): 232,523 B, SHA-256 `A0C8482990D9BD3177187FFAC46911A170EE3AA677D0C211F1EF53869176097E`.
- Release runner DLL: 921,600 B, SHA-256 `1B3666FAA760DC28F98D8E0D1EF99B33A6321E5354BBB7C67303F3B7C3705CDF`.

R37 is `DiagnosticOnly`. It does not create or admit production BIR/SSA, general expression equivalence, source-to-effect lowering, helper/fault semantics, timing/clock/commit behavior, canonical HWIR, RTL or publication. Applicable production state/effect admission remains gated by ADR-0020.
