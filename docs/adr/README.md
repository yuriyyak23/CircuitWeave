# Architecture Decision Records

Each ADR retains its own explicit status and date. A proposed decision is not approved by implementation presence or inclusion in this index. The [current status](../current/STATUS.md) records observed implementation, not automatic ADR approval; [P15 normative gap](../architecture/NORMATIVE_GAP_P15.md) remains open.

For the current bounded captured-project C# HLS route, see the [progress and gaps report](../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md). The route implements candidate production and Studio publication; it does not approve proposed ADRs, qualify general C#, or establish independent RTL verification.

- [ADR-0001: Two authoring modes](ADR-0001.md)
- [ADR-0002: Portable versioned HWIR](ADR-0002.md)
- [ADR-0003: Reactor-inspired mapping](ADR-0003.md)
- [ADR-0004: CIRCT backend CLI-first](ADR-0004.md)
- [ADR-0005: IP provider and independent verification](ADR-0005.md)
- [ADR-0006: CPU porting order](ADR-0006.md)
- [ADR-0007: Manifest-first source of truth](ADR-0007.md)
- [ADR-0008: Attributes are intent](ADR-0008.md)
- [ADR-0009: .NET11 host and C#15 profile](ADR-0009.md)
- [ADR-0010: Exact identity and staleness](ADR-0010.md)
- [ADR-0011: HwComponent structural only](ADR-0011.md)
- [ADR-0012: Independent verification authority](ADR-0012.md)
- [ADR-0013: Optional MLIR.NET and native CIRCT](ADR-0013.md) — proposal; no status change from implementation presence
- [ADR-0014: External IP generators](ADR-0014.md)
- [ADR-0015: CircuitWeave library boundary](ADR-0015.md)

- [ADR-0016: Pinned tool bridge and orchestration](ADR-0016.md)
- [ADR-0017: Dependency-aware pass planning](ADR-0017.md)

Changes that alter source matching, hardware semantics, clock/memory behavior or verification gates require new ADRs and explicit tests.

- [ADR-0018 — Studio interchange and visualization boundary](ADR-0018.md)

- [ADR-0019 — Candidate-only Studio publishing and coordinator handoff](ADR-0019.md)
- [ADR-0020 — Bounded state, memory, and timing admission](ADR-0020-bounded-state-memory-timing-admission.md) — accepted admission boundary; behavioral expansion remains gated
- [ADR-0021 — Immutable combinational ROM lookup](ADR-0021-immutable-combinational-rom-lookup.md) — accepted architectural direction for an isolated v0.2 profile; implementation deferred pending fresh capture and versioned contracts
- [ADR-0022 — Imported MSBuild edge effects in exact capture](ADR-0022-imported-msbuild-edge-effects.md) — proposed; current HardwareBridge imports remain refused
- [ADR-0023 — Validation modes for captured C# HLS](ADR-0023-validation-modes.md) — proposed for Core, HardwareBridge and Studio owner review
- [ADR-0024 — File-scoped source origin and project revision](ADR-0024-file-scoped-source-origin.md) — proposed; current bindings and strict readers are unchanged
- [ADR-0025 — Ordered multi-port scalar source-to-HWIR-to-RTL lineage](ADR-0025-multiport-source-hwir-rtl-lineage.md) — proposed; no schema, reader, writer, signer, or admission change is approved
- [ADR-0026 — Candidate-only isolated emitter handoff](ADR-0026-candidate-only-isolated-emitter-handoff.md) — proposed; no owner approval or emitter/host integration is authorized
- [ADR-0027 — RunPolicy v1 cross-repository fixture distribution and CI](ADR-0027-run-policy-v1-cross-repo-ci-fixtures.md) — proposed; no distribution, remote trigger, workflow, credential, or pin change is authorized
- [ADR-0028 — Same-run Csc analyzerconfig byte capture for U2](ADR-0028-same-run-analyzerconfig-capture.md) — proposed; no writer/host integration, consumption claim, or admission change is authorized
- [ADR-0029 — Bounded multi-result combinational lowering and lineage](ADR-0029-bounded-multi-result-combinational-lineage.md) — proposed; diagnostic-only direction, no multi-result route or downstream admission is authorized
- [ADR-0030 — Bounded 8080 effect-transition semantics for ADC](ADR-0030-8080-bounded-effect-transition.md) — proposed/pending; diagnostic transition-record direction only, no implementation or admission is authorized

## Active research

- [M2 transition semantics study](../implementation/CW_HLS_M2_transition_semantics_study_2026-12-03.md) — research only; no behavioral model or HWIR expansion authorized

[ADR-0031 · Инженерная приёмка и независимая квалификация](ADR-0031-optional-qualification.md) · принято для RepairPlan 22.12.2026. Дополняет ADR-0023 и ADR-0027. Старые wire-контракты сохраняют прежние требования.
