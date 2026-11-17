param(
  [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
  [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
  [string]$OssSuite = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite',
  [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\issue-packet-lane-resolution-v2'),
  [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$run = Join-Path ([IO.Path]::GetTempPath()) ('cw-issue-packet-lane-' + [guid]::NewGuid().ToString('N'))
New-Item -ItemType Directory -Path $run | Out-Null
$packet = Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'
$classes = Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Scheduling\SlotLegality\SlotClassDefinitions.cs'
$bundle = Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Metadata\BundleMetadata.cs'
$mlir = Join-Path $run 'issue-packet-lane.mlir'
$oracle = Join-Path $run 'oracle-vectors.txt'
dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- --issue-packet-lane-resolution-mlir $packet $classes $bundle $mlir
if ($LASTEXITCODE -ne 0) { throw 'Source-bounded issue-packet lane HWIR generation failed.' }
dotnet run --project (Join-Path $PSScriptRoot '..\CircuitWeave.IssuePacketLaneOracle\CircuitWeave.IssuePacketLaneOracle.csproj') -- $packet $classes (Join-Path $ModelRoot 'CloseToHSL\Core\Pipeline\Scheduling\SlotPlacementMetadata.cs') $oracle
if ($LASTEXITCODE -ne 0) { throw 'Exact scalar lane resolver Roslyn oracle failed.' }
& (Join-Path $CirctBin 'circt-opt.exe') $mlir --lower-comb --export-verilog -o NUL | Set-Content -Encoding ascii (Join-Path $run 'issue-packet-lane.sv')
if ($LASTEXITCODE -ne 0) { throw 'Issue-packet lane RTL emission failed.' }
$tb = Join-Path $run 'tb.sv'
python (Join-Path $PSScriptRoot 'issue_packet_lane_resolution_rtl_test.py') (Join-Path $run 'issue-packet-lane.sv') $oracle $tb
if ($LASTEXITCODE -ne 0) { throw 'Issue-packet lane vector generation failed.' }
$env:PATH = (Join-Path $OssSuite 'bin') + ';' + (Join-Path $OssSuite 'lib') + ';' + $env:PATH
& (Join-Path $OssSuite 'bin\iverilog.exe') -g2012 -s tb -o (Join-Path $run 'sim.vvp') (Join-Path $run 'issue-packet-lane.sv') $tb
if ($LASTEXITCODE -ne 0) { throw 'Issue-packet lane RTL compilation failed.' }
& (Join-Path $OssSuite 'bin\vvp.exe') (Join-Path $run 'sim.vvp')
if ($LASTEXITCODE -ne 0) { throw 'Issue-packet lane exact-source comparison failed.' }
$dest = [IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $dest) { throw "Immutable artifact directory already exists: $dest" }
New-Item -ItemType Directory -Path $dest | Out-Null
Copy-Item $mlir (Join-Path $dest 'issue-packet-lane.mlir')
Copy-Item (Join-Path $run 'issue-packet-lane.sv') (Join-Path $dest 'issue-packet-lane.sv')
Copy-Item $tb (Join-Path $dest 'tb.sv')
Copy-Item $oracle (Join-Path $dest 'oracle-vectors.txt')
function Hash([string]$path) { (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant() }
$receipt = [ordered]@{
  schema = 'circuitweave.issue-packet-lane-resolution-run/v1'
  status = 'pass'
  modelCommit = '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
  modelInputs = @($packet,$classes,$bundle) | ForEach-Object { [ordered]@{ path = [IO.Path]::GetFullPath($_); sha256 = Hash $_ } }
  oracle = [ordered]@{ method = 'exact extracted scalar TryResolvePacketLane body and SlotClassLaneMap.GetLaneMask; minimal surrounding stubs'; vectors = 16000; sha256 = Hash $oracle }
  hwirMlirSha256 = Hash $mlir
  rtlSha256 = Hash (Join-Path $run 'issue-packet-lane.sv')
  testbenchSha256 = Hash $tb
  simulator = 'Icarus Verilog; 0 mismatches'
  scope = 'Scalar resolver function only. No Create iteration/order, occupancy state commit, decoded descriptor overload, execution handoff, stateful timing, or whole Processor equivalence.'
}
$receiptText = $receipt | ConvertTo-Json -Depth 8
[IO.File]::WriteAllText((Join-Path $dest 'run-receipt.json'), $receiptText, [Text.UTF8Encoding]::new($false))
if ($Publish) {
  $publicationRoot = Join-Path $dest 'publication'
  dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') -- --issue-packet-lane-publish $packet $classes $bundle $dest $publicationRoot
  if ($LASTEXITCODE -ne 0) { throw 'Issue-packet lane stable Studio snapshot publication failed.' }
}
Write-Host "Artifacts: $dest"
Write-Host "Temporary run: $run"
