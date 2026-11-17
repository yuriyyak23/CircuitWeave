param(
    [Parameter(Mandatory = $true)]
    [string] $EvidenceDirectory,
    [Parameter(Mandatory = $true)]
    [string] $SourceCapturePath,
    [string] $OutputPath
)

$ErrorActionPreference = 'Stop'
$evidence = (Resolve-Path -LiteralPath $EvidenceDirectory).Path
$indexPath = Join-Path $evidence 'evidence-index.json'
$receiptPath = Join-Path $evidence 'exact-target-csc-receipt.json'
$index = Get-Content -LiteralPath $indexPath -Raw | ConvertFrom-Json
$receipt = Get-Content -LiteralPath $receiptPath -Raw | ConvertFrom-Json
$sourceCapture = Get-Content -LiteralPath $SourceCapturePath -Raw | ConvertFrom-Json
$buildManifestPath = Join-Path $evidence 'build-output-manifest.json'
$buildManifest = Get-Content -LiteralPath $buildManifestPath -Raw | ConvertFrom-Json
$buildManifestPins = @($index.copiedItems | Where-Object { $_.path -eq 'build-output-manifest.json' })
if ($buildManifestPins.Count -ne 1) { throw 'Evidence index must contain exactly one build output manifest pin.' }
$buildManifestPin = $buildManifestPins[0]
if ((Get-FileHash -LiteralPath $buildManifestPath -Algorithm SHA256).Hash.ToLowerInvariant() -ne $buildManifestPin.sha256.ToLowerInvariant()) {
    throw 'Build output manifest does not match the evidence-index hash.'
}
$commandPath = Join-Path $evidence $receipt.cscCommandLineFile
$commandHash = (Get-FileHash -LiteralPath $commandPath -Algorithm SHA256).Hash.ToLowerInvariant()
if ($commandHash -ne $receipt.cscCommandLineSha256.ToLowerInvariant()) {
    throw "Captured Csc command hash mismatch: $commandHash"
}

Add-Type -TypeDefinition @'
using System;
using System.Runtime.InteropServices;
public static class CapturedCscArgv {
    [DllImport("shell32.dll", SetLastError = true)]
    public static extern IntPtr CommandLineToArgvW([MarshalAs(UnmanagedType.LPWStr)] string commandLine, out int argc);
    [DllImport("kernel32.dll")]
    public static extern IntPtr LocalFree(IntPtr memory);
}
'@

$command = (Get-Content -LiteralPath $commandPath -Raw).Trim()
$count = 0
$argvPointer = [CapturedCscArgv]::CommandLineToArgvW($command, [ref] $count)
if ($argvPointer -eq [IntPtr]::Zero) { throw 'CommandLineToArgvW failed.' }
try {
    $argumentList = [System.Collections.Generic.List[string]]::new()
    for ($i = 0; $i -lt $count; $i++) {
        $itemPointer = [Runtime.InteropServices.Marshal]::ReadIntPtr($argvPointer, $i * [IntPtr]::Size)
        $argumentList.Add([Runtime.InteropServices.Marshal]::PtrToStringUni($itemPointer))
    }
} finally {
    [void] [CapturedCscArgv]::LocalFree($argvPointer)
}
$arguments = $argumentList.ToArray()

$sources = @($arguments | Where-Object { $_ -match '\.cs$' -and -not $_.StartsWith('/', [StringComparison]::Ordinal) })
$embeddedSources = @($arguments | Where-Object { $_ -like '/embed:*' })
$references = @($arguments | Where-Object { $_ -like '/reference:*' })
$analyzers = @($arguments | Where-Object { $_ -like '/analyzer:*' })
$analyzerConfigs = @($arguments | Where-Object { $_ -like '/analyzerconfig:*' })
$additionalFiles = @($arguments | Where-Object { $_ -like '/additionalfile:*' })
$defines = @($arguments | Where-Object { $_ -like '/define:*' })
$expectedDefines = 'TRACE;TESTING;DEBUG'
if ($sourceCapture.project -ne $index.targetProject) { throw 'MSBuild source capture is for a different target project.' }
if ($sources.Count -ne 1136) { throw "Expected 1136 Csc C# source inputs, found $($sources.Count)." }
if ($embeddedSources.Count -ne 1) { throw "Expected one embedded source argument, found $($embeddedSources.Count)." }
if ($references.Count -ne $receipt.cscReferenceArgumentCount) { throw 'Csc reference count does not match receipt.' }
if ($defines.Count -ne 1 -or -not $defines[0].StartsWith("/define:$expectedDefines;", [StringComparison]::Ordinal)) {
    throw 'Captured defines do not begin with the receipt Debug defines.'
}
if ($additionalFiles.Count -ne 0) { throw 'Unexpected Csc additional files were captured.' }

