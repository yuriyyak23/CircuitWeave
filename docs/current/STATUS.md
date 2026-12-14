# CircuitWeave HLS current status

Last consolidated from verified records on 2026-12-14. This page is the short status index. Dated run notes and receipts retain command lines, pins, byte inventories, and historical outcomes.

## Repository snapshot

- Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; current dirty work includes R15 memory-alias checks, R16 S5 schedule-certificate verifier, R17 diagnostic partial-fault snapshots, R18 shared typed scalar shape rules, R19 diagnostic Boolean toggle FSM, R20 shared Add/Convert rules and compatibility matrix, and the Core NodeBuildEvidence v2 duplicate `/analyzerconfig` reader refusal. R11–R20 evidence is in [the dated recheck](STATUS-recheck-2026-12-14-r11.md). [Local r9 commands and pins](STATUS-recheck-2026-12-14-r9.md).
- Studio HEAD `b782acda82c23d69aee692152b20397c485bd2cb`. HardwareBridge HEAD `ceae5e6b586197fd67961b5463e8a6cdbf75ef45`; its worktree has `Docs/current/STATUS.md` and the NodeBuildEvidence v2 reader test `Program.cs` modified. Commit `6845240` removed its diagnostic session-binding fixture/helper and wiring; the R12 passing run remains historical. Current duplicate `/analyzerconfig` operand coverage is reader-only. No production capture host exists; same-run Csc consumption remains `NotEstablished`.
- SDK baseline is `11.0.101`. Clean-host reproducibility and complete compiler closure remain unestablished.

## HLS and EDA

