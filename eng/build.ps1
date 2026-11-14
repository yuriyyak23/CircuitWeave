$ErrorActionPreference = 'Stop'
dotnet --info
if ($LASTEXITCODE -ne 0) { throw 'dotnet unavailable' }
dotnet restore CircuitWeave.slnx
if ($LASTEXITCODE -ne 0) { throw 'restore failed' }
dotnet build CircuitWeave.slnx --no-restore --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'build failed' }
dotnet run --no-restore --project tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj --configuration Release
if ($LASTEXITCODE -ne 0) { throw 'smoke failed' }
