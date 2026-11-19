# CW-INT-03 — Core-owned HardwareBridge strict read-only import

**Status: partial, candidate-only implementation.** Scope S1/S2, source and reference facts only. No accepted RTL, independent P02 binding resolution, P06 proof, P10 native execution, target observation, or physical signoff.

## Baseline and dependency

- Audit baseline 2026-11-19: CircuitWeave master `58a7c44c3353a9c95108192224b5ea190f96464b`; HardwareBridge master `c66d2ec2bb8a06e29ced1d884c98a055054b4a26`.
- Fresh before-write refs: CircuitWeave master `555672232e46cb4e8b157e2d1b1db1e873c4194e`; HardwareBridge master `94f59223b36659c9162620224f91349ac79fb896`.
- Plans: [Core #1](https://github.com/yuriyyak23/CircuitWeave/pull/1), [HardwareBridge #4](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/4) are merged **documentation**, not proof of pipeline completion. The machine-readable backlog still says CW-INT-02/03 `NotStarted`, although bounded implementations have now landed; treat those backlog statuses as stale until independently reconciled.
- Post-merge Core audit base `master@26724fc70a1cb7c403aa50d8e0f41383202a22ac`: the default `CircuitWeave.Cli.csproj` **no longer has a mandatory sibling HardwareBridge ProjectReference**. The historical P14 adapter requires opt-in `EnableBridgeHwirCompat=true`, explicit `BridgeHwirProject`/`BridgeHwirRevision` and separate checkout. See [CW-INT-02 portable boundary](CW_INT_02_Portable_Bridge.md). This CW-INT-03 hardening does not change the build graph; full pinned cross-repo qualification and source-admission integration remain **Blocked**.
- .NET pin from `global.json`: `11.0.100-rc.2.26504.105` (allowPrerelease); no native tool pins are changed.

## v1 compatibility — strict independent importer

Entry point: `CircuitWeave.Frontend.Roslyn.Bridge.BridgeSidecarImporterV1.Import(BridgeV1ImportRequest, CancellationToken)`.

The caller **must supply** (1) compact sidecar bytes (maximum 16 MiB), (2) independently owned absolute workspace, (3) current external `ExpectedLiveSnapshotDigest`, (4) ordered relative reference-image paths, and (5) PE/PDB relative paths whenever compiler facts say `Candidate`. No filesystem paths in an untrusted document grant authority or allow locating a source checkout.

The following v1 objects have exact required key sets and property order: envelope, payload, source-snapshot, document, reference, root-selector, compiler facts, methods, edges, PDB maps, diagnostics, and optional Golden observation. Duplicate/extra/missing/reordered fields, non-canonical JSON, stale checksum, unsupported schemas, malformed reference roles, duplicate roots, untokened generic selectors, ambiguous overloads, invalid/null hashes and budget excess fail closed.

Hashes checked separately:

| Identity | Meaning and trust boundary |
|---|---|
| `PayloadSha256` | SHA-256 of **raw compact UTF-8 payload JSON**. Integrity only; **not a signature**. |
| `BridgeSnapshotDigest` | Re-derived SHA-256 of the source-snapshot writer's ordered preimage, excluding `SnapshotDigest`; must equal independently supplied live value. |
| `CompanionSourceInputDigest` | Reported compiler source-input identity; distinct from snapshot and never synthesized if absent. |
| `CompilerPeSha256` / `CompilerPdbSha256` | Rehashed **actual separate** PE/PDB bytes from caller-owned workspace; no blanket trust in the JSON values. |
| Per-source SHA-256 | Rehashed actual file content, exact length and virtual-path match. |
| Per-reference SHA-256 | Rehashed caller-bound ordered image bytes; owned-body, metadata-only and unselected roles are kept separate. A metadata-only image hash appearing as an executable method PE is rejected. |
| `ReportedGitHead` | **Unverified external label**, not a worktree digest; cannot qualify a modified checkout. |
| `CapturedWorkspaceSha256` | Deterministic SHA-256 receipt over *re-read* ordered `role<TAB>path<TAB>bytes<TAB>sha` rows; it is **not** a Git tree SHA or a compiler digest. |

Workspace path checks: canonical POSIX-style relative paths only, no traversal/drive/UNC, no dot segments, no case-colliding paths, reject reparse points/symlinks at workspace ancestors and each path component. Bounded 64 KiB SHA-256 streaming for actual source/reference/PE/PDB reads; checked sizes and aggregate v1 64 MiB source/reference inventory; source max 1 MiB, reference max 32 MiB. This consumer writes no source or output files. Concurrent hostile worktree writes remain a possible race on filesystems without immutable snapshots: a downstream binding verifier **must freeze/recheck** the same physical bytes. The importer's receipt is not such a verifier.

Typed result `BridgeImportResult`: `Candidate` means only that sidecar self-consistency, live expected digest and physical file identities matched; `Rejected` means malformed/stale/forged data or explicitly rejected compiler facts; `Blocked` means missing source/input, missing facts, cancellation or read failure. A well-formed `Rejected` v1 fixture can have a captured `Closure`, but cannot be used as an executable candidate. Methods, edges and source maps remain *software claims*: no Roslyn symbol reconstruction or source body proof is performed in this package. Only an independently qualified P02/P08 binding flow may construct and pass a `HardwareSourceRequest` into existing `IHardwareFrontend`.

## v2 external segmented source-closure index — Core reader specification

**Proposed new producer format**, `circuitweave.bridge-source-closure-index/v2`, implemented as Core **consumer** only. It does **not** revise `hybridcpu.hardwarebridge.sidecar/v1` or the v1 writer. A paired HB-INT-02/03 schema/writer PR must independently agree on, implement, and pin this format before any cross-repo production interoperability claim.

The UTF-8 index is a **single compact canonical object, exactly ordered fields**:

```json
{"Schema":"circuitweave.bridge-source-closure-index/v2","Roots":[{"TypeName":"Processor","MethodName":"Tick","MetadataToken":100663298,"TypeArguments":[],"MethodArguments":[]}],"Chunks":[{"Path":"chunks/0000.jsonl","Sha256":"<64 uppercase hex>","Bytes":1234,"Rows":8}],"ClosureSha256":"<64 uppercase hex>"}
```

Each chunk is a regular file beneath the separately owned workspace. Content is newline-terminated, compact canonical UTF-8 JSONL; every line has exactly `{"Path":"src/00000.cs","Role":"source","Sha256":"<64 uppercase hex>","Bytes":123}` in that order. Supported roles are `source`, `owned-body`, `metadata-only`, `unselected`, `compiler-pe`, `compiler-pdb`. Every chunk's `Sha256` is SHA-256 of **its entire raw bytes**, including LF. Chunks are sorted by `Path` ordinal; all file rows globally sorted by `Path` ordinal, with case-insensitive uniqueness across rows. `ClosureSha256` is SHA-256 over the **ordered concatenation of all raw chunk bytes**. The caller MUST supply **two independent SHA-256 pins**: `ExpectedLiveClosureSha256` for the ordered raw chunk concatenation **and** `ExpectedIndexSha256` for the entire exact canonical UTF-8 index bytes (including `Roots`, `Chunks`, paths, roles and the claimed closure digest). `ClosureSha256` alone does **not** bind root selectors or the manifest. A missing/wrong index pin is `Rejected`; a caller must obtain both pins from independently controlled current capture metadata, never by simply reading the untrusted index being imported. The v2 result exposes separate `IndexSha256`, `ClosureSha256`, and `WorkspaceCaptureSha256`; these are different identity domains. An index contains explicit roots; v1 `SnapshotDigest` is **not** reproduced, equated or invented by v2.

Import limits: index 1 MiB, 256 chunks, one chunk 4 MiB, 64 MiB aggregate chunk manifest, 8,192 source/reference rows, 512 MiB aggregate actual file bytes, 2 MiB per source, 32 MiB per image, max 32 selected roots. The importer validates and reserves **all declared chunk paths before processing any source row**. A source/reference row may not alias an earlier **or later** chunk path, including case-folded aliases. Chunk input is hashed and checked before line parsing. Live files are SHA-streamed with a fixed 64 KiB buffer. The importer never accumulates the full source closure or all chunk contents; it retains only bounded per-row digest/role receipts and one chunk at a time. Cancellation propagates as `Blocked`, no partial import is returned.

`BridgeSegmentIndexImporterV2.Import` returns `BridgeV2IndexResult`, with typed `Candidate/Rejected/Blocked` diagnostic, full index closure digest, separately re-derived live workspace capture digest, and exact input/selector receipts. The word Candidate means **unqualified capture**, not Candidate RTL or qualified compiler facts. The index by itself cannot upgrade a method to an owned body. A method claiming a metadata-only assembly must still be independently rejected by a future owner verifier.

## Migration / compatibility

1. v1 producers keep writing unchanged `hybridcpu.hardwarebridge.sidecar/v1`, without new `Chunks` fields. Consumers of old pinned v1 fixtures use the independent v1 entry point with explicit source file/ordered image mappings. A malformed or missing v1 file is never auto-repaired from an untrusted JSON path.
2. For 1k+ sources, an **opt-in producer** may emit the proposed v2 index and JSONL chunks into a separate output root (never Golden), preserving external caller-approved root selectors. Existing v1 files remain unchanged. Existing v2 consumers must migrate to the new mandatory `ExpectedIndexSha256` argument in `BridgeV2IndexRequest` **as well as** `ExpectedLiveClosureSha256`. The index-pin requirement is Core-owned reader hardening of a proposal-only wire version; v2 still needs independent HB producer approval. A claimed digest copied from an input is never an independent pin.
3. Validate both provenance domains separately. Build a compiler-specific binding only after the future CW-INT-04 verifier re-derives owned source body and exact assembly/target/toolchain identity. Do not construct a binding from index rows alone.
4. When HB writer is merged, add pinned cross-repo fixture matrices and compare actual payload/chunk SHA and root identity before declaring HB-INT-02/03 interoperability.

## QA commands and evidence meaning

```bash
git rev-parse HEAD
dotnet --info
dotnet restore tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj
dotnet build tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-build -c Release
```

The dedicated `.github/workflows/cw-int-03-bridge-import.yml` executes these commands with `set -euo pipefail` and prints SHA-256 of actual restore, build and test logs. The harness writes only a unique **temporary** workspace, generates 1,200 real source files, independently SHA-verifies v1 source/reference/PE/PDB and v2 chunks/closure, checks mutations, validates source/reference restoration and removes the fixture workspace. It does not call native compilers or claim formal verification. A missing SDK or unavailable runner is **NotRun**, not passing code. CI job outcome and log hashes must be attached from an **actual completed run**; a checked-in test source is not a passed test.

### Negative coverage

Duplicate JSON fields, duplicate roots, ambiguous untokened generic, altered payload, stale expected snapshot, bad schema, mutated source and metadata-only references, fake owned method, missing reference, symlink, oversized sidecar, cancelled read; v2 malformed/oversized index, wrong/missing independent index SHA, mutation of roots with unchanged source-chunk closure, source row aliasing a future chunk, invalid reported Git HEAD syntax, changed raw chunk digest, truncated/missing chunk, out-of-order rows, modified source file, cancelled read. Additional cross-repo/host tests still required: actual HB v2 writer fixtures, checked Git worktree source identity including dirty/unstaged/untracked status, wrong tool pins, native timeout/process isolation, PE/PDB mutation in producer integration, and multi-root Roslyn semantic closure. ToolBridge and independent verification remain separate owners.

**Downstream gates: Blocked** — CW-INT-02 portable integration; HB-INT-02/03 v2 producer; CW-INT-04 authoritative binding; CW-INT-05 composition; CW-INT-06 semantic frontend; CW-INT-08 real RTL; CW-INT-10/11 independent verification; CW-INT-12 RTL acceptance; CW-INT-13 CPU; CW-INT-15/16 physical. This PR must never be labelled complete CPU, Accepted RTL, Verified or physical signoff.
