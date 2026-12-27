# PQ-10 · G2 observer coverage contract v1

**ID:** `PQ-10-observer-coverage-v1`  
**Status:** `Proposed` / `Blocked` / `EvidenceUnavailable`  
**Owner:** HB governance + named independent observer; Core is the reader and cross-check owner.  
**Scope:** one original compiler invocation and one Host attempt. This reader-first contract grants no observer authority, no G1/G2 pass, no provenance and no publication capability.

## Required identity and ordering

Every record carries `schema`, `eventId`, `ordinal`, `observedAtUtc`, `invocationId`, `challengeId`, `attemptId`, `processKey`, and approved `sdkRootSha256`, `hbSha256`, `coreSha256`, `runtimeSha256`, and `compilerInputSha256`. `processKey` is an observer-issued stable identity containing PID, process creation time and parent/job identity; PID alone is never sufficient. The observer retains the deployment/controller tuple ID and observer adapter identity/version.

The ordered digest is SHA-256 over canonical UTF-8 JSON records in ascending `ordinal`, with no whitespace and deterministic property order. Each record includes `previousDigest`; the first record uses the approved empty digest. The final receipt includes event count, first/last ordinal, ordered digest, raw byte length, raw SHA-256, `closed=true`, and observer adapter/version. A digest over producer output, a sorted set, or a second run is not an ordered observer digest.

## G2 event classes

The following classes are required when the underlying operation exposes them. `observable` means the adapter has a direct, independently controlled observation point; a producer-reported row is not independent evidence.

| Class | Required event details | Coverage rule |
|---|---|---|
| `process.lifecycle` | evaluator/Csc process keys, create/start/exit, parent/job/LPAC identity, start and end times | Start precedes every child event; exit and containment closure precede receipt close. |
| `resolver.environment` | resolver identity/version, SDK/root, environment allow-list digest, path and resolver decisions | Record every resolved compiler/runtime dependency and refusal; missing decisions are a gap. |
| `input.read` | ordinal, logical role, exact path identity, byte length, raw SHA-256, and read outcome | Covers source, project, config, reference, analyzer and generated-input reads used by the attempt. |
| `analyzer.load` | analyzer identity, load path, assembly SHA-256, load result and process key | A compiler diagnostic row alone is insufficient. |
| `generated.output` | generator identity, output path/role, exact length/SHA-256 and completion outcome | Empty output is an event with length zero; absence is not empty output. |
| `callback.visit` | callback family, target identity, `phase` (`Enter`/`Return`), arguments/result digest where allowed, and process key | Empty visits are explicit `visitCount=0` for an observed target. No timing inference. |
| `cache.reuse` | cache/table/node/entry identity, lookup, hit/miss, reuse source and process key | A hit identifies the exact reused identity; unexplained hit/miss is unavailable. |
| `trace.control` | observer start/stop, adapter health, sequence checkpoints, backpressure, loss counters, closure and refusal | Controls are part of the ordered stream and cannot be supplied after closure. |

## Explicitly unavailable events

The adapter emits an `unavailable` control record with a stable reason for any required event it cannot observe: private Roslyn callback entry/return, callback arguments or result, resolver decision, environment read, analyzer load, generated-output bytes, cache identity, process creation/containment, or a lost source read. Allowed reason codes are `api-unavailable`, `adapter-not-loaded`, `permission-denied`, `unsupported-runtime`, `source-not-exposed`, `process-key-unavailable`, `budget-exhausted`, and `observer-fault`. The record names the class, affected identity/range, and whether the gap is bounded or makes closure impossible.

`EvidenceUnavailable` is never `Passed`. Timing, an empty diagnostic list, compiler-reported callbacks, a producer claim, a local hash, or a second invocation cannot fill an unavailable event.

## Proposed limits (require owner approval before activation)

These are contract bounds, not evidence that the limits were exercised: maximum 1,000,000 events; maximum 64 MiB raw trace bytes; maximum 1 MiB per event; maximum 8,192 process keys; maximum 65,536 input/output records; maximum 16,384 analyzer loads; maximum 1,024 callback families; and maximum 256 MiB aggregate referenced artifact bytes. The adapter refuses before allocation when a bound is exceeded. The approved G1 tuple may tighten these limits; it may not widen them without a new contract version and digest.

## Loss, gap and closure semantics

