# PQ-17/20 · final verifier preflight summary

**Status:** `Proposed` / `Blocked`; evidence `EvidenceUnavailable`; execution `NotRun`. This summary records document readiness only and does not issue a verdict or activate authority.

## Preflight conclusion

The transfer-manifest contract is internally aligned for a future bounded verifier intake:

- **Canonical bytes:** manifest and inventory require versioned canonical UTF-8 bytes, exact lengths, SHA-256 digests, duplicate/unknown-field refusal and raw-byte retention.
- **Inventory/reference closure:** every receipt, scope-attempt manifest, mutation parent, key and revocation reference must resolve exactly once; digest or resolution mismatch stops review before parsing.
- **Mutation uniqueness:** each negative case has one unique `mutationId`, one parent and one mutation category; duplicate or multi-mutated attribution refuses the transfer.
- **Trusted references/revocation:** signer, verifier, algorithm, trust root and revocation source are external approved references; missing, stale or unavailable revocation fails closed.
- **Scope/attempt binding:** subject/candidate/manifest/snapshot/input, policy, scope, attempt, invocation, claim and challenge are compared byte-for-byte across manifest, receipts and evidence rows.
- **Refusal vocabulary:** transfer-preflight and reader codes are enumerated before execution, including digest, closure, mutation, revocation, scope, attempt, status, receipt, pin and bound failures.

## Execution gate

All preflight fields remain `Pending` or `NotRun` until an external immutable transfer bundle is supplied. A preflight failure must preserve original bytes and stop before receipt parsing, evidence admission, writer invocation, CAS, retry or cleanup. A preflight pass permits only the bounded reader review; it does not establish qualification or authority.

## Missing external inputs

The workspace has no independently supplied canonical transfer manifest, raw-byte inventory, valid/invalid receipt pair, mutation artifacts, trusted signer/verifier key references, revocation source, or same-attempt subject tuple. No fixtures, signatures, credentials or verdict were fabricated. The next verifier input is the complete externally sourced bundle and its independent inventory digest.

