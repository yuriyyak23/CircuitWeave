# Legacy join-operation refusal probe

Status: DiagnosticOnly/NotAdmitted. This fixture isolates the legacy fixed-diamond join-block preflight. It compares a pure six-block diamond with a same-shaped diamond whose join contains one pure, initialized scalar local copied from an exact byte parameter before returning the merged result.

The pure control is accepted and validated by both legacy `Build` and shared `BuildPureAssignmentCfg`. On the candidate, legacy `Build` refuses at the join-operations check with `BIRCFG0001 / Join must return a pure scalar expression and flow directly to exit.` Shared CFG accepts and validates the pure join declaration, then matches an independently compiled C# oracle over all 131,072 bool × byte × byte inputs. The declaration is otherwise unobserved, which keeps the input side-effect free; the source suppresses only the expected CS0219 warning on that declaration.

The immutable r3 receipt is `artifacts/csharp-hls/semantic-slices/20261212-bir-build-join-operation-refusal-r3/receipt.json`. It records the two superseded attempts explicitly: r1 stopped before invoking either builder because an assertion expected the wrong Roslyn operation shape; r2 invoked both builders, with legacy reaching the target refusal but shared refusing earlier on an inserted conversion. The accepted r3 uses a byte parameter initializer and reaches shared acceptance.

Run from the Core repository root with SDK 11.0.101:

```powershell
$project = 'tests/CircuitWeave.CWINT06.BIR.JoinOperationRefusalProbe/CircuitWeave.CWINT06.BIR.JoinOperationRefusalProbe.csproj'
$out = 'TempEnv/bir-build-join-operation-refusal-r3'
dotnet restore $project --property:MSBuildProjectExtensionsPath="$out/obj" --property:BaseIntermediateOutputPath="$out/obj/"
dotnet build $project --configuration Release --no-restore --property:MSBuildProjectExtensionsPath="$out/obj" --property:BaseIntermediateOutputPath="$out/obj/" --property:BaseOutputPath="$out/bin/"
dotnet "$out/bin/Release/net11.0/CircuitWeave.CWINT06.BIR.JoinOperationRefusalProbe.dll"
```

This measures one exact legacy boundary and one shared-path result; complete refusal parity, Build migration, production admission, public IR/schema, canonical HWIR, RTL, publication, and Studio routing remain open.
