# C# HLS producer — progress and remaining gaps

**Reviewed Core revision:** `8c7fcdb76acafcf8d3c7b32e808ae565cd80f45a` (`HLS 3 upd`, clean at review).  
**Studio evidence revision:** `49b0e3c26ee3b98860368f22a969fc24d8f2f529`; its worktree contains uncommitted integration work.  
**Scope:** general captured-project C# → HLS candidate producer and Core → Studio publication handoff. This is not an overall Core qualification or hardware signoff.

## Current implementation

Core owns the versioned capture/request contracts, generator lineage, semantic admission, HWIR lowering and candidate RTL production. The Studio host supplies typed semantic context and exact capture SHA, invokes Core CLI from a pinned runtime, validates bounded receipts and opens the atomic publication through `StudioWorkspaceLoader`; it does not reimplement HLS semantics.

- `csharp-hls request-from-capture` and `CSharpHlsSemanticRequestFactoryV1` bind the exact capture SHA and typed semantic context. They preserve capture identity, project graph, TFM/configuration, defines, metadata references and compile-item mode without reevaluating the snapshot. Companion binding is a separate Core CLI step.
- `capture-project` supports a bounded SDK-style profile. The capture runtime is separately locked; current support is intentionally narrower than arbitrary MSBuild. Pinned analyzer/source-generator inputs use the isolated route above; unsupported imports, conditions, custom targets and build-item behavior remain refusals.
- `generator-request`, isolated `generator-observe`, and `attach-generated` form the signed generator path. Capture v2/request v10 preserve generator observations and attestations recursively for ProjectReference nodes. Missing output without an explicit signed zero-output observation fails closed with `CWHLS1017`; evidence remains `StructuralOnly / NotEstablished`.
- `tools/linux/run-csharp-hls-generator-route.py` derives a deterministic child-first analyzer-node sequence, chains capture SHA values, and returns a bounded route receipt v2 bound to the final request and producer identities.
- The Core producer validates canonical HWIR before CIRCT emission. Publication includes captured Sources/inventory, HWIR, candidate RTL and bounded receipts; design-index v3 and the manifest-bound RTL location map preserve exact relations when proven and leave other relations `Unmapped`.

## Verified progress

### Live graph producer and loader

A fresh `net11.0/Debug` SDK capture containing analyzer-bearing child and root projects passed the complete two-node route → Core request v10 → producer → normal Studio loader path. Dependency-first order was `p-b182243f97e7c937fa38ae64ccd9d3f7 → <root>`.

| Output | SHA-256 |
|---|---|
| Original capture | `f6620c2ebfef59a68154ec15d98d081191c8e1743e46830dc3d48803cbf9b944` |
| Attached capture | `72610aa294f78b3f4457c5b5e6834b0d4dca3ad5159b9fa31e4386cedf455e8d` |
| Core HLS request v10 | `020a1f01dfcc64636a27da437e2364e255406b008313c54f995d749d60f76dec` |
| Generator route receipt v2 | `dc0f8db2488950b41790cb2ae16e8a071fd03534e0c8bfde3e8ab80a8076ae65` |
| Publication manifest | `8b2cb97e44f416bb38837b3798bc9d698a59ca2ad3a812ad98fa640bfdfea679` |
| Studio snapshot | `f71ba13b92235818438a5d05847a53abc06861c9a251d458a6217ecaece7a1bd` |

Core verified the v10 attestations for each generator-bearing node. Studio preserved the graph order and per-node capture chain and admitted the publication through its normal loader. The route host-pins were recomputed after staged POSIX mode normalization; the old pin was rejected with `CWHLS3006` before observation. On the accepted run, the host cgroup reported no high/max/OOM events. The outer Studio route wrapper is bounded at 16 GiB to materialize the exact SDK graph capture; individual generators remain subject to the separately attested per-generator resource envelope.

