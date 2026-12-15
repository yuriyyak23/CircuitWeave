# R69 · typed BIR path predicates · 2026-12-15

## Revision and toolchain

Core HEAD ref/reflog resolves to `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse HEAD` and `git status --short` produced no output and fail with `-1073741801`; full dirty inventory is `EvidenceUnavailable`, and this receipt does not claim a clean tree. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled; `dotnet --version` returned `11.0.101`. `CircuitWeave.Studio.WinUI` was excluded.

## Typed transition change

`BehavioralStateTransitionEventProjector` now puts an explicit true and false path predicate on every conditional control-flow event. Each predicate binds the condition's SSA value, expected Boolean value, and target block. The projector now refuses undefined conditions and values whose static BIR type is not Boolean. This makes branch path conditions inspectable in the common typed transition result while keeping the route diagnostic-only; it does not add helper/fault execution, loop semantics, timing, production admission, or HWIR.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; 0 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
# exit 0; full diagnostic compatibility, CFG/state, helper/fault prototype and synthetic HWIR/MLIR checks
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; 1020 pre-existing CS1591 warnings, 0 errors
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
# exit 0; production-assembly typed snapshot commit checks and public frontend regressions
```

Mutations for missing and non-Boolean predicates refused; branch path records and the full runner passed. ADC, RTL and Source→RTL remain `NotRun`/`Unmapped` as applicable; no acceptance or qualification state is promoted.

## Source pins at verification

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralStateTransitionEventProjector.cs` | 14973 | `e17461df62b1bfea98ab5e122c26b9a8effafb9a9417af30b885ec5f0659cd56` |
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralStateTransitionEventProjectionChecks.cs` | 11150 | `8c37987e0603fb6f7ab242c0a401712d98398edcfc29320966468f37e25fe378` |
