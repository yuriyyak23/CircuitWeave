# BIR entry-operation refusal boundary

This standalone diagnostic fixes one source form with a scalar local initializer in the first ordinary Roslyn block before the conditional. The exact six-block Roslyn graph contains one operation in the condition block. Legacy `Build` refuses at its condition-block preflight with the pinned `BIRCFG0001` reason; `BuildPureAssignmentCfg` accepts, validates, and matches an independently compiled C# oracle over all `bool × sbyte × sbyte` inputs.

Run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BIR.EntryOperationProfile/CircuitWeave.CWINT06.BIR.EntryOperationProfile.csproj --artifacts-path TempEnv/bir-entry-operation-r2
dotnet build tests/CircuitWeave.CWINT06.BIR.EntryOperationProfile/CircuitWeave.CWINT06.BIR.EntryOperationProfile.csproj -c Release --no-restore --artifacts-path TempEnv/bir-entry-operation-r2
dotnet run --project tests/CircuitWeave.CWINT06.BIR.EntryOperationProfile/CircuitWeave.CWINT06.BIR.EntryOperationProfile.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/bir-entry-operation-r2
```

Status is `DiagnosticOnly/NotAdmitted`; source revision is not established because the Core tree is dirty. This establishes only this bounded legacy preflight refusal and shared-path oracle result. It does not claim legacy/shared equivalence, full refusal-profile coverage, general CFG/SSA, production admission, canonical HWIR, RTL, publication, source-to-RTL lineage, or 8080 U2/U3 admission.

The immutable [receipt](../../artifacts/csharp-hls/semantic-slices/20261212-bir-entry-operation-r1/receipt.json) is 3,138 B / SHA-256 `d7e8d60b60f56c69706bc82a33cae3b072ba823f7bc2c7b001da8c60f4585c3f`; it binds 12 inputs, 35 outputs, and 3 logs. SDK `11.0.101` / Roslyn `5.12.0.0` / `net11.0` restore/build/run exited `0/0/0`; independent oracle coverage is 131,072 vectors. `legacySharedEquivalence=NotEstablished`.
