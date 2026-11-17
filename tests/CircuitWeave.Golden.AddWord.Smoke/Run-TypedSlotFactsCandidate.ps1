param(
  [string]$ArtifactDirectory,
  [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
  [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
  [string]$OssSuite = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite'
)
$ErrorActionPreference = 'Stop'
$run = Join-Path ([IO.Path]::GetTempPath()) ('cw-typed-slot-facts-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$src = Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Scheduling\SlotLegality\SlotClassDefinitions.cs'
$mlir = Join-Path $run 'typed-slot.mlir'
$oracle = Join-Path $run 'oracle-vectors.txt'
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- --typed-slot-facts-mlir $src $mlir
if ($LASTEXITCODE -ne 0) { throw 'Typed-slot source-bound HWIR generation failed.' }
dotnet run --project (Join-Path $PSScriptRoot '..\CircuitWeave.TypedSlotSourceOracle\CircuitWeave.TypedSlotSourceOracle.csproj') -- $src $oracle
if ($LASTEXITCODE -ne 0) { throw 'Exact captured FromBundle Roslyn oracle failed.' }
& (Join-Path $CirctBin 'circt-opt.exe') $mlir --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii (Join-Path $run 'typed-slot.sv')
if ($LASTEXITCODE -ne 0) { throw 'Typed-slot RTL emission failed.' }
$tb = Join-Path $run 'tb.sv'
python (Join-Path $PSScriptRoot 'typed_slot_facts_rtl_test.py') (Join-Path $run 'typed-slot.sv') $tb $oracle
if ($LASTEXITCODE -ne 0) { throw 'Typed-slot vector generation failed.' }
$env:PATH = (Join-Path $OssSuite 'bin') + ';' + (Join-Path $OssSuite 'lib') + ';' + $env:PATH
& (Join-Path $OssSuite 'bin\iverilog.exe') -g2012 -s tb -o (Join-Path $run 'sim.vvp') (Join-Path $run 'typed-slot.sv') $tb
if ($LASTEXITCODE -ne 0) { throw 'Typed-slot RTL compilation failed.' }
& (Join-Path $OssSuite 'bin\vvp.exe') (Join-Path $run 'sim.vvp') 2>&1 | Tee-Object -FilePath (Join-Path $run 'simulation.log')
if ($LASTEXITCODE -ne 0) { throw 'Typed-slot source-projection comparison failed.' }
if ($ArtifactDirectory) {
  $artifact = [IO.Path]::GetFullPath($ArtifactDirectory)
  if (Test-Path -LiteralPath $artifact) { throw 'ArtifactDirectory must not exist.' }
  New-Item -ItemType Directory -Path $artifact | Out-Null
  foreach ($name in @('typed-slot.mlir','typed-slot.sv','oracle-vectors.txt','tb.sv','simulation.log')) {
    Copy-Item -LiteralPath (Join-Path $run $name) -Destination (Join-Path $artifact $name)
  }
  function Sha256([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
  $cases = (Get-Content -LiteralPath (Join-Path $run 'oracle-vectors.txt')).Count
  $sourceHash = Sha256 $src
  $firtoolVersion = (& (Join-Path $CirctBin 'circt-opt.exe') --version 2>&1 | Where-Object { $_ -match '^CIRCT firtool-' } | Select-Object -First 1)
  $receipt = [ordered]@{
    schema = 'circuitweave.typed-slot-facts-rtl-run/v1'
    status = 'PASS'
    modelHead = '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
    goldenCommit = '6946ccab9d888f7dae0a4d8e18480f436138acd9'
    source = [ordered]@{ path = [IO.Path]::GetFullPath($src); sha256 = $sourceHash }
    generator = [ordered]@{ path = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'Program.cs')); sha256 = (Sha256 (Join-Path $PSScriptRoot 'Program.cs')) }
    oracle = [ordered]@{ path = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\CircuitWeave.TypedSlotSourceOracle\Program.cs')); sha256 = (Sha256 (Join-Path $PSScriptRoot '..\CircuitWeave.TypedSlotSourceOracle\Program.cs')); method = 'Roslyn-extracted FromBundle and TypedSlotBundleFacts projection with explicit fact stubs' }
    runner = [ordered]@{ path = [IO.Path]::GetFullPath($PSCommandPath); sha256 = (Sha256 $PSCommandPath) }
    commands = @(
      "& '$([IO.Path]::GetFullPath($PSCommandPath))' -ArtifactDirectory '$artifact'",
      "dotnet run --project '$([IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj')))' -- --typed-slot-facts-mlir '$([IO.Path]::GetFullPath($src))' '$([IO.Path]::GetFullPath((Join-Path $run 'typed-slot.mlir')))'",
      "dotnet run --project '$([IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\CircuitWeave.TypedSlotSourceOracle\CircuitWeave.TypedSlotSourceOracle.csproj')))' -- '$([IO.Path]::GetFullPath($src))' '$([IO.Path]::GetFullPath((Join-Path $run 'oracle-vectors.txt')))'",
      "& '$([IO.Path]::GetFullPath((Join-Path $CirctBin 'circt-opt.exe')))' '$([IO.Path]::GetFullPath((Join-Path $run 'typed-slot.mlir')))' --lower-comb --export-verilog -o NUL",
      "python '$([IO.Path]::GetFullPath((Join-Path $PSScriptRoot 'typed_slot_facts_rtl_test.py')))' '$([IO.Path]::GetFullPath((Join-Path $run 'typed-slot.sv')))' '$([IO.Path]::GetFullPath((Join-Path $run 'tb.sv')))' '$([IO.Path]::GetFullPath((Join-Path $run 'oracle-vectors.txt')))'",
      "& '$([IO.Path]::GetFullPath((Join-Path $OssSuite 'bin\iverilog.exe')))' -g2012 -s tb -o '$([IO.Path]::GetFullPath((Join-Path $run 'sim.vvp')))' '$([IO.Path]::GetFullPath((Join-Path $run 'typed-slot.sv')))' '$([IO.Path]::GetFullPath((Join-Path $run 'tb.sv')))'; & '$([IO.Path]::GetFullPath((Join-Path $OssSuite 'bin\vvp.exe')))' '$([IO.Path]::GetFullPath((Join-Path $run 'sim.vvp')))'")
    tools = [ordered]@{
      sdk = (& dotnet --version).Trim()
      firtool = ([string]$firtoolVersion).Trim()
      iverilog = ((& (Join-Path $OssSuite 'bin\iverilog.exe') -V 2>&1 | Select-Object -First 1) -join '').Trim()
    }
    artifacts = [ordered]@{}
    simulation = [ordered]@{ tool = 'Icarus Verilog iverilog/vvp'; result = 'PASS'; comparedVectors = $cases; errors = 0; waveform = 'not-generated' }
    scope = 'Combinational source-bounded projection of typed slot bundle facts. Occupied/class/HardPinned facts are inputs; no lane allocation, admission, HardPinned lane-6 legality, state, clock/reset/stall/replay, scheduler, or CPU equivalence is claimed.'
  }
  foreach ($name in @('typed-slot.mlir','typed-slot.sv','oracle-vectors.txt','tb.sv','simulation.log')) { $receipt.artifacts[$name] = [ordered]@{ sha256 = (Sha256 (Join-Path $artifact $name)); byteLength = (Get-Item (Join-Path $artifact $name)).Length } }
  $receipt | ConvertTo-Json -Depth 10 | Set-Content -LiteralPath (Join-Path $artifact 'run-receipt.json') -Encoding utf8
}
Write-Host "Temporary run: $run"
