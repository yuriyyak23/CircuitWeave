# BIR multi-local CFG pair diagnostic

This standalone harness compares the legacy `Build` wrapper with `BuildPureAssignmentCfg` for two exact source forms containing two simultaneously live merged locals. It checks exact symbol/signature, two-input predecessor maps, CFG topology, validation, exhaustive independent compiled-C# oracle results, paired refusal codes, instruction budget, and cancellation.

Run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair.csproj --artifacts-path TempEnv/bir-multilocal-cfg-pair-r2
dotnet build tests/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair.csproj -c Release --no-restore --artifacts-path TempEnv/bir-multilocal-cfg-pair-r2
dotnet run --project tests/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair/CircuitWeave.CWINT06.BIR.MultiLocalCfgPair.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/bir-multilocal-cfg-pair-r2
```

The result is `DiagnosticOnly/NotAdmitted`. It does not establish the full legacy refusal profile, production migration/admission, general CFG/SSA, canonical HWIR, RTL, publication, or 8080 U2/U3 admission.
