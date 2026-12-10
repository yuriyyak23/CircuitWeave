param([Parameter(Mandatory=$true)][string]$OutputDirectory)
$ErrorActionPreference = 'Stop'
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory)) { throw 'OutputDirectory must be absolute.' }
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (Test-Path -LiteralPath $out) { throw 'OutputDirectory must not already exist.' }
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
New-Item -ItemType Directory -Path $out | Out-Null
$candidateRoot = Join-Path $out 'candidate'
$buildLog = Join-Path $out 'build.log'
$generationLog = Join-Path $out 'candidate-generation.log'
$argsFile = Join-Path $candidateRoot 'counter-vectors.txt'
$rtlPath = Join-Path $candidateRoot 'counter.sv'
$bench = Join-Path $PSScriptRoot 'WrapCounterVectors.sv'
$log = Join-Path $out 'simulation.log'
$simulationResultPath = Join-Path $out 'simulation-result.json'
$cases = [System.Collections.Generic.List[object]]::new()

Push-Location $repo
try {
    if ((& dotnet --version).Trim() -ne '11.0.101') { throw 'Requires .NET SDK 11.0.101.' }
    $project = Join-Path $PSScriptRoot 'CircuitWeave.ClockedEnable.Wrap.Smoke.csproj'
    & dotnet build $project -c Release --no-restore -v:minimal *> $buildLog
    if ($LASTEXITCODE -ne 0) { throw "Fixture build failed: $(Get-Content -LiteralPath $buildLog -Raw)" }
    & dotnet run --project $project -c Release --no-build -- $candidateRoot *> $generationLog
    if ($LASTEXITCODE -ne 0) { throw "Candidate generation failed: $(Get-Content -LiteralPath $generationLog -Raw)" }
    foreach ($path in @($rtlPath, $argsFile)) {
        if (!(Test-Path -LiteralPath $path -PathType Leaf)) { throw "Generated simulator input is missing: $path" }
    }
    $wslHashes = @(& wsl.exe --exec /usr/bin/sha256sum /usr/bin/iverilog /usr/bin/vvp)
    if ($LASTEXITCODE -ne 0 -or $wslHashes.Count -ne 2 -or
        $wslHashes[0] -notmatch '^a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631\s+/usr/bin/iverilog$' -or
        $wslHashes[1] -notmatch '^e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d\s+/usr/bin/vvp$') {
        throw 'Pinned WSL Icarus/VVP SHA-256 verification failed.'
    }
    $iverilogVersion = @(& wsl.exe --exec /usr/bin/iverilog -V 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $iverilogVersion -notmatch 'Icarus Verilog version 12\.0 \(stable\)') {
        throw 'Pinned Icarus Verilog 12.0 version check failed.'
    }
    $vvpVersion = @(& wsl.exe --exec /usr/bin/vvp -V 2>&1) -join "`n"
    if ($LASTEXITCODE -ne 0 -or $vvpVersion -notmatch 'Icarus Verilog runtime version 12\.0 \(stable\)') {
        throw 'Pinned VVP 12.0 version check failed.'
    }
    $linuxOut = (& wsl.exe --exec /usr/bin/wslpath -a $out).Trim()
    $linuxRtl = (& wsl.exe --exec /usr/bin/wslpath -a $rtlPath).Trim()
    $linuxBench = (& wsl.exe --exec /usr/bin/wslpath -a $bench).Trim()
    $linuxVectors = (& wsl.exe --exec /usr/bin/wslpath -a $argsFile).Trim()
    foreach ($path in @($linuxOut, $linuxRtl, $linuxBench, $linuxVectors)) {
        if ($LASTEXITCODE -ne 0 -or -not $path.StartsWith('/mnt/')) { throw 'Cannot map simulator input/output through WSL.' }
    }

    function Run-Sim([string]$Name, [string]$Rtl, [bool]$ExpectPass) {
        $simLinux = "$linuxOut/$Name.vvp"
        $compile = @(& wsl.exe --exec /bin/bash -c 'export TMPDIR="$1"; shift; exec "$@"' -- $linuxOut /usr/bin/iverilog -g2012 -s wrap_counter_tb -o $simLinux $Rtl $linuxBench 2>&1)
        $compileCode = $LASTEXITCODE
        if ($compileCode -ne 0) { throw "Icarus compile failed for ${Name}: $($compile -join "`n")" }
        $run = @(& wsl.exe --exec /bin/bash -c 'export TMPDIR="$1"; shift; exec "$@"' -- $linuxOut /usr/bin/vvp $simLinux ("+vectors=" + $linuxVectors) 2>&1)
        $runCode = $LASTEXITCODE
        if ($ExpectPass -and $runCode -ne 0) { throw "Candidate simulation failed: $($run -join "`n")" }
        if (-not $ExpectPass -and ($runCode -eq 0 -or (($run -join "`n") -notmatch 'FATAL'))) {
            throw "Mutant survived: $Name; output=$($run -join "`n")"
        }
        $cases.Add([ordered]@{ name = $Name; compileExitCode = $compileCode; simulationExitCode = $runCode;
            expectedDisposition = $(if ($ExpectPass) { 'Pass' } else { 'MutationDetected' }); output = ($run -join "`n") })
        Add-Content -LiteralPath $log -Value ("CASE={0} COMPILE_EXIT={1} SIMULATION_EXIT={2}`n{3}" -f $Name,$compileCode,$runCode,($run -join "`n"))
        Write-Output "PASS $Name compile=$compileCode simulation=$runCode"
    }

    Run-Sim 'candidate' $linuxRtl $true
    $original = Get-Content -LiteralPath $rtlPath -Raw
    $ungated = $original.Replace('if (advance) count_q <= count_next;', 'count_q <= count_next;', [StringComparison]::Ordinal)
    if ($ungated -eq $original) { throw 'Enable-guard mutation did not match emitted RTL.' }
    $ungatedPath = Join-Path $out 'mutant-ungated.sv'
    [IO.File]::WriteAllText($ungatedPath, $ungated, [Text.UTF8Encoding]::new($false))
    $linuxUngated = (& wsl.exe --exec /usr/bin/wslpath -a $ungatedPath).Trim()
    Run-Sim 'mutant-ungated' $linuxUngated $false

    $saturating = $original.Replace('count_q <= count_next;',
        "count_q <= (count_q == 64'hffffffffffffffff) ? count_q : count_next;", [StringComparison]::Ordinal)
    if ($saturating -eq $original) { throw 'Saturating-overflow mutation did not match emitted RTL.' }
    $saturatingPath = Join-Path $out 'mutant-saturating.sv'
    [IO.File]::WriteAllText($saturatingPath, $saturating, [Text.UTF8Encoding]::new($false))
    $linuxSaturating = (& wsl.exe --exec /usr/bin/wslpath -a $saturatingPath).Trim()
    Run-Sim 'mutant-saturating' $linuxSaturating $false

    $candidateSummaryPath = Join-Path $candidateRoot 'candidate-summary.json'
    $candidateSummary = Get-Content -LiteralPath $candidateSummaryPath -Raw | ConvertFrom-Json
    $candidateSummary.checks.rtlSimulation = 'Passed'
    $candidateSummary.checks | Add-Member -MemberType NoteProperty -Name simulator `
        -Value 'Icarus Verilog 12.0 stable / VVP 12.0 stable, hash-pinned' -Force
    $candidateSummary | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $candidateSummaryPath -Encoding utf8NoBOM
    $result = [ordered]@{
        schemaVersion = 'circuitweave.clocked-wrap-simulation/v1'
        sdk = '11.0.101'
        simulator = [ordered]@{
            iverilogPath = '/usr/bin/iverilog'
            iverilogSha256 = 'a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631'
            iverilogVersion = ($iverilogVersion -split "`n")[0].Trim()
            vvpPath = '/usr/bin/vvp'
            vvpSha256 = 'e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d'
            vvpVersion = ($vvpVersion -split "`n")[0].Trim()
        }
        candidate = [ordered]@{
            rtlSha256 = (Get-FileHash -LiteralPath $rtlPath -Algorithm SHA256).Hash.ToLowerInvariant()
            vectorsSha256 = (Get-FileHash -LiteralPath $argsFile -Algorithm SHA256).Hash.ToLowerInvariant()
            vectorCount = @(Get-Content -LiteralPath $argsFile).Count
        }
        cases = @($cases.ToArray())
        physicalInitialization = 'NotEstablished'
        csharpStateLowering = 'NotRun'
        s3Closure = 'NotEstablished'
    }
    $result | ConvertTo-Json -Depth 16 | Set-Content -LiteralPath $simulationResultPath -Encoding utf8NoBOM
    $global:LASTEXITCODE = 0
    Write-Output 'PASS all clocked wrap candidate and mutation simulations; results and pins written to simulation-result.json.'
} finally {
    Pop-Location
}
