# PQ-17/20 · external verifier-input register

**Status:** `Proposed` / `Blocked`; all entries `Missing` or `Pending`. This register names required external inputs only. It does not create fixtures, signatures, credentials or a verdict.

| Input ID | Required external input | Required identity/pins | State | Blocker |
|---|---|---|---|---|
| VI-01 | Canonical transfer manifest | manifest version, canonicalization rules, canonical bytes, length, manifest SHA-256, inventoryDigest | `Missing` | No supplied manifest |
| VI-02 | Immutable raw-byte inventory | read-only original bytes, item IDs, roles, lengths, SHA-256, source owners | `Missing` | No supplied inventory |
| VI-03 | Reference-closure map | receipt, scope, mutation, key and revocation references | `Missing` | No resolved external references |
| VI-04 | Valid receipt | signer, complete subject/policy/scope/attempt tuple, applied pins | `Missing` | No signed same-attempt receipt |
| VI-05 | Invalid receipt pair | parent digest, one mutation ID/category, mutated digest | `Missing` | No controlled negative artifact |
| VI-06 | Mutation set | unique IDs, one category per case, expected refusal code | `Missing` | No mutation artifacts |
| VI-07 | Trusted key set | verifier/signer IDs, key IDs, algorithm, trust root | `Missing` | No approved key references |
| VI-08 | Revocation lookup | source, record digest, lookup time, freshness bound, fail-closed unavailable/stale behavior | `Missing` | No revocation source |
| VI-09 | Scope/attempt tuple | subject/candidate/manifest/snapshot/input, policy/scope, attempt/invocation/claim/challenge | `Missing` | No same-attempt subject |
| VI-10 | Refusal vocabulary | expected transfer and reader reason codes | `Pending` | Defined documentally; no fixture mapping |

## Intake gate

The verifier may begin only after VI-01 through VI-09 are supplied, hashed and cross-bound. Any missing, stale, unresolved or mismatched input returns `Blocked`/`EvidenceUnavailable` before receipt parsing or writer/CAS activity. VI-10 must be recorded before each negative case; observed results remain `NotRun` until an approved execution.

## Expected refusal codes

The register uses the documented vocabulary: `NonCanonicalBytes`, `UnknownOrDuplicateField`, `InventoryDigestMismatch`, `ReferenceClosureFailure`, `MutationIdDuplicate`, `MutationAttributionInvalid`, `UntrustedSigner`, `RevocationUnavailable`, `RevocationStale`, `ScopeBindingMismatch`, `SameAttemptMismatch`, `ExpectedCodeMissing`, `UnknownReasonCode`, `MissingRequiredEvidence`, `IncompleteRequiredRow`, `ScopeExpired`, `SignerExpired`, `SignerRevoked`, `VerifierRevoked`, `NonceReplay`, `UnknownStatus`, `ReceiptBindingMismatch`, `AppliedPinMismatch` and `BoundExceeded`.

No register entry is evidence of qualification. The next verifier input is the complete independently sourced VI-01–VI-09 bundle with immutable raw-byte inventory and valid/invalid receipt pair.

