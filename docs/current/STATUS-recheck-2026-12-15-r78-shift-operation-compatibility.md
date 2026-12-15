# R78 · shift operation compatibility rows · 2026-12-15

## Revision and toolchain

Last recorded Core HEAD ref: `c5b4faca7bf61bd81673c177213b1a4691cd0695`. `git rev-parse --verify HEAD` and `git status --short` fail with `-1073741801`; exact current revision and full dirty inventory are `EvidenceUnavailable`. `global.json` pins .NET SDK `11.0.101` with roll-forward disabled. Studio WinUI and Golden were excluded.

## Compatibility slice

Extended the diagnostic operation compatibility fixture with all eight C# shift rows: left/right shift for signed and unsigned 32/64-bit result types. Each row verifies the operation catalog's operand/result count, no state effects, no overflow/fault, combinational profile, implemented materialization, and width-masked shift count. Positive signatures pass through scalar BIR, multi-result, and one-block CFG validators; a `ushort` shift-count mutation refuses in all three.

A Roslyn-built source fixture compiles eight matching C# methods. The source-derived BIR evaluator applies width-specific count masking, signed arithmetic right shift, and unsigned logical right shift; it agrees with compiled C# over 616 boundary value/count pairs. This is operation compatibility evidence only; it does not add timing, source admission, state semantics, or a scheduler claim.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release -v:q
dotnet run --no-build --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release
dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release -v:q
dotnet run --no-build --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj -c Release
```

All commands exited `0`; both Release builds had 0 warnings and 0 errors. The full prototype runner reported `addRows=9`, `convertRows=81`, `shiftRows=8`, `compiledShiftOracle=616`, then passed its diagnostic state/CFG and compatibility suite. PublicFrontend production state commit and refusal checks passed.

## Source pin

| File | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralScalarOperationCompatibilityChecks.cs` | 23616 | `a3b9d93a8d8391e779f6e5ba91fe03d2999e2884a6256b6091e0d9fc759c4a9d` |

Disposition remains `DiagnosticOnly/NotAdmitted`; RTL `NotRun`, Source→RTL `Unmapped`, qualification `NotEstablished`.
