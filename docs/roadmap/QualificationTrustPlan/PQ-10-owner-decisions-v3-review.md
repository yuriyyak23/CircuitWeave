# PQ-10 · owner decision packet v3 adversarial review

**ID:** `PQ-10-OWNER-DECISIONS-V3-REVIEW-v1`  
**Owner:** HB governance + independent observer own coverage decisions; Core owns reader cross-check; Deployment/Host own G1/process inputs; security/key custodian owns trust-root and observer key evidence; Independent Verifier/schema owner own cardinality/status mapping.  
**Status:** packet `Proposed`; decision closure `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. Independent document review only; no owner values supplied.

## Revision basis and exact inputs

Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c` with unrelated local source change preserved; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` per handoff. Concurrent Core documents and HB source change are preserved.

Exact inputs: [QualificationTrustPlan queue](README.md), [phase 03 deployment/capture](03-deployment-capture.md), [updated owner decision packet](PQ-10-reader-contract-owner-decisions.md), and fresh [Core/HB](../RepairPlan/handoff-core-hb.md), [Studio](../RepairPlan/handoff-studio.md), [Studio roadmap](../handoff-studio.md) handoffs. No other contract or source was used to fill owner decisions.

## Review findings

| Area | Finding | Remaining gap / outcome |
|---|---|---|
| Dependency graph | The declared order `OD-01 → OD-04a → OD-02 → OD-04b → OD-03 → OD-05 → Core reader` is acyclic as written. OD-04a precedes cardinality; OD-04b consumes fixed wire and receipt kinds; precedence consumes prior meanings; process proof consumes the resulting profile/wire/signing/status contract. | G1 tuple/pin authority is called an external prerequisite but is not a decision node in the graph. Add it as an explicit external gate before profile binding and before any response scope can be accepted. If OD-01’s exact profile bytes depend on OD-04a grammar, distinguish trust-root authorization of issuer from semantic profile resolution to avoid circular dependency. |
| Authority boundary | Envelope has `ownerRole`, `approvingIdentity`, `authorityReference`, scope/effective period and signature reference, and explicitly says presence alone is not authority. | Authority registry, role/key binding, trusted time, exact signed envelope bytes and revocation path are still unspecified. A template envelope cannot authenticate itself. Keep every answer non-authoritative until an independent resolver validates the signer against a pre-existing trust root. |
| Partial responses | Packet states missing fields/evidence/dependencies leave decision Proposed/Blocked, with no silent completion from another response. | Define completeness mechanically: required schema field set per decision version, duplicate/missing field behavior, whether unknown fields refuse, and how pending evidence resolution affects the record. A partial response must not be merged with a second partial response. |
| Duplicate responses | Exact one response per decision is requested. | No explicit deterministic result for duplicate identical response IDs/bytes or two distinct complete responses under the same decision/scope/version. Require exact replay as idempotent only if owner policy says so; otherwise duplicate/conflicting candidates block. Never choose by file order. |
| Conflicting responses | New explicit rule leaves two non-superseding responses Blocked until a resolution response references both exact digests. | Conflict-resolution authority and whether resolution is a separate decision ID/version are unspecified. Ensure resolver cannot simply choose its own conflicting response; require independent authority plus exact inputs/evidence. |
| Supersession | New response must name prior ID/version/digest and preserve both immutable records; no last-writer-wins. | It does not say whether a superseding response must repeat every prior evidenceRef, when old dependent decisions become invalid, or how a revoked prior response affects downstream approvals. Define invalidation/recomputation propagation through the dependency graph. |
| Expired/revoked responses | Packet correctly blocks expired/revoked/freshness-unverifiable dependencies. | OD-03 status table is itself downstream of OD-04b; until then exact reader/G2 mapping is unresolved. Preserve generic `Blocked` at packet layer, with G1/G2 `NotRun`; do not manufacture a terminal decision. |
| Exact evidence references | Envelope asks for immutable artifact ID, media/version, byte length, digest domain/algorithm/value, issuer/role, scope/attempt, signature/authority proof, resolver and freshness. | Good checklist but still no canonical `EvidenceRef` object or distinction among authoritative input, owner decision, implementation artifact and fixture. Require each reference to state exact raw-byte digest and the bytes it authenticates; fixture-only refs cannot fulfill authority. |
| OD-04a / OD-04b boundary | OD-04a owns byte grammar and signed-vs-referenced boundary; OD-04b owns signer role/key trust and verification. They are separate response IDs. | OD-04a answer still includes “exact signed-vs-referenced byte boundary identifiers” while OD-04b sets “exact signature input reference”; this is acceptable only if OD-04a defines the byte-set IDs and OD-04b references them without changing them. Add a no-redefinition rule. |
| Fail-closed propagation | Missing/unauthorized, malformed, conflict, expiration and dependency gaps all avoid promotion. | Packet needs one explicit propagation rule: unresolved OD → dependent decisions remain Blocked; absent evidence for a concrete attempt → G2 EvidenceUnavailable and verdict diagnostic Incomplete/Blocked; malformed/unauthorized submitted response → reader Refused; only an authorized Independent Verifier can issue Rejected. Owner packet itself never emits a verdict. |

## Required fail-closed propagation

Until owners version a total status mapping, use these document-only boundaries:

- Missing/partial/unresolved decision or evidence reference → decision `Proposed`/`Blocked`; dependent decisions remain `Blocked`; no G1/G2 advancement.
- Malformed exact response bytes, digest/signature mismatch, unauthorized identity/scope or invalid dependency binding → reader `Refused`; preserve exact bytes and reason.
- Expired, revoked or freshness-unverifiable authority/evidence → dependent gate `Blocked` / `EvidenceUnavailable`; no implicit current approval.
- Conflicting or duplicate distinct responses → `Blocked` pending independently authorized resolution; no last-writer-wins.
- Missing G1 tuple/pins for a proposed capture → G1/G2 `NotRun` or `Blocked`; no owner packet or local hash fills the input.
- Reader refusal is not an Independent Verifier verdict. `Rejected` only follows an authenticated, verified failed check under that verifier’s policy.

## Limits, commands, evidence and next pool

No answer values or numeric bounds are selected. Read-only commands/outcome: `git rev-parse HEAD`, scoped `git status --short`, and `Get-Content` of queue/phase/packet/handoffs. Only this review file is owned; packet was not changed. No tests, build, restore, runtime, WinUI or graph operation. Evidence links above are design references only; no authority, identity, approval, pin, receipt, fixture or verdict was created.

**Status:** review `Proposed`; packet closure `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`. **Blockers:** trusted authority registry, G1 tuple/pins, canonical envelope/response completeness, duplicate/conflict/supersession invalidation rules, exact evidence-reference schema, and owner responses. **Next pool:** packet owner adds explicit G1 prerequisite, canonical completeness and dependency invalidation, and no-redefinition boundary between OD-04a/OD-04b; owners then provide versioned decisions for Core review.
