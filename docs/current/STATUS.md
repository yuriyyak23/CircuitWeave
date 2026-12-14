# CircuitWeave HLS current status

Last consolidated from verified records on 2026-12-14. This page is the short status index. Dated run notes and receipts retain command lines, pins, byte inventories, and historical outcomes.

## Repository snapshot

- Core base `a5be0fd3f397fd400ab302c80effcedaf3c6432c` plus [local r10 diagnostics](STATUS-recheck-2026-12-14-r10.md). [Local r9 commands and pins](STATUS-recheck-2026-12-14-r9.md).
- Studio `b782acda82c23d69aee692152b20397c485bd2cb`, HB `dbf77b90ede7f6d749946865d7abf314cc2bc9aa` plus local reuse and session-binding fixtures. The standalone HB adapter graph passed two-root, intent, target, replay and capture mutation checks. R10 additionally passed run-ID and request binding within one diagnostic session. Actual same-run Csc consumption remains NotEstablished.
- SDK baseline is `11.0.101`. Clean-host reproducibility and complete compiler closure remain unestablished.

## HLS and EDA

- **Synthetic six-output ALU:** SyntheticOnly/CandidateOnly. The pinned six-output RTL sample passed independent 131,072-vector replay. Earlier diagnostic BIR/HWIR runs exercised the synthetic multi-result boundary. This demonstrates the synthetic slice only.
- **Effect model:** DiagnosticOnly PASS. The enabled counter invokes an exact scalar BIR increment helper, writes version 1 and reads it back. Predicate swaps now check path, value and state together. Calls with unknown totality refuse even on bypassed paths. The r10 single join reuses a scalar block argument and merges each state target by predecessor. The counter and sample latch passed 64 comparisons and the predicate mutation. No production call site.
- **Actual emu8080 / ADC:** source-semantic extraction, exact helper closure, ordered effects, and captured Csc consumption are NotEstablished. ADR-0028 and ADR-0030 remain Proposed/Pending. Actual ADC lowering and production integration remain gated by the documented owner decisions and evidence.
- **RTL, publication, and Studio:** actual RTL and ordinary Design Set publication are NotRun. Source→RTL lineage is Unmapped. Actual project import through Studio UIv2 and native acceptance are NotRun. The historical SyntheticOnly UIv2 import is StructuralOnly evidence.
- **Qualification:** M0-Q Blocked; M6-Q/M8-Q NotRun; overall NotEstablished. Recovery candidates remain unaccepted and do not change admission.

## CI and stabilization

- CW-INT-09 managed publisher and Studio boundary smoke passed last-good retention after refusal and cancellation on separate controls. No same-run Actual ADC handoff or native GUI acceptance.

- Three HardwareBridge Stage A reader contract suites passed on the recorded Core/HB revisions with locked restore and build/test runs. These are structural/diagnostic reader checks, not emitter or qualification acceptance.
- The nine-item regression recovery checklist remains proposal-only and does not alter the official GitHub backlog. Its current verified findings and owners are in [REGRESSION_RECOVERY_2026-12-14.md](REGRESSION_RECOVERY_2026-12-14.md).
- Frozen ADC diagnostics passed 917504 vectors and rejected a changed source pin. The ROM feasibility checks passed 256 entries. GetParity remains NotEligible. Studio runtime audit exited 2 without repair.

## Next route

Advance the shared typed effect and temporal model, then establish actual ADC semantics from an exact-symbol capture under accepted policy. Reuse shared BIR/SSA, canonical HWIR, ToolBridge, publication, and Studio loader paths. Do not introduce ADC-specific BIR, materializer, ToolBridge, Studio workspace, or qualification infrastructure.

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
