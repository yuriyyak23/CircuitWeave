# CW-INT-12 — signed evidence ingestion and scoped refusal slice

**Status:** PARTIAL / production consumer hardening; **Accepted RTL and complete CPU proof remain Blocked**. The implementation does not issue trust, run an EDA tool, sign its own output, or change Golden C#. Audited base: `master@555672232e46cb4e8b157e2d1b1db1e873c4194e` (2026-11-19), following planning PR [CircuitWeave #1](https://github.com/yuriyyak23/CircuitWeave/pull/1). Task: CW-INT-12, dependencies CW-INT-04/09/10/11.

## Ownership and contract versions

- **P02** remains the only `IHardwareBindingEvidenceGate` authority. `FileSystemBindingEvidenceArtifactReader` implements `IBindingEvidenceArtifactReader` with bounded actual source/HWIR/RTL/tool/manifest/lock/target byte reads. `SignedBindingEvidenceVerifier` implements `IIndependentBindingEvidenceVerifier`: it *consumes* an externally issued ECDSA-P256/SHA-256 receipt; it never creates signatures.
- Signed P02 receipt schema: `cw.binding.authority/v1`. The exact canonical JSON is `SignedBindingEvidenceAuthorityReceipt.CanonicalBytes()`. Signed message: ASCII domain `CircuitWeave/binding-authority/v1`, LF, then canonical JSON with `SignatureBase64` equal to the empty string. Signature: Base64 IEEE P1363 fixed-field ECDSA P-256 over SHA-256; trust-anchor public key is injected from an independent operator-controlled source, **not read from the bundle**.
- Stage proof bytes are read separately from a trusted configured location and compared against signed `ProofDigest`. The signed receipt binds `BindingId`, `EvidenceId`, stage, payload, manifest, lock, target, source, source symbol, semantic contract, implementation, HWIR, RTL, toolchain, executable tool digest/version and `Scope=scalar-combinational`. `PASS` and untrusted JSON status alone fail. An authority signing a receipt MUST have independently validated the underlying proof within its declared scope: a cryptographic signature establishes issuer provenance, not semantic validity by itself.
- **P06** continues to own `IIndependentStageAttestationGate` and `IIndependentOracleProvenanceGate`. `SignedIndependentVerificationGates` is a receipt-verification adapter for both, not a second verification ladder. Signed scope schema `cw.verification.authority/v1`; domain `CircuitWeave/verification-authority/v1` + LF + canonical unsigned JSON. P06 v1 receipts include explicit `ToolchainDigest`, `ToolVersion` and `ExactCommandLine` as signed fields, and Golden oracle receipts include `OracleAssemblyDigest` (actual runtime assembly file SHA-256) and `OracleRuntimeType` (assembly-qualified runtime type). The externally controlled signer must qualify formal/SBY/EQY output and the Golden assembly/body independently; the adapter only checks signed identity and exact pinned inputs. Missing receipt, wrong key, wrong scope, altered tool or proof bytes returns null and the P06 ladder blocks.
- **P08** `HardwareCompilationCoordinator` requires mandatory stage-set coverage and independent P06 authority receipt fields for `GoldenVectors`, `BoundedFormal` and `RtlEquivalence`, before calling P02. `EvidenceId` SHA and tool exit 0 are insufficient.

## Evidence path and deterministic DAG

`BindingEvidenceArtifactRegistration` is constructed by the Core-owned captured-input resolver; it has an explicit `BindingEvidenceFileSet` with **absolute** file paths to the source, target, tool, lock, manifest, HWIR, RTL and content-addressed payload `.../evidence/sha256/<payloadSha256>`. It never accepts executable paths or trust keys from a received receipt. Snapshot replay refuses output directories within the pinned source directory or under a symlinked ancestor; it never writes into Golden inputs. P02 independently checks binding/manifest/lock and signed authority scope. Files larger than their fixed ceilings, symlinked files/directories, changed bytes during bounded reads and missing inputs refuse. The reader never executes or modifies the source. Target snapshot must use the exact UTF-8 `JsonSerializer.Serialize(HwTargetDescription)` bytes; manifest and lock use the existing canonical codecs.

`ReplaySnapshot(reference, <new-owned-empty-directory>)` makes an isolated byte-only replay by copying the observed parents to a **new** workspace, re-reading/hashing copies and re-reading the originals. Its `InputDagDigest` is SHA-256 over ordered UTF-8 records `<name> NUL <sha256> LF` for `payload, source.bin, hwir.bin, rtl.bin, tool.bin, manifest.json, lock.json, target.json`. No timestamps or absolute paths enter the digest. Byte-only replay is **not** an independent native process replay and confers no acceptance; actual native rerun, command/argv comparison, output-set comparison and attested OS isolation depend on CW-INT-11/14 and remain Blocked.

