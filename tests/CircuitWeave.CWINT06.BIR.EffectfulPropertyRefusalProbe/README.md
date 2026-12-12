# Effectful property getter refusal probe

Status: DiagnosticOnly/NotAdmitted. This fixture pins a valid, owned static Select(bool, byte): byte method with an exact six-block Roslyn diamond. Each arm has one exact-type simple local assignment. The true arm reads a static property whose getter increments a public counter and returns a byte.

The compiled C# oracle calls the getter exactly once. Before both lowering calls, the counter is reset to zero; after legacy Build and shared BuildPureAssignmentCfg refuse the source, it remains zero. Both return BIRCFG0001 / Unsupported operation kind PropertyReference. The fixture therefore checks that lowering refuses this effectful operation without executing it or silently removing its observable effect. It does not claim lowered equivalence, broad refusal parity, production admission, or Build migration.

Run from the Core repository root with SDK 11.0.101:

    $project = 'tests/CircuitWeave.CWINT06.BIR.EffectfulPropertyRefusalProbe/CircuitWeave.CWINT06.BIR.EffectfulPropertyRefusalProbe.csproj'
    $out = 'TempEnv/bir-effectful-property-refusal-r4'
    dotnet restore $project --artifacts-path $out
    dotnet build $project -c Release --no-restore --artifacts-path $out
    dotnet run --project $project -c Release --no-build --no-restore --artifacts-path $out

The immutable run receipt is artifacts/csharp-hls/semantic-slices/20261212-bir-effectful-property-refusal-r4/receipt.json. The fixture and receipt bind exact Core source, SDK/Roslyn tools, TPA metadata references, outputs, and command logs; sourceRevision remains NotEstablished.
