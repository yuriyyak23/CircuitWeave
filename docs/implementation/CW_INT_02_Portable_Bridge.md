# CW-INT-02 — Portable HardwareBridge software-facts boundary

**Implementation status:** bounded Core-only consumer and opt-in legacy regression
compatibility. Downstream CW-INT-03/04 acceptance is **Blocked**. Depends on
CW-INT-01 R0 (not established by docs-only plan PR #1). Companion plan:
[HB-INT-01](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4) (docs
only); detachable HWIR regression fix requires a **separate Bridge PR**.

## Ownership

The default `CircuitWeave.Cli.csproj` references Core-owned projects only.
`CandidateCliWorkflow.cs`, `InventoryEvidenceValidator.cs` and
`CapturedWordContext.cs` require the specialized BridgeHwir regression adapter
and compile **only** with explicit `EnableBridgeHwirCompat=true`. P14's original
source-derived vector tests are preserved and only run in that mode. Default
`candidate`/`hwir`/`studio publish-*` return `CWINT0201 MissingBridge`
with exit code 3, `Blocked`, and all verification stages `NotRun`—never a
fabricated successful candidate. Unrelated manifest and Studio demo commands
remain Core-owned and available. This is a migration boundary, not an alternate
compiler or replacement for Coordinator.

The default Core checkout needs **no** sibling compiler repository. The original
`HybridCPU.Companion` remains a software-facts exporter, not a Hardware compiler.
The special Bridge HWIR regression project must be provided explicitly from a
separately pinned checkout. Never infer directories named
`HybridCPU Compilers` or `CircuitWeave-main` in production.

## Core-owned versioned import descriptor

Existing wire sidecar **unchanged**: `hybridcpu.hardwarebridge.sidecar/v1`.
New Core-owned input descriptor: `circuitweave.bridge-import/v1`:

```json
{
  "schema": "circuitweave.bridge-import/v1",
  "bridgeRevision": "<reviewed-lowercase-40-hex-commit>",
  "artifact": {
    "path": "bridge/facts.json",
    "sha256": "<UPPERCASE-SHA256-of-exact-sidecar-bytes>",
    "schema": "hybridcpu.hardwarebridge.sidecar/v1"
  },
  "sourceSnapshotDigest": "<UPPERCASE-BridgeSourceSnapshotV1-digest>"
}
```

Use a dedicated read-only working directory **outside Golden roots**, containing
this descriptor and the unmodified Bridge-generated sidecar. All paths are explicit:
the descriptor's `artifact.path` is canonical relative and remains under its
directory, with no `..`, absolute drive path, reparse/symlink or traversal. The
Core CLI never writes imported files or Golden sources.

```bash
dotnet run --project src/CircuitWeave.Cli -- bridge inspect \
  --index /absolute/temp/bridge-import/input.json \
  --expected-revision '<externally-reviewed-40-hex-revision>' \
  --expected-sha256 '<independent-UPPERCASE-sidecar-SHA256>' \
  --expected-snapshot '<independent-UPPERCASE-snapshot-digest>'
```

The caller must supply **independently expected** revision/artifact/snapshot pins.
The reader enforces bounded JSON (descriptor 16 KiB, sidecar 16 MiB, depth 32),
duplicate/unknown fields, payload and snapshot self-digests, bounded paths/roles,
compiler-facts statuses, and allowlisted Golden observation form. It reports
`ImportedUnqualified` with software-only `FactsStatus` and `OracleStatus`.
It does **not** read or execute Golden, run a native tool, or promote binding
acceptance/RTL verification/Physical signoff. Checksums and claimed Git revisions
in a descriptor are **not** signatures and are not independent external provenance.

No exporter format is changed in HB-INT-01. A v2 segmented capture has not been
implemented and is rejected as unknown. Current Core reader does not reconstruct
source documents, independently recompile Csc/PE/PDB inputs, revalidate target
pins, or satisfy P02/P06. Those must be implemented by CW-INT-03/04/10 without
adding a second execution or evidence authority.

## Regression and migration

Core-only:

```bash
dotnet restore src/CircuitWeave.Cli/CircuitWeave.Cli.csproj
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release
dotnet run --project tests/CircuitWeave.INT02.Portability/CircuitWeave.INT02.Portability.csproj -c Release
dotnet run --project tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj -c Release
```

Opt-in P14 with a **reviewed** external Bridge revision and its sibling-free
HB-INT-01 fixed HWIR project:

```bash
bash eng/cw-int-02-bridge-compat.sh /absolute/other/name/bridge-checkout \
  <reviewed-bridge-40-hex> <reviewed-core-40-hex> \
  <reviewed-core-sdk-version> <reviewed-bridge-sdk-version>
```

This launcher refuses wrong Bridge AND Core checkout HEAD and passes explicit absolute Core
Roslyn project, Bridge HWIR .csproj and revision pins to MSBuild. It is regression
only, not a production dependency; the P14 vector suite remains candidate-only.

## Evidence and known blockers

Positive: actual sidecar byte import, SHA and schema checks; Core-only renamed
directory build. Negative/mutation: wrong revision/schema/sidecar bytes and source
digest, missing file, duplicate fields, traversal/Desktop path, linked artifact,
cancellation and fixture Golden SHA pre/post. GitHub CI job
`cw-int-02-portability` executes available managed checks and logs SHA-256.
Local execution where .NET 11 is unavailable is `NotRun`, not Passed.
Native pinned CIRCT/ToolBridge, external Golden source byte identity, verified RTL,
target observation and physical signoff are **NotRun/Blocked** in this package.


## Post-merge S1 hardening: exact-checkout opt-in preflight

The legacy P14 compatibility launcher now refuses unsafe inputs *before* launching
MSBuild. An explicit Git HEAD pin alone is insufficient: a dirty worktree can
contain different compiler bytes even while the pinned commit is unchanged.
The launcher checks both Core and Bridge repositories independently, using
their actual HEAD and Git tree IDs, clean tracked/staged/untracked state, tracked
project locations, ignored build-affecting `*.cs`, `*.csproj`, `*.props`,
`*.targets`, `*.rsp` and `*.dll` files outside ignored output directories,
and symlinked checkout/project ancestors. No implicit sibling directory is used.

For a dry, *non-executing* check of two already-reviewed Git checkout revisions
(use any canonical absolute directory names, including spaces):

```bash
bash eng/cw-int-02-bridge-compat.sh \
  /absolute/path/to/bridge-checkout \
  <reviewed-bridge-40-hex-HEAD> <reviewed-core-40-hex-HEAD> \
  <reviewed-core-sdk-version> <reviewed-bridge-sdk-version> --preflight-only
```

A successful dry preflight prints both actual tree hashes and
`PreflightOnly`, followed by explicit `NotRun` for dotnet/Golden/RTL/physical.
It means **only** that the selected Git trees and checked paths meet the local
regression host's input policy; it is not a source signature or independent
hardware evidence. Without `--preflight-only` the existing opt-in P14 test
host is started, unchanged, only after the same checks.

The refusal contract is: `CWINT0201` missing checkout/project (exit 3),
`CWINT0202` malformed input (exit 2), `CWINT0203` wrong revision
(exit 2), `CWINT0206` symlink/traversal/nested checkout (exit 2), and
`CWINT0207` dirty/untracked/ignored build-affecting input (exit 2),
and `CWINT0208` missing Git/Python/.NET prerequisite (exit 3).
`CWINT0209` refuses malformed, mismatched or incorrect SDK pins (exit 2).
The caller must explicitly review and supply **both** Core and Bridge SDK versions;
the joint MSBuild graph requires identical versions, and Core `global.json`
must match. A successful `--preflight-only` validates declared pins and
Git input trees but does **not** claim an installed SDK; actual mode compares
`dotnet --version` with the reviewed version before executing tests.
The launcher now passes `CircuitWeaveRepoRoot`, `CircuitWeaveExpectedHeadSha`,
and `BridgeExpectedSdkVersion` into the opt-in HWIR project.

**Separate Bridge-owned blocker (not silently fixed in Core):**
at HybridCPU-Compilers `master@797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`,
`Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/HardwareBridge.Hwir.csproj`
still unconditionally includes three `../../../../../CircuitWeave-main/...`
`ProjectReference` entries. These are not portable across renamed checkouts.
The Bridge owner must remove/parameterize these reverse references under
independently pinned Core paths, with CI validation, before the joint
opt-in P14 build can be claimed Passed. Legacy fixtures are not RTL proof.
Strict clean checkouts are intentional; legitimate local development changes
must be committed and explicitly re-pinned before this compatibility run.

Run the OS-level positive/negative/mutation harness without .NET:

```bash
python3 tests/CircuitWeave.INT02.Portability/BridgeCompatPreflight.Tests.py
```

This harness makes disposable minimal Core/Bridge Git fixture repositories under
TEMP, never inside Golden/Studio, and executes the **real** Bash launcher in
`--preflight-only` mode. It covers renamed checkouts, correct pins, wrong
Core/Bridge SHA, missing/relative/traversal paths, changed tracked project bytes,
untracked and ignored MSBuild import, symlinked project where permitted, output
determinism and a separate synthetic Golden SHA before/after. Passing the
preflight suite cannot be used as a fake .NET/native tool success. Native tool
pins, exact source closure, unrelated ignored runtime dependencies, TOCTOU
outside the sampled checks, cross-platform Windows Git Bash behavior and real
Golden source immutability still need their respective independent evidence.
The CW-INT-03 reader remains the owner of typed source/facts interchange;
this change creates no parallel importer, coordinator or verifier.

**Captured local preflight result (isolated fixtures, not original Golden):**
`bash -n eng/cw-int-02-bridge-compat.sh` exit 0;
`python3 -m py_compile tests/CircuitWeave.INT02.Portability/BridgeCompatPreflight.Tests.py` exit 0;
`python3 tests/CircuitWeave.INT02.Portability/BridgeCompatPreflight.Tests.py` exit 0,
18/18 checks; captured stdout SHA-256
`1fde05134f29a8358d50e8e6a2f66043be898a75fd74acce85f3d8341e0eb279`.
Exact checked source blobs: launcher Git SHA-1
`986028ac17ae07fb11d0be9339fd2bce1aadc8fd`, Python test Git SHA-1
`633f8164b54b281434320cf6a0b93058244026b4`. The synthetic Golden
sentinel was unchanged at SHA-256
`2804b4248973e6b4adc13f15f1e816f36eba9d9b31899a69aa57df7e96a25276`.
Runtime .NET11, original HybridCPU Golden, target observation and downstream
verification remain **NotRun/Blocked**; the local machine has no `dotnet`.


### CI follow-up for SDK-pin hardening (2026-11-20)

The 18/18 check result and SHA digests quoted above describe the **historical
pre-SDK-pin launcher**, not this PR's changed script. The added SDK-pin mutations
are **Implemented, NotRun locally, NotRun in CI** until a job actually executes
those steps. Do not reuse the historical output SHA as proof for the current
launcher. At this audit the relevant PR job had no assigned runner and zero steps.
