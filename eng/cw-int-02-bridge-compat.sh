#!/usr/bin/env bash
# Explicit pin check and opt-in legacy P14 regression, not production compilation.
set -euo pipefail
if [[ $# -ne 3 ]]; then
  echo "CWINT0201 MissingBridge: usage $0 <bridge-checkout> <pinned-40-hex-bridge-commit> <pinned-40-hex-core-commit>" >&2
  exit 3
fi
bridge_root="$1"
pin="$2"
core_pin="$3"
if [[ ! "$bridge_root" = /* || ! "$pin" =~ ^[0-9a-f]{40}$ || ! "$core_pin" =~ ^[0-9a-f]{40}$ ]]; then
  echo "CWINT0202 Invalid absolute bridge root or revision pin" >&2
  exit 2
fi
core_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
bridge_root="$(cd "$bridge_root" && pwd -P)"
core_actual="$(git -C "$core_root" rev-parse --verify HEAD)"
if [[ "$core_actual" != "$core_pin" ]]; then
  echo "CWINT0203 WrongCoreRevision: expected $core_pin but found $core_actual" >&2
  exit 2
fi
hwir="$bridge_root/Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/HardwareBridge.Hwir.csproj"
frontend="$core_root/src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj"
if [[ ! -f "$hwir" || ! -f "$frontend" ]]; then
  echo "CWINT0201 MissingBridge: explicit .csproj unavailable" >&2
  exit 3
fi
actual="$(git -C "$bridge_root" rev-parse --verify HEAD)"
if [[ "$actual" != "$pin" ]]; then
  echo "CWINT0203 WrongBridgeRevision: expected $pin but found $actual" >&2
  exit 2
fi
echo "CW-INT-02 legacy fixture Bridge HEAD=$actual Core HEAD=$core_actual"
dotnet run --project "$core_root/tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj" \
  -p:EnableBridgeHwirCompat=true \
  -p:BridgeHwirProject="$hwir" \
  -p:BridgeHwirRevision="$pin" \
  -p:CircuitWeaveFrontendRoslynProject="$frontend" \
  --configuration Release
