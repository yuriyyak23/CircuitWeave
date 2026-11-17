# Pinned AddWord Studio publication

`studio publish-addword` shares the bounded AddWord compilation and scalar HWIR
validation with `candidate addword`. It publishes a content-addressed structural
snapshot using `StudioSnapshotPublisher`. It does not emit RTL or claim verification.
The current CLI routes this bounded candidate through HardwareBridge and validates the scalar HWIR. This is not general Processor elaboration or a full-assembly compilation.

The existing P14 fixture is checked against the compiler's pinned Git blob SHA-1
and SHA-256 before use; it is not a substitute for the separate requirement to
obtain the pinned Git commit when running Studio's Git-based launcher. From the
CircuitWeave checkout in PowerShell:

```powershell
$workspace = Join-Path $env:TEMP 'cw-addword-codex'
New-Item -ItemType Directory -Force $workspace | Out-Null
dotnet run --project src/CircuitWeave.Cli -- studio publish-addword `
  --golden-source (Resolve-Path tests/CircuitWeave.P14.Cli/fixtures/ScalarAluOps.golden.txt).Path `
  --manifest (Resolve-Path samples/HybridCPU/bindings.v0.2.json).Path `
  --output $workspace
```

Open `$workspace\studio.project.json` with Studio's `Run-CircuitWeave-Studio.cmd`.
`Run-HybridCpu-AddWord.cmd` separately requires a Git checkout containing commit
`6946ccab9d888f7dae0a4d8e18480f436138acd9`; the local ISE checkout currently lacks it.
Tests: `dotnet run --project tests/CircuitWeave.P14.Cli` and
`dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -- <pinned-source> <manifest>`.
