# PQ-10 · status/refusal matrix adversarial review

**ID:** `PQ-10-STATUS-MATRIX-ADVERSARIAL-REVIEW-v1`  
**Owner:** HB governance + independent observer define typed coverage/receipt; Core owns reader outcomes; Deployment/Host own G1/process inputs; security/key custodian owns observer-key validation; Independent Verifier owns verdict mapping.  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Static adversarial review only; reader execution and tests were not run.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Exact inputs: [QualificationTrustPlan queue](README.md), [phase 03 deployment/capture](03-deployment-capture.md), [status/refusal matrix](PQ-10-g2-status-refusal-matrix.md), [PQ-10 observer coverage contract](PQ-10-observer-coverage-contract.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. These are design references only.

## Deterministic-outcome review

| Adversarial/missing input | Matrix’s intended outcome | Determinism review / remaining ambiguity |
|---|---|---|
| Missing/unknown profile or issuer authority | `Blocked` or `EvidenceUnavailable`; no positive G2. Unauthorized/malformed binding → `Refused`. | Correct direction. Define exact precedence when the profile bytes are also malformed: framing/signature invalidity should be `Refused`; a syntactically valid but unavailable authority lookup is `Blocked`/`EvidenceUnavailable`. Distinguish stale profile authority from stale observer key. |
| Cardinality mismatch / opaque legacy ref | Missing required receipt → `EvidenceUnavailable`; duplicate/extra/reused/contradictory part → `Refused`; opaque `Passed` is ignored. | Good refusal intent. Deterministic only after an approved profile defines expected cardinality, IDs and whether unexpected but well-formed extra parts are unauthorized (`Refused`) or incomplete (`EvidenceUnavailable`). No such profile exists yet. |
| Missing/unavailable class | `EvidenceUnavailable`; malformed or unauthorized exclusion → `Refused`; verified failed requirement may be `Rejected`. | Good, but “class absent from profile” versus “class absent from receipt” must differ: absent required-set authority → `Blocked`; required class omitted from a resolved attempt → `EvidenceUnavailable`; retroactive exclusion → `Refused`. |
| Digest/order error | Invalid bytes/contradictory digest → `Refused`; missing/unresolved ordering evidence → `EvidenceUnavailable`. | Correct high-level split. Define a supplied validly signed but mathematically inconsistent digest as `Refused` (invalid signed object) versus authenticated verified negative check as `Rejected`; avoid returning both. Only Independent Verifier may emit verdict `Rejected`. |
| Incomplete interval/process closure | Missing proof → `EvidenceUnavailable`; invalid signed identity → `Refused`. | Correct. `allRegisteredChildrenExited` and `processCount` are not sufficient. Host/Deployment completeness evidence and derivation algorithm are still unspecified, so reader cannot presently make this determination. |
| Gap/loss/missing counter | `EvidenceUnavailable` for unknown/missing/nonzero/gap; malformed record → `Refused`. | Correct, but need explicit treatment of a well-formed, signed nonzero `lossCount`: it is a verified failed G2 requirement, not merely absent evidence. G2 is not Passed; verdict `Rejected` only if Independent Verifier policy authenticates that failed check. Missing counter remains unavailable, not zero. |
| Stale/revoked key or signature | Invalid/unauthorized/revoked → `Refused`; unavailable/stale revocation evidence → `Blocked`/`EvidenceUnavailable`. | Distinction is sound. Need trusted time, freshness threshold, authority, anti-rollback and cache policy before deterministic stale/revoked classification. Signature mismatch and unavailable key lookup must be separate outcomes. |
| Cross-attempt/G1/pin mismatch | Mismatch/replay → `Refused`; absent authority/pins → `Blocked`; no repair by another attempt. | Correct. Define exact comparison set and nested-part equality; V1’s generic outer fields do not guarantee every receipt has identical joins. |
| Valid signature over incomplete bytes / self-asserted summary | `EvidenceUnavailable`; no positive G2 from summary or producer claim. | Correct. Signed bytes must bind the exact event/manifest references and authorized profile; completeness still requires independently derivable class, source and process coverage. |

## Status distinction and precedence

The matrix generally preserves four distinct layers, but the following precedence is needed to avoid nondeterministic mixed-condition results. This is a proposed reader ordering, not a normative implementation:

1. **Malformed or cryptographically invalid supplied object:** reader `Refused`; retain exact bytes and reason. Do not mask an invalid signature/digest with a generic missing-evidence result.
2. **Well-formed but absent/unavailable authority input:** acceptance `Blocked`; if required for a captured G2 attempt, evidence `EvidenceUnavailable`; verdict diagnostic `Incomplete`/`Blocked`.
3. **Required observation/object missing or unresolvable:** G2 `EvidenceUnavailable`; verdict `Incomplete`/`Blocked`. Missing observation is not `Rejected`.
4. **Authenticated, fully resolved evidence proves a required check failed:** Independent Verifier may issue `Rejected` under its policy. Core reader `Refused` is not itself a verdict.
5. **Positive G2:** only after every required profile class is matched, exact cardinality/bytes/signatures and same-attempt bindings validate, closure is independently derived, and loss/gap is zero. No opaque fields may substitute.

### Opaque legacy no-pass check

V1’s G2 row can contain `status=Passed` and `evidenceIds`; its generic evidence object can contain `status`, `digest`, `receiptId`, `receiptDigest`, `independentSource` and `limitsDigest`. None proves authorized profile/cardinality, observer signature/key freshness, exact event bytes, process-tree closure or loss coverage. The proposed matrix correctly requires these to be ignored for positive G2 unless a versioned external contract is bound and fully validated. A naive v1 consumer that trusts the row status can still display apparent Passed; no current implementation has been reviewed or exercised to establish an enforced gate. Acceptance must remain `Blocked`, G2 `NotRun` until schema/profile and reader are ready.

## Remaining owner decisions

- Authoritative profile issuer/trust root, resolver, trusted time, expiry/revocation and anti-rollback.
- Aggregate/split cardinality, exact expected set, extra/duplicate policy, part ordering and nested same-attempt fields.
- Closed event class/result/reason enumerations and class absence vs unavailable vs pre-approved exclusion.
- Exact signature payload, observer key authorization, revocation freshness and signature/cardinality rules.
- Digest/order profile and deterministic mismatch classification.
- Host/Deployment proof and algorithm for complete process discovery and interval closure.
- Explicit mixed-condition precedence and mapping from verified failed G2 checks to verdict `Rejected`.
- Independent positive/negative fixtures and bounded reader implementation review.

## Limits, commands, evidence and next pool

PQ-10 numeric limits remain `Proposed`; none are approved or exercised. Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of exact inputs above. Only this review document is owned. No tests, build, restore, runtime, WinUI or graph operation. No trace, signature, fixture, approval, pin or verdict was created. Evidence links above are design references only.

**Status:** review `Proposed`; reader contract `Blocked`/`EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** trusted profile authority, exact receipt/cardinality/field contract, deterministic mixed-condition precedence, G1 tuple/pins, observer adapter/key/revocation evidence, exhaustive process closure and independent fixtures. **Next pool:** owners freeze the status precedence and typed profile/receipt contract; Core reviews deterministic reader outcomes against independent fixtures before capture.