## Version migration

Legacy P02 `hardware-bindings/v0.2` mandatory labels `exact-identity/golden-vectors/rtl-simulation/negative-refusal` remain valid. A separate **P06 profile** admits only the complete mandatory `SourceIdentity/HardwareAdmission/CanonicalHwir/GoldenVectors/RtlSimulation/BoundedFormal/RtlEquivalence` set; mixed legacy/P06 profiles are rejected. Optional P06 `NotRun` records are not converted into required P02 positive references.

**Open interface mismatch (Blocked):** P08 currently builds P02 `HwEvidenceReference.Digest` from P06 stage `ArtifactDigest` (an output-artifact-set digest). The P02 evidence reader requires the SHA-256 of the *actual raw content-addressed payload*. The conversion cannot be corrected by simply relabelling a hash. CW-INT-09/11 must publish the content-addressed verified payload and immutable stage-to-proof linkage; only then can P08 pass exact P02 reference digests without changing P02 authority. Similarly the existing P08 request requires an already Verified binding/lock; no code in this package invents initial authorization.

## QA commands and evidence boundaries

Run from repository root on a host with approved .NET 11 SDK:

```bash
dotnet run --project tests/CircuitWeave.P02.BindingResolution/CircuitWeave.P02.BindingResolution.csproj
dotnet run --project tests/CircuitWeave.P06.VerificationLadder/CircuitWeave.P06.VerificationLadder.csproj
dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj
git diff --check master...feat/cw-int-12-signed-evidence-replay-gate
```

P02 includes tests for the signed isolated fixture, byte snapshot repeatability, forged/wrong-key/altered-scope receipt, missing proof, wrong-stage reuse, changing source/HWIR/RTL/target/lock/tool executable, and restoring originals. P08 tests prohibit claimed Passed without signed oracle/formal/EQY metadata, and truncating the required-stage set. Fixture issuer keys, fake proof bytes and fixture verification ladders are **test-only**. These tests prove rejection/transport logic, **not** a Golden↔RTL proof.

**Known limitations and blockers:** No production independent issuer/proof-validator/qualified Golden oracle registered by CW-INT-04/10/11; no verified source closure or native formal/EQY run in this change; no CW-INT-09 content-addressed producer/publisher receipt; no full fresh-workspace native tool execution, Linux/Windows OS-level open-by-handle or anti-TOCTOU isolation (CW-INT-14). No claim of physical FPGA/ASIC signoff, full CPU equivalence, or automatic promotion. Safe publication/accepted RTL remains disabled until all external validation and issuer qualifications exist.

Source immutability: only Core-owned paths in this PR; no HybridCPU-v2, HardwareBridge or Studio writes. Test input Golden fixtures remain byte-identical; the replay writes only to a new explicitly owned destination. No cross-repo PR is needed for this read-only consumer slice.


## Verification record (2026-11-19)

- Audited master moved from `555672232e46cb4e8b157e2d1b1db1e873c4194e` to `8fca2f08cdb31d62bf0f15e656548c66292594d0` after unrelated CW-INT-02 PR #2; this branch targets `master` without touching that package.
- Local `dotnet --info`: **exit 127**; raw stderr `bash: line 1: dotnet: command not found`; stderr SHA-256 `9cd0debefd267abf71610dae54a6c7ef42823f042f9b8ad886fc8c53bfc7c9fb`; stdout SHA-256 `e3b0c44298fc1c149afbf4c8996fb92427ae41e4649b934ca495991b7852b855` (empty).
- Dedicated [GitHub Actions CW-INT-12 run](https://github.com/yuriyyak23/CircuitWeave/actions/runs/44554763227): status **failure**; job API returned no steps, logs endpoint returned `404 BlobNotFound` for preceding run. There is **no observed .NET test command exit code or result**; code tests are `NotRun` (not Passed). This is a CI availability/observability blocker; do not infer a compiler failure from the run's status.
- Static PR patch inspection: no trailing whitespace in added lines. This is **not a build or proof check**.
- Latest recheck: `master@21706d19ede6a1ff87230fa2e41071f4f32d72a7` merges [CW-INT-04 #7](https://github.com/yuriyyak23/CircuitWeave/pull/7), but its merged code still requires independent qualification before a Verified claim. [CW-INT-09 #11](https://github.com/yuriyyak23/CircuitWeave/pull/11), [CW-INT-10 #17](https://github.com/yuriyyak23/CircuitWeave/pull/17), [CW-INT-11 #16](https://github.com/yuriyyak23/CircuitWeave/pull/16) remain open/draft. Do not promote based on a merged code PR alone.
