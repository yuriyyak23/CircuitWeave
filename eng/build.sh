#!/usr/bin/env bash
set -euo pipefail
dotnet --info
dotnet restore CircuitWeave.slnx
dotnet build CircuitWeave.slnx --no-restore --configuration Release
dotnet run --no-restore --project tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj --configuration Release
