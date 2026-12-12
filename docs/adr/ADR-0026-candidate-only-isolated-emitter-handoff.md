# ADR-0026 — Candidate-only isolated emitter handoff

**Status:** Proposed for Core Contracts, Core CLI, ToolBridge, HardwareBridge, Deployment/Trust, Independent Verification, and Studio Integration review. No owner approval is recorded. **Date:** 2026-12-12.

## Context

Core's `CSharpHlsProduceCommand.EmitSelectedRootRtl` currently returns `NotRun / CWHLS2105`: a pinned executable identifies tool bytes but does not establish an isolation boundary. Core already contains an additive Linux `PrototypeLinuxRtlCandidateIsolationV2` API in `src/CircuitWeave.ToolBridge/External`; it can emit `CandidateOnly` output under a proposed, hash-pinned profile and a root-owned isolated host. This API is not wired into the Core producer/publisher, and its result is not the strict `CSharpHlsRtlAttemptV1` result. The API is absent from the external universal HardwareBridge repository. HardwareBridge currently has no corresponding CandidateOnly emitter receipt reader or shared contract for this route.

The existing Core runner request binds a run ID and hashes for the request, invocation, source, selected symbol and MLIR, plus an output directory. Its raw receipt records those values, emitter/tool pins, one fixed output file, execution and cleanup details, isolation, profile SHA and provenance gaps. The raw request/receipt does not bind the Csc/project capture, typed intent or companions, selected source path, or explicit host/executor identity. Those bindings must be supplied and checked by the proposed versioned handoff contract; the current receipt must not be treated as establishing them.

This proposal concerns only an explicit Prototype candidate-emission route. It does not change canonical HWIR v0.1, strict legacy validation, Engineering/Qualification, publication authority, or Source→RTL lineage. In particular, it does not unblock GetValue r4: its request/companion probes still refuse `CWHLS1017`, its analyzer/runtime closure is `Incomplete` with `sdkClosureComplete=false`, and no accepted same-run generated-source bytes or trusted signed zero-output attestation exists. The current Core emitter remains `NotRun / CWHLS2105`; historical emitter evidence is not transferred to r4 or a different selected symbol.

## Decision proposed

Add a versioned, type-distinct `CandidateOnly` emitter attempt/result and receipt, for example `circuitweave.csharp-hls-prototype-rtl-attempt/v1`. It must not be cast to, serialized as, or attached as `CSharpHlsRtlAttemptV1`, `HwValidatedDesign`, or a strict/Qualification artifact. The result carries an explicit disposition and requested/effective mode pair; a candidate is produced only when both equal `Prototype` and every bound input and host check succeeds.

The immutable attempt envelope must bind, at minimum:

- run ID, source/project-capture identity and digest, actual Csc-input capture and accepted generator-evidence references;
- exact request bytes/SHA, typed intent and companion bytes/hashes, and the exact Roslyn-owned symbol/signature selected from the bound compilation;
- the input design's discriminant and digest domain, keeping candidate-HWIR bytes, canonical-HWIR bytes, validator digest, MLIR bytes and RTL bytes distinct;
- ToolBridge profile bytes/SHA, emitter and producer identities, host/executor identity, tool/runtime pins, requested/effective mode, and the isolation configuration and resource budget;
- the bounded output inventory (canonical relative path, byte length and SHA-256 for each emitted file), process result, cleanup result, and bounded diagnostics/truncation disposition.

Use the existing isolation-aware ToolBridge API only through a reviewed adapter; do not invoke native tools from Core with a pinned executable alone. Candidate emitter output remains `CandidateOnly` regardless of process exit code. This attempt does not establish independent RTL correctness or signed Source→RTL lineage.

## Ownership and review

These are proposed review roles, not named assignees or approvals:

- **Core Contracts** owns the versioned envelope/readers, digest domains, and refusal vocabulary.
- **Core CLI/producer** owns binding the explicit request, exact capture, typed intent/companions and owned symbol, then preserving the result discriminant and stage statuses.
- **Core ToolBridge API/isolator** owns the existing bounded process execution, cancellation, output collection and workspace cleanup, and would own any additive runner receipt changes. Its current raw receipt is insufficient for the full handoff binding described above.
- **Universal HardwareBridge toolchain custodian** owns review and supply of the exact profile, executable/archive and per-file pins to the versioned readers; HardwareBridge reader/contract implementation is a separate proposed responsibility. Pins are never updated by this ADR.
- **Deployment/Trust** owns the qualified root-owned Linux host, isolation controls, key custody and any host/budget attestation.
- **Independent Verification** owns compatible positive/refusal fixtures and independent RTL checks.
- **Studio Integration** owns later non-WinUI loader compatibility and last-good behavior; it receives only the explicitly typed candidate result and cannot promote it.