The exact HardwareBridge capture `907d65062ba8d27802c89f4c8359aaef89dfc35c03f3787debcfeb0da9008502` also passed generator observation/attach, Core request creation, producer and loader. That run is a root capture; the graph result above is the separate proof for ProjectReference orchestration. HardwareBridge's local adapter has since been extended to emit request v10 and preserve the attached capture SHA and graph attestations; its contract host passes. A current attached capture `44410a3dcc83f97a6c9ffddedf799bcb2c2d7c585dfdcd356a70f9a5818f4edd` was adapted to request v10 SHA `e3124cd1054bd43e5750d8c24e0c03cff98e1e4e18c2eda08acb08fb2ab7ec62`. Core read the request but refused it with `CWHLS1017` because the existing signed generator observation/attestation is bound to the prior frozen request, not this newly adapted request. This does not contradict the separately live-accepted Core `request-from-capture` route: that Core-owned factory is the current boundary binding exact capture bytes/SHA and semantic context, and generator observation must be issued against the corresponding frozen request. Do not claim HardwareBridge adapter → producer acceptance until the adapter consumes a fresh Core generator-route result and the exact request/key/observation bindings pass.

### Refusals and test coverage

- A fresh analyzer-bearing capture without output or signed zero-output observation is refused with `CWHLS1017`.
- Studio ToolProviders smoke directly exercises the production route-receipt parser: valid child-first receipt passes; reordered steps, a broken capture SHA chain, a missing zero-output observation field, a missing graph node and a mismatched final request SHA fail closed. The malformed project ID classifier refusal is also covered.
- Core CWINT05 covers source-order-preserving attachment and recursive v10 attestations; Roslyn sandbox contract checks cover the declared 8-core envelope and over-limit refusals. Relevant local verification on this revision includes CWINT05, the Roslyn sandbox contract program, and the Linux route issuer tests; see the dated run records in the producer documentation and Studio handoff TODO.
- The Studio ToolProviders smoke project was built after the receipt-parser regression was added: 0 warnings, 0 errors. Its focused command was:

  ```powershell
  dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --no-build --no-restore -- --csharp-hls-generator-route-receipt-smoke
  ```

  It passed all positive and negative cases listed above. This is a contract smoke, not native UI acceptance.

## Bundle and identity

The composed route bundle already contains the locked Core producer, capture SDK, WSL system libraries/native tools and flattened Python runtime. The current machine-local root v15 has 8,315 files and 1,059,645,666 bytes. Its lock SHA is `7226b6d4a37a85f8c622b734ff0c3584f76e2b68bc17d0b1eee98be4c13bbc05`; effective host-pins SHA is `49e4176a8f7dfc3cbf8a429f3e66e4142a855707cb758c8040c5f7631d1861a4`. Core producer v22 lock SHA is `a00a2d3e06c4461a71b2312ecc1aa9743b4c8d794f333071a05e0e311b950c8b`. Shared source snapshot SHA is `f416be1c0c84796bb61f9a19ad4e341be53498b1bfed5f818040b5fce833678d`.

The composition/lock path is implemented by `tools/linux/publish-csharp-hls-generator-route-runtime.py`; it verifies component locks and bytes, rejects links/collisions/required-file omissions, applies executable modes, and emits a full per-file lock. `tools/linux/install-csharp-hls-generator-route-runtime.py` installs an already composed closure only after validating the externally pinned lock SHA against the exact Studio-consumed route-runtime-lock v1 schema; publication uses no-replace semantics. Four installer tests passed, one skipped. `tools/linux/generate-csharp-hls-generator-route-profile.py` now revalidates that installed closure and emits the Studio route-profile v1 fragment using explicit machine-local inputs; three focused tests pass, including Studio-required helper and executable-marker refusals. This is local closure installation and route-fragment generation, not trusted release acquisition or full producer-profile composition. Studio-consumed route lock still has no sourceHead field; adding it requires a coordinated versioned reader contract. Update/rollback, trusted artifact acquisition, WSL/cgroup host provisioning and signing-key provisioning remain open. See [runtime install contract](../csharp-hls-generator-route-runtime-install.md).

## Confirmed gaps and errors

