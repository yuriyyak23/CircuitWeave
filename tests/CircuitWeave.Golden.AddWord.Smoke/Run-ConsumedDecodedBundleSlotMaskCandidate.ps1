param(
    [string]$ModelRoot = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE',
    [string]$CirctBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\circt-firtool-1.163.0\firtool-1.163.0\bin',
    [string]$OssBin = 'C:\Users\Yuriy\Desktop\CircuitWeave ExTool\final\packages\oss-cad-suite-2026-11-10\oss-cad-suite\bin',
    [string]$StudioRoot = 'C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main',
    [string]$SourceSnapshot = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\issue-packet-create-materialization-composition-v16\publication\snapshots\ad0c0ea7c5ff9f18bd8d4f53a21074c32350b2ac7f4065a49fbb77d95b44ac2c'),
    [string]$ArtifactDirectory = (Join-Path (Split-Path $PSScriptRoot -Parent) '..\artifacts\processor-20261114\consumed-decoded-bundle-slot-mask-v8')
)
$ErrorActionPreference = 'Stop'
$artifact = [IO.Path]::GetFullPath($ArtifactDirectory)
if (Test-Path -LiteralPath $artifact) { throw "Immutable artifact already exists: $artifact" }
New-Item -ItemType Directory -Path $artifact | Out-Null
$core = Join-Path $ModelRoot 'CloseToHSL\Core'
$sources = @(
    (Join-Path $core 'Pipeline\ExecutionFlow\StageFlow\CPU_Core.PipelineExecution.StageFlow.cs'),
    (Join-Path $core 'Pipeline\ExecutionFlow\Materialization\CPU_Core.PipelineExecution.Materialization.cs'),
    (Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.BundleIssuePacket.cs'),
    (Join-Path $core 'Pipeline\Core\RuntimeClusterAdmissionPreparation.IssuePacketLane.cs'),
    (Join-Path $core 'Decoder\DecodedBundleDescriptor.cs')
)
foreach ($source in $sources) { if (-not (Test-Path -LiteralPath $source -PathType Leaf)) { throw "Missing pinned model source: $source" } }
$repo = (Resolve-Path (Join-Path $PSScriptRoot '..\..')).Path
$oracleProject = Join-Path $repo 'tests\CircuitWeave.IssuePacketConsumedSlotsOracle\CircuitWeave.IssuePacketConsumedSlotsOracle.csproj'
dotnet run --project $oracleProject --configuration Release -- @sources $artifact
if ($LASTEXITCODE -ne 0) { throw 'Exact-source Roslyn oracle failed.' }
$smokeProject = Join-Path $PSScriptRoot 'CircuitWeave.Golden.AddWord.Smoke.csproj'
dotnet build $smokeProject --configuration Release --no-restore
if ($LASTEXITCODE -ne 0) { throw 'Producer Bridge/CLI build failed.' }
$cli = Join-Path $PSScriptRoot 'bin\Release\net11.0\CircuitWeave.Golden.AddWord.Smoke.dll'
$hwir = Join-Path $artifact 'consumed-slots.hwir.json'
$mlir = Join-Path $artifact 'consumed-slots.mlir'
$sourceManifest = Join-Path $artifact 'source-hashes.txt'
dotnet $cli --consumed-decoded-bundle-slot-mask-mlir @sources $hwir $mlir $sourceManifest
if ($LASTEXITCODE -ne 0) { throw 'Bridge rejected captured input bytes or HWIR validation failed.' }
$circtOpt = Join-Path $CirctBin 'circt-opt.exe'
if (-not (Test-Path -LiteralPath $circtOpt -PathType Leaf)) { throw "circt-opt not found: $circtOpt" }
$sv = & $circtOpt $mlir --lower-comb --export-verilog -o NUL
if ($LASTEXITCODE -ne 0) { throw 'CIRCT RTL export failed.' }
$rtl = Join-Path $artifact 'consumed-slots.sv'
[IO.File]::WriteAllText($rtl, (($sv -join "`n") + "`n"), [Text.UTF8Encoding]::new($false))
$oracleJsonl = Join-Path $artifact 'oracle.jsonl'
$vectorFile = Join-Path $artifact 'vectors.mem'
$python = Join-Path $repo 'tests\CircuitWeave.Golden.AddWord.Smoke\consumed_decoded_bundle_slot_rtl_test.py'
python $python $rtl $oracleJsonl $vectorFile $artifact $OssBin
if ($LASTEXITCODE -ne 0) { throw 'RTL/oracle trace or mutation sensitivity check failed.' }
$hashes = [ordered]@{}
foreach ($file in @($sources)) { $hashes[[IO.Path]::GetFileName($file)] = (Get-FileHash -LiteralPath $file -Algorithm SHA256).Hash.ToLowerInvariant() }
$artifacts = [ordered]@{}
foreach ($name in @('consumed-slots.hwir.json','consumed-slots.mlir','source-hashes.txt','consumed-slots.sv','oracle.jsonl','vectors.mem','consumed_slots_tb.sv','rtl-simulation.log','rtl-compile.log','mutant-simulation.log','mutant-compile.log','consumed_slots_zero_output_mutant.sv')) {
    $path = Join-Path $artifact $name
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Missing receipt artifact: $name" }
    $artifacts[$name] = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
}
$receipt = [ordered]@{
    schema = 'circuitweave.processor-consumed-decoded-bundle-slots/v1'
    status = 'RTL_SIMULATION_PASS_SOURCE_FACTS_ONLY'
    modelCommit = '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
    golden = '6946ccab9d888f7dae0a4d8e18480f436138acd9'
    sourceHashes = $hashes
    oracleVectors = 4240
    independentSimulation = 'Icarus comparison against dynamically compiled Roslyn-extracted Processor methods; zero-output mutant detected.'
    factBoundary = 'Packet lanes and current foreground transport descriptors are explicit independent inputs. No proof that they originate from the same live Processor cycle.'
    hwirDigest = (Select-String -LiteralPath (Join-Path $artifact 'consumed-slots.mlir') -Pattern 'canonical-hwir-sha256: ([0-9a-f]{64})').Matches.Groups[1].Value
    artifacts = $artifacts
}
$receiptPath = Join-Path $artifact 'simulation-receipt.json'
[IO.File]::WriteAllText($receiptPath, ($receipt | ConvertTo-Json -Depth 8), [Text.UTF8Encoding]::new($false))
$receiptSha = (Get-FileHash -LiteralPath $receiptPath -Algorithm SHA256).Hash.ToLowerInvariant()
Write-Host "PASS consumed decoded-bundle slot-mask RTL; vectors=4240; receipt-sha256=$receiptSha; artifacts=$artifact"
$publicationRoot = Join-Path $artifact 'publication'
$publishArgs = @('--consumed-decoded-bundle-slot-mask-publish') + $sources + @(
    $artifact, $publicationRoot,
    (Join-Path $SourceSnapshot 'source-inventory.json'),
    (Join-Path $SourceSnapshot 'captured-sources.json'),
    (Join-Path $SourceSnapshot 'source-dependencies.json'),
    $rtl,
    $receiptPath)
dotnet $cli @publishArgs
if ($LASTEXITCODE -ne 0) { throw 'Stable Studio candidate publication failed.' }
$consumer = Join-Path $repo 'tests\CircuitWeave.StudioConsumer.Local\Run.ps1'
$consumerOutput = Join-Path $artifact 'studio-consumer'
$consumerRun = & pwsh -NoProfile -ExecutionPolicy Bypass -File $consumer -StudioRoot $StudioRoot -Manifest (Join-Path $publicationRoot 'studio.project.json') -OutputDirectory $consumerOutput 2>&1
$consumerRun | Set-Content -LiteralPath (Join-Path $artifact 'studio-consumer-check.log') -Encoding utf8
if ($LASTEXITCODE -ne 0) { throw 'Read-only Studio consumer source selection/pagination/integrity checks failed.' }
Write-Host "PASS read-only Studio consumer; log=$(Join-Path $artifact 'studio-consumer-check.log')"
