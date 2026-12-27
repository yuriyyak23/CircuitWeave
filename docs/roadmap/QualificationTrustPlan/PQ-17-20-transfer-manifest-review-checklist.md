# PQ-17/20 · verifier transfer-manifest review checklist

**Status:** `Proposed` / `Blocked`. Reader preflight checklist only; no fixture, signature, verdict or authority is created.

## Review order and fail-before-execution rule

The verifier must complete this order against immutable supplied bytes. Any failed item stops review before receipt parsing, evidence admission, writer invocation, CAS, retry or cleanup. The failed item receives a stable refusal code and the original bytes remain retained.

1. **Canonical manifest:** verify schema/version, UTF-8 canonical bytes, property order, duplicate/unknown-field rejection, exact manifest length and `manifestDigest`.
2. **Inventory digest:** recompute the canonical inventory digest from the raw-byte rows and compare it with the manifest. Recheck every item length and SHA-256 without replacing bytes.
3. **Reference closure:** ensure every valid/invalid receipt, scope-attempt manifest, key reference, revocation reference and mutation parent resolves to exactly one inventory item or approved external reference.
4. **Mutation uniqueness:** require unique `mutationId` and one mutation category per negative case. Reject missing parents, duplicate IDs, multi-mutation attribution or locally regenerated invalid receipts.
5. **Trusted references:** resolve verifier, signer, algorithm and trust root through the approved key set. Self-declared or absent keys fail closed.
6. **Revocation lookup:** verify lookup source, record digest, lookup time and freshness bound. Unavailable or stale revocation state is a refusal, never `Passed`.
7. **Scope/attempt binding:** compare the complete tuple byte-for-byte across manifest, receipts and evidence rows: subject/candidate/manifest/snapshot/input digests, policy/scope digests, attempt, invocation, claim and challenge.
8. **Expected refusal table:** confirm every negative case has an expected code before any reader execution. `observedCode` remains `NotRun` until an approved execution exists.

## Review record

```text
reviewId: <external UUID>
manifestId: <external UUID>
manifestDigest: <external SHA-256>
inventoryDigest: <external SHA-256>
canonicalization: Pending
inventory: Pending
referenceClosure: Pending
mutationUniqueness: Pending
trustedKeys: Pending
revocationLookup: NotRun
scopeAttemptBinding: Pending
expectedRefusals: Pending
executionStarted: false
status: Blocked
refusalCode: <assigned only after supplied review>
```

## Refusal codes

| Failed preflight | Code | Execution permission |
|---|---|---|
| Non-canonical or duplicate manifest fields | `NonCanonicalBytes` / `UnknownOrDuplicateField` | Stop |
| Manifest and inventory digest differ | `InventoryDigestMismatch` | Stop |
| Missing or multiply resolved reference | `ReferenceClosureFailure` | Stop |
| Duplicate or multi-mutated case | `MutationIdDuplicate` / `MutationAttributionInvalid` | Stop |
| Missing/untrusted key or trust root | `UntrustedSigner` | Stop |
| Missing, stale or unavailable revocation lookup | `RevocationUnavailable` / `RevocationStale` | Stop |
| Scope, policy, subject or attempt tuple differs | `ScopeBindingMismatch` / `SameAttemptMismatch` | Stop |
| Expected refusal code absent or unknown | `ExpectedCodeMissing` / `UnknownReasonCode` | Stop |

These codes describe the transfer review, not a qualification verdict. A preflight pass permits only the bounded reader review specified by the intake checklist; it does not activate a writer or grant authority.

## Current blocker

No externally supplied transfer manifest, canonical inventory, receipt pair, mutation artifacts, trusted key set, revocation source or same-attempt tuple is available. Therefore this checklist is `Proposed`/`Blocked`, evidence is `EvidenceUnavailable`, and execution is `NotRun`.