Each role reviews the contract boundary it supplies or consumes before implementation. This ADR records no owner consent.

## Ordering and compatibility

1. Review the envelope and refusal semantics. Add byte-identical shared fixtures and versioned read-only Core and HardwareBridge readers for the new handoff receipt first. The same fixtures must be reachable from both projects' supported test/checkouts; an ignored local-only copy is not a shared compatibility fixture. Existing Core project-bundle V2 fixtures exercise a separate read-only bundle consumer and do not establish Core/HardwareBridge parity for the raw runner receipt.
2. Verify compatible Core/HardwareBridge readers, unknown/incompatible-version rejection, and unchanged strict legacy behavior before adding any writer, host or producer call site.
3. Only after reader fixtures, qualified host/profile pins and required owner dispositions exist may a separate additive Core Prototype writer/adapter be proposed for review. Keep it behind an explicit requested mode and effective-mode check.
4. Publisher/Studio consumption is a later step. It must preserve immutable candidate artifacts and replace its active pointer last; refusal or cancellation preserves the latest successful publication.

Existing commands, `CSharpHlsRtlAttemptV1`, canonical HWIR v0.1 bytes/digests, strict validators and existing publication receipts retain their current meanings. `CWHLS1017` remains the strict request/companion refusal when required generated-source evidence is missing. `CWHLS2105 / NotRun` remains the Core RTL result when no qualified isolated emitter is configured. This proposal authorizes no fallback, automatic mode downgrade/promotion, strict-artifact substitution, or inference of lineage from names.

## Required refusal and compatibility checks

The proposed readers and eventual adapter must refuse unknown or duplicate schemas/fields, incompatible versions, requested/effective mode mismatch, stale or mismatched run/request/capture/source/symbol/intent/companion/MLIR/profile digests, missing or ambiguous tool/host/isolation pins, non-root-owned or out-of-scope paths, malformed/duplicate/unbounded output inventory, missing output bytes, and cleanup failure. Timeout, cancellation, non-zero exit, diagnostic truncation, output overflow, stale output or receipt mismatch must not create an accepted candidate or replace last-good. Missing host/runtime evidence remains `EvidenceUnavailable` or `Blocked`; it cannot be converted to `NotRun` success or a pinned-binary fallback. In particular, the raw Core runner receipt alone cannot satisfy capture, intent/companion, source-path or explicit host/executor identity checks.

Required fixtures include: matching Prototype request/effective mode positive; compatible reader pairs over identical bytes; strict legacy positive and `CWHLS1017` refusal unchanged; unknown schema/version and all pin/mode/symbol mismatches; missing isolation/tool/host evidence; timeout/cancel/overflow/truncated diagnostics/stale output/cleanup failures; deterministic repeated receipt bytes where promised; and publisher refusal/cancellation preserving the active manifest and prior files. A positive emitter fixture must independently verify the emitted RTL on the complete intended input domain and include a mutation expected to fail. These fixtures qualify only the pinned candidate slice; they do not establish Qualification, physical implementation, a complete C# profile, or Source→RTL evidence.

## Fail-closed operation and rollback

If the reader, host or profile is absent or not qualified, retain `NotRun / CWHLS2105`. If any binding or execution check refuses, publish no replacement and preserve the previous publication. Do not retry through a less isolated runner, another mode, a historical profile, system binaries or altered pins.

Rollback disables the additive Prototype-emitter capability and removes its future call sites/advertisement. Core returns to `NotRun / CWHLS2105`; strict legacy continues to return its existing results, including `CWHLS1017`. Preserve all immutable attempt receipts and the last-good publication; never rewrite or relabel historical artifacts.

## Retry conditions and current disposition

Implementation review can resume only after the common reader fixtures are available to both Core and HardwareBridge, the supported host and every runtime/tool pin are independently verified, generated-source bytes or an approved same-run signed zero-output observation are available, analyzer/runtime and source-symbol/request bindings are complete, and the applicable owner roles have recorded their dispositions. Then form a fresh run-bound request and validate the additive attempt on exact new inputs.

As of this proposal, GetValue r4 is `CandidateOnly`; its analyzer/runtime closure remains `Incomplete`, strict request creation and companion binding returned `CWHLS1017`, canonical HWIR/RTL/publication/Studio are `NotRun`, and Source→RTL is `Unmapped`. This ADR creates no implementation authorization and changes none of those statuses.
