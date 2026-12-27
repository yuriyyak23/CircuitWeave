# PQ-18 · owner decision register

## Record

- **ID:** `PQ18-OWNER-DECISIONS-20261227-01`
- **Owner:** CA + Host/Deployment + Studio trust owners; Core verifier and Independent Publishing/verifier own reader/transfer mapping.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** decision worksheet only. Blank or Proposed rows are not approvals and create no credential, pin, authority, receipt or verdict.
- **Revision basis:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Revision note

This revision incorporates the dependency audit and cross-contract lifecycle join review. D2 is split conceptually into cutover and retirement gates; it stays one owner decision row. No decision value or approval is selected.

## Prerequisite order

1. **Trust/context foundation:** CA and Deployment settle D1 generation identity, issuer/key ownership, independent expected-pin delivery, audience, scope and validity carrier. CA/Deployment settle D3 revocation authority and check semantics alongside D1. No reader can accept a new protected context without both applicable trust and current revocation evidence.
2. **Operation state and cutover:** Host and Studio define D4 in-flight stages and terminal outcomes against the D1/D3 context. D2 cutover requires matching Host and Studio acknowledgements for the exact generation, audience, scope and expiry context plus an operation-to-generation record. Acknowledgement does not itself retire the old generation.
3. **Retirement and lifetime closure:** D2 retirement additionally requires current D3 revocation status and resolved D4 in-flight state; where a lease/session remains, require D5 closure evidence bound to that generation and original attempt. D5 defines the event-to-lease/session mapping and unconfirmed-closure behavior. Missing or unknown state blocks retirement and new protected use.
4. **Recovery and re-enrollment:** Host/Studio/CA define D6 original-attempt reconciliation from D1–D5 state. The original generation and exact expiry/validity context must remain bound in the durable recovery query and receipt; a new enrollment cannot replace or rewrite that attempt.
5. **Receipt and verifier join:** Host/Studio define receipt source/bytes; CA supplies signer trust/revocation; Core and Independent verifier map fields to PQ-17/20 (D7). Transfer rechecks exact generation/expiry context, attempt/scope bindings and signer/revocation status against the immutable receipt bytes. This depends on decisions D1–D6 and stable field meanings.

No step may skip a missing prerequisite by inferring it from a local hash, successful handshake, ordinary Local result or later attempt.

## Owner decisions

| ID | Accountable owner(s) | Exact decision needed | Dependent evidence / reader field | Fail-closed behavior until decided | Prerequisite |
|---|---|---|---|---|---|
| D1 · generation identity and two-generation overlap | CA + Deployment/Host + Studio | Define generation identifier, permitted old/new pair, eligible operation scope, whether overlap exists, and the approval authority for its start/end. Set no implicit duration. | Signed G1/controller tuple; independent server/client pin-set bytes and digests; `generationId`, audience, profile/scope, valid-from/expiry, invocation/challenge/attempt. Host and Studio reader generation selection. | Reject unknown generation, audience, pair or scope; keep writer disabled. If no approved overlap exists, do not accept both generations by default. | Root trust, issuer/key and expected-pin delivery must be approved first. |
| D2 · cutover and retirement | Deployment/Host + Studio; CA confirms credential state and revocation applicability | Define who initiates cutover; require both reader acknowledgements to bind the same approved generation, audience, scope and exact validity/expiry context; record the generation consumed by each original operation. Define retirement separately: require D3 current revocation evidence and resolved D4 in-flight/terminal state, plus D5 confirmed lease/session closure wherever an affected lease/session remains. Set no implicit clock tolerance or drain rule. | Host/Studio acknowledgements and generation-consumed entry bound to exact context bytes/digests; approved cutover/retirement decision bytes; D3 revocation response/policy digest; D4 original-attempt terminal evidence; where applicable D5 lease/session closure evidence. Recovery receipt retains the original generation and expiry context. | Missing/mismatched context or either reader acknowledgement blocks writer switch. Unknown/stale/unverifiable D3 status, unknown D4 outcome, or unconfirmed applicable D5 closure blocks retirement; do not infer closure from ACK, timeout or cancellation. Changed generation/scope/expiry invalidates dependent acknowledgements and recovery binding. | D1 + D3 + D4 for cutover/retirement; D5 for retirement where an affected lease/session remains. |
| D3 · revocation source freshness | CA/revocation owner + Deployment | Identify authoritative revocation source, response format/signature, freshness timestamp semantics, outage behavior and approved stale threshold. Numeric threshold remains unselected. | CA chain/credential references; revocation snapshot or query receipt; `checkedAt`, source/key ID, credential/generation ID, status and freshness policy digest. Readers must check before issuance and at recovery/transfer points selected by owners. | Unknown, stale, unavailable, contradictory or unverifiable status is not valid. Block new protected issuance/use and report `EvidenceUnavailable`/`Blocked`. | D1 issuer and key ownership. |
| D4 · in-flight operations during cutover/revocation | Host + Studio; CA supplies event meaning | For each operation stage, decide drain, cooperative cancellation or outcome-unknown behavior; define who reports `Consumed`, `Completed`, `Failed`, `Unknown`, and whether any action is permitted after revocation. Specify treatment of ACK followed by trailing-data/shutdown failure. | Original invocation/attempt/challenge/claim and generation; stage/lease/session state; cancellation and terminal receipt fields; publication/commit outcome source. | Preserve original attempt and last known state; no retry/second consume/publication/CAS based solely on timeout or ACK. Unknown terminal outcome remains unknown. | D1–D3. |
| D5 · lease/session shutdown | Host owns Linux lease; Studio owns session lifetime; CA owns revocation event | Define event-to-lease/session mapping, cancellation propagation, shutdown owner, acknowledgement of closure, timeout and treatment when close cannot be confirmed. Set no numeric timeout here. | Exact lease/session IDs bound to generation and attempt; revocation event digest/time; Host close result; Studio lifetime cancellation/disposal result; closure-unconfirmed reason. | Refuse new issuance/use if shutdown is pending or uncertain. Do not mark revoked operation complete merely because cancellation was requested. | D1–D4. |
| D6 · recovery and re-enrollment | Host + Studio + CA; Core reader/cross-check | Define authoritative read-only outcome source after interruption/restart, allowed same-attempt query, retention, one-use state persistence, re-enrollment prerequisites and how an old generation is permanently excluded. Preserve the original generation and exact validity/expiry context; a new enrollment is separate and cannot rewrite the original attempt. | Original signed receipt and exact bytes/SHA; invocation/attempt/challenge/claim/subject/policy/scope; exact generation plus validity/expiry context and revocation state; durable same-attempt outcome query; separate new enrollment reference and fresh independent pins. | Refuse cross-attempt repair, replay, second consume or second CAS. If original outcome, exact generation/expiry binding or revocation state is unavailable, preserve `Unknown`/`EvidenceUnavailable`. Never roll back to revoked generation or substitute later context. | D1–D5 and agreed outcome vocabulary. |
| D7 · signed audit receipt and PQ-17/20 transfer | Host + Studio produce source receipt; CA/credential owner establishes signer trust; Core + Independent verifier/Publishing define reader join | Approve receipt schema/version, canonical exact-byte encoding, signing roles/keys, what event is recorded, field preimages, retention/privacy and size limits. Define direct fields vs independently verifiable joins for complete PQ-17/20 tuple. | Exact immutable receipt bytes, byte length/SHA, signature/key ID, receipt/evidence IDs and digests, generation, audience/scopeDigest, invocation/challenge/attempt/claim, subject/candidate/manifest/snapshot/input, policy/limits, revocation check, lease/session closure, terminal outcome and reason. | Missing/unsigned/noncanonical receipt, untrusted or revoked signer, digest mismatch, replay, absent tuple field or ambiguous join prevents transfer; classify as `Blocked` or `EvidenceUnavailable` under approved reader mapping. Never infer a PQ verdict. | D1–D6. |

