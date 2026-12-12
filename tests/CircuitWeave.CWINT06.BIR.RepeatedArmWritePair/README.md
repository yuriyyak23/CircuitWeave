# BIR repeated arm-write equivalence

This standalone diagnostic compares legacy `Build` and `BuildPureAssignmentCfg` for a single diamond where the true arm assigns the same return-live local twice (`right` followed by `left`) and the false arm assigns it once. It checks the exact source SHA, owned symbol/signature, six-block Roslyn source CFG, validated four-block BIR topology, the exact two predecessor keys for the merge, and last-write-wins behavior against an independently compiled C# oracle over all `bool × sbyte × sbyte` inputs.

Run from the Core repository root with SDK `11.0.101`:

```powershell
dotnet restore tests/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair.csproj --artifacts-path TempEnv/bir-repeated-arm-write-r2
dotnet build tests/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair.csproj -c Release --no-restore --artifacts-path TempEnv/bir-repeated-arm-write-r2
dotnet run --project tests/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair/CircuitWeave.CWINT06.BIR.RepeatedArmWritePair.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/bir-repeated-arm-write-r2
```

The fixture is `DiagnosticOnly/NotAdmitted`; it demonstrates equivalence only for this exact form. It does not close the full legacy refusal profile, general CFG/SSA, production admission, canonical HWIR, RTL, publication, source-to-RTL lineage, or 8080 U2/U3.

The immutable [receipt](../../artifacts/csharp-hls/semantic-slices/20261212-bir-repeated-arm-write-r2/receipt.json) is 3,340 B / SHA-256 `f2748d5b3604e97ec5bbcc95c98f3bd5d8e21fa2263dfc6df21977f2c9faf4d5`; it binds 21 inputs, 34 outputs, and 3 logs. SDK `11.0.101` / Roslyn `5.12.0.0` / `net11.0` restore/build/run exited `0/0/0`. `sourceRevision=NotEstablished`; only this exact source form has a paired equivalence result.