- **Synthetic six-output ALU:** SyntheticOnly/CandidateOnly. The pinned six-output RTL sample passed independent 131,072-vector replay. Earlier diagnostic BIR/HWIR runs exercised the synthetic multi-result boundary. This demonstrates the synthetic slice only.
- **Effect and memory model:** DiagnosticOnly. The r10 join passed 64 comparisons. R11 byte field read/modify/write passed 44,032 bitwise checks. R12 shared backing regions pass exact-alias write visibility, disjoint projection preservation, key-collision and version-boundary checks. R13 adds ordered typed byte `ReadMemory`/`WriteMemory`, signed int32 indexing, versioned read-after-write and explicit bounds faults, with 4,096 independent array-oracle cases. R14 adds bounded memory views over a shared backing region; R15 covers stale cross-view reads, WAW `0→1→2` with distinct store values, disjoint windows sharing a version chain, and separate-region isolation. R17 returns a partial state/memory/version/trace snapshot for execution faults: `WriteState → WriteMemory → fault` preserves prior effects, while `fault → write` preserves initial state; the caller image remains unchanged. R19 adds a diagnostic Boolean NOT operation and non-8080 toggle/hold FSM with a versioned state write, four independent next-state comparisons, and a wrong-result-type refusal. Root and independent restore/build/run both passed. These test-only behaviors remain DiagnosticOnly and do not settle production exception/partial-write or temporal commit contracts. This is a clockless sequential diagnostic interpreter with a mandatory initial image and extent ≤16. Memory CFG joins, ports/timing and source-derived provenance remain unsupported. ADR-0020 still leaves memory outside admission (`HwMemoryNode` remains HWI0306); canonical HWIR/RTL are NotRun. See [R11–R19 receipt](STATUS-recheck-2026-12-14-r11.md).
- **Schedule feasibility:** A C# verifier in `CircuitWeave.Verification` checks immutable, digest-bound schedule inputs/certificates for explicit value/effect separation and loop distance, known resource models, issue interval 1, per-assignment explicit interchangeable `ResourceInstance` selection and per-unit occupancy/capacity, zero-distance cycles, and same-cycle delay against a named clock period. Focused cases passed (`resourceCases=11`, `recurrence=2`, `timing=5`, `moduloTiming=2`, `effectOrder=2`, `refusalCases=21`), including same-cycle use of distinct instances and refusal of a same-instance collision. Other issue intervals and unknown models refuse. This is `FeasibilityOnly/DiagnosticOnly`: no scheduler, SSP adapter, source-derived constraints, ports/banks, storage lifetimes, guard exclusivity, functional equivalence or production scheduling path is claimed. The separately pinned CIRCT CLI/Python feasibility receipt remains distinct.
- **Typed scalar rules:** `BehavioralScalarTypeRules` now supplies the shared CLR name/width/signedness/Boolean shape check to the scalar validator, multi-result validator, materializer and synthetic bridge. All ten accepted CLR types and fully qualified aliases retain their prior shape; a 20-name/60-malformed-shape matrix and `char`→unsigned-16 check passed with the full synthetic CFG/effect runner. This is an internal diagnostic consistency slice; source admission and `hwir/v0.1` did not change. Exact pins are in [R18](STATUS-recheck-2026-12-14-r11.md#r18--shared-typed-scalar-shape-rules--2026-12-14).
- **Typed operation compatibility:** R20 centralizes the current Add and Convert operand/result shape rules used by scalar BIR and the diagnostic HWIR materializer. Its matrix covers nine numeric Add types and 81 numeric Convert pairs through scalar BIR, multi-result validation and one-block CFG validation; overflow, fault, and production-profile semantics remain `NotEstablished`. Boolean-to-integer Convert remains materializer-profile-only for the existing carry CFG; scalar BIR continues to refuse Boolean conversions. The full runner and independent replay were pending when this status snapshot was written; see [R20](STATUS-recheck-2026-12-14-r11.md#r20--shared-addconvert-typed-rules-and-compatibility-matrix--2026-12-14).
- **Actual emu8080 / ADC:** source-semantic extraction, exact helper closure, ordered effects, and captured Csc consumption are NotEstablished. ADR-0028 and ADR-0030 remain Proposed/Pending. Actual ADC lowering and production integration remain gated by the documented owner decisions and evidence.
- **RTL, publication, and Studio:** actual RTL and ordinary Design Set publication are NotRun. Source→RTL lineage is Unmapped. Actual project import through Studio UIv2 and native acceptance are NotRun. The historical SyntheticOnly UIv2 import is StructuralOnly evidence.
- **Qualification:** M0-Q Blocked; M6-Q/M8-Q NotRun; overall NotEstablished. The current r7 evidence-index check fails because the generic effect review matrix changed after its pin was recorded. Do not rewrite the historical index.

## CI and stabilization

- Local CIRCT 1.160.0 SSP verifier passed acyclic, one-resource and modulo feasibility fixtures. This is CLI evidence only, not a Core scheduling adapter. The new C# schedule-certificate checker is independently callable and its focused project restore/build/run exited 0/0/0; it does not consume CIRCT output or select a production solver.

- CW-INT-09 managed publisher and Studio boundary smoke passed last-good retention after refusal and cancellation on separate controls. No same-run Actual ADC handoff or native GUI acceptance.

- Three HardwareBridge Stage A reader contract suites passed on the recorded Core/HB revisions with locked restore and build/test runs. These are structural/diagnostic reader checks, not emitter or qualification acceptance.
- The nine-item regression recovery checklist remains proposal-only and does not alter the official GitHub backlog. Its current verified findings and owners are in [REGRESSION_RECOVERY_2026-12-14.md](REGRESSION_RECOVERY_2026-12-14.md).
- Frozen ADC diagnostics passed 917504 vectors and rejected a changed source pin. The ROM feasibility checks passed 256 entries. GetParity remains NotEligible. Studio runtime audit exited 2 without repair.

## Next route

Advance from fixture-supplied memory geometry toward source-derived provenance, explicit initialization/read-result/port/order/collision semantics, and memory phis before applying schedules to memory effects. The new schedule checker covers a bounded pure/resource/recurrence slice only; continue the pinned SSP CLI versus library feasibility comparison and bind any future certificate to actual immutable problem inputs. Then establish actual ADC semantics from an exact-symbol capture under accepted policy. Reuse shared BIR/SSA, canonical HWIR, ToolBridge, publication, and Studio loader paths. Do not introduce ADC-specific BIR, materializer, ToolBridge, Studio workspace, or qualification infrastructure.

Рекомендации SIMP-01–10 сопоставлены с владельцами, действующими пакетами и критериями. Публичные managed CI аннотации подтвердили отдельные Companion и paired importer отказы на HB `97c0d7e` и build exit 1 на Core `010c9dc`. Это исторические наблюдения. [Roadmap audit mapping](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md#external-simplification-review) · [Hosted CI evidence](REGRESSION_RECOVERY_2026-12-14.md#hosted-audit-2026-12-14)

## Evidence index

- [Archived STATUS and historical receipts](STATUS-archive-2026-12-14.md)

- [Effect IR and Actual ADC vertical slice](../implementation/CW_HLS_effect_ir_and_adc_vertical_slice_2026-12-14.md)
- [Generic effect transition review matrix](../implementation/CW_HLS_generic_effect_transition_review_matrix_2026-12-14.md)
- [Regression recovery checklist](REGRESSION_RECOVERY_2026-12-14.md)
- [Historical status recheck r8](STATUS-recheck-2026-12-14-r8.md)
- [Synthetic RTL run and replay](U4-20261213-rtl.md)
- [Synthetic multi-result MLIR cycle](U4-20261213-mlir.md)
- [U8 prequalification readiness](U8-next-20261213.md)
- [Unified refactoring plan](../roadmap/unified-refactoring/README.md)
