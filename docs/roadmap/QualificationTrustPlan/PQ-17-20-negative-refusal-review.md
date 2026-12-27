# PQ-17/20 · bounded negative/refusal review appendix

**Status:** `Proposed`, design review only. This appendix defines expected reader outcomes for the scoped verdict schema. It is not an execution report and does not issue a verdict or activate authority.

## Refusal matrix

| Case | Bounded input mutation or absence | Required reader outcome | Reason code / retained state |
|---|---|---|---|
| Missing evidence | A required G1–G5, COST1 or COST2 row has no evidence reference or receipt | Refuse `Passed`; return `Incomplete` when the requirement is evaluable but absent, otherwise `Blocked` | `MissingRequiredEvidence`; preserve original bytes and missing row IDs |
| Incomplete rows | Any required row is `Incomplete`, `EvidenceUnavailable` or `NotRun` | Refuse issuance/use as positive qualification | `IncompleteRequiredRow`; no automatic downgrade to CandidateOnly |
| Stale expiry | Current time is at or after scope or signer `expiresAt` | Mark artifact `Expired`, refuse use | `ScopeExpired` or `SignerExpired`; preserve historical artifact |
| Revoked signer | Trusted revocation source names signer key, verifier key or verdict before use | Mark artifact `Revoked`, refuse use | `SignerRevoked` or `VerifierRevoked`; retain revocation reference |
| Scope mismatch | Evidence or receipt changes `scopeDigest`, profile, target, runtime, policy digest or any subject digest | Refuse before evidence is admitted | `ScopeBindingMismatch`; do not join evidence across scopes |
| Attempt mismatch | Receipt has a different attempt, invocation, claim or challenge | Refuse before receipt verification completes | `SameAttemptMismatch`; do not repair with a later run |
| Replayed nonce | Receipt/challenge/nonce was already consumed or appears twice in one verdict | Refuse the artifact and retain the replay marker | `NonceReplay`; no second consume or CAS |
| Unknown status | `status` or `decision` is outside the versioned enum, including a future value without a negotiated schema | Refuse as unrecognized | `UnknownStatus`; do not infer lifecycle or decision |
| Unknown field / duplicate field | Canonical JSON contains an unknown or duplicate property | Refuse before materialization | `UnknownOrDuplicateField`; retain raw bytes for audit |
| Non-canonical bytes | Re-encoding changes property order, escaping, number/string form or SHA | Refuse signature and artifact | `NonCanonicalBytes`; do not verify parsed-object equivalence |
| Untrusted signer | Key, role, algorithm or verifier identity is absent from the trusted configuration | Refuse signature/trust check | `UntrustedSigner`; no producer claim substitutes for trust |
| Receipt mismatch | Receipt digest, evidence digest or signed subject/policy/scope tuple differs from the row | Refuse that evidence and the positive decision | `ReceiptBindingMismatch`; preserve the receipt and row IDs |
| Duplicate evidence ID | Same `evidenceId` appears with different bytes, kind, status or receipt | Refuse the whole artifact | `DuplicateEvidenceId`; no last-write-wins behavior |
| Changed pins | SDK, runtime, binary, manifest, input, snapshot or applied policy pin differs from the signed receipt | Refuse the affected row and positive decision | `AppliedPinMismatch`; do not recompute a replacement pin |
| Oversized artifact | Artifact exceeds 1 MiB, evidence exceeds 256 references, row count exceeds 7, or ID exceeds 256 UTF-8 bytes | Refuse before unbounded allocation | `BoundExceeded`; no partial verdict is emitted |

## Expected lifecycle behavior

`Incomplete` describes a bounded artifact whose required evidence is absent or unavailable; `Blocked` describes a refusal caused by an unmet authority, trust or binding precondition. `Expired` and `Revoked` are terminal validity states for an otherwise formed artifact. `Refused` is used when the artifact cannot be safely interpreted or authenticated. None of these states may be converted to `Passed` by omission, replay, local hashes, a producer report or a second attempt.

For every refusal, the reader returns a stable reason code, keeps the exact input bytes and records the relevant evidence/row IDs. It must not edit the candidate, reuse a receipt for another attempt, retry a CAS, or attach the artifact to another BIR with a matching digest. A new attempt requires a new immutable artifact and new same-attempt receipts.

## Review boundary and blocker

This is a document-only negative review. No live artifact, trusted key, revocation feed, signed receipt, verifier identity, G1–G5 evidence or COST cohort is present in the workspace, so no case above was executed and no outcome is evidence of a real run. The review remains `Proposed`/`Blocked`; external evidence is `EvidenceUnavailable` and execution is `NotRun`.

The next verifier input is a bounded reader fixture set containing one independently signed same-attempt receipt and controlled mutations for each row above, together with the approved signer/verifier keys and revocation source. The verifier must then confirm each reason code, byte preservation and absence of writer/CAS side effects before any writer readiness discussion.

The intake requirements for that fixture set are maintained in [PQ-17/20 verifier intake checklist](PQ-17-20-verifier-intake-checklist.md). They require a supplied valid/invalid receipt pair, one mutation category per negative case, trusted signer and revocation lookup inputs, and separate expected versus observed refusal codes.

