# BIR compound-assignment refusal

This standalone diagnostic pins a diamond with unchecked `x += right` in one arm. Roslyn must classify the operation as `ICompoundAssignmentOperation` with `BinaryOperatorKind.Add` and `IsChecked=false`. Legacy `Build` and `BuildPureAssignmentCfg` both refuse it with `BIRCFG0001`, each at its own exact guard and refusal message. Four compiled-C# vectors check the source fixture's runtime behavior only; neither route lowers the source, so no lowered equivalence is claimed.

Run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal.csproj --artifacts-path TempEnv/bir-compound-assignment-refusal-r1
dotnet build tests/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal.csproj -c Release --no-restore --artifacts-path TempEnv/bir-compound-assignment-refusal-r1
dotnet run --project tests/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal/CircuitWeave.CWINT06.BIR.CompoundAssignmentRefusal.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/bir-compound-assignment-refusal-r1
```

The immutable [receipt](../../artifacts/csharp-hls/semantic-slices/20261212-bir-compound-assignment-refusal-r1/receipt.json) is 3,698 B / SHA-256 `132a0776f9b52fcf4f66ccbf3b16cd5974fd6a91a2965236ab7679984d8591fe`; it pins 192 inputs, 35 outputs and 3 logs. Status is `DiagnosticOnly/NotAdmitted`, `sourceRevision=NotEstablished`. Full legacy refusal-profile coverage, general CFG/SSA, production admission and U2/U3 remain open.
