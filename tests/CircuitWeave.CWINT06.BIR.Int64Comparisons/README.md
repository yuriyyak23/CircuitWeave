# BIR Int64 comparisons diagnostic

This standalone harness checks the internal scalar builder for all six built-in comparisons over exact `long` and `ulong` signatures. It validates typed 64-bit operands and Boolean results, compares against an independently compiled C# oracle for signed/unsigned boundaries plus deterministic vectors, and exercises signedness mutation plus invalid-result, mixed-width, and overloaded-operator refusals.

Run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BIR.Int64Comparisons/CircuitWeave.CWINT06.BIR.Int64Comparisons.csproj --artifacts-path TempEnv/bir-int64-comparisons-r2
dotnet build tests/CircuitWeave.CWINT06.BIR.Int64Comparisons/CircuitWeave.CWINT06.BIR.Int64Comparisons.csproj -c Release --no-restore --artifacts-path TempEnv/bir-int64-comparisons-r2
dotnet run --project tests/CircuitWeave.CWINT06.BIR.Int64Comparisons/CircuitWeave.CWINT06.BIR.Int64Comparisons.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/bir-int64-comparisons-r2
```

The result is `DiagnosticOnly/NotAdmitted`. It does not establish a producer route, canonical HWIR, RTL, publication, source-to-RTL lineage, or 8080 U2/U3 admission.
