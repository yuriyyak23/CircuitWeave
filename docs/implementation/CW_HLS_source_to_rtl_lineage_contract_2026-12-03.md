# C# HLS source→HWIR→RTL lineage evidence contract

**Current status · 2026-12-04:** The Core `6088fbf` retained-capture replay and Core validation are indexed in [Core STATUS](../current/STATUS.md) and the [runtime handoff](../csharp-hls-runtime-bundle.md). The replay remains `CandidateOnly`, Source→RTL is `Unmapped`, producer-time verification is `NotRun`, and target qualification is `NotEstablished`.

The independent GetLow replay compiled the exact published `Utils.cs` bytes in a narrow source oracle, evaluated the canonical HWIR with a separate interpreter, and simulated the pinned published SystemVerilog with Icarus 12.0. All 65,536 inputs passed. A change from `value[7:0]` to `value[6:0]` was detected at `0x0080`. The [current verification index](../../artifacts/csharp-hls/m6-6088fbf-independent-rtl-20261204/verification-evidence.json) binds the current request, producer identity, manifest and atomic receipt. Signed v3 attachment remains pending an independently operated verifier and trusted key custody.

## Admission contract

New lineage mappings require evidence schema [`circuitweave.csharp-hls-source-hwir-rtl-evidence/v3`](../../schemas/csharp-hls-source-hwir-rtl-evidence.v3.schema.json). The schema bounds evidence to one captured `UInt16` input and `UInt8` output scalar root. Unsigned v1/v2 evidence cannot create a new mapping (`CWHLS2003`). The attachment command requires all three out-of-band trust inputs: verifier public-key PEM, the SHA-256 of those exact key bytes, and trusted key ID.

The attach path verifies the ECDSA P-256 signature, trusted key identity, exact evidence-to-publication bindings, canonical receipt encoding, and attestation freshness. The signed `issuedUtc` must be no more than one hour old and cannot be in the future. The verifier result binds request, capture, producer image, producer source snapshot, source and publication snapshots, companion set, selected root, captured declaration, canonical HWIR, candidate RTL, verifier/tool identity, proof inputs and proof logs. Signature validation authenticates the trusted issuer's bounded result envelope; attachment does not rerun the independent proof or establish the verifier host's provenance.

Before producing a new publication copy, attachment checks pinned artifact bytes and lengths, selected source symbol/declaration and mapping index, proof-artifact bindings, HWIR output trace and candidate RTL endpoints. Unsupported or ambiguous input, missing/stale evidence, pin mismatch, untrusted key, expired attestation, or invalid signature refuses attachment. No relation is inferred from matching names, firtool comments, backend co-production, or source-derived RTL proof alone.

## Meaning and status ceilings

- `Unmapped` is the default. Keep a relation `Unmapped` unless exact source→HWIR→RTL evidence is attached and accepted against the same pinned publication bytes.
- `ExactLocationCandidate` means the externally evidenced relation is linked to the exact selected source, canonical HWIR and candidate RTL endpoints. Its qualification remains `CandidateOnly`.
- The attachment receipt is separate from the producer execution receipt. It cannot change producer-time `rtlVerification=NotRun`, establish whole-program coverage, or qualify a target, timing constraints, physical implementation, authenticated upstream source provenance, or reproducible distribution.
- Preserve digest domains. Canonical HWIR digest is the SHA-256 of canonical HWIR artifact bytes; the HWIR validator digest identifies the validator separately. Preview SHA identifies a preview artifact and is not the canonical HWIR digest. RTL and evidence have their own artifact SHA pins. Never substitute one domain for another.
- Evidence and status apply only to the exact request, capture, producer identity, source snapshot, root and publication pins named in the receipt. An attachment made to a separate immutable publication copy does not promote the original or a later replay.

## Historical evidence

The older v1/v2/v6 GetLow proof, attachment and Studio loader records preserve historical compatibility evidence. [Original v1 proof](../../artifacts/getlow-independent-evidence-2026-12-03-v3/source-hwir-rtl-evidence.v1.json), [final2 fixture verification](../../artifacts/csharp-hls/m6-final2-independent-rtl-20261204/verification-evidence.json), [current retained handoff](../../artifacts/csharp-hls/m6-6088fbf-live-replay-20261204/retained-handoff.json).