Ordinals are contiguous from zero. A dropped record, duplicate ordinal, reorder, counter mismatch, sequence overflow, truncated raw stream, unclosed process, late observer start, or event after `closed` is a `gap` and makes the original attempt `EvidenceUnavailable`. `lossCount=0` is required for a complete G2 trace; a non-zero loss counter is not repaired by a later snapshot. Backpressure must preserve the event or emit a loss control record before continuing; silent dropping is refusal. The observer closes only after all child processes exit and the final digest/length/SHA is independently written. Crash or lease expiry leaves closure unconfirmed and is refusal.

## Refusal rules

Refuse G2 cross-check when the G1 tuple, independent expected pins, observer adapter/version, process keys, or same-attempt trace is absent; when any identity/pin differs; when invocation/challenge/attempt or compiler input does not match; when the observer starts after evaluator/Csc; when PID reuse or parent/job ambiguity exists; when any required class is unavailable; only a pre-approved out-of-scope class may be excluded; when there is a gap, loss, duplicate/reordered ordinal, truncated/unsigned receipt, digest mismatch, or unconfirmed closure; or when the trace comes from another attempt or a second run. Core retains the refusal and exact missing reason; it must not synthesize events or upgrade producer claims.

## Activation gate and current blocker

Activation requires an approved G1 deployment/controller tuple, independently issued expected pins, a named observer deployment, a source-pinned HB adapter compatible with this schema, and one live trace bound to the exact invocation/challenge/attempt and compiler input. None is present in the reviewed workspace. Therefore this contract remains `Proposed`/`Blocked`/`EvidenceUnavailable`; no live trace, build, runtime, test, restore, writer activation or G2 verdict was performed.

## v1.1 alignment appendix · PQ-09 cross-check

This appendix tightens v1 wording against [PQ-09-capture-checklist.md](PQ-09-capture-checklist.md) and does not activate the contract.

### Canonical ordered digest

The canonicalization profile is part of the schema identity. For v1, each record is UTF-8 JSON with lexicographically sorted property names at every object depth, arrays retained in capture order, no insignificant whitespace, no duplicate property names, and shortest round-trip JSON number forms. Strings use the JSON escaping emitted by the approved canonicalizer. The digest input is `recordBytes || LF` for each record in ascending ordinal; `previousDigest` is the lowercase hexadecimal SHA-256 of the preceding digest, and the first record uses the schema's fixed zero digest. The receipt repeats the canonicalization profile, first/last ordinal, event count, raw trace length and raw trace SHA-256. A digest over normalized producer output, event IDs sorted independently of ordinal, or a recomputed second attempt is not equivalent.

### Limits and refusal before allocation

The `65,536 input/output records` bound is two independent bounds: at most 65,536 `input.read` records and at most 65,536 `generated.output` records. The 1 MiB event cap applies to encoded canonical event bytes before buffering; the 64 MiB cap applies to the complete raw ordered stream. The adapter also refuses before allocation when process keys, analyzer loads, callback-family identities, aggregate referenced artifact bytes, or receipt bytes exceed the v1 limits. A counter overflow, arithmetic overflow while summing lengths, or unknown numeric encoding is a refusal, not truncation.

### Unavailable versus out-of-scope

`EvidenceUnavailable` is emitted when a class required by the approved coverage profile cannot be observed, including every unavailable reason listed in v1. An event class may be `out-of-scope` only when the approved coverage profile excludes it before the attempt, names the reason and owner, and binds that exclusion to the G1 tuple and observer configuration. Discovering that a class is unavailable during capture cannot retroactively make it out-of-scope; it remains `EvidenceUnavailable` and cannot produce a G2 pass.

### Receipt and closure authentication

The final receipt is an observer-signed, bounded record containing the ordered digest, raw length/SHA-256, closure state, loss/gap counters, G1 tuple ID, invocation/challenge/attempt IDs, adapter version, observer deployment key ID and signature algorithm. The signature covers the canonical receipt bytes and is checked independently of producer output. Missing, stale, unverifiable or post-closure signatures are refusal. A locally computed digest or unsigned file can preserve diagnostic evidence, but it cannot close a G2 trace.

### Cross-check result vocabulary

Core records each covered class as `Matched`, `Missing`, `Unavailable`, `OutOfScope` or `Mismatched`, with the source ordinal/range and reason. `Missing`, `Unavailable` or `Mismatched` on a required class, any gap/loss, or any failed identity/receipt check yields `EvidenceUnavailable`/refusal. `OutOfScope` is admissible only for a pre-approved exclusion and never upgrades a missing required class. No aggregate `Passed` result is produced unless every required class is `Matched`, all approved exclusions are explicit, loss is zero, closure is authenticated and all same-attempt pins agree.

