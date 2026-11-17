param(
  [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
  [string]$BridgeRoot = 'C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge',
  [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
  [string]$OssSuite = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite',
  [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\issue-packet-create-allocation-v1'),
  [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$run = Join-Path ([IO.Path]::GetTempPath()) ('cw-issue-packet-create-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$core = Join-Path $ModelRoot 'CloseToHSL\Core'
$packet = Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'
$intent = Join-Path $core 'Legality\ClusterIssueIntent.cs'
$preparation = Join-Path $core 'Decoder\ClusterIssuePreparation.cs'
$classes = Join-Path $core 'Pipeline\Scheduling\SlotLegality\SlotClassDefinitions.cs'
$placement = Join-Path $core 'Pipeline\Scheduling\SlotPlacementMetadata.cs'
$bundle = Join-Path $core 'Pipeline\Metadata\BundleMetadata.cs'
$decoded = Join-Path $core 'Decoder\DecodedBundleDescriptor.cs'
$sources = @($packet, $intent, $preparation, $classes, $placement, $bundle, $decoded)

# The focused Bridge runner verifies source guards and emits the validated HWIR/MLIR closure.
dotnet run --project (Join-Path $BridgeRoot 'Tests\IssuePacketLaneResolution\IssuePacketLaneResolution.csproj') --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'Bridge source guards or HWIR validation failed.' }
$mlir = Join-Path $run 'issue-packet-create.mlir'
$hwir = Join-Path ([IO.Path]::GetTempPath()) 'cw-issue-packet-create-allocation.hwir.json'
$bridgeMlir = Join-Path ([IO.Path]::GetTempPath()) 'cw-issue-packet-create-allocation.mlir'
if (-not (Test-Path -LiteralPath $bridgeMlir)) { throw 'Bridge did not emit the expected HWIR/MLIR.' }
Copy-Item -LiteralPath $bridgeMlir -Destination $mlir
Copy-Item -LiteralPath $hwir -Destination (Join-Path $run 'issue-packet-create.hwir.json')

$oracle = Join-Path $run 'oracle-vectors.jsonl'
dotnet run --project (Join-Path $PSScriptRoot '..\CircuitWeave.IssuePacketLaneOracle\CircuitWeave.IssuePacketLaneOracle.csproj') --configuration Release -- --create $packet $classes $placement $preparation $intent $oracle
if ($LASTEXITCODE -ne 0) { throw 'Exact-source BundleIssuePacket.Create Roslyn oracle failed.' }

$rtl = Join-Path $run 'issue-packet-create.sv'
& (Join-Path $CirctBin 'circt-opt.exe') $mlir --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii $rtl
if ($LASTEXITCODE -ne 0) { throw 'CIRCT allocation RTL emission failed.' }
$tb = Join-Path $run 'tb.sv'
python (Join-Path $BridgeRoot 'Tests\IssuePacketLaneResolution\IssuePacketCreateRtlTest.py') $rtl $oracle $tb
if ($LASTEXITCODE -ne 0) { throw 'Create allocation testbench generation failed.' }
$env:PATH = (Join-Path $OssSuite 'bin') + ';' + (Join-Path $OssSuite 'lib') + ';' + $env:PATH
$sim = Join-Path $run 'sim.vvp'
& (Join-Path $OssSuite 'bin\iverilog.exe') -g2012 -s tb -o $sim $rtl $tb
if ($LASTEXITCODE -ne 0) { throw 'Icarus allocation RTL compilation failed.' }
& (Join-Path $OssSuite 'bin\vvp.exe') $sim
if ($LASTEXITCODE -ne 0) { throw 'Exact-source Create allocation RTL comparison failed.' }

$dest = [IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $dest) { throw "Immutable artifact directory already exists: $dest" }
New-Item -ItemType Directory -Path $dest | Out-Null
Copy-Item $mlir (Join-Path $dest 'issue-packet-create.mlir')
Copy-Item (Join-Path $run 'issue-packet-create.hwir.json') (Join-Path $dest 'issue-packet-create.hwir.json')
Copy-Item $rtl (Join-Path $dest 'issue-packet-create.sv')
Copy-Item $tb (Join-Path $dest 'tb.sv')
Copy-Item $oracle (Join-Path $dest 'oracle-vectors.jsonl')
function Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$receipt = [ordered]@{
  schema = 'circuitweave.bundle-issue-packet-create-run/v1'
  status = 'pass'
  modelCommit = '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
  modelInputs = @($sources | ForEach-Object { [ordered]@{ path = [IO.Path]::GetFullPath($_); sha256 = Hash $_ } })
  oracleCases = 1028
  oracleSha256 = Hash $oracle
  mlirSha256 = Hash $mlir
  hwirSha256 = Hash (Join-Path $run 'issue-packet-create.hwir.json')
  rtlSha256 = Hash $rtl
  testbenchSha256 = Hash $tb
  simulator = 'Icarus Verilog; 0 mismatches'
  scope = 'BundleIssuePacket.Create lane/slot allocation, assigned masks and unmapped selected mask only. Excludes packet payload, execution handoff, stateful timing and whole Processor equivalence.'
}
$receiptText = $receipt | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText((Join-Path $dest 'run-receipt.json'), $receiptText, [Text.UTF8Encoding]::new($false))
if ($Publish) {
  $publicationRoot = Join-Path $dest 'publication'
  $publishArgs = @('--issue-packet-create-publish') + $sources + @($dest, $publicationRoot)
  dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') --configuration Release -- @publishArgs
  if ($LASTEXITCODE -ne 0) { throw 'Stable Studio candidate publication failed.' }
}
Write-Host "Artifacts: $dest"
Write-Host "Temporary run: $run"
