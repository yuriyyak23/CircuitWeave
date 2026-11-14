# EXT14 — immutable candidate publication of approved external tool artifacts

**Scope:** CircuitWeave producer only, not Studio UI, a native tool runner, an RTL
qualifier, or an evidence verifier. **Trust: candidateUnqualified**, regardless of
raw report status or pinned hashes. Implementation base:
`yuriyyak23/CircuitWeave` `main` at
`4457b4f7222b3325154365e43ca30092d0bd51d3` (PR #48/#49 merged).
Read-only Studio consumer contract compared against Studio `main`
`0cd294196861c8ca58afab57adacd3f81d2e3956`. The Studio repo is NOT edited.

## Integration and immutable contract

- `ExternalToolPublicationProjection.CreatePublisher(batch)` returns an
  `IStudioSnapshotPublisher` that binds approved already-produced bytes to a
  `StudioCompilerPublicationRequest`. It delegates atomic snapshot creation,
  source-map validation, output hashing, and CAS pointer replacement to the
  existing `StudioSnapshotPublisher`.
- `ExternalToolPublicationProjection.CreateCompilationService(compiler, batch)`
  creates the **existing** `StudioCompilationPublicationService` with that
  publisher. It does not bypass `IHardwareCompilationCoordinator`; a compiler
  refusal before validated HWIR produces no Studio project.
- `ExternalToolPublicationBatch` pins project/build, source closure SHA-256,
  binding lock SHA-256, validated HWIR canonical SHA-256, ordered original RTL
  paths and SHA-256, publisher-local target identity SHA-256, and a distinct
  target toolchain SHA-256. Values are checked against the actual compiler
  publication request **before** any snapshot is committed.
- Each external item is (role, original **relative** raw path, byte length,
  SHA-256 of actual bytes, format version, scoped report ID, native tool ID,
  native tool version, native executable SHA-256, SPDX license identifier,
  redistribution decision, disposition). Arrays are cloned on acceptance;
  source paths are metadata and are never dereferenced by this bridge.
- The optional `IndependentAttestation` is a **separate, unverified**
  (authority ID, relative path, SHA-256) pointer. The referenced bytes are
  not opened, signatures/issuers are not verified, and its mere existence
  does not grant `ProvenanceValidated` or `VerifiedEvidence` trust.
- `ext14-artifact-projection.json` is an immutable **unindexed** diagnostic
  sidecar with schema `cwstudio.external-projection/v1`; it binds all these
  hashes to original RTL paths, snapshot RTL names, tool pins and raw snapshot
  filenames. The producer's existing unindexed `studio-provenance.json` and
  `studio-build-state.json` remain unchanged.
- A Studio v1 consumer sees the **unchanged**
  `cwstudio.project/v1`, `cwstudio.graph/v1` and
  `cwstudio.sourcemap/v1` formats. `graph.trust = structuralOnly`,
  source maps remain partial, and no RTL signals are fabricated.

| Raw role | Allowed original suffix | Studio v1 artifact |
| --- | --- | --- |
| `yosys-json` | `.json` | `yosysNetlist`, indexed, candidate |
| `vcd` | `.vcd` | `vcdWaveform`, indexed, candidate |
| `fst` | `.fst` | `fstWaveform`, indexed, candidate |
| `sby-report`, `eqy-report`, `mcy-report` | `.json`, `.txt`, `.log`, `.xml` | unindexed raw sidecar; proof scope required |
| `csr-map`, `ip-map` | `.json`, `.csv`, `.yaml`, `.yml`, `.xml`, `.lock` | unindexed raw sidecar; no v1 kind |

Only the first three kinds appear in `studio.project.json`; the remaining
raw bytes live alongside them in the same content-addressed snapshot, and
can be read by an explicitly reviewed future consumer using the digest index.
**Never** index an SBY/EQY/MCY result as `verificationReport` under v1:
that would make an unverified tool status look like independent proof. EQY
proves at most a scoped RTL-to-RTL relation under its assumptions, not
C#-to-RTL equivalence. An `mcy` status is not proof of mutation coverage
without an independent result verifier.

## Admission and refusal

`EXT1401`: invalid batch/inventory; `EXT1402`: unsafe/duplicate path,
unrecognized role/suffix/scope; `EXT1403`: missing or mismatched size/digest,
or byte budget; `EXT1404`: bad tool version/license/redistribution policy;
`EXT1405`: source/lock/HWIR/RTL/target/toolchain/build drift;
`EXT1406`: missing formal proof scope or unsafe attestation reference;
`EXT1407`: `Verified=true` or any disposition besides
`candidateUnqualified`. The existing publisher separately enforces RTL
byte SHA, schema consistency, path hygiene, 32 MiB per artifact,
96 MiB per snapshot, immutable snapshot replay and atomic last manifest
replacement.

Strict lower-case SHA-256 required (64 hex characters). Raw artifacts are
limited to 32 items and 48 MiB combined; input RTL pins limited to 16.
Source and lock digests are **mandatory** for EXT14, not optional as in a
generic Studio structural export. All original paths are nonrooted ASCII
relative paths with safe segments; duplicate paths are case-insensitively
rejected. No caller-visible metadata flag can request proof promotion.

An upstream actor must independently approve the exact input bytes and tool
binary before creating this batch. This component **does not** open native
binaries to verify their recorded hashes. The declared `ExecutableSha256`
is a versioned supply-chain *pin*, not an independently observed runtime pin;
when there is no independent provenance for it, native execution and
qualification remain **BLOCKED**. Snapshot SHA-256 is **file integrity only**.

## Threat model, permissions and licenses

Untrusted: original filenames, opaque tool stdout/reports, report status and
scope fields, caller-owned byte arrays, native tool version/license strings,
external attestation references, and current workspace content. Controls:
strict paths and bounded raw bytes; no input path reads or network fetch;
no implicit PATH lookup, shell, process launch, script/plugin execution or
nested Python; immutable in-memory copy, publisher-verified artifact hash,
workspace lock and CAS check, and rejected verified promotion flags. The
existing `StudioSnapshotPublisher` workspace requirements and reparse-point
checks remain the authority for filesystem writes. A trusted process with
workspace write permission could still race non-linked directory components;
this projector does **not** claim an OS-level sandbox or race-free hostile FS.

Native tools are **not** bundled or run. For production approval the upstream
tool stage must pin full executable AND dependency closure, source provenance,
SPDX/NOTICE, an SBOM, redistribution rights and the exact scope of artifact
production. EXT14 persists a declared SPDX license and explicit
`noNativeRedistribution` or `redistributionReviewed` decision per item;
it does not certify that either claim is accurate. Tool EDA output may also
have separate generated-artifact or IP license requirements.
Do not redistribute commercial/vendor binaries through a Studio bundle.

## Reproducibility and verification matrix

Host is `.NET 11 / C# 15`; repository `global.json` pins
`11.0.100-rc.2.26504.105` (`latestPatch`, prerelease allowed).
No native EDA executable or pinned real EDA binary was provided for this
task, so only synthetic **test-owned** bytes and actual computed SHA-256 are
used by the regression harness; its tool ID `fixture` is not an installed
Yosys/Verilator/SBY binary. None of the synthetic tool report contents
establish any formal property.

| Scope / OS | Command or action | Status at authoring |
| --- | --- | --- |
| Local Linux container | `dotnet --info` | **NOT RUN**: `dotnet` absent (`command not found`) |
| Local Linux container | `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git refs/heads/main` | **FAIL**: network/DNS unavailable; GitHub connector used instead |
| Linux, hosted CI | `dotnet restore tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj` | **NOT RUN**: workflow run `42910551596` failed before runner allocation (no steps) |
| Linux, hosted CI | `dotnet build tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj -c Release --no-restore` | **NOT RUN**: no runner/steps in first run |
| Linux, hosted CI | `dotnet run --project tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj -c Release --no-build` | **NOT RUN**: no runner/steps in first run |
| Linux, hosted CI | `dotnet test` | **NOT RUN**: executable, self-asserting test harness; `dotnet run` is the actual test command |
| Windows / macOS | EXT14 publish and consumer interop | **NOT RUN**, not advertised as verified |
| Every OS | Yosys, Verilator, SBY, EQY, MCY, FST verifier, CSR/FPGA/ASIC EDA invocation | **NOT RUN/BLOCKED**: no approved executable pin/runner, no input fixture, no authority |
| Studio consumer | Current consumer source schema audit | **READ-ONLY PASS** for v1 kind/schema match; runtime import with EXT14 bundle **NOT RUN** |

The [first dedicated CI run](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910551596) finished with a GitHub Actions **failure before any runner or job step** (empty steps; runner name empty). The exact failing infrastructure cause could not be determined from job logs (unavailable), so this is NOT a code test result and NOT a PASS.\n\nThe dedicated `tests/CircuitWeave.EXT14.Publication` self-asserting executable
tests immutable roundtrip; real SHA-256/size of every referenced or unindexed
payload; same-snapshot replay; output pointer stability on refusal; actual
`StudioCompilationPublicationService` wiring with a fake validated-result
compiler; malicious relative paths; bad size/digest; stale source, lock,
HWIR, target, RTL paths and hashes; modified RTL content with unchanged
digest; duplicate artifacts; unsupported formats, wrong executable pin,
unsanctioned `verified` metadata, and corrupt attestation references.
A fake compiler exercises the wiring, **not** the real Roslyn/HWIR pipeline.

## Follow-up blockers

1. A reviewed independent pre-publication approval authority and executable
   dependency/SBOM/NOTICE audit are needed before native EDA claims.
2. Studio v2 needs an explicit **raw unqualified report / CSR / IP map** kind
   and a consumer contract test before these sidecars may be indexed.
3. A pinned main-to-main consumer runtime import and hostile-input fuzzing
   suite must run in CI. The existing Studio consumer fixture currently covers
   the original three-artifact structural demo, not this expanded bundle.
4. Full source→RTL equivalence, waveform semantic accuracy, formal scope
   interpretation, target-specific PPA and licensed native execution remain
   **outside this package**, unverified.


## Post-merge audit and fail-closed corrections (2026-11-11)

**Reviewed merged PR:** [#58](https://github.com/yuriyyak23/CircuitWeave/pull/58),
merged as `b75b370d5954aea6cbf1959eb3538869de21b73f`.
**Audit base:** CircuitWeave `main` at
`dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a`; Studio consumer
`main` at `bfdee9cb56144db1c0d786f54dcd88991a8eaf49`
was inspected **read-only**, without Studio modifications.

Four integrity defects were found in the original projection:

1. **False HWIR digest fixture / unvalidated claim.** The prior test used
   `SHA256(StudioHwirPreviewSerializer.Serialize(design))` as
   `HwValidatedDesign.CanonicalDigest`. This is **not** the normative,
   domain-separated `CanonicalHwirSerializer.ComputeSha256` identity.
   The adapter compared the caller's claims, but did not recompute the design.
   EXT14 now runs `CanonicalHwirSerializer.Serialize(validated)` (which
   independently recomputes and verifies the canonical hash) and
   `Deserialize` (which constructs a **detached** canonical design tree),
   refusing mismatch/malformed canonical bytes with `EXT1410`. This
   establishes *exact identity*, **not** independent semantic admission.
2. **Open, unpinned artifact closure.** The generic P13 publisher legitimately
   accepts independent `Supplements` and `MappingCandidates`, but EXT14's
   input graph did not enumerate either. EXT14 now explicitly refuses any
   nonempty supplemental input or mapping candidate with `EXT1408`.
   Those outputs require their own preapproved, pinned EXT14 graph extension.
3. **Raw unindexed race.** Original code hashed mutable caller bytes *before*
   cloning them. A concurrent mutation could invalidate the sidecar's declared
   SHA without the generic publisher noticing, because SBY/EQY/MCY/CSR/IP
   files are intentionally unindexed. The adapter now bounds, clones, then
   hashes each detached buffer and rejects mismatches with `EXT1403`.
4. **Unqualified stage/path associations.** EXT14 requires a real
   `HardwareIrValidation: Completed` stage and no refused/blocked stage
   (`EXT1409`), without treating a caller-supplied stage as proof.
   Independent-attestation paths cannot alias an input RTL path or raw
   output (`EXT1406`). Raw paths are also checked against RTL paths to
   keep identity ownership disjoint even if future suffix rules widen.

### Post-merge negative/roundtrip regression changes

The self-asserting EXT14 harness now generates the **correct canonical** HWIR
SHA-256 (and asserts it differs from the Studio preview hash), exercises
stale design content paired with a still-matching claimed SHA, two-sided
forged preview SHA, unlisted valid MLIR supplement, unpinned lexical mapping,
missing HWIR validation, `NotRun` stage, forbidden verified promotion, and
an independent-attestation path aliasing an RTL input. It separately mutates
**indexed Yosys** and **unindexed SBY** caller-owned buffers after factory
construction, verifies both immutable snapshot bytes and their real SHA, and
rejects a content-changed unindexed report. Existing wrong relative path,
size, hash, stale source/lock/target/RTL, CAS replay, and Studio schema tests
remain in place.

### Compatibility and blocking prerequisites

- A genuine canonical `HwValidatedDesign` is now mandatory at the EXT14
  boundary. A known earlier **legacy scalar-candidate** identity is
  *not* interchangeable with the current domain-separated HWIR canonical
  identity (see `docs/implementation/P03_POSTMERGE_AUDIT.md`).
  Legacy producers must convert through a **separately reviewed,
  versioned** integration path, not fabricate matching SHA claims.
- A `CompilationStageRecord` with `Completed` is still a *declaration*,
  not independent source-to-HWIR/RTL proof. EXT14 does not invoke a compiler,
  independent verifier, external EDA executable or signature validator.
- Studio consumer still supports `cwstudio.project/v1`,
  `cwstudio.graph/v1` and `cwstudio.sourcemap/v1` with the same
  `yosysNetlist`, `vcdWaveform`, and `fstWaveform` enum cases; this
  was verified by **static source review only**. Cross-repo importer/runtime
  compatibility on the expanded EXT14 bundle remains **NOT RUN**.

### Actual command/evidence matrix for follow-up audit

| Action | Environment | Observed result |
| --- | --- | --- |
| `dotnet --info` | Local Linux container | **Exit 127**, `dotnet: command not found` |
| `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git refs/heads/main` | Local Linux container | **Exit 128**, DNS `Could not resolve host: github.com`; GitHub connector checked actual main instead |
| `command -v yosys/verilator/sby/eqy/mcy` | Local Linux container | All **absent**; none was executed |
| `dotnet restore tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj` | Local and hosted CI | **NOT RUN**: local SDK unavailable; previous Actions runs failed before runner step scheduling |
| `dotnet build tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj -c Release --no-restore` | Local and hosted CI | **NOT RUN**: same prerequisite |
| `dotnet run --project tests/CircuitWeave.EXT14.Publication/CircuitWeave.EXT14.Publication.csproj -c Release --no-build` | Local and hosted CI | **NOT RUN**: same prerequisite |
| `dotnet test` | Local and hosted CI | **NOT RUN**; standalone self-asserting executable uses `dotnet run`, not VSTest |
| Real EDA/native tool simulation or formal proof | All OS | **NOT RUN / BLOCKED**: no pinned, approved executable and no independent attestation |
| File allowlist and contracts | GitHub connector source/diff | **PASS by static inspection only**, not a compiler/run result |

A failure of a GitHub Actions job **before runner allocation** is not a
failed EXT14 test and certainly not a PASS. Review the separate follow-up
PR's CI runs before asserting executable acceptance. No new workflow,
project, global schema, executor, registry, or native tool is introduced in
this repair; `src/CircuitWeave.Visualization.Publishing/External/ArtifactProjection/**`,
the dedicated EXT14 test directory and this documentation remain the only
modified paths.