$projectDirectory = [System.IO.Path]::GetDirectoryName($sourceCapture.project)
$normalizedSources = @($sources | ForEach-Object {
    if ([System.IO.Path]::IsPathRooted($_)) { [System.IO.Path]::GetFullPath($_) }
    else { [System.IO.Path]::GetFullPath((Join-Path $projectDirectory $_)) }
})
$sourceSet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
$captureSet = [System.Collections.Generic.HashSet[string]]::new([StringComparer]::OrdinalIgnoreCase)
foreach ($source in $normalizedSources) { [void] $sourceSet.Add($source) }
$captureDigests = @{}
foreach ($file in $sourceCapture.files) {
    $path = [System.IO.Path]::GetFullPath($file.path)
    [void] $captureSet.Add($path)
    $captureDigests[$path] = $file.sha256.ToLowerInvariant()
    if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "Captured root source is missing: $path" }
    $info = Get-Item -LiteralPath $path
    $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
    if ($info.Length -ne $file.length -or $sha -ne $captureDigests[$path]) { throw "Current root source differs from exact capture: $path" }
}
$missingCapturedSources = @($captureSet | Where-Object { -not $sourceSet.Contains($_) })
$extraCscSources = @($sourceSet | Where-Object { -not $captureSet.Contains($_) })
if ($missingCapturedSources.Count -ne 0) { throw "Csc omitted $($missingCapturedSources.Count) captured root sources." }
if ($extraCscSources.Count -ne 1) { throw "Expected one generated C# source beyond root capture, found $($extraCscSources.Count)." }

$manifestByAbsolutePath = @{}
foreach ($file in $buildManifest.files) {
    $absolute = [System.IO.Path]::GetFullPath((Join-Path $buildManifest.root $file.path))
    $manifestByAbsolutePath[$absolute] = $file
}
foreach ($generatedSource in $extraCscSources) {
    if (-not $generatedSource.StartsWith($index.originalTempRoot, [StringComparison]::OrdinalIgnoreCase)) {
        throw "Additional Csc source is outside the audited TEMP root: $generatedSource"
    }
    if (-not $manifestByAbsolutePath.ContainsKey($generatedSource)) { throw "Generated Csc source is absent from the build output manifest: $generatedSource" }
    $record = $manifestByAbsolutePath[$generatedSource]
    if ((Get-FileHash -LiteralPath $generatedSource -Algorithm SHA256).Hash.ToLowerInvariant() -ne $record.sha256.ToLowerInvariant()) {
        throw "Generated Csc source differs from the build output manifest: $generatedSource"
    }
}

$sourceIdentities = foreach ($sourcePath in $normalizedSources) {
    if (-not (Test-Path -LiteralPath $sourcePath -PathType Leaf)) { throw "Csc source is missing: $sourcePath" }
    $sourceInfo = Get-Item -LiteralPath $sourcePath
    [pscustomobject]@{ path = $sourcePath; length = $sourceInfo.Length; sha256 = (Get-FileHash -LiteralPath $sourcePath -Algorithm SHA256).Hash.ToLowerInvariant() }
}