1. **Native UIv2 project-button acceptance is incomplete.** ToolProviders live acceptance proves host orchestration and loader admission, but not the native user flow, approval presentation, cancellation or recovery. `CircuitWeave.Studio.WinUI` is outside this task's permitted scope.
2. **Runtime release handoff remains incomplete.** A no-replace installer and route-profile fragment generator for an already composed local closure exist, but there is no trusted release acquisition, full producer host-profile composition, or update/rollback contract. The Studio-consumed route lock has no sourceHead field under its current exact v1 reader contract. Provisioned WSL/cgroup configuration and the generator signing key remain host prerequisites.
3. **The supported capture/compiler profile is intentionally bounded.** Arbitrary MSBuild evaluation, custom targets/imports, general source-generator behavior, hierarchy beyond the admitted scalar profile, state/clock/reset semantics outside a supported profile, memory/IP inference and a general language subset are not established by these passes. Unsupported cases must remain refusals/`NeedsContract`.
4. **RTL remains a candidate.** One retained `hls-smoke-add` publication has now passed a separate HWIR-to-RTL simulation: `tools/linux/verify-csharp-hls-add-rtl.py` verified the manifest/design-index artifact bindings, canonical HWIR SHA `f06a7d3f5672d2ea2b517fc3fda9c233ddd6fea7594e07bb3bbda11f075f6251`, and RTL SHA `bd1ba0107242cab9e3e72fe70487d01fb9a1dffc72898c5a92507f7116f3edff`, then ran 263 edge/seeded vectors in Icarus 12.0. Tool identities were pinned to Icarus `a6681e0b577dcfc4ea83d1591a5714710b0b3535ebb36491ee8177553bab9631` and vvp `e0a087a4906d5a9cd1b0b85c9b4c2081704c2c9bcd94f224437fc56b15fc440d`. A focused regression updates the mutant RTL's manifest and index hashes coherently and confirms simulation rejects `a ^ b`; a wrong tool pin and unsupported HWIR opcode also refuse. Machine-readable receipt: [independent add RTL check](../evidence/csharp-hls-add-rtl-iverilog-2026-11-29.json), SHA-256 `3b86a773e8e752ae160066c61afa573fb0b2715496ab55c641901aa888b16173`. This validates only this previously retained 32-bit unsigned wrap-add candidate, not fresh emission at current Core HEAD, C# source equivalence, source-to-RTL mapping (`Unmapped` in the design index), general RTL correctness or target qualification. Current Ubuntu WSL still has no `firtool` in `PATH` and `CWINT05_FIRTOOL` is unset, so fresh Core RTL emission and broader independent verification remain `NotRun`; generator status remains `StructuralOnly / NotEstablished`.
5. **Documentation drift was present and corrected.** `docs/current/STATUS.md` and `INVENTORY.md` were based on Core `66ffa4a…` from 2026-11-26; the focused HLS refresh now separates new evidence from the still-historical global review. Older HLS notes said ProjectReference live routing remained untested, required a v2 Studio reader for design-index v3, claimed Windows-rooted exact maps still failed, referenced capture schema v1 as current and described an earlier producer-only path as the current Studio handoff. Those statements were checked against current Studio reader code and live loader evidence and corrected or explicitly labeled historical. The host-attestation lifetime description was also updated from 30 to 45 minutes to match the issuer. Dated audit records were retained as history rather than rewritten as current acceptance.

## Next work

1. Define trusted acquisition/provenance for released component closures, then version profile generation and update/rollback, with explicit WSL/cgroup and signing-key prerequisites; evolve the Studio route-lock reader/schema before binding a sourceHead field.
2. Complete native UIv2 project-button acceptance without touching the excluded WinUI project: approval, graph display, cancellation, refusal display and publication reopening.
3. Expand the malformed receipt/route negative matrix as schemas evolve; retain exact SHA and fail-closed checks.
4. Add supported profiles only with explicit contracts and positive/refusal evidence. Keep unsupported sequential, hierarchical and other language features unqualified.
5. Run independent RTL verification and target qualification as separate gates; do not merge them into producer success.

## Source of detail

- [C# HLS producer contract](../../docs/csharp-hls-producer.md)
- [Current status](../current/STATUS.md)
- [Roadmap](../roadmap/circuitweave/10_Studio_Integration.md)
- The Studio repository keeps a checkout-local acceptance record and local runtime pins; those absolute machine paths are intentionally not treated as a portable Core contract.
