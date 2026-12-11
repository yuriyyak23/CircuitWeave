# Shared synthetic target-input reader fixture

This fixture contract lets the Core v3 same-run reader and HardwareBridge v2 analyzer-crosswalk reader consume the **same generated document and image bytes**. The committed item is the versioned generator entry point in `CircuitWeave.SameRunTargetInputsV1.Tests`; mutable output belongs under `TempEnv` and must be written to a new directory.

The generated case has ten small arbitrary analyzer-root byte arrays, two ProjectEvaluated analyzer rows, ten final `BeforeCoreCompile` Analyzer rows, and a 2/10/8 byte-relation result. The Core reader also needs one parseable managed PE in its synthetic runtime-image bundle. That anchor is the Core test harness assembly produced by the pinned build; it is **synthetic test data**, not a captured SDK/compiler runtime image and not dependency-closure evidence.

Both readers must receive the emitted fixture directory from one invocation. Independently building or regenerating the fixture in two repositories does not establish byte identity. The HardwareBridge reader verifies the Core-emitted index and every listed byte pin before invoking its reader.

Expected status is always `DiagnosticOnly/NotAdmitted`; dependency closure, generator callback execution, and accepted zero-output remain `NotEstablished`. This fixture changes no production reader, schema, writer, host, or admission behavior. It does not repair or replace the separate ignored GetHigh r3 capture bundle.

Run from the Core repository with the SDK pinned by `global.json` (`11.0.101`):

```powershell
$runRoot = Join-Path (Get-Location).Path 'TempEnv/u1-shared-reader-synthetic-<unique-run>'
$fixtureRoot = Join-Path $runRoot 'fixture'
dotnet restore tests/CircuitWeave.SameRunTargetInputsV1.Tests/CircuitWeave.SameRunTargetInputsV1.Tests.csproj `
  --artifacts-path (Join-Path $runRoot 'core-artifacts')
dotnet run --project tests/CircuitWeave.SameRunTargetInputsV1.Tests/CircuitWeave.SameRunTargetInputsV1.Tests.csproj `
  --configuration Release --no-restore --artifacts-path (Join-Path $runRoot 'core-artifacts') `
  -- --emit-shared-synthetic-v1 $fixtureRoot
```

Then pass that exact `$fixtureRoot` to the HardwareBridge test runner's `--shared-synthetic-v1` mode. Keep both readers' logs and the emitted fixture under `TempEnv`; retain only the bounded receipt and pins under `artifacts/csharp-hls/contract-verifications/`.
