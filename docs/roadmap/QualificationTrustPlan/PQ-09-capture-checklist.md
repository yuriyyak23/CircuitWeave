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

## 2026-12-27 · reader-first capture worksheet refresh · `PQ-09-CAPTURE-REFRESH-v1`

**Owner:** HB observer governance with Core verifier; Deployment/controller supplies G1, independent observer owns capture/receipt. **Status:** `Proposed`; live capture `Blocked` / `EvidenceUnavailable`; G1 and G2 `NotRun`. This refresh is a one-attempt worksheet, not capture evidence.

**Revision basis:** Core HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB HEAD `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio HEAD `76ffca4459ac417b072cc06288601538a0dad062` from handoff. Core has other local edits and several concurrent untracked QualificationTrustPlan reviews; HB showed no local changes. Preserve them. Exact design inputs: [PQ-10 contract](PQ-10-observer-contract.md), [PQ-09/10 reader recheck](../archive/QualificationTrustPlan/PQ-09-10-reader-recheck.md), [phase 03](03-deployment-capture.md), and existing Core `Execution`, `KernelTrace`, `CompilerWitness` readers. No source was edited.

### One-attempt worksheet

| Capture item | Record exact observer-owned evidence | Refuse when |
|---|---|---|
| G1/scope | Tuple ID, exact bytes/length/SHA, protected revision, SDK/root, HB/Core/runtime pins, allowed paths, principals, signer, lease/expiry; separate expected pins with audience, nonce, invocation/challenge/attempt, request/snapshot | Missing/unsigned/stale/revoked tuple, producer-only pin, replayed nonce or any mismatch before observer start |
| Process identity | Evaluator and Csc process keys; PID + creation time; parent/job/LPAC; every child lineage; start/end; source namespace | PID-only identity, missing key/time, PID reuse ambiguity, untracked child, parent cycle, event outside lifetime |
| Observer boundary | Observer start timestamp before evaluator/Csc creation; stop after evaluator/compiler/all descendants terminate; lease status at close | Late/ambiguous start, missing stop, live/unaccounted child, expired/revoked lease or post-close event |
| Resolver/environment | Resolver identity/version, SDK/root, environment allow-list digest and each resolution/read/refusal | Missing required decision/read or identity not bound to G1 and attempt |
| Inputs/reads | Exact compiler request, policy/design set, source/config/reference/analyzer/generated-input role, path, length/SHA, read outcome; images, negative probes, Update/Remove, signed package loads/responses | Missing required read, length/SHA mismatch, unexplained probe or event without process/attempt binding |
| Analyzer/generator | Analyzer identity/version/load path/SHA/result; consumed inputs; generated-output identity/path/length/SHA, including explicit zero output; callback Enter/Return and cache identity/reuse | Compiler-reported-only claims, absent result where required, unexplained empty list, unavailable required class or mismatch |
| Loss/order | Per-source sequence and loss/gap counters; backpressure and unavailable declarations; proposed global ordinal/digest fields only if an owner-approved schema exists | Missing counter, nonzero loss, gap, duplicate/reorder, truncation or unresolved schema/order. Existing per-process digest is not a global digest. |
| Closure/receipt | First/last ordinal, event count, ordered digest, raw length/SHA, all process termination and loss state; observer signature/key ID/algorithm and revocation lookup bound to G1 and same attempt | Unsigned/stale/revoked/unverifiable signature, count/length/digest mismatch, unresolved loss, incomplete termination or wrong attempt |

### Limits and unavailable inputs

The PQ-10 draft limits are proposals only: 1,000,000 events, 64 MiB total trace, 1 MiB/event, 8,192 process keys, 65,536 input reads and 65,536 generated outputs, 16,384 analyzer loads, 1,024 callback families, 256 MiB referenced artifacts and 64 KiB receipt. Owners must approve exact wire limits and parser allocation behavior before activation; no capture used or validated them here.

Unavailable external inputs remain: approved G1 deployment/controller tuple and independent pins; named observer deployment and source-pinned adapter/version/config; observer key custody and current revocation source; independent ExpectedContext issuer; owner-approved global framing/order/digest schema and fixtures; one original-attempt trace and signed closure receipt. Unobservable required callbacks, cache identities or reads must be declared `EvidenceUnavailable`; timing, empty output, producer reports, local hashes or a second attempt cannot fill them. Only a pre-approved exclusion bound to G1 may be `OutOfScope`.

### Commands, evidence and next pool

Read-only commands: `git rev-parse HEAD`, scoped `git status --short`, `Get-Content` for queue/phase/checklist/handoffs and `rg`/source reads for Core readers. No build, test, restore, qualification runtime or WinUI/graph access. Evidence links above are design/source references only; no live evidence exists. Next: Deployment/controller supplies approved G1 tuple/pins; HB governance and independent observer resolve coverage/limits/key custody and source-pinned adapter; Core freezes a reader contract and reviews owner-provided byte/refusal fixtures; only after ReaderReady may one original-attempt capture and cross-check be considered. PQ-09 and PQ-10 remain separate from any G1/G2 verdict.

## 2026-12-27 · crosswalk gap proposal · `PQ-09-CONTROL-CLOSURE-PROPOSAL-v1`

**Owner:** independent observer + HB governance define capture fields; Core verifier reviews mapping; Deployment/Host owns G1 scope and process-tree evidence. **Revision basis:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062` from handoff. **Exact inputs:** this checklist and refresh, [PQ-09/10 capture crosswalk](PQ-09-10-capture-crosswalk.md), [PQ-10 observer contract](PQ-10-observer-contract.md), phase 03 and Core reader recheck. Existing changes preserved. This section proposes fields/checks only; bounds and wire remain for owner approval.

