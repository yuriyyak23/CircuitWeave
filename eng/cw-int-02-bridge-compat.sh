#!/usr/bin/env bash
# Explicit, fail-closed, candidate-only BridgeHwir P14 regression launcher.
# Does not compile Golden or attest RTL. Never modifies either source checkout.
set -euo pipefail

if [[ $# -lt 5 || $# -gt 6 || ( $# -eq 6 && "$6" != "--preflight-only" ) ]]; then
  echo "CWINT0201 MissingBridge: usage $0 <absolute-bridge-checkout> <40-hex-bridge-commit> <40-hex-core-commit> <reviewed-core-sdk-version> <reviewed-bridge-sdk-version> [--preflight-only]" >&2
  exit 3
fi
bridge_arg="$1"
bridge_pin="$2"
core_pin="$3"
core_sdk_pin="$4"
bridge_sdk_pin="$5"
preflight=0
[[ $# -eq 6 ]] && preflight=1

if [[ ! "$core_sdk_pin" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[A-Za-z0-9.-]+)?$ ||
      ! "$bridge_sdk_pin" =~ ^[0-9]+\.[0-9]+\.[0-9]+(-[A-Za-z0-9.-]+)?$ ]]; then
  echo 'CWINT0209 WrongSdk: both independently reviewed SDK versions must be explicit' >&2
  exit 2
fi
# A single MSBuild invocation loads both sets of projects under one host SDK.
# Different independently reviewed pins must be rejected, not silently unified.
if [[ "$core_sdk_pin" != "$bridge_sdk_pin" ]]; then
  echo 'CWINT0209 WrongSdk: opt-in joint build requires identical Core and Bridge SDK pins' >&2
  exit 2
fi

if [[ "$bridge_arg" != /* || ! "$bridge_pin" =~ ^[0-9a-f]{40}$ || ! "$core_pin" =~ ^[0-9a-f]{40}$ ]]; then
  echo 'CWINT0202 Invalid absolute Bridge root or full revision pins' >&2
  exit 2
fi
# Reject ambiguous spellings before resolving: a path with .. can escape an intended root.
if [[ "/$bridge_arg/" == *'/../'* || "/$bridge_arg/" == *'/./'* ]]; then
  echo 'CWINT0206 Traversing or noncanonical Bridge checkout path' >&2
  exit 2
fi
for tool in git python3; do
  if ! command -v "$tool" >/dev/null 2>&1; then
    echo "CWINT0208 MissingPrerequisite: required $tool command unavailable" >&2
    exit 3
  fi
done
core_root="$(cd "$(dirname "${BASH_SOURCE[0]}")/.." && pwd -P)"
# global.json controls the Core host, but an opt-in caller also supplies the
# Bridge SDK expectation independently. Neither is inferred from a sibling.
python3 - "$core_root/global.json" "$core_sdk_pin" <<'PY'
import json, pathlib, sys
p = pathlib.Path(sys.argv[1])
def unique(pairs):
    result = {}
    for key, value in pairs:
        if key in result:
            raise ValueError('duplicate global.json field: ' + key)
        result[key] = value
    return result
try:
    if not p.is_file() or p.is_symlink() or p.stat().st_size > 16384:
        raise ValueError('missing, linked or oversized Core global.json')
    model = json.loads(p.read_text(encoding='utf-8'), object_pairs_hook=unique)
    sdk = model.get('sdk')
    if not isinstance(sdk, dict) or sdk.get('version') != sys.argv[2]:
        raise ValueError('Core global.json SDK disagrees with the reviewed pin')
except (OSError, UnicodeError, ValueError, AttributeError) as exc:
    print('CWINT0209 WrongSdk: ' + str(exc), file=sys.stderr)
    sys.exit(2)
PY
if [[ ! -d "$bridge_arg" ]]; then
  echo 'CWINT0201 MissingBridge: explicit checkout directory unavailable' >&2
  exit 3
fi
bridge_root="$(cd "$bridge_arg" && pwd -P)"
frontend="$core_root/src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj"
hwir="$bridge_root/Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/HardwareBridge.Hwir.csproj"
if [[ ! -f "$frontend" || ! -f "$hwir" ]]; then
  echo 'CWINT0201 MissingBridge: explicit source project unavailable' >&2
  exit 3
fi

# A .NET regression run may execute MSBuild imports. Do not trust Git HEAD alone:
# an altered worktree, symlinked project or ignored import can execute different code.
# This path validation is specific to the opt-in harness, not a verification gate.
python3 - "$bridge_arg" "$core_root" "$frontend" "$hwir" <<'PY'
import pathlib, sys
for value in sys.argv[1:]:
    p = pathlib.Path(value)
    if not p.is_absolute() or '..' in p.parts or '.' in p.parts:
        print('CWINT0206 Noncanonical absolute path: ' + value, file=sys.stderr)
        sys.exit(2)
    current = pathlib.Path(p.anchor)
    for part in p.parts[1:]:
        current /= part
        if current.is_symlink():
            print('CWINT0206 Symlinked checkout, ancestor or project: ' + str(current), file=sys.stderr)
            sys.exit(2)
PY

check_checkout() {
  local root="$1" pin="$2" project="$3" actual top dirty ignored
  top="$(git -C "$root" rev-parse --show-toplevel 2>/dev/null)" || {
    echo 'CWINT0201 MissingBridge: checkout is not a Git repository' >&2; exit 3;
  }
  if [[ "$top" != "$root" ]]; then
    echo "CWINT0206 Nested checkout path: $root" >&2
    exit 2
  fi
  actual="$(git -C "$root" rev-parse --verify HEAD 2>/dev/null)" || {
    echo 'CWINT0201 MissingBridge: cannot resolve checkout HEAD' >&2; exit 3;
  }
  if [[ "$actual" != "$pin" ]]; then
    echo "CWINT0203 WrongRevision: expected $pin but found $actual" >&2
    exit 2
  fi
  # This also rejects staged changes and untracked build-affecting files.
  dirty="$(git -C "$root" status --porcelain=v1 --untracked-files=all 2>/dev/null)" || {
    echo 'CWINT0206 Unable to enumerate working-tree status' >&2; exit 2;
  }
  if [[ -n "$dirty" ]]; then
    echo 'CWINT0207 DirtyCheckout: opt-in regression requires exact clean input bytes' >&2
    exit 2
  fi
  # The checkout must contain the project as a tracked Git blob, not an
  # untracked ignored replacement or a generated .csproj at the expected path.
  local relative="${project#"$root"/}"
  git -C "$root" ls-files --error-unmatch -- "$relative" >/dev/null 2>&1 || {
    echo "CWINT0207 UntrackedProject: $relative" >&2; exit 2;
  }
  # A tracked .gitignore could conceal extra MSBuild imports or compiled C#
  # under an ignored path. Artifact bin/obj trees are not compilation inputs.
  ignored="$(git -C "$root" ls-files --others --ignored --exclude-standard 2>/dev/null)" || {
    echo 'CWINT0206 Unable to enumerate ignored files' >&2; exit 2;
  }
  if [[ -n "$ignored" ]]; then
    while IFS= read -r item; do
      case "/$item/" in
        *'/obj/'*|*'/bin/'*|*'/.artifacts/'*) continue ;;
      esac
      case "$item" in
        *.cs|*.csproj|*.props|*.targets|*.rsp|*.dll)
          echo "CWINT0207 IgnoredBuildInput: $item" >&2; exit 2 ;;
      esac
    done <<< "$ignored"
  fi
}
check_checkout "$core_root" "$core_pin" "$frontend"
check_checkout "$bridge_root" "$bridge_pin" "$hwir"

# Source hashes below are Git tree identities, not PE/PDB evidence or proof.
core_tree="$(git -C "$core_root" rev-parse HEAD^{tree})"
bridge_tree="$(git -C "$bridge_root" rev-parse HEAD^{tree})"
echo "CWINT02 PreflightOnly CoreHead=$core_pin CoreTree=$core_tree BridgeHead=$bridge_pin BridgeTree=$bridge_tree CoreSdkPin=$core_sdk_pin BridgeSdkPin=$bridge_sdk_pin"
if [[ "$preflight" == 1 ]]; then
  echo 'CWINT02 PreflightOnly: dotnet, Golden, RTL, independent verification and physical signoff NotRun'
  exit 0
fi

if ! command -v dotnet >/dev/null 2>&1; then
  echo 'CWINT0208 MissingPrerequisite: .NET 11 SDK command unavailable; P14 NotRun' >&2
  exit 3
fi
observed_sdk="$(cd "$core_root" && dotnet --version 2>&1)" || {
  echo 'CWINT0209 WrongSdk: dotnet --version failed; P14 NotRun' >&2
  exit 2
}
if [[ "$observed_sdk" != "$core_sdk_pin" ]]; then
  echo "CWINT0209 WrongSdk: expected $core_sdk_pin, observed $observed_sdk; P14 NotRun" >&2
  exit 2
fi
echo 'CWINT02 Executing opt-in P14 regression host (candidate-only; no trust promotion)'
dotnet run --project "$core_root/tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj" \
  -p:EnableBridgeHwirCompat=true \
  -p:EnableBridgeHwirLegacyFixtures=true \
  -p:BridgeHwirProject="$hwir" \
  -p:BridgeHwirRevision="$bridge_pin" \
  -p:CircuitWeaveRepoRoot="$core_root" \
  -p:CircuitWeaveExpectedHeadSha="$core_pin" \
  -p:BridgeExpectedSdkVersion="$bridge_sdk_pin" \
  -p:CircuitWeaveFrontendRoslynProject="$frontend" \
  --configuration Release
