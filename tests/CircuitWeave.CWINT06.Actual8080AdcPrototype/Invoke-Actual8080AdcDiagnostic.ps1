param(
  [Parameter(Mandatory=$true)][string]$Emu8080CoreProject,
  [string]$TempEnv = (Join-Path $env:TEMP 'TempEnv')
)
$ErrorActionPreference='Stop'
$fixtureRoot=Join-Path $PSScriptRoot 'Fixtures'
$manifest=Get-Content (Join-Path $fixtureRoot 'source-snapshot-manifest.json') -Raw | ConvertFrom-Json
foreach($entry in $manifest.files){
  $path=Join-Path $fixtureRoot $entry.path
  $file=Get-Item -LiteralPath $path
  $sha=(Get-FileHash -LiteralPath $path -Algorithm SHA256).Hash.ToLowerInvariant()
  if($file.Length -ne $entry.byteLength -or $sha -ne $entry.sha256){ throw "Fixture pin mismatch: $($entry.path)" }
  $suppliedPath=Join-Path (Split-Path -Parent $Emu8080CoreProject) (Split-Path -Leaf $entry.path)
  $suppliedSha=(Get-FileHash -LiteralPath $suppliedPath -Algorithm SHA256).Hash.ToLowerInvariant()
  if((Get-Item -LiteralPath $suppliedPath).Length -ne $entry.byteLength -or $suppliedSha -ne $entry.sha256){ throw "Supplied source project does not match frozen pin: $($entry.path)" }
}
$package=Join-Path $env:USERPROFILE '.nuget\packages\microsoft.extensions.logging.abstractions\11.0.0\microsoft.extensions.logging.abstractions.11.0.0.nupkg'
$expectedPackageSha='8bf2e244848021a81502e342d7ae282f60f04c9d57a8c4e2ea5219293941fc71'
if(!(Test-Path -LiteralPath $package)){throw 'Pinned logging package is absent from global cache'}
if((Get-FileHash -LiteralPath $package -Algorithm SHA256).Hash.ToLowerInvariant() -ne $expectedPackageSha){throw 'Pinned logging package SHA-256 mismatch'}
$runId=[guid]::NewGuid().ToString('N')
$work=Join-Path $TempEnv "CWINT06-Actual8080Adc-$runId"
$snapshot=Join-Path $work 'snapshot'
$isolatedProject=Join-Path $work 'emu8080.Core'
$feed=Join-Path $work 'feed'
New-Item -ItemType Directory -Force -Path $snapshot,$isolatedProject,$feed | Out-Null
Copy-Item -Path (Join-Path $fixtureRoot '*') -Destination $snapshot -Recurse -Force
Copy-Item -Path (Join-Path $fixtureRoot 'inputs\emu8080.Core\*') -Destination $isolatedProject -Recurse -Force
Copy-Item -LiteralPath $package -Destination $feed
$nugetConfig=Join-Path $work 'NuGet.Config'
@"
<configuration><packageSources><clear/><add key="verified-local" value="$feed" /></packageSources></configuration>
"@ | Set-Content -LiteralPath $nugetConfig -Encoding utf8
$project=Join-Path $PSScriptRoot 'CircuitWeave.CWINT06.Actual8080AdcPrototype.csproj'
$isolatedCore=Join-Path $isolatedProject 'emu8080.Core.csproj'
$artifacts=Join-Path $work 'artifacts'
dotnet --version
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
dotnet restore $project --configfile $nugetConfig -p:Emu8080CoreProject=$isolatedCore --artifacts-path $artifacts
if($LASTEXITCODE -ne 0){exit $LASTEXITCODE}
dotnet run --project $project --no-restore --artifacts-path $artifacts -p:Emu8080CoreProject=$isolatedCore -- --source-snapshot-root $snapshot
exit $LASTEXITCODE