function Get-CompilerPathInputs([string[]] $allArguments, [string] $prefix, [string] $kind) {
    $result = [System.Collections.Generic.List[object]]::new()
    foreach ($argument in $allArguments | Where-Object { $_.StartsWith($prefix, [StringComparison]::OrdinalIgnoreCase) }) {
        $path = $argument.Substring($prefix.Length).Trim('"')
        if ($path -match '^[^\\/]+=([A-Za-z]:\\.*)$') { $path = $Matches[1] }
        $path = [System.IO.Path]::GetFullPath($path)
        if (-not (Test-Path -LiteralPath $path -PathType Leaf)) { throw "$kind input is missing: $path" }
        $info = Get-Item -LiteralPath $path
        $sha = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
        if ($path.StartsWith($index.originalTempRoot, [StringComparison]::OrdinalIgnoreCase)) {
            if (-not $manifestByAbsolutePath.ContainsKey($path)) { throw "$kind TEMP input is absent from the build output manifest: $path" }
            if ($sha -ne $manifestByAbsolutePath[$path].sha256.ToLowerInvariant()) { throw "$kind TEMP input differs from the build output manifest: $path" }
        }
        $result.Add([pscustomobject]@{ path = $path; bytes = $info.Length; sha256 = $sha })
    }
    return $result.ToArray()
}
$referenceInputs = @(Get-CompilerPathInputs $arguments '/reference:' 'Reference')
$analyzerInputs = @(Get-CompilerPathInputs $arguments '/analyzer:' 'Analyzer')
$analyzerConfigInputs = @(Get-CompilerPathInputs $arguments '/analyzerconfig:' 'Analyzer config')
if ($referenceInputs.Count -ne $references.Count -or $analyzerInputs.Count -ne $analyzers.Count -or $analyzerConfigInputs.Count -ne $analyzerConfigs.Count) {
    throw 'Csc input path/hash inventory count mismatch.'
}

$report = [pscustomobject]@{
    schema = 'circuitweave.captured-csc-argv-crosscheck/v1'
    result = 'PASS'
    evidenceIndexSha256 = (Get-FileHash -LiteralPath $indexPath -Algorithm SHA256).Hash.ToLowerInvariant()
    cscCommandSha256 = $commandHash
    sourceCaptureSha256 = (Get-FileHash -LiteralPath $SourceCapturePath -Algorithm SHA256).Hash.ToLowerInvariant()
    buildOutputManifestSha256 = $buildManifestPin.sha256.ToLowerInvariant()
    buildOutputManifestPath = $buildManifestPath
    argumentCount = $arguments.Count
    csharpSourceArgumentCount = $sources.Count
    rootCapturedSourceCount = $captureSet.Count
    rootSourcesMatchedToCsc = $missingCapturedSources.Count -eq 0
    currentRootSourceByteHashesMatched = $captureDigests.Count
    additionalGeneratedSourceCount = $extraCscSources.Count
    additionalGeneratedSources = $extraCscSources
    sources = @($sourceIdentities | Sort-Object path)
    generatedSourcesMatchBuildOutputManifest = $true
    embeddedSourceArgumentCount = $embeddedSources.Count
    referenceArgumentCount = $references.Count
    referenceInputs = $referenceInputs
    analyzerArgumentCount = $analyzers.Count
    analyzerInputs = $analyzerInputs
    analyzerConfigArgumentCount = $analyzerConfigs.Count
    analyzerConfigInputs = $analyzerConfigInputs
    defines = $expectedDefines
    additionalFileArgumentCount = $additionalFiles.Count
    targetOutput = ($arguments | Where-Object { $_ -like '/out:*' } | Select-Object -First 1)
    interpretation = 'Captured Csc source paths exactly join the 1,135-file MSBuild Debug source capture plus one build-manifest-pinned generated GlobalUsings source; current captured root bytes match. Does not recompile or prove semantic completeness or hardware equivalence.'
}
$json = $report | ConvertTo-Json -Depth 4
if ($OutputPath) {
    $output = [System.IO.Path]::GetFullPath($OutputPath)
    $parent = [System.IO.Path]::GetDirectoryName($output)
    if (-not (Test-Path -LiteralPath $parent -PathType Container)) { throw "Output directory does not exist: $parent" }
    [System.IO.File]::WriteAllText($output, $json + "`n", [System.Text.UTF8Encoding]::new($false))
}
$json
