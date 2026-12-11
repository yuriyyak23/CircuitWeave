# C# HLS semantic architecture — phased design proposals

**Status: Proposed architecture, 2026-11-29.** This package elaborates M1–M7, M10–M12 of the [external review modernization roadmap](../circuitweave/EXTERNAL_REVIEW_MODERNIZATION_2026-11-29.md). It is not a wire specification, an approved ADR, or a statement of implemented capability. Each phase must be reviewed and accepted by its contract owner before dependent implementation. The term phase below is a delivery dependency, not a replacement for the eight Studio stages, P0–P10 or CW-INT packages.

**Decision checkpoint · 2026-12-04:** ADR-0020 is accepted and bounds state/memory/timing admission. ADR-0021 accepts only a future immutable combinational-ROM direction; its implementation and HWIR v0.2 gates are not approved. ADR-0022 remains proposed. Canonical HWIR v0.1 is unchanged. At that checkpoint the retained replay and GetLow proof attachment were limited to their own inputs. The fresh 8080 diagnostics and Prototype evidence now have separate run identities in [Core STATUS](../../current/STATUS.md). The [ADR index](../../adr/README.md) records current review status.

## Why this work is necessary

The two external reviews (28 and 29 November 2026) identify the same structural risk: translating Roslyn operations directly into a fixed register/mux graph loses the freedom to choose time, memory and resources. KiwiC illustrates the value of separating computation from scheduling; Quokka illustrates explicit state and deterministic hierarchy; Hastlayer illustrates differential execution and optional accelerator integration. Adopt the ideas, not a second frontend, DSL, CLR runtime or device ABI. A successful capture or RTL candidate does not establish general HLS.

Baseline inspected: Core [1bf132527e10](https://github.com/yuriyyak23/CircuitWeave/commit/1bf132527e10d2fb44cf13350d608f4b713cc8ea), Studio [3514f8df3895](https://github.com/yuriyyak23/CircuitWeave.Studio/commit/3514f8df3895487a19c0a46e8580d31e9bbcc334), on 2026-11-29. This is a historical design baseline, not the current repository revision. Existing bounded scalar frontend, canonical HWIR and CIRCT candidate emission are assets, not replacement targets. See [current status](../../current/STATUS.md), [producer contract](../../csharp-hls-producer.md), [HLS progress and gaps](../../implementation/CW_HLS_Progress_and_Gaps_2026-11-29.md) and [Whitebook](../../whitebook/README.md). Whitebook is an adaptation with original-source parity unverified.

The December 11 external architecture review adds a migration criterion to these phases. A new combination of admitted operations should compile through the same production entry point with the frontend revision frozen. See the [review traceability](../unified-refactoring/05_TRACEABILITY.md#внешний-архитектурный-обзор-2026-12-11) for proposed gates and owners.

## Target architecture

    Captured C# project + exact external intent + bindings
                       |
              Roslyn admission and closure
                       |
              Behavioral IR (typed CFG/SSA/effects)
                       |
           temporal/memory contracts + dependence graph
                       |
            schedule + allocation + resource binding
                       |
              Scheduled representation
                       |
         structural elaboration + canonical HWIR validation
                       |
              CIRCT hw / comb / seq → RTL
                       |
          independent equivalence and target-specific flow

    Trusted explicit component DSL → structural elaboration ──┘

Independent Golden execution feeds verification at every appropriate boundary. The canonical public structural contract remains HWIR; internal levels are logical boundaries, not mandatory new assemblies or public wire formats. Explicit structural design need not take a fictitious behavioral scheduling path. Alternative static/dynamic CIRCT flows must converge on a checkable structural contract or obtain a separately reviewed boundary decision; they cannot silently bypass canonical identity and validation.

## Phases and ownership

| Phase | Proposed decisions | Dependencies | Existing work packages |
|---|---|---|---|
| [00 — Architecture baseline](00_Architecture_and_Decisions.md) | Responsibility, intent, compatibility, ADR lifecycle | existing capture/authority | M0–M2/M5, CW-INT-04/05/06 |
| [01 — Behavioral IR](01_Behavioral_IR.md) | Typed CFG/SSA, effects, bounded language profiles | 00 | M1/M2, CW-INT-06 |
| [02 — Execution and temporal semantics](02_Execution_and_Temporal_Semantics.md) | State, clocks, commit, execution modes, channels | 00; 01 interfaces | M3/M5/M12, CW-INT-13 |
| [03 — Memory and alias model](03_Memory_and_Alias_Model.md) | Bounded regions, effects, ports, banking | 01, 02 contracts | M4/M5, CW-INT-06/13 |
| [04 — Scheduling and resource binding](04_Scheduling_and_Allocation.md) | Dependences, static/modulo scheduling, dynamic control, allocation | 01–03 | M3/M10, CW-INT-07/13 |
| [05 — Structural HWIR and CIRCT](05_Structural_HWIR_and_CIRCT.md) | Materialization, backend seams, migration and Design Set | 02–04 | M2/M8, CW-INT-08/09/14 |
| [06 — Independent execution and proof](06_Execution_Providers_and_Verification.md) | Reference semantics, comparisons, evidence | 00 onward; per-slice gates | M6/M7/M12, CW-INT-10/11/12 |
| [07 — Delivery, DSE and acceptance](07_Delivery_and_Acceptance.md) | Slices, benchmarks, cache, UI, decisions | parallel with 01–06 | M7–M14, CW-INT-06–16 |
| [Research references](REFERENCES.md) | Upstream rationale, adoption limits, source anchors | all | M13/M14 |

Phases 01–03 can be specified in parallel against reviewed common types and effects. Verification fixtures begin before implementation, not after backend completion. The first vertical slice is pure scalar compatibility; next bounded CFG, then explicit single-clock state and static scheduling, then memory and pipelines. Elastic channels and additional clock domains require separate admission.

## Acceptance rule

The review of a document does not promote any artifact. Existing P02/P06 evidence authority, CW-INT gates, immutable publications, exact capture and fail-closed semantics remain in force. No claim that the entire C# runtime, HybridCPU or arbitrary ASIC/FPGA targets are supported. Missing large evidence is recorded as unavailable, not manufactured or assumed failed. The package deliberately does not change schema versions, runtime code, test statuses or toolchain pins.

Language: English to align with the Core Whitebook and existing integration packages. All new identifiers, example profiles and diagnostics are conceptual until owners approve their schemas.

## Единый план рефакторинга · 2026-12-06

[Prototype / Engineering / Qualification и пофазные планы трёх проектов](../unified-refactoring/README.md) — новый предложенный порядок реализации и разделение экспериментального маршрута и строгой приёмки. Не отменяет семантические контракты, независимую квалификацию, прежние ID и исторические свидетельства; изменения runtime требуют отдельных ADR/PR.
