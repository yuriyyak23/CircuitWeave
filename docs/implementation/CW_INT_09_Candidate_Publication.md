# CW-INT-09 — Candidate artifact lifecycle and immutable publication

**Scope:** CircuitWeave Core-owned publishing integration only. **Priority:** P0.
**Plan:** [CW-INT-09 execution package](../roadmap/circuitweave/12_CW_INT_Execution_Packages.md),
[CircuitWeave plan PR #1](https://github.com/yuriyyak23/CircuitWeave/pull/1),
[HardwareBridge plan PR #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4).
**Baseline master:** `555672232e46cb4e8b157e2d1b1db1e873c4194e` on 2026-11-19;
previous audit baseline `58a7c44c3353a9c95108192224b5ea190f96464b`.
No Golden C# or HardwareBridge/Studio-owned files changed.

## Contract / ownership

The existing `HardwareCompilationCoordinator` remains the sole compiler orchestration
path. `StudioCompilationPublicationService.ResearchAndPublishCandidateAsync`
calls **only** `ResearchCandidateAsync`; it never calls `CompileAsync` as a
fallback and never runs a secondary EDA/verification executor.

Exact `HardwareCandidateResearchResult` is frozen, canonical HWIR bytes are emitted
by the OWN `CanonicalHwirSerializer` (domain-separated canonical identity), the
whole RTL set digest is recomputed by `HardwareCompilationCoordinator.ComputeRtlSetDigest`,
and `Ext15CandidatePublicationPreflight.Inspect` performs **semantic admission again**
with exact seven-stage shape and candidate trust. No Studio preview digest is accepted
as canonical HWIR. The existing `StudioSnapshotPublisher` then creates a CAS folder
and moves the project manifest pointer LAST.

**Atomic publication contract:** a stable pointer is read **before** research and
validated again inside the publisher's exclusive lock. Existing pointer uses
`ExpectedManifestSha256`; previously absent pointer uses the new optional
`RequireMissingManifest`. Hash-check both new and reused snapshot directories
before stable pointer update. Persistent `.studio-publish.lock` uses an exclusive
handle, not `FileMode.CreateNew`; stale lock bytes from crash do not block forever.
Only orphan `.studio-staging-<32hex>` folders and `.studio-project-<32hex>.tmp`
files are cleaned under the lock; unexpected symlinks fail closed. CAS folders
are never repaired or overwritten if tampered. Cross-filesystem atomicity and
host power-fail directory fsync semantics are outside the current contract.

## Trust/state matrix

| Stage condition | Publication | Visible trust |
| --- | --- | --- |
| Research refused before validated HWIR or without candidate RTL | Refuse, leave prior pointer unchanged | No new snapshot |
| Canonical HWIR digest or semantic revalidation refused; malformed/mutated RTL | Refuse, leave prior pointer unchanged | No new snapshot |
| Research tuple: binding authorization NotRun, symbol/front/HWIR/RTL Completed, independent verification and evidence promotion NotRun | Publish frozen diagnostic candidate | `candidateOnly`, `candidateUnqualified`, verification `notRun` |
| Report contains text `PASS`, tool returned zero, independently refused proof supplied as raw report | Preserve as untrusted byte diagnostic only (when report passes byte/path bounds) | Never proof, never Accepted |
| `CompileAsync` refused with a purported `ValidatedDesign` | Refuse, do not silently reclassify as candidate | No new snapshot |
| `CompileAsync` truly promoted | Do **not** reinterpret promoted output as candidate in Studio v1 | Accepted publication contract not implemented / Blocked |
| FPGA/ASIC target observation or physical signoff | Not executed here | NotRun / Blocked |

Research's independent verification stage is **always NotRun**, even if a raw
external report documents a refusal from another attempt. Linking another attempt
to the *exact same frozen session* and rendering its independently checked
verification disposition is a downstream evidence-authority contract, not a
publisher feature.

## Immutable snapshot identities

- `cw-int09-canonical-hwir.json`: **actual canonical bytes** (not
  `hwir-preview.json`), with their distinct plain file SHA-256.
  `hwp-scalar-v1` uses a historical **semantic-admission digest** that is
  not the domain-separated `CanonicalHwirSerializer.ComputeSha256` digest.
  Record `hwirSemanticAdmissionDigest` (validator/P08/EXT15), `hwirCodecDigest`
  (normative wire format) and `hwirFileSha256` (plain file bytes) separately.
  Serialize with codec identity, but retain the original validator identity in
  `HwValidatedDesign` for re-admission; a codec hash cannot grant admission.
- `rtl-NNN.sv`: producer RTL bytes, with original relative path and SHA-256
  in `cw-int09-pins.json` and the existing producer provenance.
- `cw-int09-stages.json`: ordered seven-stage status journal, explicitly
  `verification.status=notRun` and `evidenceAuthority=none`; EXT15 preflight disposition.
- `cw-int09-diagnostics.json`: research and backend diagnostics.
- `cw-int09-pins.json`: source-input/source-symbol, owned assembly claim,
  canonical HWIR, RTL set, target, SDK/language/backend pin claims,
  target-toolchain digest and optional lock hash. Claims are recorded, not
  independently authenticated by this seam.
- `cw-int09-raw-NNN.bin` plus `cw-int09-raw-index.json`: raw supplementary
  reports with **exact original relative source path**, digest, length and
  upstream tool pin claims. These are unindexed in the Studio v1 manifest,
  included in CAS digest, and **never** `VerificationReport`.

All raw reports require unique IDs and unique original paths (case-insensitive),
safe relative paths, exact declared SHA-256, nonempty bytes (max 32 MiB), tool
ID/version and a lowercase 64-hex binary SHA claim. This is a *shape and byte*
gate; it cannot authenticate that a native tool really ran. Caller-supplied
`VerificationReport` remains forbidden by the existing publisher.

## Compatibility and migration

- Studio project `cwstudio.project/v1`, `cwstudio.build-state/v1` and
  `cwstudio.producer-provenance/v1` remain unchanged. New sidecars
  `cw-int-09.stage-journal/v1`, `cw-int-09.diagnostics/v1`,
  `cw-int-09.pins/v1`, `cw-int-09.raw-reports/v1` are Core-owned
  candidate diagnostics. Studio remains a **read-only consumer**.
- Existing `StudioCompilerPublicationRequest` appends optional
  `RequireMissingManifest=false`. Existing `StudioSupplementArtifact` appends
  optional `Unindexed=false` for backwards compatibility.
- **Behavior change:** `CompileAndPublishAsync` no longer publishes a candidate
  from a *refused* `CompileAsync` with nonnull `ValidatedDesign`. Use the
  explicit `ResearchAndPublishCandidateAsync` method and inspect the separate
  `StudioCandidatePublicationResult.Research`. An accepted result requires
  a separately specified independent attestation consumer; the candidate-only
  publisher cannot provide it.
- Supply an existing absolute workspace **outside Golden source directories**.
  This service never writes input source files and does not discover or rewrite
  Golden trees. The caller must enforce output workspace vs original source-root
  containment: no canonical source-root locator exists in this request DTO.
- When upgrading from old publisher versions, a stray legacy lock file is safe:
  exclusive OS lock is acquired using OpenOrCreate, with no unlink/reopen race.
  Metadata readers should ignore unknown `cw-int09-*` files; raw reports are
  deliberately unindexed until Studio establishes a reviewed consumer schema.

## QA / honest prerequisites

Managed, synthetic integration harness:
```bash
dotnet restore tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj
dotnet build tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj -c Release --no-build --no-restore
dotnet run --project tests/CircuitWeave.StudioPublication.Smoke/CircuitWeave.StudioPublication.Smoke.csproj -c Release
dotnet run --project tests/CircuitWeave.P13.StudioPublisher/CircuitWeave.P13.StudioPublisher.csproj -c Release
dotnet run --project tests/CircuitWeave.EXT15.EndToEnd/CircuitWeave.EXT15.EndToEnd.csproj -c Release
```
Each CI command has an actual exit and SHA-256 of captured output on its logs.
The harness **does not invoke native CIRCT, simulator, SBY, P02 or P06**.
It tests scope-specific transport/refusal invariants with a declared-only
scalar source origin, never Golden equivalence.

**DoD / downstream gates still Blocked:** CW-INT-05 real integrated
Coordinator acceptance, CW-INT-08 actual native pinned CIRCT emission,
CW-INT-10/11 verified oracle/native proof materials, CW-INT-12 accepted
evidence authority, CW-INT-13/14 physical target observation/signoff.
CW-INT-09 does not turn exit 0, checksum, preview or a raw report into proof.
No cross-repo PR is required for the scoped Core consumer; a new HardwareBridge
sidecar version must be planned separately and approved if required later.


## Post-merge S9 hardening — predecessor CAS integrity (follow-up)

The original CW-INT-09 integration checked the *new* snapshot and the SHA-256
of the preceding stable pointer, but not the bytes of the **currently
referenced** snapshot before replacing that pointer. A caller that rehashed
a manually changed stable manifest, or silently corrupted an unindexed raw
report in an old snapshot, could otherwise advance the history.

`StudioCurrentSnapshotIntegrity.VerifyAsync` is invoked by the same
`StudioSnapshotPublisher` **under the existing exclusive workspace lock**
before any staging/last-pointer move. For a pre-existing project, it:

1. Validates one unique, flat, bounded `snapshots/<64-lowercase-hex>/<file>`
   directory identity across all manifest artifacts and rejects duplicate
   IDs or ambiguous case-insensitive filenames.
2. Rehashes **every** file in that directory, including unindexed raw
   reports, canonical HWIR, diagnostics, journal and self-contained manifest.
   Recomputes the established `CircuitWeave/StudioSnapshot/v2` digest and
   compares it to the snapshot folder name. Missing, linked, oversize,
   additional and changed entries fail closed.
3. Checks all Studio artifact digests and byte lengths against those disk
   files. Rebuilds the stable pointer from the **snapshot's own** manifest
   with the same v1 serializer and checks byte equality with the current
   `studio.project.json`. A rehashed but forged pointer is refused.
4. Keeps previous pointer bytes unchanged on failed validation. The publisher
   does not repair a damaged old snapshot or elevate any proof/target status.

This introduces no schema migration: Studio project v1, build-state v1,
producer provenance v1 and snapshot address v2 remain byte compatible for
snapshots emitted by the existing publisher. A **legacy manually authored or
partially migrated pointer** not reproducible from a valid snapshot is now
explicitly blocked with `CWSP1309` instead of overwritten. Such a workspace
requires an explicit operator-controlled migration/import into a new empty
publisher workspace; never silently rewrite the old pointer.

The existing standalone P13 publisher also rejects `RtlEmission=Completed`
with no emitted backend files and `RtlEmission=NotRun` with accepted emitted
RTL (`CWSP1310`). Structural-only callers that omit `RtlEmission` retain
their original v1 compatibility behavior.

**New mutation regression:** real publisher replays a valid two-snapshot
history, changes an *unindexed* raw file without changing its byte length,
changes the snapshot-internal manifest, changes and rehashes the stable
pointer, and supplies contradictory RTL stage status. Each must refuse and
leave the pointer unchanged; a later valid publish must still advance.
The harness is managed and synthetic for source/RTL semantics; these are CAS
integrity tests, **not** native CIRCT or independent proof.

**Residual limits:** OS-level process/isolation and hostile concurrent
filesystem writers remain external security responsibilities. Source/GPU/CPU
hardware equivalence cannot be inferred from a file SHA. In-flight
uncoordinated modification after the final checksum and before the filesystem
replace is not ruled out by an advisory workspace lock; do not use this as a
multi-process hostile-storage attestation or Physical signoff.
