# PQ-18 · status-resolver owner response form

## Record

- **ID:** `PQ18-STATUS-RESOLVER-OWNER-RESPONSE-20261227-01`
- **Owner:** Governance + Host admission reader. **Accountable owner(s):** ______; **approver:** ______; **independent resolver:** ______.
- **Status:** `Proposed` / `Blocked`; runtime `NotRun`.
- **Authority:** blank owner-response form only. No response, mechanism, authority, assignment, approval, status, receipt or operational evidence is supplied.
- **Revision basis:** Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; HB `9b71dd854d34f220998249558c5d5509a8cdf93c`; Studio `76ffca4459ac417b072cc06288601538a0dad062`.

## Revision note · Proposed

This update addresses [v3 review](../archive/QualificationTrustPlan/PQ-18-resolver-response-v3-review.md): signature coverage, typed outcome domains, signing authority, revocation cross-product, persistence ordering and idempotency preimage remain blank owner decisions.

## Exact inputs and limits

Read [QualificationTrustPlan queue](README.md), [PQ-18 authority phase](02-authority.md#pq-18-ротация-и-отзыв), current [Core/HB](../RepairPlan/handoff-core-hb.md) and [Studio](../RepairPlan/handoff-studio.md) handoffs, [status-resolver contract review](../archive/QualificationTrustPlan/PQ-18-status-resolver-contract-review.md), [status-resolver input contract](PQ-18-status-resolver-input-contract.md), [admission race decision template](PQ-18-admission-race-owner-decision-template.md), and [admission sequence review](../archive/QualificationTrustPlan/PQ-18-admission-control-sequence-review.md). Core HEAD/status, HB HEAD/status, and Studio HEAD/status were checked. Existing local changes were preserved; status cannot establish the complete parallel-chat inventory. WinUI and its graph were not inspected.

This form asks for owner semantics and required proof only. Numeric bounds, strategy, identities, signatures, status sources and outcomes stay blank until supplied by authorized owners. No runtime tests, build, restore or qualification run is part of this form.

## Response controls

Return exact value or explicit “unresolved/refuse to decide” for every row. Attach immutable decision bytes with version/revision, scope and approver evidence when authorized. A blank or Proposed row does not authorize admission. Do not write credential or private key material in the response.

| Decision | Owner response (blank) | Exact supporting evidence / artifact required | Refusal if absent, mismatched or unverifiable |
|---|---|---|---|
| **R1 · resolver authority and trust** | **Resolver service/owner:** ______; **governance authority source:** ______; **trust reference:** ______; **independent verifier:** ______; **outage/conflict owner:** ______ | Versioned governance authority/role record exact bytes, scope, authorized signature/trust path, resolver identity and immutable resolution reference. Name who can issue and who can independently verify assignment status. | No authorized resolver/trust source or no exact resolvable assignment bytes => refuse evidence admission; `Blocked` / `EvidenceUnavailable`. |
| **R2 · status epoch/version monotonicity** | **Epoch/version namespace and issuer:** ______; **scope of version:** ______; **initialization:** ______; **monotonic transition rule:** ______; **supersession/reinstatement:** ______; **replica/recovery behavior:** ______ | Exact status response including assignment revision, role/scope, status epoch/version, causal predecessor or supersession reference, resolver/source signature, and immutable bytes/digest. Provide reader-checkable examples/fixtures for replay, rollback, incomparable and conflicting responses before reader readiness. | Missing, replayed, regressed, incomparable or conflicting version => `EvidenceUnavailable`/`Blocked`; do not infer “current” from wall-clock or local cache. |
| **R3 · trusted freshness limits** | **Trusted time/source:** ______; **timestamp semantics/precision:** ______; **freshness rule/bound:** ______; **cache/replica rule:** ______; **clock uncertainty behavior:** ______; **required check points:** ______ | Signed/authorized status observation with checked-at/source, exact assignment revision/scope/version, applicable freshness-policy reference and response bytes. Define how the reader proves status meets the owner-selected rule at admission and any later transfer check. | Missing policy, stale or uncertain time, unavailable/contradictory status, or response outside owner rule => refuse. No numeric interval is prefilled. |
| **R4 · atomic snapshot / lease / version recheck boundary** | **Selected or rejected candidate:** ______; **mechanism owner:** ______; **linearization point:** ______; **commit binding:** ______; **revocation race behavior:** ______; **evidence resolver:** ______ | Immutable evidence connecting lifecycle read to admission commit: exact assignment/status snapshot or lease/version references, exact artifact bytes/scope, final admission receipt and causal/version relationship. Specify how an intervening status change is detected through commit. | No verifiable status-to-commit binding, changed version, expired/revoked lease or unresolved race => admission result is not positive; refuse and retain `Unknown` if commit outcome is ambiguous. |
| **R5 · revocation precedence** | **Assignment revocation source/owner:** ______; **CA credential revocation source/owner:** ______; **state precedence:** ______; **effective-time/propagation rule:** ______; **pending/historical receipt treatment:** ______ | Verifiable revocation/suspension/compromise event references and current status response tied to exact assignment version, signer/credential, role/scope and admission/transfer context. Define how conflicting sources are resolved and how any superseding/reissue event is authenticated. | Applicable revocation, conflict, unavailable current state or undefined precedence => refuse new admission. Preserve history; do not silently rebind. Retroactive effects remain unresolved until owner decision. |
| **R6 · ambiguous retry/idempotency** | **Request identity/key:** ______; **durable outcome source:** ______; **same-request read-only retry rule:** ______; **ambiguous commit result:** ______; **revocation after initial read:** ______; **receipt replay rule:** ______ | Immutable admission request and result/receipt bind same assignment revision, status version/observation, artifact bytes/digest, scope and original attempt/context where applicable. Name a read-only resolver that can distinguish not-admitted, admitted and unknown without repeating side effects. | Timeout or missing receipt => `Unknown`/`EvidenceUnavailable`; query only the same request if approved. No new attempt, second operational side effect or later assignment may repair the original. |

## Revision note

This revision adds exact response-shape fields for canonical signed projection/digest preimages and artifact join, closed enum transitions, trusted freshness observation, governance-vs-CA revocation precedence, commit atomicity evidence, and exact idempotency-key semantics. All candidate values remain `Proposed`; every owner, identity, mechanism and numeric limit stays blank.

## Response-shape completion · Proposed, unanswered

These additions make the requested response auditable. They do not select a profile or status code. Governance and Host admission reader must return exact values or explicitly mark each item unresolved/refused.

### R7 · canonical bytes, signed projection and artifact join

- **Canonical encoding/profile and version:** ______
- **Exact bytes covered by assignment signature:** ______
- **Fields in signed scope projection (role, subject, artifact kind, resource/context, validity/delegation):** ______
- **Resolver reference resolution and exact length/digest check:** ______
- **Duplicate/unknown/noncanonical field refusal:** ______
- **Recusal/substitution/quorum attachment join:** ______
- **Requested artifact identity:** exact bytes/reference ______; length ______; digest ______; role/scope ______; original invocation/challenge/attempt/generation/context fields if applicable ______
- **Admission receipt join to assignment bytes and artifact bytes:** ______

**Required supporting evidence:** immutable assignment bytes, signature verification input/result, complete signed scope, resolver resolution result, exact requested artifact bytes and a receipt that binds both. An unresolved reference or detached unsigned scope refuses admission.

### R8 · closed status and transition vocabulary

Candidate vocabulary for owner disposition only (not adopted enum): `Effective`, `Superseded`, `Suspended`, `Compromised`, `Revoked`, `Unknown`, `Refused`, `EvidenceUnavailable`. Owners may define a different versioned vocabulary.

- **Selected vocabulary version:** ______
- **Meaning and class for each state (current/terminal/error/refusal):** ______
- **Valid transition table and authorized transition source:** ______
- **Reinstatement/new assignment semantics:** ______
- **Unknown/malformed/unavailable mapping:** ______
- **Authenticated negative decision vs invalid input mapping:** ______

**Required supporting evidence:** versioned transition specification and exact status record with source, assignment revision/scope, status version/causal reference and signature. Unknown state never maps to effective; missing evidence is not an authenticated failed check.

### R9 · signed freshness observation

- **Authorized status observation signer/source:** ______
- **Observation exact bytes/reference and signature coverage:** ______
- **Checked-at field, precision, trusted time source and uncertainty representation:** ______
- **Status epoch/version and assignment scope covered:** ______
- **Freshness policy identifier/version and owner-selected bound:** ______
- **Admission and transfer recheck points:** ______
- **Cache/replica consistency evidence:** ______

**Required supporting evidence:** verifiable signed response over exact assignment version/scope and lifecycle state, with trusted observation-time basis and policy reference. Numeric freshness bound remains blank. Missing signature/source/time or untrusted time refuses; last-known-good is not current by default.

### R10 · distinct authority namespaces and revocation precedence

- **Governance approver/assignment trust authority and resolver:** ______
- **Governance assignment lifecycle/revocation source and issuer:** ______
- **CA credential/signer revocation authority and resolver:** ______
- **Cross-source precedence/conflict rule:** ______
- **Supersession or reissue after prior revocation:** ______
- **Pending, admitted-but-untransferred and historical receipt treatment:** ______

**Required supporting evidence:** independently verifiable authority references and current signed status/revocation observations, each bound to its own namespace, issuer, credential/assignment version, role/scope and admission/transfer context. Do not treat CA credential revocation as governance role status, or vice versa. Any applicable revocation or unresolved authority conflict refuses new admission; historical effects remain an owner decision.

### R11 · atomicity/recheck commit receipt

- **Chosen/rejected strategy or fully specified hybrid:** ______
- **Admission operation and linearization/commit event:** ______
- **Status read/snapshot/lease/version binding through commit:** ______
- **Intervening status/revocation change detection:** ______
- **Receipt producer/store/resolver:** ______
- **Receipt exact canonical bytes, signature authority and scope:** ______
- **Receipt fields binding assignment digest/revision, status observation/version, artifact bytes/digest and final result:** ______

**Required supporting evidence:** immutable receipt or transaction-resolution artifact showing the exact assignment/status result and requested artifact were jointly committed under the selected mechanism. For recheck, evidence proves the version boundary through commit; for lease, proves applicable authority/status at admission; for snapshot, proves serialized authoritative snapshot use. Two reads without a commit boundary do not satisfy this field. No mechanism is preselected.

### R12 · same-request idempotency and ambiguous retry

- **Request/idempotency key construction and scope:** ______
- **Durable outcome resolver and read-only retry operation:** ______
- **Duplicate submission result rule:** ______
- **Timeout before/after commit resolution:** ______
- **Revocation/status change between decision and receipt publication:** ______
- **Receipt replay and assignment revision change behavior:** ______
- **Original evidence attempt identity and immutable artifact binding:** ______

**Required supporting evidence:** resolver can return not-admitted/admitted/unknown for the identical request, assignment revision/status version, artifact bytes and scope, and the admission receipt proves which result committed. A changed request is not a retry. Ambiguous commit remains `Unknown`; no operational side effect is repeated and no later assignment rewrites the original request.

## V3 exact response fields · Proposed, unanswered

These fields answer the v2 review gaps. They do not adopt an enum, signature format, resolver, precedence, mechanism, freshness bound or key scheme. Fill with exact owner text or record “unresolved/refuse to decide.”

### R13 · canonical signed projection, digest preimages and artifact join

- **Canonical record encoding/version and projection ID:** ______
- **Complete ordered list of fields covered by the assignment signature:** ______
- **Exact signed-byte preimage/projection construction:** ______
- **Digest algorithm label and exact preimage/domain for each digest:** ______
- **Resolver-reference immutability and content/length/digest validation rule:** ______
- **Duplicate, unknown, noncanonical and trailing-data treatment:** ______
- **Recusal/delegation attachment join rule and signed coverage:** ______
- **Requested artifact identity and exact join fields:** bytes/ref ______; length ______; digest ______; role/kind ______; resource/scope ______; request/attempt/context binding ______
- **Admission receipt signature projection and join to assignment + artifact:** ______

**Evidence required:** exact canonical decision bytes, signature bytes/reference and verification result; projection test vectors/fixture references; resolved assignment and artifact bytes with lengths/digests; a reader-checkable join proving the signature covers the full scope and selected response. All encoding, algorithm and preimage values remain blank.

### R14 · closed enums and transition matrix

Candidate status vocabulary from the prior draft remains **Proposed only**: `Effective`, `Superseded`, `Suspended`, `Compromised`, `Revoked`, `Unknown`, `Refused`, `EvidenceUnavailable`.

- **Chosen closed vocabulary ID/version (or replacement):** ______
- **State classification and meaning, including current vs historical:** ______
- **Transition rows (from → to → authorized source → required evidence → result):** ______
- **Initial state and valid terminal states:** ______
- **New revision, supersession, reissue and reinstatement rules:** ______
- **Malformed input vs authenticated negative decision vs unavailable resolver mapping:** ______
- **Transition table exact bytes/reference and signature:** ______

**Evidence required:** versioned closed enum/transition table and signed status response identifying the state and transition evidence. Unknown or unlisted state/transition must not map to `Effective`. No transition is approved in this template.

### R15 · trusted signed freshness observation

- **Status response signer/source and distinct authority role:** ______
- **Exact signed response fields, including checked-at, status, assignment version, role/scope and policy reference:** ______
- **Signature projection and digest preimage for status response:** ______
- **Trusted clock/source, timestamp precision, uncertainty and validation evidence:** ______
- **Freshness policy ID/version and owner-selected bound:** ______
- **Cache/replica sequence consistency proof:** ______
- **Admission-time and transfer-time recheck points:** ______

**Evidence required:** immutable signed status observation verifiable against independently established authority; proof that observation time and assignment/status version/scope are covered by signature and freshness policy. Numeric bound and clock source stay blank.

### R16 · cross-source revocation precedence

Fill the matrix with owner-defined precedence and evidence rules. Blank cells mean unresolved.

| Source/state pair | Governance assignment status | CA credential/signer status | Conflict resolver/source | Effective-time / propagation evidence | Result |
|---|---|---|---|---|---|
| Assignment active/effective + credential active | ______ | ______ | ______ | ______ | ______ |
| Assignment revoked/suspended + credential active | ______ | ______ | ______ | ______ | ______ |
| Assignment active/effective + credential revoked | ______ | ______ | ______ | ______ | ______ |
| Conflicting or unavailable sources | ______ | ______ | ______ | ______ | ______ |
| Supersession/reissue after prior revocation | ______ | ______ | ______ | ______ | ______ |

- **Pending, admitted-but-untransferred and historical receipt effect:** ______
- **Who verifies each source authority and any override/supersession signature:** ______

**Evidence required:** separately resolvable governance and CA trust references; exact signed status/revocation bytes and causal/effective-time binding. No source may assert away another source's applicable revocation. No precedence value is selected.

### R17 · commit atomicity evidence

- **Chosen mechanism or explicit unresolved/rejected status:** ______
- **Status read/snapshot/lease/version identifier:** ______
- **Admission commit/linearization event and authoritative source:** ______
- **Proof the checked assignment/status remained applicable through commit:** ______
- **Intervening status/revocation change detection and failure behavior:** ______
- **Receipt persistence ordering relative to commit:** ______
- **Receipt writer/store/resolver and exact signed bytes/scope:** ______
- **Receipt fields joining assignment projection/digest, freshness observation, artifact bytes/digest, recusal record and final result:** ______

**Evidence required:** immutable transaction-resolution artifact showing exact status/assignment and exact requested artifact were bound at the owner-defined commit point. If the receipt cannot say whether the commit occurred, result is ambiguous and not positive. The response must specify what evidence demonstrates atomic snapshot, lease validity or version continuity; mechanism remains unselected here.

### R18 · exact idempotency-key and same-request retry semantics

- **Key grammar/version and canonical input projection:** ______
- **Key preimage fields (assignment revision/status epoch, artifact digest, scope, request/attempt identity):** ______
- **Namespace and collision/duplicate behavior:** ______
- **Durable result lookup source and immutable resolver reference:** ______
- **Concurrent duplicate submission handling:** ______
- **Timeout before commit / after commit / receipt-delivery failure resolution:** ______
- **Revocation after commit but before response and later replay behavior:** ______
- **Retention/recovery rule for resolving the same request:** ______

**Evidence required:** same-request resolver output and admission receipt bound to identical key preimage, assignment/version/status observation, artifact bytes and scope, with enough durable state to distinguish not-admitted, admitted and unknown. A changed input is a different request; it cannot resolve the original. No key shape, retention or retry count is selected.

## V4 typed owner questions · Proposed / unanswered

- **Response version and selected R1–R18 range:** ______; **signed projection identifier/version and exact canonical bytes/preimage:** ______; **attachment join and digest domain:** ______. The signature must bind the response version, complete selected range, scope, unresolved/refused entries and attachments, or an independently verifiable versioned join. Unbound fields cannot authorize admission.
- **Typed outcome domains:** assignment lifecycle enum/version and transitions ______; resolver transport/error enum/version ______; evidence-admission outcome enum/version ______; mappings and unknown-value refusal ______. The candidate vocabulary remains Proposed and is not an approved closed enum.
- **Status-source signing authority:** signer/issuer role and independently resolvable authority ______; exact signed status projection/version and scope ______; trusted observation time and freshness policy reference ______; signer revocation check ______. Missing or untrusted source, time or policy binding refuses admission.
- **Revocation cross-product:** per assignment lifecycle state × CA credential/signer status, define source authority, precedence, effective-time/propagation and reissue rule ______; conflict resolver ______; historical versus pending receipt handling ______. Unknown or conflicting applicable status blocks admission.
- **Receipt persistence ordering:** status read, linearization/commit and receipt persistence causal ordering ______; atomicity proof/source ______; crash-after-commit recovery and durable resolver ______; replay/correction rule ______. An unresolved commit remains `Unknown` and does not authorize a repeated side effect.
- **Idempotency preimage:** key grammar/version, namespace and exact canonical preimage ______; binding to assignment revision, status epoch, complete artifact bytes/digest and scope, and original request/attempt ______; collision/concurrent duplicate handling and authorized same-request lookup ______. Missing or changed binding refuses retry as the original request.

## Proposed mandatory signed set · owner decision pending

The proposed versioned set comprises all R1–R18 rows, all V4 typed owner questions, response version, scope, explicit unanswered/unresolved/refused markers, and all authorized attachments or independently verifiable versioned joins. An omitted or unbound required entry is incomplete and blocks admission; omission is never an implicit exclusion. The owner must define the exact canonical byte projection, attachment inventory and independently verifiable join, signature coverage and version before acceptance. No owner response, signer, authority or trust source is supplied.

**Required-set version:** ______; **canonical byte projection:** ______; **attachment inventory/join:** ______; **authorized approver:** ______.

## Common signed decision and exact binding

The returned decision record must define its canonical byte/version profile, exact scope representation, authorized signature role and independently resolvable trust source. Signature verification covers the precise immutable decision bytes and full assignment scope, including the versioned required-set definition, response form version, every R1–R18 row and every V4 typed owner question, explicit unanswered/unresolved/refused entries, and all authorized attachments or their independently verifiable versioned joins. Resolver responses and admission receipts reference the assignment digest/revision, scope, status version/observation and artifact digest actually checked. Do not infer identity or authority from a digest alone.

**Decision record exact bytes/reference:** ______  
**Length and digest:** ______  
**Version/revision and effective scope:** ______  
**Authorized signature/authority reference:** ______  
**Resolver response artifact/reference:** ______  
**Recusal/substitution record/reference:** ______  
**Admission receipt/reference (if separately defined):** ______

## Response outcome

- **Selected contract revision:** ______
- **Unresolved/refused rows:** ______
- **Owner-signed refusal or decision artifact:** ______
- **Independent resolver/check result:** ______
- **Operational proof status:** `NotRun` unless separately supplied and reviewed.

A completed owner form defines governance inputs only. It does not prove a generation switch, complete inventory, in-flight terminal outcome, lease/session closure, valid lifecycle receipt, ReaderReady state or PQ verdict.

## Commands, evidence, status and blockers

- **Commands/outcome:** read-only `git rev-parse HEAD`, scoped `git status --short`, `Get-Content`, and `rg`; only this new response form is owned. `git diff --check -- docs/roadmap/QualificationTrustPlan/PQ-18-status-resolver-owner-response.md` is the document check. No build, tests, restore or runtime.
- **Evidence links:** queue, phase, handoffs, resolver review/contract, race template and sequence review above. Planning references only; no owner response or signed exact-byte artifact exists in this scope.
- **Limits:** all response fields remain blank; no mechanisms, thresholds, identities, approvals, credentials, pins, provenance, receipts or verdicts were generated.
- **Status:** response `Proposed` / `Blocked`; resolver evidence `EvidenceUnavailable`; operational/runtime `NotRun`.
- **Blocker:** Governance + Host admission reader have not returned authorized decisions or resolver evidence for R1–R6 and common signed bytes/scope.
- **Next pool:** owners return the versioned signed response or explicit refusal, with independently resolvable authority and status source. Reader owners then map the response to admission/refusal behavior. Any same-attempt runtime demonstration remains a separate later gate.
