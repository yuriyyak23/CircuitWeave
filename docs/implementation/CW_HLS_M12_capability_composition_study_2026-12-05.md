# M12 component capability and evidence composition study

**Status:** `ResearchOnly`. This study adds no component profile, composition wire format, approval authority, semantic capability, or implementation. Canonical HWIR v0.1 and current candidate/refusal behavior remain unchanged.

## Current Core boundary

The current Core `HwBuildCapabilities` record contains elaboration permissions and a `MaxNodes` budget. `HwBuildContext` uses those values for static graph construction and structural preflight; they do not describe versioned semantic capabilities or proof scope. `StudioCandidateEvidenceGate` checks compilation stages and preserves candidate-only publication status, but it does not calculate the compatible capability set or evidence scope of composed child components. Structural export and a passing child gate are not composition authority.

The M12 row in the [language and architecture matrix](CW_HLS_language_and_architecture_matrix_2026-12-01.md) already requires versioned component capabilities, evidence scope, and negative tests. The study makes the minimum composition invariant and fixture more concrete without duplicating an accepted ADR.

## Proposed invariant for a future reviewed contract

For a composition with children `C1…Cn`, every required parent capability must be supported by every child that participates in that capability, under compatible profile versions and matching port/timing/reset semantics. The resulting capability set is the compatible intersection for the declared composition, never the union or strongest child's advertised set. The parent evidence scope is no stronger than its weakest required child evidence and must remain bound to each exact child profile/version, artifact digest and evidence reference.

In particular:

- Missing, unknown, incompatible, or ambiguous capabilities refuse before publishing a composed artifact.
- Composition cannot promote `CandidateOnly`, `Unmapped`, `NotRun`, or `NotEstablished` to a stronger status. Adding structure or child components does not create source-to-RTL lineage or verification authority.
- A changed child digest, capability version, port contract, latency, reset contract, or evidence reference invalidates the composed result and every dependent receipt.
- Studio may present the Core composition result and its evidence scope, but it does not define hardware semantics or fill missing Core authority.
- Existing component-build budgets and structural validation remain separate from semantic admission.

## Decisive fixture and refusal cases

A future implementation should use a bounded two-component positive fixture whose exact profile versions, ports, timing/reset constraints and child artifact digests are compatible. Composition may produce a structural candidate while preserving the weakest child status and evidence scope; this does not assert RTL correctness.

The same harness must refuse, without a publication, when it removes one required child capability, changes a child profile/version or evidence pin, introduces incompatible timing/reset/port semantics, or rehashes the composed record after falsely claiming `Verified`. It must also show that a child's `Unmapped` lineage remains `Unmapped` after composition. Any stronger result requires a separate evidence contract and independent verifier.

## Compatibility and next gate

Do not change `HwBuildCapabilities`, canonical HWIR v0.1, serializers, digest domains, Studio contracts, or the producer path under this research note. Before implementation, the owner must decide capability vocabulary/versioning, compatibility rules, evidence-scope ordering, diagnostic codes, and how the exact child set and pins enter a versioned composition record. Then add positive/refusal tests and independently verify that rehashed false claims cannot promote evidence. RTL, loader acceptance and target qualification remain distinct gates.

The M12 implementation and admission status remain `NotEstablished`; no test is claimed by this document.
