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
    $special = @('CircuitWeave.Golden.AddWord.Smoke','CircuitWeave.IsolatedRawBundleOracle','CircuitWeave.StudioConsumer.Interop','CircuitWeave.StudioConsumer.Local')
    $results = foreach($directory in Get-ChildItem (Join-Path $root 'tests') -Directory | Sort-Object Name) {
        $name=$directory.Name
        $project=Join-Path $directory.FullName ($name+'.csproj')
        if(-not (Test-Path -LiteralPath $project) -or $name -in $special) {continue}
        $log=Join-Path $output ($name+'.log')
        if($windowsHost -and $name -in $linuxOnly) {
            [ordered]@{project=$name;status='Blocked';exitCode=$null;reason='Linux-only path/process/permission or CIRCT execution contract; no pass claimed.';log=$null}
            continue
        }
        $arguments=@()
        if($name -eq 'CircuitWeave.ClockedEnable.Smoke') { $arguments=@('--',(Join-Path $output 'synthetic-clock-enable')) }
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
