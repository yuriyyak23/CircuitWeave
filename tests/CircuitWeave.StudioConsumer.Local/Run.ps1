param(
    [Parameter(Mandatory=$true)][string]$StudioRoot,
    [string[]]$Manifest = @(),
    [string]$OutputDirectory = (Join-Path $env:TEMP ('cw-studio-consumer-' + [guid]::NewGuid().ToString('N')))
)
$ErrorActionPreference = 'Stop'
$source = (Resolve-Path -LiteralPath $StudioRoot).Path
$out = [IO.Path]::GetFullPath($OutputDirectory)
$producer = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '../..'))
$tempRoot = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\','/')
if (-not ($out.StartsWith($producer.TrimEnd('\','/') + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase) -or
    $out.StartsWith($tempRoot + [IO.Path]::DirectorySeparatorChar, [StringComparison]::OrdinalIgnoreCase))) { throw 'Output must be inside producer or TEMP.' }
if (Test-Path -LiteralPath $out) { throw 'OutputDirectory must not exist.' }
if ($out.StartsWith($source.TrimEnd('\') + '\', [StringComparison]::OrdinalIgnoreCase)) { throw 'Output must be outside read-only Studio.' }
New-Item -ItemType Directory -Path $out | Out-Null
$copy = Join-Path $out 'consumer'
New-Item -ItemType Directory -Path $copy | Out-Null
$pins = [Collections.Generic.List[object]]::new()
function Copy-Pinned([string]$relative) {
    $inputFile = Join-Path $source $relative
    $target = Join-Path $copy $relative
    New-Item -ItemType Directory -Force -Path ([IO.Path]::GetDirectoryName($target)) | Out-Null
    Copy-Item -LiteralPath $inputFile -Destination $target
    $hash = (Get-FileHash -LiteralPath $inputFile -Algorithm SHA256).Hash.ToLowerInvariant()
    if ((Get-FileHash -LiteralPath $target -Algorithm SHA256).Hash.ToLowerInvariant() -ne $hash) { throw 'Consumer copy changed.' }
    $pins.Add([ordered]@{path=$relative;sha256=$hash})
}
Copy-Pinned 'Directory.Build.props'
Copy-Pinned 'global.json'
foreach ($name in @('Contracts','Model','Traces','Integration','GraphNavigation')) {
    $relativeRoot = 'src/CircuitWeave.Studio.' + $name
    foreach ($file in Get-ChildItem -LiteralPath (Join-Path $source $relativeRoot) -Recurse -File) {
        $relative = [IO.Path]::GetRelativePath($source,$file.FullName)
        if ($relative -match '[\\/](bin|obj)[\\/]' -or $file.Extension -notin @('.cs','.csproj')) { continue }
        Copy-Pinned $relative
    }
}
$pins | ConvertTo-Json -Depth 5 | Set-Content -LiteralPath (Join-Path $out 'consumer-source-pins.json') -Encoding utf8
$project = Join-Path $PSScriptRoot 'CircuitWeave.StudioConsumer.Local.csproj'
$artifacts = Join-Path $out 'artifacts'
& dotnet build $project --configuration Release --artifacts-path $artifacts "-p:StudioSourceRoot=$copy" --nologo
if ($LASTEXITCODE -ne 0) { throw 'Consumer harness build failed.' }
$dll = Join-Path $artifacts 'bin/CircuitWeave.StudioConsumer.Local/release/CircuitWeave.StudioConsumer.Local.dll'
& dotnet $dll @Manifest
if ($LASTEXITCODE -ne 0) { throw 'Consumer harness checks failed.' }
foreach ($pin in $pins) {
    if ((Get-FileHash -LiteralPath (Join-Path $source $pin.path) -Algorithm SHA256).Hash.ToLowerInvariant() -ne $pin.sha256) {
        throw ('Studio source changed during check: ' + $pin.path)
    }
}
