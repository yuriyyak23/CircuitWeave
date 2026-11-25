[CmdletBinding()]
param(
    [Parameter(ValueFromRemainingArguments = $true)]
    [string[]] $CliArguments
)

$ErrorActionPreference = 'Stop'
$repoRoot = (Resolve-Path (Join-Path $PSScriptRoot '..')).Path
$project = Join-Path $repoRoot 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj'
$dotnet = Get-Command dotnet -ErrorAction SilentlyContinue
if (-not $dotnet) {
    Write-Error 'CircuitWeave requires the .NET 11 SDK on Windows.'
    exit 20
}

$artifactRoot = if ($env:CW_APP_ARTIFACTS_PATH) {
    [IO.Path]::GetFullPath($env:CW_APP_ARTIFACTS_PATH)
} else {
    Join-Path ([IO.Path]::GetTempPath()) 'CircuitWeave-AppArtifacts'
}

$dotnetArguments = @(
    'run',
    '--project', $project,
    '--configuration', 'Release',
    '-p:UseArtifactsOutput=true',
    "-p:ArtifactsPath=$artifactRoot",
    '--'
) + $CliArguments

Push-Location $repoRoot
try {
    & $dotnet.Source @dotnetArguments
    $exitCode = $LASTEXITCODE
}
finally {
    Pop-Location
}
exit $exitCode
