# CWINT06 BIR exception-edge refusal fixture

Status: `DiagnosticOnly/NotAdmitted`. This standalone fixture pins one C# source body and exact owned method symbol, inspects the Roslyn control-flow graph, then exercises both existing builder entry points. It does not claim lowered equivalence or admission to Behavioral IR.

The source is `Fixture.Exact.Select(bool, sbyte)` with a direct return on one arm and `throw null!` on the other. Roslyn compiles it, produces a five-block CFG, and reports one `Throw` successor with no destination. The source has no try/catch/finally syntax. The throw block's `BranchValue` is a `Conversion`; the evidence does not claim it is an `IThrowOperation`.

Expected results:

- `Build`: refuse with `BIRCFG0001`, reason `Roslyn CFG is outside the single-condition, two-arm, one-join profile.`
- `BuildPureAssignmentCfg`: refuse with `BIRCFG0001`, reason `CFG contains a loop, exception/unsupported edge, effectful branch, or non-scalar return.`

Reproduce from the Core repository root with SDK `11.0.101`:

```powershell
$out = Join-Path (Get-Location) 'TempEnv/bir-exception-edge-r1'
$project = 'tests/CircuitWeave.CWINT06.BIR.ExceptionEdgeRefusal/CircuitWeave.CWINT06.BIR.ExceptionEdgeRefusal.csproj'
dotnet restore $project --artifacts-path $out
dotnet build $project -c Release --no-restore --artifacts-path $out
dotnet run --project $project -c Release --no-build --no-restore --artifacts-path $out
```

The immutable receipt is [here](../../artifacts/csharp-hls/semantic-slices/20261212-bir-exception-edge-r1/receipt.json), 7,811 B / SHA-256 `f7802bd9d0cf37fcc292a0da5c61c4bc3bc9dca581e4990b990737fe3774e46d`; it binds 9 inputs, 9 outputs, and 3 logs. The full legacy refusal profile, general CFG/SSA, and U2 remain open. Source→RTL is `Unmapped`; canonical HWIR, RTL, publication, and Studio gates are `NotRun`. SDK closure completeness is false, and `sourceRevision=NotEstablished`.
