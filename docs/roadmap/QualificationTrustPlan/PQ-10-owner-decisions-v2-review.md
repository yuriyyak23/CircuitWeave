# PQ-10 · owner decision packet v2 post-update review

**ID:** `PQ-10-OWNER-DECISIONS-V2-REVIEW-v1`  
**Owner:** HB governance + independent observer own coverage decisions; Core owns reader cross-check; Deployment/Host own G1/process inputs; security/key custodian owns trust-root and observer key evidence; Independent Verifier/schema owner own cardinality/status mapping.  
**Status:** packet `Proposed`; decision closure `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Static review only; packet remains blank.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Exact inputs: [QualificationTrustPlan queue](README.md), [phase 03 deployment/capture](03-deployment-capture.md), updated [owner decision packet](PQ-10-reader-contract-owner-decisions.md), prior [completeness review](PQ-10-owner-decisions-completeness-review.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. Inputs are design references only.

## Canonical response envelope review

The packet now requires one `OwnerDecisionResponse` per OD and names response schema/version, decision ID/version, status, owner role/approving identity, authority reference, scope/effective period, dependencies, answer, evidence refs, exact raw bytes/length/digest and signature reference. This is a material improvement: a partial or unsigned response is not to be treated as an owner decision.

| Check | Result | Remaining gap / required correction before use |
|---|---|---|
| One response per decision | Explicitly stated. | Define whether every OD has exactly one current response and how superseded/conflicting responses are retained and rejected. Do not silently merge partial answers. |
| Authority | `ownerRole`, `approvingIdentity`, `authorityReference`, `signatureRef` exist. | No authority registry, key/role binding, trusted-time/revocation input or signer scope validation is defined. Reference presence alone is not authority. |
| Scope/effective period | `effectiveScope`, `effectiveFrom`, `expiresOrReviewAt` exist. | Define canonical scope fields and their binding to G1/profile/contract versions; define expired vs review-due vs revoked outcomes and trusted time. |
| Exact bytes/digest | `exactRawBytes`, length, algorithm/domain/value are listed. | “exactRawBytes” should be a supplied immutable artifact reference, never inline placeholder text; state which exact envelope bytes are hashed/signed, canonicalization, length cap, digest verification, and signed-vs-referenced boundaries. Envelope schema is explicitly unresolved, so no response is valid yet. |
| Evidence refs | Lists artifact ID, media/version, length/digest, issuer/role, scope/attempt, signature/authority proof, resolver and freshness. | Require each evidence ref to be uniquely identified, immutable/resolvable, and classified as owner authority, implementation evidence or fixture-only. Specify no evidence reuse across decision scopes unless expressly authorized. |
| Dependencies | Field carries exact decision IDs and artifact digests. | Define whether dependencies are version-pinned and how a dependent decision is invalidated when an upstream response changes/revokes. Current dependency list can otherwise point to mutable/ambiguous responses. |
| Blankness/status | Answers and approver/date fields remain `[blank]`; packet says no authority is implied. | Keep every response `Proposed` until externally filled and authenticated. A template status cannot be copied as an owner approval or evidence status. |

## Dependency order and acyclicity

As a conceptual graph, the requested sequence is acyclic if OD-04 is split into two independently versioned subdecisions:

`OD-01 profile authority → OD-04a byte grammar → OD-02 cardinality → OD-04b signing/key trust → OD-03 status precedence → OD-05 process proof → Core reader review`.

No step points back to an earlier one, provided signing/key trust consumes the fixed byte grammar and cardinality, and process proof consumes the fixed profile, wire, cardinality, signer and status semantics. **Current packet labels both byte grammar and signing/key trust as OD-04.** It says byte grammar before OD-02, then signing/key trust after OD-02; this is a self-reference to different parts of one response and makes the stated decision order ambiguous, though not inherently cyclic. Split OD-04 into `OD-04a` and `OD-04b` (or state grammar and signature as separate phases with separately versioned outputs) before owners respond. OD-05 also depends on approved G1 tuple/pins, which must be explicit upstream inputs even if handled outside this packet.

## Partial-response and refusal review

The packet says empty/conflicting/unsigned answers remain unresolved and requires all answer fields/evidence. This establishes “do not promote” but not a total deterministic outcome. Proposed handling for a future completed packet:

- Missing field/evidence, absent answer or partial response → decision remains `Proposed`/`Blocked`; dependent acceptance `Blocked`; no G1/G2 promotion.
- Malformed exact bytes, digest/signature mismatch, unauthorized identity or contradictory dependency digest → response `Refused`; preserve exact bytes/reason and do not pick another partial field to complete it.
- Expired/revoked authority or stale evidence → `EvidenceUnavailable`/`Blocked` per the approved status policy; do not treat `expiresOrReviewAt` as self-verifying.
- Two valid but conflicting owner responses → `Blocked` until the authorized supersession/revocation rule chooses the current response; no last-writer-wins assumption.
- A fixture reference proves reader behavior only; it cannot satisfy trust-root, profile, G1, deployment or process evidence requirements.

These are proposed review outcomes, not claims about an existing reader. No decision response was filled.

## Limits, commands, evidence and next pool

No limits or owner values are selected. Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` of queue/phase/packet/review/handoffs. Only this review file is owned; packet was not edited in this task. No tests, build, restore, runtime, WinUI or graph operation. Evidence links above are design references only; no authority, approval, pin, receipt, fixture or verdict was created.

**Status:** review `Proposed`; packet closure `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** envelope wire/authority registry, canonical raw-byte and signature semantics, evidence classification/resolution, conflict/supersession rules, OD-04 split, upstream G1/pin dependency, owner answers and independent fixtures. **Next pool:** packet owner splits OD-04 grammar/signing, adds exact response/evidence verification and supersession semantics, then collects named-owner decisions; Core reviews only the completed, authenticated, version-pinned packet.
