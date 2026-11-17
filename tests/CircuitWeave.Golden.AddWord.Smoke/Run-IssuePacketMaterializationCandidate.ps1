param(
  [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
  [string]$BridgeRoot = 'C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge',
  [string]$OssBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite\bin',
  [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\issue-packet-materialization-eligibility-v1'),
  [switch]$Publish
)
$ErrorActionPreference = 'Stop'
$core = Join-Path $ModelRoot 'CloseToHSL\Core'
$materialization = Join-Path $core 'Pipeline\ExecutionFlow\Materialization\CPU_Core.PipelineExecution.Materialization.cs'
$packet = Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'
$lane = Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.IssuePacketLane.cs'
$oracle = Join-Path ([IO.Path]::GetTempPath()) 'issue-packet-materialization-oracle-v1.jsonl'
dotnet run --project (Join-Path $PSScriptRoot '..\CircuitWeave.IssuePacketMaterializationOracle\CircuitWeave.IssuePacketMaterializationOracle.csproj') --configuration Release -- $materialization $packet $lane $oracle
if ($LASTEXITCODE -ne 0) { throw 'Exact-source materialization eligibility oracle failed.' }
$bridgeRunner = Join-Path $BridgeRoot 'Tests\IssuePacketMaterializationEligibility\Run-IssuePacketMaterializationEligibility.ps1'
& $bridgeRunner -OracleJsonl $oracle -OssBin $OssBin -ArtifactDirectory $ArtifactDirectory
if ($LASTEXITCODE -ne 0) { throw 'Bridge materialization eligibility RTL comparison failed.' }
if ($Publish) {
  $publicationRoot = Join-Path ([IO.Path]::GetFullPath($ArtifactDirectory)) 'publication'
  $publishArgs = @('--issue-packet-materialization-publish', $materialization, $packet, $lane, [IO.Path]::GetFullPath($ArtifactDirectory), $publicationRoot)
  dotnet run --project (Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj') --configuration Release -- @publishArgs
  if ($LASTEXITCODE -ne 0) { throw 'Stable Studio materialization candidate publication failed.' }
}
Write-Host "Artifacts: $ArtifactDirectory"
