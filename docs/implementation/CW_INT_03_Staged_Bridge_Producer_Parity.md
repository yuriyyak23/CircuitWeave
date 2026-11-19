# CW-INT-03: Core-owned staged Bridge v2 import (R2-01 consumer boundary)

**Status: implemented code, managed execution and producer→reader CI pending.** This is an additive Core-only import path, not binding admission. Base: CircuitWeave `master@18caf04768df6abf31f5517dbb489e7fea2e1c7e` (2026-11-20); observed HardwareBridge `master@797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. No Bridge repository or Golden checkout is edited by this PR.

## Existing wire contract — unchanged

`BridgeV2StagedSourceImporter.Import(BridgeV2StagedImportRequest)` opens the caller-approved **absolute staging directory** and caller-approved relative `index.json` or `bridge-index.json`. The legacy `BridgeSegmentIndexImporterV2.Import` still accepts in-memory raw index bytes. Both use existing `circuitweave.bridge-source-closure-index/v2`: compact canonical `Schema,Roots,Chunks,ClosureSha256` and ordinal JSONL `Path,Role,Sha256,Bytes`. No project reference to HardwareBridge was added; v1 sidecar and Core CLI are untouched.

The caller must obtain these **before reading any untrusted producer index/crosswalk**, from an independent current capture/reviewed source identity:

- `ExpectedIndexSha256` — raw index byte SHA (pins exact selected roots and chunk manifest).
- `ExpectedLiveClosureSha256` — ordered concatenated raw JSONL chunk SHA, independently expected for current source/input closure.
- `ExpectedRoots` — exact, ordered `TypeName/MethodName/MetadataToken/TypeArguments/MethodArguments` selectors from a separately approved source root specification.

`BridgeV2ReviewedPins` is a typed caller boundary, **not cryptographic attestation**. A caller copying the expected values from `index.json`, a Bridge `capture-map.json`, a crosswalk or self-hashed Bridge output **does not** establish independent source qualification, even when the API returns `Candidate`. The Core reader cannot infer the true Golden worktree, executed Csc command, PE/PDB provenance, source ownership or reviewed source roots from this wire alone. A trusted composition root must enforce independent pin custody; otherwise the flow must remain Blocked for qualification.

`BridgeV2StagedSourceImporter` bounds the index to 1 MiB, verifies explicit rooted paths and rejects a staged index aliased by any chunk/input, symlinks/reparse ancestors, missing/modified index, wrong reviewed roots or missing pins. The existing reader rejects unexpected/duplicate/reordered fields, unknown schema/role, path traversal/case collisions, source UTF-8 invalidity, chunk collisions, manifest/source size overages and changed raw chunks/source/reference/PE/PDB bytes. Before returning a receipt, it now **reopens and rehashes every chunk and indexed physical file**. The staged entrypoint also rehashes the index file at the end. These checks reduce but do not remove TOCTOU risk; they are **not** a filesystem snapshot or signed provenance.

Output is an `BridgeV2IndexResult` with `Candidate/CWINT03_V2_UNQUALIFIED_CLOSURE` only on a strictly passing byte inventory; `Rejected` and `Blocked` remain typed. `source`, `owned-body`, `metadata-only`, `unselected`, `compiler-pe`, `compiler-pdb` roles are preserved **as claims**; owned-body requires separate CW-INT-04 independent Roslyn re-emission and symbol/PE/PDB checks. No admitted HWIR, Verified, AcceptedRTL, P02, P06, P08 or EDA execution is granted. A changed declared role with an independently reviewed *old* full index pin is rejected, but the importer cannot validate claims if a caller dishonestly re-pins a manipulated manifest.

## Exact consumer tests

```sh
dotnet --version  # must resolve SDK 11.0.100-rc.2.26504.105
dotnet restore tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj
dotnet build tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-build -c Release
```

The test code exercises 1,200 physically staged synthetic sources, exact reviewed roots, index pin/closure pin absence, changed index/source, missing index, traversal and symlink refusal alongside existing v1/v2 positive/negative cases (including v1 PE/PDB mutation). These **source-code assertions are not reported as Passed until executed**.

## Locked actual producer writer smoke (synthetic Csc observations)

The separate CI workflow `.github/workflows/cw-int-03-bridge-import.yml (separate producer-reader job)` always attempts the gate, but refuses it with **exit 42/Blocked** unless the repository has `CW_INT_03_BRIDGE_READ_TOKEN` with *contents:read* access to `yuriyyak23/HybridCPU-Compilers`. The default GitHub token is not treated as cross-repo permission. Checkout uses `persist-credentials: false` and exact Bridge commit `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. This is a separate gate from the local synthetic Core fixtures.

On a functioning runner and with that secret the workflow:

1. Confirms the exact producer blob SHA in `Fixtures/bridge-v2-producer.lock.json` and pristine Bridge checkout.
2. Invokes the actual upstream `Tests/CscCoreV2Parity/emit_fixture.py`, which runs the existing **production** `project_csc_to_core_v2.py` converter on temporary *synthetic* observations (no Golden Csc run or Golden checkout). Raw stage files/index/chunks are generated in a new OS-TEMP location.
3. Requires Core-owned lock's **previously published**, independently reviewed synthetic fixture index SHA `8F4B195CE064F06DC24C67383BD57A3497A5FBCCE959BB64360605AF18F50E7E` and closure SHA `8107F7A9B676F2A39558A3FF333FABE9E547E63A45F1E57EF4104AC679A83520`, recorded by [HB producer parity run 44570684887](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/44570684887). Any current fixture drift is a failure requiring re-review, not a reason to read new pins from index.
4. Restores/builds Core-owned tests under exact pinned .NET 11, runs `--stage <temp> <reviewed-index-sha> <reviewed-closure-sha>`, checks raw inputs/roles/roots and mutates every present supported source/image role. Logs real commands/exits/SHA-256 and attempts to upload raw logs even on failure. It does not silently pass absent PE/PDB cases: it prints `NOTRUN` if fixture lacks those roles.
5. Asserts Bridge tracked/untracked workspace is unchanged. This is not an original Golden no-write check.

**No current execution receipt is claimed in advance.** The 2026-11-19 upstream success shows only **synthetic production codec byte parity** in the Bridge repository; independent Core importer pairing remained untested there. If this workflow has zero steps, lacks a token, lacks the pinned SDK or cannot retrieve the private repository, the actual producer-reader gate is Blocked/NotRun, never Passed.

## Dependencies / excluded gates

- **HardwareBridge owner:** HB-INT-02/03 R2-01 contract review if its new root/crosswalk semantics differ from this existing wire; upstream PRs [#14](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/14), [#18](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/18) and [#20](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/20). No producer/schema edits in this Core PR.
- **R0-03 / repository maintainer:** install explicitly scoped read-only token and allow full step/log execution in GitHub Actions, then capture actual run/job URL and raw command exit/log SHA.
- **HB-INT-01/02 and Golden capture owner:** independently attested executed Csc task inputs, current source/dirty worktree, real PE/PDB images, source digest and no-write receipts. Absent current approved Golden workspace: **NotRun**.
- **CW-INT-04 owner:** independently reconstruct source-owned method graph and PE/PDB/Csc identity in supported Roslyn profile; this importer does not authorize body claims.
- **P02/P06/P08 and ToolBridge owners:** independently qualified bindings, verification and accepted RTL gates. **Blocked/NotRun**, outside this PR.

No symlink/reparse or TOCTOU mitigation here constitutes an OS-level atomic openat-style tree pin. Future accepted-binding transport needs immutable file descriptor/snapshot semantics plus independent live provenance, not a self-consistent Bridge index.
