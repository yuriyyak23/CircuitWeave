# PQ-13–16 · v1.9 independent closure review

**ID:** `PQ-13-16-V1_9-CLOSURE-REVIEW`. **Owner:** Publishing + independent verifier + Architecture/IP/EDA. **Status:** `Proposed` / `Blocked`; `EvidenceUnavailable`; predicate enforcement `NotRun`; G5 `NotRun`. No approval or verdict is issued.

## Inputs and limits

Reviewed [approval form v1.9](PQ-13-16-version-approval-form.md) and [v1.8 closure review](PQ-13-16-v1_8-closure-review.md). Core HEAD checked: `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`. The form records HB `9b71dd854d34f220998249558c5d5509a8cdf93c` and Studio `76ffca4459ac417b072cc06288601538a0dad062`; these two HEADs were not independently checked in this review. Scoped Core status shows the form and prior review untracked and both shared handoffs modified; existing work was preserved.

Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, targeted `Get-Content`, and `rg`; the listed inputs were readable. No test, build, restore, runtime, EDA or measurement was run. WinUI and its graph were not read, modified, built, tested or launched.

## Findings

| Check | Result |
|---|---|
| Typed joins | v1.9 names separate evidence-reference-key fields for approval signature, approval revocation, evaluation record, evaluation signature and evaluator revocation. Each joins one evidence row by `evidence_reference_id`, then one custody row by `immutable_evidence_id`. ID equality is explicitly required. |
| Byte pins and scope | The proposal requires matching original bytes, length, SHA-256, scope/attempt, recipient and custody transitions; revocation observation bytes are taken from its evidence/custody records. No actual artifact, custody or same-attempt evidence is present to check equality. |
| Refusal | Zero/multiple matches, duplicate or absent keys, unavailable bytes, mismatched pins or tuple, stale lookup and invalid custody yield `Incomplete` or `Blocked`. This is a proposed rule, not evidence of reader enforcement. |
| Grammar and vectors | Grammar, exact byte serialization and positive/negative vectors are explicitly owner-supplied future inputs. No approved grammar, vectors or conformance results are asserted. |

## Remaining document-level gaps

1. **Non-circular signature evidence:** v1.9 requires the signature's raw ID, length and SHA in an evidence row and custody row inside the signed decision root, while the signature authenticates that root. The signature cannot generally be known before the bytes it signs. The form itself leaves non-circular coverage to owners and blocks acceptance. An explicit versioned external inventory or other non-circular binding must be decided, with exact byte coverage and migration/refusal. The same issue can affect evaluation artifacts created after root signing; no method is selected here.
2. **Conflicting root rule:** v1.9 says evidence rows reference detached artifacts, while the earlier unsigned-byte section prohibits any evidence row from being typed as or used to include detached artifacts. Clarify permitted metadata references versus embedded bytes and reconcile the field catalog without silently excluding a row.
3. **Attachment schema/crosswalk:** v1.9 defines five new fields in separate additions blocks and says they extend attachment objects, but the existing authoritative attachment shape, leaf inventory and source-to-envelope crosswalk still list the v1.8 members. Integrate each field into those enumerations and define its intake source and cardinality, so unknown-field refusal does not reject the additions and no field is omitted.
4. **Evaluation bytes:** the evaluation attachment carries its ID, length and SHA, but does not carry evaluation-record bytes or an explicit controlled link to retrieve them. A typed reference can resolve a link through its evidence row, but the grammar must explicitly identify which raw bytes are the evaluation record and exclude recursive self-hashing; the current proposal leaves exact coverage undecided.

## Disposition and next input

The requested join and refusal semantics are described as Proposed, but closure is **Blocked** by the non-circular signing/custody decision and unresolved schema consistency above. `EvidenceUnavailable` applies to signed payloads, artifact and custody records, approved grammar/vectors, current trust/revocation observations and independent reader results. Predicate enforcement and G5 remain `NotRun`.

Next pool: Publishing and independent verifier agree a versioned non-circular evidence/custody boundary and reconcile attachment schema, crosswalk and signed-root rule. Artifact owners and Deployment then supply authentic raw artifacts, trust/custody records, grammar and conformance vectors bound to the exact scope/attempt. Do not select an owner policy or issue a verdict from this review.
