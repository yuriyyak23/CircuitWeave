# Core and HardwareBridge capture handoff

Checked against local Core `5aec648dc5d2e0e14c9624ef875088b8b7b98e00`, Studio `26a623d0c58883d49168e2bbe391a2650b3b2b7b`, and HardwareBridge `d2e9871334cf59ca9b6e1f134223b60fd28d45ac` on 2026-12-17. This records current interfaces and follow-up producer work. It does not claim fresh capture or qualification.

## Current capture contract

HardwareBridge `CSharpCapture/CoreHlsCaptureEngineV1.cs` advertises capture schemas v1–v11, request schemas v2–v17, a 384 MiB request bound, `hardwarebridge/compiler-graph/v1`, `hardwarebridge/csc-request-binding-receipt/v1`, and ETW observation/v2 with `NotAdmitted`. The capability says `ReopenTransfersCscEvidence=false`. Request v17 adds incoming global properties. These declarations describe supported wire formats and do not establish signer trust, freshness, or compiler admission.

Core admission is in `src/CircuitWeave.Cli/CSharpHlsGeneratorAttestationVerifierV1.cs` and the trust reader is `CSharpHlsGeneratorAttestationTrustReaderV1.cs`. An externally pinned public key, its SHA-256, and key id are required together. Core binds signed evidence to request document digest, sandbox request digest, input snapshot digest, canonical generated-source manifest, and output count. For pinned captures, analyzer nodes require exact receipt coverage. The verifier rejects malformed evidence and bounds project-node traversal. Do not relax these checks to admit historical or fixture artifacts.

Studio's `src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/STUDIO_CORE_HB_HANDOFF_20261217.md` reports that installation and trusted SHA-256 pinning of `HardwareBridge.CSharpCapture.dll` are deployment prerequisites. The owner must retain the capture authority and provide approved root/reference observations across process restart. New Actual8080 capture status is unknown. CWHLS1017 remains fail-closed.

## Producer work required

- Provide a signed fresh capture whose request, snapshot, producer identity, analyzer pins, and canonical source bytes all match the observed compiler execution. Preserve the request v17 graph and incoming global properties when serializing or reopening.
- If reopen cannot transfer CSC evidence, expose that limitation in the capability response and keep Core admission blocked for that capture. Do not reconstruct evidence from logs or older snapshots.
- Deliver trusted physical-stage retention into the same workspace before Studio calls `RetainPhysicalVariant`. Each checkpoint must supply stage, stage-key SHA-256, artifact SHA-256, and workspace ownership. Reacquire and release must compare source/variant project IDs, retention ID, capture identity, snapshot, compiler graph, and exact roots, including ABA-safe ownership checks.
- Do not report persistence across restart until the same authority can reacquire the bound roots and prove ownership after restart.

## Core and Studio consumers

Core owns request admission and compilation. It must keep the external key pin, freshness, exact request binding, closure, and canonical-byte checks. Studio owns presentation and invokes the installed capture SDK through its configured host. Studio local `.cw-stage` files are not an authority-retention substitute. No candidate can be labeled Verified or Qualified solely from capture signatures, structural reports, or HWIR traces.

## Evidence status

No new capture, end-to-end producer run, tests, RTL verification, or qualification was performed for this handoff. Status for a particular Actual8080 capture remains unknown until a fresh signed request is admitted by Core.

## Core changes and integration points

- HB `SourceSnapshot/CoreCSharpHlsRequestV2.cs`, `ValidateGeneratorEvidence` reserves the observation object for zero generated files. Core `CSharpHlsGeneratedSourceManifestV1.AttachToSnapshot` and `AttachToProjectNode` now emit that form. For a positive count, the generated rows carry the input snapshot, sandbox request digest, analyzer and file pins. The attestation remains separate. `ValidateAttestation` checks the digest of canonical sandbox request document v2.
- The existing `CSharpHlsGeneratedSourceAttachCommand` reads independently pinned bytes through `RoslynGeneratorSandboxRequestJsonV2.Read` and verifies the signed v1 receipt. Core `produce` can additionally require `--root-sandbox-request <document> --root-sandbox-request-sha256 <approved SHA-256>` together with all three generator signer options. `CSharpHlsGeneratorAttestationVerifierV1.MatchesRootDocument` checks the canonical document and request digest after graph signature verification. This is root-only. A caller requiring independent byte comparison must obtain the document and pin from its approved source. Ordinary request v17 contains no independent copy. HB must still provide authenticated per-node documents and approved pins for full graph comparison. There is no automatic search or signer discovery.
- `HardwareBridgeStageRetention.Open` uses the explicitly linked capture SDK under HARDWAREBRIDGE_CAPTURE_HOST, a 32-byte key and a pinned Reopened manifest for the same request. `CommitRetained` calls `PublishCompilerStageGraph` with a checkpoint root keyed by the SHA-256 of the Core manifest and a separate HB artifact digest. `FindCheckpoints` uses `FindCompilerCheckpoints` and accepts only workspace-owned checkpoint roots. `OpenRetained` uses `WithRetainedCompilerCheckpoint`. No authority is created on the default Core-only build. Existing HB operations must be deployed with the same project and workspace authority used by Studio.
- `CWHLS1017` remains a refusal. No change to capture/request versions or to CWHLS3001/3011 authority. The independently pinned root option does not establish fresh CSC observation, host isolation, closure, or qualification.
