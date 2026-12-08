param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true, ParameterSetName='Windows')][string]$Iverilog,
    [Parameter(Mandatory=$true, ParameterSetName='Windows')][string]$Vvp,
    [Parameter(Mandatory=$true, ParameterSetName='PinnedWsl')][switch]$UsePinnedWsl
)
$ErrorActionPreference='Stop'
if(-not [IO.Path]::IsPathFullyQualified($OutputDirectory)){throw 'An absolute output path is required.'}
if(-not $UsePinnedWsl){foreach($path in @($Iverilog,$Vvp)){if(-not [IO.Path]::IsPathFullyQualified($path)){throw 'Absolute tool paths are required.'}}}
$out=[IO.Path]::GetFullPath($OutputDirectory)
if(Test-Path -LiteralPath $out){throw 'Output directory must not exist.'}
$desktop=[Environment]::GetFolderPath('Desktop')
foreach($protected in @((Join-Path $desktop 'HybridCPU ISE'),(Join-Path $desktop 'HybridCPU Compilers'))){
    $root=[IO.Path]::GetFullPath($protected)
    if($out.Equals($root,[StringComparison]::OrdinalIgnoreCase) -or $out.StartsWith($root.TrimEnd('\')+'\',[StringComparison]::OrdinalIgnoreCase)){throw 'Output cannot be inside protected source trees.'}
}
for($ancestor=[IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($out));$ancestor -ne $null;$ancestor=$ancestor.Parent){
    if($ancestor.Exists -and ($ancestor.Attributes -band [IO.FileAttributes]::ReparsePoint)){throw 'Linked output ancestor is unsupported.'}
}
$repo=[IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Push-Location $repo
try {
    & dotnet run --project tests/CircuitWeave.ClockedEnable.Smoke -- $out
    if($LASTEXITCODE -ne 0){throw 'Candidate or reference vector generation failed.'}
    $bench=Join-Path $PSScriptRoot 'EnabledRegisterVectors.sv'; $vectors=Join-Path $out 'vectors.txt'; $rtl=Join-Path $out 'enabled.sv'
    $counterBench=Join-Path $PSScriptRoot 'SourceInitializedCounterVectors.sv'; $counterVectors=Join-Path $out 'counter-vectors.txt'; $counterRtl=Join-Path $out 'source-initialized-counter.sv'
    if($UsePinnedWsl){
        $iverilogHash=@(& wsl.exe --exec /usr/bin/sha256sum /usr/bin/iverilog /usr/bin/vvp)
        if($LASTEXITCODE -ne 0 -or $iverilogHash.Count -ne 2 -or
           $iverilogHash[0] -notmatch '^a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631\s+/usr/bin/iverilog$' -or
           $iverilogHash[1] -notmatch '^e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d\s+/usr/bin/vvp$'){
            throw 'Pinned WSL Icarus/VVP SHA-256 verification failed.'
        }
        $iverilogVersion=@(& wsl.exe --exec /usr/bin/iverilog -V 2>&1) -join "`n"
        $vvpVersion=@(& wsl.exe --exec /usr/bin/vvp -V 2>&1) -join "`n"
        if($LASTEXITCODE -ne 0 -or $iverilogVersion -notmatch 'Icarus Verilog version 12\.0 \(stable\)' -or
           $vvpVersion -notmatch 'Icarus Verilog runtime version 12\.0 \(stable\)'){
            throw 'Pinned WSL Icarus/VVP version verification failed.'
        }
        $linuxOut=(& wsl.exe --exec /usr/bin/wslpath -a $out).Trim()
        if($LASTEXITCODE -ne 0 -or -not $linuxOut.StartsWith('/mnt/')){throw 'Cannot map output directory into WSL.'}
        $linuxBench=(& wsl.exe --exec /usr/bin/wslpath -a $bench).Trim()
        $linuxCounterBench=(& wsl.exe --exec /usr/bin/wslpath -a $counterBench).Trim()
        if($LASTEXITCODE -ne 0 -or -not $linuxBench.StartsWith('/mnt/') -or -not $linuxCounterBench.StartsWith('/mnt/')){throw 'Cannot map testbench paths into WSL.'}
    } else {
        $bin=[IO.Path]::GetDirectoryName($Iverilog); $env:PATH=$bin+';'+(Join-Path ([IO.Directory]::GetParent($bin).FullName) 'lib')+';'+$env:PATH
    }
    function Invoke-Iverilog([string]$Top,[string]$Simulation,[string]$Source,[string]$Bench){
        if($UsePinnedWsl){
            $sourceLinux=(& wsl.exe --exec /usr/bin/wslpath -a $Source).Trim()
            $simLinux="$linuxOut/$([IO.Path]::GetFileName($Simulation))"
            $benchLinux=if($Bench -eq $counterBench){$linuxCounterBench}else{$linuxBench}
            $output=@(& wsl.exe --exec /bin/bash -c 'export TMPDIR="$1"; shift; exec "$@"' -- $linuxOut /usr/bin/iverilog -g2012 -s $Top -o $simLinux $sourceLinux $benchLinux 2>&1)
        } else {
            $output=@(& $Iverilog -g2012 -s $Top -o $Simulation $Source $Bench 2>&1)
        }
        return [pscustomobject]@{ExitCode=$LASTEXITCODE;Output=$output}
    }
    function Invoke-Vvp([string]$Simulation,[string]$VectorFile){
        if($UsePinnedWsl){
            $vectorsLinux=(& wsl.exe --exec /usr/bin/wslpath -a $VectorFile).Trim()
            $simLinux="$linuxOut/$([IO.Path]::GetFileName($Simulation))"
            $output=@(& wsl.exe --exec /bin/bash -c 'export TMPDIR="$1"; shift; exec "$@"' -- $linuxOut /usr/bin/vvp $simLinux ("+vectors="+$vectorsLinux) 2>&1)
        } else {
            $output=@(& $Vvp $Simulation ("+vectors="+$VectorFile) 2>&1)
        }
        return [pscustomobject]@{ExitCode=$LASTEXITCODE;Output=$output}
    }
    function Run-Simulation([string]$source,[string]$name,[string]$top,[string]$bench,[string]$vectorFile,[bool]$shouldPass){
        $sim=Join-Path $out ($name+'.vvp')
        $compiled=Invoke-Iverilog $top $sim $source $bench
        if($compiled.ExitCode -ne 0){throw "Icarus compilation failed: $name $($compiled.Output)"}
        $result=Invoke-Vvp $sim $vectorFile
        if($shouldPass -and $result.ExitCode -ne 0){throw "Candidate simulation failed: $name $($result.Output)"}
        if(-not $shouldPass -and ($result.ExitCode -eq 0 -or -not (($result.Output | Out-String) -match 'FATAL'))){throw "Mutant survived: $name $($result.Output)"}
        Write-Output "PASS: $name"
        if($shouldPass){Write-Output (($result.Output | Out-String).Trim())}
    }
    Run-Simulation $rtl 'candidate' 'enabled_register_tb' $bench $vectors $true
    $original=Get-Content -Raw -LiteralPath $rtl
    foreach($mutant in @(@{Name='priority'; Text=$original.Replace('if (rst) q <= 8''b10100101;', 'if (rst && en) q <= 8''b10100101;')},
                          @{Name='hold'; Text=$original.Replace('else if (en) q <= din;', 'else q <= din;')})){
        if($mutant.Text -eq $original){throw 'Mutation did not alter RTL.'}
        $path=Join-Path $out ($mutant.Name+'.sv'); [IO.File]::WriteAllText($path,$mutant.Text)
        Run-Simulation $path $mutant.Name 'enabled_register_tb' $bench $vectors $false
    }
    Run-Simulation $counterRtl 'initialized-counter-candidate' 'source_initialized_counter_tb' $counterBench $counterVectors $true
    $counterOriginal=Get-Content -Raw -LiteralPath $counterRtl
    $counterMutants=@(
        @{Name='counter-initial-value';Text=$counterOriginal.Replace("initial count_q = 64'h0;", "initial count_q = 64'h1;")},
        @{Name='counter-ungated-increment';Text=$counterOriginal.Replace('always_ff @(posedge step_clk) if (advance) count_q <= count_next;', 'always_ff @(posedge step_clk) count_q <= count_next;')},
        @{Name='counter-wrong-step';Text=$counterOriginal.Replace("count_q + 64'h1", "count_q + 64'h2")}
    )
    foreach($mutant in $counterMutants){
        if($mutant.Text -eq $counterOriginal){throw "Counter mutation did not alter RTL: $($mutant.Name)"}
        $path=Join-Path $out ($mutant.Name+'.sv'); [IO.File]::WriteAllText($path,$mutant.Text)
        Run-Simulation $path $mutant.Name 'source_initialized_counter_tb' $counterBench $counterVectors $false
    }
    Write-Output 'Synthetic clocked-register/counter cycle test only; no C# state lowering, HybridCPU timing contract, or independent Processor verification.'
} finally { Pop-Location }