## Current decisions and evidence

All rows are `Proposed` and unanswered. No numeric window, freshness threshold, shutdown timeout, drain deadline, retention or receipt bound is selected. No credential, approved pin set, signed owner decision, live lease/session, revocation event or original-attempt receipt is present in this evidence scope.

| Decision group | Owner status | Blocker |
|---|---|---|
| D1–D2 generation/overlap/cutover | `Proposed` / `Blocked` | CA/Deployment have not supplied approved generation and pin contract; Host/Studio reader acknowledgements and cutover record are absent. |
| D3 revocation freshness | `Proposed` / `Blocked` | CA revocation source, freshness policy and failure semantics are not approved or supplied. |
| D4–D5 in-flight and shutdown | `Proposed` / `Blocked` | Host/Studio have not agreed terminal outcome vocabulary, event propagation or closure evidence. |
| D6 recovery/re-enrollment | `Proposed` / `Blocked` | No durable original-attempt outcome source, persistence rule or approved new enrollment package. |
| D7 receipt/transfer | `Proposed` / `Blocked` | Receipt byte/signature contract, signer trust/revocation and PQ-17/20 field mapping remain unresolved. |

## Exact inputs, limits and outcome

- **Inputs:** [current queue](README.md), [PQ-18 authority phase](02-authority.md#pq-18-rotation-и-отзыв), [PQ-18 runbook](PQ-18-rotation-runbook.md), [PQ-18 reader recheck](PQ-18-reader-recheck.md), [PQ-02 role/pin schema](PQ-02-role-pin-schema.md), [PQ-02/PQ-18 cross-reference](PQ-02-pq07-pq18-reader-cross-reference.md), and fresh Core/HB + Studio handoffs.
- **Revisions:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.
- **Observed local changes:** Core docs/TEST_TODO, RepairPlan handoffs, CLI Reopen and Verification files; other untracked PQ review files. They were preserved. No parallel chat inventory was performed.
- **Limits:** no PQ-18 lifecycle numeric values are approved. Component limits cited by PQ-07/08 or other readers do not define these decisions.
- **Commands/outcome:** read-only `Get-Content`, `rg`, `git rev-parse HEAD`, scoped `git status --short`, `git worktree list`; decision matrix drafted. `git diff --check` is the only content check. No build, tests, restore or runtime.
- **Evidence:** planning docs and handoffs only; no owner-signed decisions, credentials, pins, revocation results, receipt bytes or qualification verdict.
- **Overall status:** `Proposed` / `Blocked`; runtime `NotRun`.

## Next pool

CA + Deployment should resolve D1–D3 first with a signed generation/pin/revocation decision package. Host + Studio can prepare D4–D5 in parallel, conditioned on those identifiers and event semantics. D6 follows stable state/outcome definitions. D7 follows all prior decisions and requires Core + Independent verifier/Publishing to accept the exact receipt-to-verdict binding. Reader review precedes any writer integration; live rotation/revocation remains blocked until approved credentials, pins and an authorized same-attempt exercise are available.


