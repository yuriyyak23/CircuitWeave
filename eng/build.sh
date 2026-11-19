#!/usr/bin/env bash
# R0 Core-owned managed build; never hardware/RTL qualification.
set -euo pipefail
root="$(cd -- "$(dirname -- "$0")/.." && pwd -P)"
cd "$root"
if ! command -v python3 >/dev/null 2>&1; then
  echo 'CW-INT-01 NotRun: python3 required to preserve typed build receipts' >&2
  exit 20
fi
out="${CW_INT01_RECEIPT_OUT:-$(mktemp -d)}"
args=(run --root "$root" --out "$out")
if [[ -n "${CW_INT01_GOLDEN_ROOT:-}" ]]; then
  args+=(--golden-root "$CW_INT01_GOLDEN_ROOT")
fi
echo "CW-INT-01 R0 receipt directory: $out"
exec python3 "$root/eng/ci/cw_int_01.py" "${args[@]}"
