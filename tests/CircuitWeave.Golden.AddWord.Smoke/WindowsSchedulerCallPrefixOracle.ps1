param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$SchedulerSource,
    [Parameter(Mandatory=$true)][string]$MethodSource,
    [Parameter(Mandatory=$true)][string]$Circt,
    [Parameter(Mandatory=$true)][string]$Iverilog,
    [Parameter(Mandatory=$true)][string]$Vvp
)
$ErrorActionPreference = 'Stop'
foreach ($path in @($OutputDirectory,$Project,$SchedulerSource,$MethodSource,$Circt,$Iverilog,$Vvp)) {
    if (-not [IO.Path]::IsPathFullyQualified($path)) { throw 'All paths must be absolute.' }
}
$out=[IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'Output directory must not exist.' }
$desktop=[Environment]::GetFolderPath('Desktop')
foreach ($name in @('HybridCPU ISE','HybridCPU Compilers')) {
    $protected=[IO.Path]::GetFullPath((Join-Path $desktop $name))
    if ($out.Equals($protected,[StringComparison]::OrdinalIgnoreCase) -or $out.StartsWith($protected.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)) { throw 'Output inside protected tree forbidden.' }
}
for ($dir=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($out)); $dir -ne $null; $dir=$dir.Parent) {
    if ($dir.Exists -and ($dir.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Linked output ancestor unsupported.' }
}
$pins=@(
 @{path=$SchedulerSource; hash='c7e675d76bb4eed9ecccb0b20c13c973895cce556e93c21457d966add731d8bf'},
 @{path=$MethodSource; hash='4ecfa34a01d71033b9d6c0b3f2ce752cb50ff8d6004b3a2ba3d6f1c5710e340d'},
 @{path=$Circt; hash='8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85'},
 @{path=$Iverilog; hash='d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87'},
 @{path=$Vvp; hash='85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797'})
foreach ($pin in $pins) { if ((Get-FileHash -LiteralPath $pin.path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.hash) { throw 'Source or tool hash differs.' } }
$projectFull=[IO.Path]::GetFullPath($Project)
$projectHash=(Get-FileHash -LiteralPath $projectFull -Algorithm SHA256).Hash.ToLowerInvariant()
function Read-ProjectEvaluation {
    $raw=& dotnet msbuild $projectFull -nologo '-getProperty:Configuration,TargetFramework,DefineConstants,EnableInternalTestHooks,CheckForOverflowUnderflow' '-getItem:Compile' '-p:Configuration=Debug' '-p:EnableInternalTestHooks=true'
    if ($LASTEXITCODE -ne 0) { throw 'MSBuild evaluation failed.' }
    $evaluated=($raw | Out-String) | ConvertFrom-Json
    $properties=$evaluated.Properties
    if ($properties.Configuration -ne 'Debug' -or $properties.TargetFramework -ne 'net11.0' -or $properties.EnableInternalTestHooks -ne 'true' -or
        $properties.CheckForOverflowUnderflow -ne 'false' -or @($properties.DefineConstants -split ';') -notcontains 'TESTING') {
        throw 'Unsupported evaluated configuration or overflow mode.'
    }
    foreach ($source in @($SchedulerSource,$MethodSource)) {
        $full=[IO.Path]::GetFullPath($source)
        $matches=@($evaluated.Items.Compile | Where-Object { [String]::Equals([IO.Path]::GetFullPath($_.FullPath),$full,[StringComparison]::OrdinalIgnoreCase) })
        if ($matches.Count -ne 1) { throw 'Scheduler source is not uniquely active in evaluated Compile.' }
    }
    return $properties
}
$evaluatedBefore=Read-ProjectEvaluation
New-Item -ItemType Directory -Path $out | Out-Null
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..')); Push-Location $repo
try {
    $mlir=Join-Path $out 'prefix.mlir'; $vectors=Join-Path $out 'vectors.txt'; $rtl=Join-Path $out 'prefix.sv'; $sim=Join-Path $out 'prefix.vvp'; $wave=Join-Path $out 'prefix.vcd'
    & dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -- --scheduler-call-hwir $SchedulerSource $MethodSource $mlir
    if ($LASTEXITCODE -ne 0) { throw 'HWIR generation failed.' }
    & dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -- --scheduler-counter-vectors $MethodSource $vectors
    if ($LASTEXITCODE -ne 0) { throw 'Source projection failed.' }
    $lines=& $Circt --export-verilog $mlir -o NUL
    if ($LASTEXITCODE -ne 0) { throw 'CIRCT failed.' }
    [IO.File]::WriteAllText($rtl,($lines -join "`n")+"`n",[Text.UTF8Encoding]::new($false))
    $bin=[IO.Path]::GetDirectoryName($Iverilog); $env:PATH=$bin+';'+(Join-Path ([IO.Directory]::GetParent($bin).FullName) 'lib')+';'+$env:PATH
    $bench=Join-Path $PSScriptRoot 'SchedulerSourceVectors.sv'
    & $Iverilog -g2012 -s scheduler_source_vector_tb -o $sim $rtl $bench
    if ($LASTEXITCODE -ne 0) { throw 'Icarus compile failed.' }
    & $Vvp $sim ("+vectors="+$vectors) ("+waveform="+$wave)
    if ($LASTEXITCODE -ne 0) { throw 'Icarus simulation failed.' }
    $evaluatedAfter=Read-ProjectEvaluation
    if ((Get-FileHash -LiteralPath $projectFull -Algorithm SHA256).Hash.ToLowerInvariant() -ne $projectHash -or
        ($evaluatedBefore | ConvertTo-Json -Compress) -ne ($evaluatedAfter | ConvertTo-Json -Compress)) { throw 'Project or evaluated configuration changed during run.' }
    foreach ($pin in $pins) { if ((Get-FileHash -LiteralPath $pin.path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.hash) { throw 'Source or tool changed during run.' } }
    $receipt=[ordered]@{schema='circuitweave.scheduler-prefix-source-oracle/v1'; status='finite-candidate'; cases=32768;
        project=$projectFull; projectSha256=$projectHash; evaluatedProperties=$evaluatedBefore; evaluationScope='MSBuild evaluation before and after; imported files and target-time compiler inputs not pinned.';
        schedulerSha256=$pins[0].hash; methodSha256=$pins[1].hash; circtSha256=$pins[2].hash; iverilogSha256=$pins[3].hash; vvpSha256=$pins[4].hash;
        mlirSha256=(Get-FileHash -LiteralPath $mlir -Algorithm SHA256).Hash.ToLowerInvariant(); rtlSha256=(Get-FileHash -LiteralPath $rtl -Algorithm SHA256).Hash.ToLowerInvariant();
        vectorsSha256=(Get-FileHash -LiteralPath $vectors -Algorithm SHA256).Hash.ToLowerInvariant(); waveformSha256=(Get-FileHash -LiteralPath $wave -Algorithm SHA256).Hash.ToLowerInvariant(); benchSha256=(Get-FileHash -LiteralPath $bench -Algorithm SHA256).Hash.ToLowerInvariant();
        scope='Unattested finite source-AST call-prefix projection; unchecked compilation consistent with before/after MSBuild evaluation; no full method, clock/reset/stall or Processor proof.'}
    [IO.File]::WriteAllText((Join-Path $out 'receipt.json'),($receipt | ConvertTo-Json),[Text.UTF8Encoding]::new($false))
    Write-Output "PASS: $out\receipt.json"
} finally { Pop-Location }
