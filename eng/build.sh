#!/usr/bin/env bash
# WSL interop wrapper for the Windows R0 entrypoint; Linux is not the app host.
set -euo pipefail
root="$(cd -- "$(dirname -- "$0")/.." && pwd -P)"
if ! command -v powershell.exe >/dev/null 2>&1 || ! command -v wslpath >/dev/null 2>&1; then
  echo 'CW-INT-01 NotRun: eng/build.sh requires WSL interop to invoke the Windows .NET runner' >&2
  exit 20
fi
root_win="$(wslpath -w "$root")"
args=(-NoProfile -ExecutionPolicy Bypass -File "$root_win\\eng\\build.ps1")
if [[ -n "${CW_INT01_RECEIPT_OUT:-}" ]]; then
  args+=(-ReceiptOut "$(wslpath -w "$CW_INT01_RECEIPT_OUT")")
fi
if [[ -n "${CW_INT01_GOLDEN_ROOT:-}" ]]; then
  args+=(-GoldenRoot "$(wslpath -w "$CW_INT01_GOLDEN_ROOT")")
fi
echo "CW-INT-01 R0 Windows .NET wrapper: $root_win"
exec powershell.exe "${args[@]}"
