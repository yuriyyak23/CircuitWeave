param(
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [Parameter(Mandatory=$true)][string]$Iverilog,
    [Parameter(Mandatory=$true)][string]$Vvp
)
$ErrorActionPreference='Stop'
foreach($path in @($OutputDirectory,$Iverilog,$Vvp)){if(-not [IO.Path]::IsPathFullyQualified($path)){throw 'Absolute paths are required.'}}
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
    $bin=[IO.Path]::GetDirectoryName($Iverilog); $env:PATH=$bin+';'+(Join-Path ([IO.Directory]::GetParent($bin).FullName) 'lib')+';'+$env:PATH
    $bench=Join-Path $PSScriptRoot 'EnabledRegisterVectors.sv'; $vectors=Join-Path $out 'vectors.txt'; $rtl=Join-Path $out 'enabled.sv'
    function Run-Simulation([string]$source,[string]$name,[bool]$shouldPass){
        $sim=Join-Path $out ($name+'.vvp')
        & $Iverilog -g2012 -s enabled_register_tb -o $sim $source $bench
        if($LASTEXITCODE -ne 0){throw "Icarus compilation failed: $name"}
        $lines=& $Vvp $sim ("+vectors="+$vectors); $code=$LASTEXITCODE
        if($shouldPass -and $code -ne 0){throw "Candidate simulation failed: $lines"}
        if(-not $shouldPass -and ($code -eq 0 -or -not (($lines | Out-String) -match 'FATAL'))){throw "Mutant survived: $name"}
        Write-Output "PASS: $name"
    }
    Run-Simulation $rtl 'candidate' $true
    $original=Get-Content -Raw -LiteralPath $rtl
    foreach($mutant in @(@{Name='priority'; Text=$original.Replace('if (rst) q <= 8''b10100101;', 'if (rst && en) q <= 8''b10100101;')},
                          @{Name='hold'; Text=$original.Replace('else if (en) q <= din;', 'else q <= din;')})){
        if($mutant.Text -eq $original){throw 'Mutation did not alter RTL.'}
        $path=Join-Path $out ($mutant.Name+'.sv'); [IO.File]::WriteAllText($path,$mutant.Text)
        Run-Simulation $path $mutant.Name $false
    }
    Write-Output 'Synthetic cycle test only; no HybridCPU timing contract or independent Processor verification.'
} finally { Pop-Location }