### Proposed global ordering fields

For each event, owners should decide whether the record carries `globalOrdinal`, `sourceId`, `sourceSequence`, `eventClass`, `attemptId`, `observedAtUtc`, and an optional process reference. Acceptance review must verify ordinals are assigned once at a named merge point, begin at the owner-selected origin, remain contiguous, and bind source sequences without timestamp-only reconstruction. Duplicate, missing, reordered, overflowed or post-closure ordinals and unresolved cross-source ties must refuse the attempt. The exact framing, ordinal width, merge rule, digest recurrence and bounds remain unresolved; the PQ-10 draft values are not approved limits.

### Proposed control-event identity

Owners should define an explicit control-event source identity (for example an observer/collector identity from the approved deployment profile) and specify when `processRef` is absent versus required. `observer.start`, `observer.stop`, health, backpressure, loss, gap, unavailable and closure records must bind to the same G1 tuple and invocation/challenge/attempt. Do not assign a fabricated PID to a control record. Refuse an unknown control source, a process-bound event without a valid process reference, or a control record whose scope cannot be joined to the original attempt.

### Proposed child-process closure evidence

Before closure, record the registered process inventory and the observer source's completion status for each evaluator/compiler/descendant key: observed start, parent/job/containment relation, observed exit, and whether event collection remained healthy through exit. Closure should bind inventory count/digest, final global/source sequence positions, per-source loss/gap counters, unavailable declarations, observer stop time, lease status, raw trace length/SHA and ordered digest to the same attempt. If collection loss could hide a descendant or its exit, closure is unconfirmed and the attempt remains `EvidenceUnavailable`; a signed receipt does not fill the missing process observation. Refuse late start, untracked child, missing exit, nonzero/missing counter, post-close event, expired lease or any digest/signature mismatch.

### Status and boundary

These proposals close checklist documentation gaps identified by the crosswalk. They do not select a canonical wire, limits, or digest algorithm; they are not implemented or owner-approved. No live capture, G1, G2, adapter, signature or fixture exists. Checklist remains `Proposed`; capture `Blocked` / `EvidenceUnavailable`; G1/G2 `NotRun`.

**Commands/outcome:** read-only `git rev-parse`, scoped `git status --short`, and `Get-Content` of queue/checklist/crosswalk/contract/phase/handoffs; only this checklist was edited. No build, test, restore, runtime, WinUI or graph command. **Evidence:** design cross-reference above, not live evidence. **Blockers/next pool:** owners must decide global order/framing/digest, control identity, closure proof and limits, then provide approved G1 tuple/pins and independent fixtures; Core reviews reader before any capture.
