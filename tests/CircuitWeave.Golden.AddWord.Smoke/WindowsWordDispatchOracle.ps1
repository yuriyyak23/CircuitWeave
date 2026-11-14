param(
    [Parameter(Mandatory=$true)][string]$Project,
    [Parameter(Mandatory=$true)][string]$AluSource,
    [Parameter(Mandatory=$true)][string]$EnumSource,
    [Parameter(Mandatory=$true)][string]$Circt,
    [Parameter(Mandatory=$true)][string]$Iverilog,
    [Parameter(Mandatory=$true)][string]$Vvp,
    [Parameter(Mandatory=$true)][string]$OutputDirectory,
    [switch]$IncludeDirect,
    [switch]$IncludeShifts,
    [switch]$IncludeExtensions,
    [switch]$IncludeNarrow,
    [switch]$IncludeAddress,
    [switch]$IncludeLogic,
    [switch]$IncludeImmediate
)
$ErrorActionPreference = 'Stop'
$out = [IO.Path]::GetFullPath($OutputDirectory)
if (-not [IO.Path]::IsPathFullyQualified($OutputDirectory) -or (Test-Path -LiteralPath $out)) { throw 'Output must be a new absolute directory.' }
foreach ($pin in @(
    @{path=$AluSource; sha='83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62'},
    @{path=$EnumSource; sha='4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6'},
    @{path=$Circt; sha='8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85'},
    @{path=$Iverilog; sha='d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87'},
    @{path=$Vvp; sha='85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797'})) {
    if (-not [IO.Path]::IsPathFullyQualified($pin.path) -or (Get-FileHash -LiteralPath $pin.path -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.sha) { throw 'Source or executable pin mismatch.' }
}
$projectPath = [IO.Path]::GetFullPath($Project)
$projectRoot = [IO.Path]::GetDirectoryName($projectPath)
$manifest = Get-Content -Raw -LiteralPath $projectPath | ConvertFrom-Json
$artifact = @($manifest.artifacts | Where-Object id -eq 'hierarchy-mlir')
if ($artifact.Count -ne 1 -or $artifact[0].kind -ne 'mlir') { throw 'Expected one hierarchy MLIR artifact.' }
$relative = $artifact[0].relativePath
if ([IO.Path]::IsPathRooted($relative) -or $relative -match '(^|[\\/])\.\.([\\/]|$)') { throw 'Invalid MLIR path.' }
$mlir = [IO.Path]::GetFullPath((Join-Path $projectRoot $relative))
if (-not $mlir.StartsWith($projectRoot.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase) -or
    (Get-Item -LiteralPath $mlir).Length -ne $artifact[0].byteLength -or
    (Get-FileHash -LiteralPath $mlir -Algorithm SHA256).Hash.ToLowerInvariant() -ne $artifact[0].sha256) { throw 'MLIR artifact identity mismatch.' }
New-Item -ItemType Directory -Path $out | Out-Null
$repo = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..\..'))
Push-Location $repo
try {
    $vectors=Join-Path $out 'vectors.txt'; $rtl=Join-Path $out 'dispatch.sv'; $sim=Join-Path $out 'sim.vvp'; $wave=Join-Path $out 'dispatch.vcd'
    if ($IncludeImmediate -and -not $IncludeLogic) { throw 'Immediate mode requires logic mode.' }
    if ($IncludeLogic -and -not $IncludeAddress) { throw 'Logic operations require address mode.' }
    if ($IncludeAddress -and -not $IncludeNarrow) { throw 'Address operations require narrow mode.' }
    if ($IncludeNarrow -and -not $IncludeExtensions) { throw 'Narrow extensions require extension mode.' }
    if ($IncludeExtensions -and -not $IncludeShifts) { throw 'Extensions require shift mode.' }
    $vectorCommand = if ($IncludeImmediate) { '--dispatch-immediate-vectors' } elseif ($IncludeLogic) { '--dispatch-logic-vectors' } elseif ($IncludeAddress) { '--dispatch-address-vectors' } elseif ($IncludeNarrow) { '--dispatch-narrow-vectors' } elseif ($IncludeExtensions) { '--dispatch-extensions-vectors' } elseif ($IncludeShifts) { '--dispatch-shifts-vectors' } elseif ($IncludeDirect) { '--dispatch-extended-vectors' } else { '--dispatch-vectors' }
    $caseCount = if ($IncludeImmediate) { 315648 } elseif ($IncludeLogic) { 245920 } elseif ($IncludeAddress) { 203520 } elseif ($IncludeNarrow) { 144160 } elseif ($IncludeExtensions) { 231168 } elseif ($IncludeShifts) { 198144 } elseif ($IncludeDirect) { 148608 } else { 49536 }
    & dotnet run --project tests/CircuitWeave.Golden.AddWord.Smoke -- $vectorCommand $AluSource $EnumSource $vectors
    if ($LASTEXITCODE -ne 0) { throw 'C# source projection failed.' }
    $lines=& $Circt --export-verilog $mlir -o NUL
    if ($LASTEXITCODE -ne 0) { throw 'CIRCT failed.' }
    [IO.File]::WriteAllText($rtl, ($lines -join "`n") + "`n", [Text.UTF8Encoding]::new($false))
    $bin=[IO.Path]::GetDirectoryName($Iverilog)
    $env:PATH=$bin+';'+(Join-Path ([IO.Directory]::GetParent($bin).FullName) 'lib')+';'+$env:PATH
    if ($IncludeImmediate) { & $Iverilog -g2012 -s scalar_immediate_dispatch_golden_tb -o $sim $rtl (Join-Path $PSScriptRoot 'ImmediateDispatchVectors.sv') }
    else { & $Iverilog -g2012 -s scalar_word_dispatch_golden_tb -o $sim $rtl (Join-Path $PSScriptRoot 'WordDispatchGoldenVectors.sv') }
    if ($LASTEXITCODE -ne 0) { throw 'Icarus compilation failed.' }
    & $Vvp $sim ("+vectors=" + $vectors) ("+waveform=" + $wave) ("+expected_count=" + $caseCount)
    if ($LASTEXITCODE -ne 0) { throw 'Icarus simulation failed.' }
    if ($IncludeDirect -or $IncludeShifts) {
        $admission = Join-Path $out 'admission.vvp'
        & $Iverilog -g2012 -s extended_dispatch_admission_tb -o $admission $rtl (Join-Path $PSScriptRoot 'ExtendedDispatchAdmission.sv')
        if ($LASTEXITCODE -ne 0) { throw 'Admission test compilation failed.' }
        if ($IncludeImmediate) { & $Vvp $admission '+shifts' '+extensions' '+narrow' '+address' '+logic' '+immediate' } elseif ($IncludeLogic) { & $Vvp $admission '+shifts' '+extensions' '+narrow' '+address' '+logic' } elseif ($IncludeAddress) { & $Vvp $admission '+shifts' '+extensions' '+narrow' '+address' } elseif ($IncludeNarrow) { & $Vvp $admission '+shifts' '+extensions' '+narrow' } elseif ($IncludeExtensions) { & $Vvp $admission '+shifts' '+extensions' } elseif ($IncludeShifts) { & $Vvp $admission '+shifts' } else { & $Vvp $admission }
        if ($LASTEXITCODE -ne 0) { throw 'Admission test failed.' }
    }
    if ($IncludeShifts) {
        $boundary = Join-Path $out 'shift-boundary.vvp'
        & $Iverilog -g2012 -s word_shift_boundary_tb -o $boundary $rtl (Join-Path $PSScriptRoot 'WordShiftBoundaryVectors.sv')
        if ($LASTEXITCODE -ne 0) { throw 'Shift boundary test compilation failed.' }
        & $Vvp $boundary
        if ($LASTEXITCODE -ne 0) { throw 'Shift boundary test failed.' }
    }
    if ($IncludeImmediate) {
        $immediateBoundary = Join-Path $out 'immediate-boundary.vvp'
        & $Iverilog -g2012 -s immediate_word_shift_boundary_tb -o $immediateBoundary $rtl (Join-Path $PSScriptRoot 'ImmediateWordShiftBoundary.sv')
        if ($LASTEXITCODE -ne 0) { throw 'Immediate boundary compilation failed.' }
        & $Vvp $immediateBoundary
        if ($LASTEXITCODE -ne 0) { throw 'Immediate boundary failed.' }
        $bitBoundary = Join-Path $out 'bit-boundary.vvp'
        & $Iverilog -g2012 -s bit_dispatch_boundary_tb -o $bitBoundary $rtl (Join-Path $PSScriptRoot 'BitDispatchBoundary.sv')
        if ($LASTEXITCODE -ne 0) { throw 'Bit boundary compilation failed.' }
        & $Vvp $bitBoundary
        if ($LASTEXITCODE -ne 0) { throw 'Bit boundary failed.' }
        $minmaxBoundary = Join-Path $out 'minmax-boundary.vvp'
        & $Iverilog -g2012 -s minmax_boundary_tb -o $minmaxBoundary $rtl (Join-Path $PSScriptRoot 'MinMaxBoundary.sv')
        if ($LASTEXITCODE -ne 0) { throw 'Min/max boundary compilation failed.' }
        & $Vvp $minmaxBoundary
        if ($LASTEXITCODE -ne 0) { throw 'Min/max boundary failed.' }
    }
    $schema = if ($IncludeImmediate) { 'circuitweave.immediate-dispatch-source-oracle/v1' } elseif ($IncludeLogic) { 'circuitweave.logic-dispatch-source-oracle/v1' } elseif ($IncludeAddress) { 'circuitweave.address-dispatch-source-oracle/v1' } elseif ($IncludeNarrow) { 'circuitweave.narrow-dispatch-source-oracle/v1' } elseif ($IncludeExtensions) { 'circuitweave.extension-dispatch-source-oracle/v1' } elseif ($IncludeShifts) { 'circuitweave.shift-dispatch-source-oracle/v1' } elseif ($IncludeDirect) { 'circuitweave.scalar-dispatch-source-oracle/v1' } else { 'circuitweave.word-dispatch-source-oracle/v1' }
    $scope = if ($IncludeImmediate) { 'Captured source AST projection of seventy-two Compute cases and forty-four helper methods; binds RV64 base, rotate, immediate, AUIPC instruction-PC input, word-immediate add and word shifts, CLZ, CTZ, CPOP, REV8 and BREV8 to exact active enum symbols and helper bodies; binds NOT to the explicit raw numeric case (InstructionsEnum)52. No full Compute, formal proof or qualified toolchain.' } elseif ($IncludeLogic) { 'Captured source AST projection of twenty-nine Compute branches and twenty-four methods; no full Compute, formal proof or qualified toolchain.' } elseif ($IncludeAddress) { 'Captured source AST projection of twenty-four Compute branches and nineteen methods; no full Compute, formal proof or qualified toolchain.' } elseif ($IncludeNarrow) { 'Captured source AST projection of seventeen Compute branches and twelve methods; no full Compute, formal proof or qualified toolchain.' } elseif ($IncludeExtensions) { 'Captured source AST projection of fourteen Compute branches and nine methods; no full Compute, formal proof or qualified toolchain.' } elseif ($IncludeShifts) { 'Captured source AST projection of twelve Compute branches and seven methods; no full Compute, formal proof or qualified toolchain.' } elseif ($IncludeDirect) { 'Captured source AST projection of nine Compute branches and four methods; no full Compute, formal proof or qualified toolchain.' } else { 'Captured source AST projection of three Compute branches and four methods; no full Compute, formal proof or qualified toolchain.' }
    $receipt=[ordered]@{schema=$schema; status='finite-candidate'; cases=$caseCount;
        projectSha256=(Get-FileHash -LiteralPath $projectPath -Algorithm SHA256).Hash.ToLowerInvariant(); mlirSha256=$artifact[0].sha256;
        vectorsSha256=(Get-FileHash -LiteralPath $vectors -Algorithm SHA256).Hash.ToLowerInvariant();
        rtlSha256=(Get-FileHash -LiteralPath $rtl -Algorithm SHA256).Hash.ToLowerInvariant(); waveformSha256=(Get-FileHash -LiteralPath $wave -Algorithm SHA256).Hash.ToLowerInvariant();
        aluSha256='83de112d1233fbd7e9782512cbb7d37f4542d5e9987720883da9b1a978ca0d62'; enumSha256='4ad1d049514cbb2f95290c7aeb16466d99fec5d7fa3950cf38f8322783185fa6';
        circtSha256='8997e1567ee76ffe5bc1943df19790ed551e0a52ec4131076f7542870f89bc85'; iverilogSha256='d6fcb17a2fd25b045ff2f65437c162f57a7bf675c51e9a859c28baa4338b3f87'; vvpSha256='85580ee2f352070b0df32a244186bea81461d35756bac26e698e144c3b2c3797';
        vectorBenchSha256=(Get-FileHash -LiteralPath (Join-Path $PSScriptRoot $(if ($IncludeImmediate) { 'ImmediateDispatchVectors.sv' } else { 'WordDispatchGoldenVectors.sv' })) -Algorithm SHA256).Hash.ToLowerInvariant();
        admissionBenchSha256=$(if ($IncludeDirect -or $IncludeShifts) { (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'ExtendedDispatchAdmission.sv') -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null });
        admissionCases=$(if ($IncludeDirect -or $IncludeShifts) { 131072 } else { 0 });
        immediateBoundaryCases=$(if ($IncludeImmediate) { 2048 } else { 0 });
        wordImmediateBoundaryCases=$(if ($IncludeImmediate) { 6144 } else { 0 });
        immediateBoundaryBenchSha256=$(if ($IncludeImmediate) { (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'ImmediateWordShiftBoundary.sv') -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null });
        bitBoundaryCases=$(if ($IncludeImmediate) { 8192 } else { 0 });
        bitBoundaryBenchSha256=$(if ($IncludeImmediate) { (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'BitDispatchBoundary.sv') -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null });
        minmaxBoundaryCases=$(if ($IncludeImmediate) { 256 } else { 0 });
        minmaxBoundaryBenchSha256=$(if ($IncludeImmediate) { (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'MinMaxBoundary.sv') -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null });
        shiftBoundaryCases=$(if ($IncludeShifts) { 3072 } else { 0 });
        shiftBoundaryBenchSha256=$(if ($IncludeShifts) { (Get-FileHash -LiteralPath (Join-Path $PSScriptRoot 'WordShiftBoundaryVectors.sv') -Algorithm SHA256).Hash.ToLowerInvariant() } else { $null });
        scope=$scope}
    [IO.File]::WriteAllText((Join-Path $out 'receipt.json'), ($receipt | ConvertTo-Json), [Text.UTF8Encoding]::new($false))
    Write-Output "PASS: $out\receipt.json"
} finally { Pop-Location }
