param([Parameter(Mandatory=$true)][string]$Output, [string]$Project = 'C:\Users\Yuriy\Desktop\HybridCPU ISE\HybridCPU_ISE\HybridCPU_ISE.csproj')
$ErrorActionPreference = 'Stop'
$outputPath = [IO.Path]::GetFullPath($Output)
$allowed = [IO.Path]::GetFullPath((Join-Path $PSScriptRoot '..')).TrimEnd('\') + '\'
$temporary = [IO.Path]::GetFullPath([IO.Path]::GetTempPath()).TrimEnd('\') + '\'
if (-not ($outputPath.StartsWith($allowed, [StringComparison]::OrdinalIgnoreCase) -or $outputPath.StartsWith($temporary, [StringComparison]::OrdinalIgnoreCase))) { throw 'Output must be inside producer or TEMP' }
for ($directory = [IO.DirectoryInfo]::new([IO.Path]::GetDirectoryName($outputPath)); $null -ne $directory; $directory = $directory.Parent) { if ($directory.Exists -and ($directory.Attributes -band [IO.FileAttributes]::ReparsePoint)) { throw 'Linked output directory refused' } }
if (Test-Path -LiteralPath $outputPath) { throw 'Output already exists' }
$project = [IO.Path]::GetFullPath($Project)
$projectHash = (Get-FileHash -LiteralPath $project -Algorithm SHA256).Hash.ToLowerInvariant()
function Get-ProjectEvaluation {
    $raw = & dotnet msbuild $project '-getProperty:Configuration,TargetFramework,DefineConstants,EnableInternalTestHooks,LangVersion,Nullable,ImplicitUsings,AssemblyName' '-getItem:Compile,ProjectReference,Using' '-p:Configuration=Debug'
    if ($LASTEXITCODE -ne 0) { throw 'MSBuild evaluation failed' }
    return ($raw | Out-String | ConvertFrom-Json)
}
function Get-EvaluationIdentity($evaluation) {
    $compile = @($evaluation.Items.Compile | ForEach-Object { [IO.Path]::GetFullPath($_.FullPath) })
    $references = @($evaluation.Items.ProjectReference | ForEach-Object { [IO.Path]::GetFullPath($_.FullPath) })
    if (@($compile | Select-Object -Unique).Count -ne $compile.Count -or @($references | Select-Object -Unique).Count -ne $references.Count) {
        throw 'Duplicate evaluated Compile or ProjectReference item.'
    }
    return ([ordered]@{
        properties = $evaluation.Properties
        compile = @($compile | Sort-Object)
        references = @($references | Sort-Object)
        usings = @($evaluation.Items.Using | ForEach-Object { [ordered]@{ identity = $_.Identity; alias = $_.Alias; static = $_.Static } } | Sort-Object identity, alias, static)
    } | ConvertTo-Json -Depth 10 -Compress)
}
$data = Get-ProjectEvaluation
$evaluationIdentity = Get-EvaluationIdentity $data
$files = @($data.Items.Compile | ForEach-Object {
    $path = $_.FullPath
    if (Test-Path -LiteralPath $path -PathType Leaf) {
        $item = Get-Item -LiteralPath $path
        [ordered]@{ path = $path; length = $item.Length; sha256 = (Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant(); status = 'captured' }
    } else { [ordered]@{ path = $path; status = 'missing' } }
})
if ((Get-FileHash -LiteralPath $project -Algorithm SHA256).Hash.ToLowerInvariant() -ne $projectHash) { throw 'Root project changed during evaluation/capture.' }
$after = Get-ProjectEvaluation
if ((Get-EvaluationIdentity $after) -cne $evaluationIdentity) { throw 'MSBuild evaluation changed during source capture.' }
foreach ($file in $files) {
    if ($file.status -ne 'captured' -or -not (Test-Path -LiteralPath $file.path -PathType Leaf)) { throw "Missing source during capture: $($file.path)" }
    $item = Get-Item -LiteralPath $file.path
    if ($item.Length -ne $file.length -or (Get-FileHash -LiteralPath $file.path -Algorithm SHA256).Hash.ToLowerInvariant() -cne $file.sha256) {
        throw "Source changed during capture: $($file.path)"
    }
}
if ((Get-FileHash -LiteralPath $project -Algorithm SHA256).Hash.ToLowerInvariant() -ne $projectHash) { throw 'Root project changed during capture recheck.' }
$result = [ordered]@{
    schema = 'circuitweave.msbuild-source-byte-inventory.v1'
    scope = 'MSBuild evaluation and source hashes checked twice; not target-time compilation, semantic coverage, generated sources, or dependency closure'
    project = $project
    projectSha256 = $projectHash
    properties = $data.Properties
    projectReferences = @($data.Items.ProjectReference | ForEach-Object { $_.FullPath })
    globalUsings = @($data.Items.Using | ForEach-Object { [ordered]@{ identity = $_.Identity; alias = $_.Alias; static = $_.Static } })
    files = $files
}
$bytes = [Text.UTF8Encoding]::new($false).GetBytes(($result | ConvertTo-Json -Depth 10))
$stream = [IO.File]::Open($outputPath, [IO.FileMode]::CreateNew, [IO.FileAccess]::Write, [IO.FileShare]::None)
try { $stream.Write($bytes, 0, $bytes.Length) } finally { $stream.Dispose() }
Write-Output "Captured $($files.Count) evaluated Compile items; missing: $(@($files | Where-Object status -eq 'missing').Count)."
