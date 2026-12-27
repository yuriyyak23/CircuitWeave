# PQ-09 · G2 capture checklist

- **ID:** PQ-09
- **Owner:** HB observer governance with Core verifier
- **Revision basis:** CircuitWeave-main `fb14dc894e8575fa357df9a5c48bbfc1c842d126`; HybridCPU Compilers `add92ff373951a41771e220d9dcc04cf1c284b41`; Studio Integration reference `5f5e585dc2e4df16150e2b675903fc32a79ad961` from the current Studio handoff. Local changes were present in the two RepairPlan repositories at review time.
- **Status:** `Proposed` checklist, `Blocked` for live capture, `EvidenceUnavailable` until an approved observer and same-attempt trace exist.

This checklist is a reader-first preparation artifact. It grants no observer authority, no G2 pass, and no qualification verdict. It must be used for one invocation and one attempt only. Producer claims, local hashes, BuildConfirmed, Integrated, CandidateOnly and ordinary Local admission cannot satisfy any unchecked item.

## Required attempt inputs

Record exact bytes, length and SHA-256 for each available input, together with owner, role, source, scope, revision and correlation.

1. Approved G1 deployment/controller tuple, including protected revision, exact SDK/root, HB/Core binaries, runtime, allowed paths, principals, signer, lease and expiry.
2. Independent expected pins delivered separately from producer documents. Include invocation/challenge, audience, nonce, attempt, request and snapshot identity.
3. Observer adapter identity and version, observer deployment identity, process-collection method and signed configuration.
4. Exact compiler request, policy/design set, source and generated-input digests, resolver configuration and environment allowlist.
5. Process keys for evaluator and Csc, Job/LPAC containment, PID and creation time, child-process lineage, start and stop timestamps.
6. Resolver and environment reads, file/image reads, negative probes, Update/Remove activity, signed package loads and response bytes.
7. Analyzer load identities and versions, consumed inputs, generated output, empty visits, Enter/Return events, and CachedNode/Table/Entry reuse with ordered event sequence.
8. Closure records, loss/gap accounting, unavailable-event declarations, observer digest and signed receipt bound to the same attempt.

## Capture procedure

- Establish the approved lease and verify independent pins before the evaluator starts.
- Start observation before evaluator and Csc creation. Register process keys and the expected invocation/challenge/attempt tuple.
- Capture all listed event classes in one bounded interval. Preserve raw records and their order. Do not synthesize events for unavailable APIs.
- Close the trace after evaluator, compiler and child processes terminate. Recheck lease, expiry, process identity and attempt binding.
- Hash the ordered raw trace and store the receipt with exact byte length and digest. Keep producer output and observer output in separate evidence namespaces.
- Run Core cross-check against the original attempt only. Record each matched, missing, unavailable and out-of-scope event.

## Refusal rules and limits

Refuse the capture as G2 evidence for any late observer start, PID reuse, missing process key, expired or revoked lease, changed SDK/root/binary pin, request or attempt mismatch, duplicate or replayed nonce, unordered or truncated trace, unexplained gap, unsigned receipt, or missing independent expected pin. An unavailable event is `EvidenceUnavailable`, never `Passed`. A second run cannot repair a missing event in the original attempt. Capture limits and event coverage must be approved and versioned before activation. No older signed v4 record may be filled with invented events.

## Evidence links

- [QualificationTrustPlan queue](README.md)
- [Authority and PQ-18 requirements](02-authority.md)
- [Deployment and capture phase](03-deployment-capture.md)
- [Protected Host receipt requirements](04-protected-host.md)
- [Current Core/HB handoff](../RepairPlan/handoff-core-hb.md)
- [Current Studio handoff](../RepairPlan/handoff-studio.md)

## Outcome

No approved G1 tuple, independent expected pins, observer adapter/version or same-attempt trace is present in the reviewed workspace. Therefore PQ-09 remains `Blocked`/`EvidenceUnavailable`; runtime, Native and Race qualification are `NotRun`. The next actionable dependency is HB governance and the independent observer supplying the approved tuple, versioned coverage/limits and one trace. Only then can Core register the reader contract and evaluate a live G2 attempt.
