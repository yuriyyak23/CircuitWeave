param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
$root = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..'))
$output = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $output) { throw 'Use a new output directory.' }
$allowed = $root.TrimEnd('\') + '\'
$temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not ($output.StartsWith($allowed,[StringComparison]::OrdinalIgnoreCase) -or $output.StartsWith($temporary,[StringComparison]::OrdinalIgnoreCase))) { throw 'Output must be producer or TEMP.' }
for ($d=[IO.DirectoryInfo]::new($output); $null -ne $d; $d=$d.Parent) { if($d.Exists -and ($d.Attributes -band [IO.FileAttributes]::ReparsePoint)) {throw 'Linked output refused.'} }
New-Item -ItemType Directory -Path $output | Out-Null
Push-Location $root
try {
    $windowsHost = [Environment]::OSVersion.Platform -eq [PlatformID]::Win32NT
    $linuxOnly = @('CircuitWeave.EXT01.ToolProfile','CircuitWeave.EXT16.Optimization','CircuitWeave.P06.VerificationLadder','CircuitWeave.P10.ToolBridge.Security','CircuitWeave.P00.Circt.Recovery')
    $manualInputs = @{
        'CircuitWeave.BundleProgressGoldenDiff' = 'Exact current and Golden source files, and a new output directory.'
        'CircuitWeave.HybridCPU.SchedulerOuterGateRefresh.Smoke' = 'Pinned scheduler and admission sources, reviewed commit, and a new output directory.'
        'CircuitWeave.IsolatedRawBundleOracle' = 'Isolated model assembly and an absolute output file.'
        'CircuitWeave.IssuePacketConsumedSlotsOracle' = 'Captured stage, materialization, packet, lane and decoded-descriptor sources.'
        'CircuitWeave.IssuePacketLaneOracle' = 'Captured packet, class and placement sources, and a .NET 10 runtime.'
        'CircuitWeave.IssuePacketMaterializationOracle' = 'Captured materialization, packet and lane sources, and a .NET 10 runtime.'
        'CircuitWeave.IssuePacketNonScalarOracle' = 'Captured stage, decoded descriptor, lane and packet sources.'
        'CircuitWeave.PacketOwner.PairedStoreOracle' = 'Pinned isolated Model assembly, source root and new output file.'
        'CircuitWeave.PacketOwner.RuntimeOracle' = 'Pinned isolated Model assembly, captured evidence and TEMP output file.'
        'CircuitWeave.PacketOwner.StoreOracle' = 'Pinned isolated Model assembly, source root and new output file.'
        'CircuitWeave.StudioConsumer.Interop' = 'Pinned Studio consumer checkout and a producer manifest.'
        'CircuitWeave.StudioConsumer.Local' = 'Isolated Studio source copy and a producer manifest.'
        'CircuitWeave.TypedSlotSourceOracle' = 'Captured SlotClassDefinitions.cs and a new vector output file.'
    }
    $results = foreach($directory in Get-ChildItem (Join-Path $root 'tests') -Directory | Sort-Object Name) {
        $name=$directory.Name
        $project=Join-Path $directory.FullName ($name+'.csproj')
        if(-not (Test-Path -LiteralPath $project)) {continue}
        if($manualInputs.ContainsKey($name)) {
            Write-Host "$name : Blocked (fixture-specific inputs required)"
            [ordered]@{project=$name;status='Blocked';exitCode=$null;reason=$manualInputs[$name];log=$null}
            continue
        }
        $log=Join-Path $output ($name+'.log')
        $projectXml = [xml](Get-Content -LiteralPath $project -Raw)
        $legacyBridgeReference = $projectXml.SelectSingleNode('/Project/ItemGroup/ProjectReference[@AdditionalProperties="EnableBridgeHwirLegacyFixtures=true"]')
        if ($null -ne $legacyBridgeReference) {
            Write-Host "$name : Blocked (explicit legacy Bridge inputs required)"
            [ordered]@{project=$name;status='Blocked';exitCode=$null;reason='Run this fixture with -p:EnableBridgeHwirLegacyFixtures=true, the exact Core checkout and SDK pins, and its source or artifact arguments where applicable.';log=$null}
            continue
        }
        if($windowsHost -and $name -in $linuxOnly) {
            [ordered]@{project=$name;status='Blocked';exitCode=$null;reason='Linux-only path/process/permission or CIRCT execution contract; no pass claimed.';log=$null}
            continue
        }
        $arguments=@()
        if($name -eq 'CircuitWeave.ClockedEnable.Smoke') { $arguments=@('--',(Join-Path $output 'synthetic-clock-enable')) }
        if($name -eq 'CircuitWeave.EXT05.Sby') { $arguments=@('--','--unit') }
        & dotnet run --project $project --configuration Release @arguments *> $log
        $code=$LASTEXITCODE
        $status=if($code -eq 0){'PassedHarness'}elseif($code -eq 42){'Blocked'}else{'Failed'}
        Write-Host "$name : $status ($code)"
        [ordered]@{project=$name;status=$status;exitCode=$code;log=$log;reason='Harness result only; native tool and independent hardware proof scope is stated in log.'}
    }
    $report=[ordered]@{schema='circuitweave.processor-test-run/v1';sdk=(& dotnet --version);configuration='Release';results=@($results);separateChecks=@('Exact raw Golden smoke/publication','ProjectReferenceAudit completeness','Current Studio source interop in TEMP','CIRCT/Icarus repeat composition');limitation='PassedHarness is not hardware verification. Linux-only and native proof gaps remain Blocked.'}
    $report | ConvertTo-Json -Depth 6 | Set-Content -LiteralPath (Join-Path $output 'results.json') -Encoding utf8
    if(@($results | Where-Object status -eq 'Failed').Count -gt 0) {throw 'Applicable test harness failures remain; inspect results.json.'}
} finally {Pop-Location}
