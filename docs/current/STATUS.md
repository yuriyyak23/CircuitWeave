# CircuitWeave HLS current status

Last consolidated from verified records on 2026-12-14. This page is the short status index. Dated run notes and receipts retain command lines, pins, byte inventories, and historical outcomes.

## Repository snapshot

- Core HEAD `eaafe8c6fb77266756b7ead6dd1fa2dcd6a9347b`, equal to `origin/master` at the recorded snapshot. Local documentation and test-only effect prototype edits are uncommitted. The prototype was moved out of `src` and has no production call site.
- Studio HEAD `b782acda82c23d69aee692152b20397c485bd2cb`. HardwareBridge HEAD `52cf4e563c72b256184045b7ea3b0e0d96ba8cd5` adds recorded evidence files over the tested `97c0d7e`. The current HardwareBridge worktree also contains local documentation edits.
- SDK baseline is `11.0.101`. Clean-host reproducibility and complete compiler closure remain unestablished.

## HLS and EDA

- **Synthetic six-output ALU:** SyntheticOnly/CandidateOnly. The pinned six-output RTL sample passed independent 131,072-vector replay. Earlier diagnostic BIR/HWIR runs exercised the synthetic multi-result boundary. This demonstrates the synthetic slice only.
- **Effect model:** a diagnostic, test-only model now represents typed pure computations, ordered state reads/writes, versions, and path predicates. The latest Compute extension has not been run. Review found its predicate-swap mutation assertion does not jointly prove selected path and associated result. It remains a prototype and does not establish Actual ADC behavior.
- **Actual emu8080 / ADC:** source-semantic extraction, exact helper closure, ordered effects, and captured Csc consumption are NotEstablished. ADR-0028 and ADR-0030 remain Proposed/Pending. Actual ADC lowering and production integration remain gated by the documented owner decisions and evidence.
- **RTL, publication, and Studio:** actual RTL and ordinary Design Set publication are NotRun. Source→RTL lineage is Unmapped. Actual project import through Studio UIv2 and native acceptance are NotRun. The historical SyntheticOnly UIv2 import is StructuralOnly evidence.
- **Qualification:** M0-Q Blocked; M6-Q/M8-Q NotRun; overall NotEstablished. Recovery candidates remain unaccepted and do not change admission.

## CI and stabilization

- Three HardwareBridge Stage A reader contract suites passed on the recorded Core/HB revisions with locked restore and build/test runs. These are structural/diagnostic reader checks, not emitter or qualification acceptance.
- The nine-item regression recovery checklist remains proposal-only and does not alter the official GitHub backlog. Its current verified findings and owners are in [REGRESSION_RECOVERY_2026-12-14.md](REGRESSION_RECOVERY_2026-12-14.md).
- The latest isolated effect-prototype test result is **NotRun** after its Compute extension. The earlier state-only prototype PASS applies only to its earlier source snapshot.

## Next route

Advance the shared typed effect and temporal model, then establish actual ADC semantics from an exact-symbol capture under accepted policy. Reuse shared BIR/SSA, canonical HWIR, ToolBridge, publication, and Studio loader paths. Do not introduce ADC-specific BIR, materializer, ToolBridge, Studio workspace, or qualification infrastructure.

Рекомендации SIMP-01–10 сопоставлены с владельцами, действующими пакетами и критериями. Публичные managed CI аннотации подтвердили отдельные Companion и paired importer отказы на HB `97c0d7e` и build exit 1 на Core `010c9dc`. Это исторические наблюдения. [Roadmap audit mapping](../roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md#external-simplification-review) · [Hosted CI evidence](REGRESSION_RECOVERY_2026-12-14.md#hosted-audit-2026-12-14)

## Evidence index

- [Archived STATUS and historical receipts](STATUS-archive-2026-12-14.md)

- [Effect IR and Actual ADC vertical slice](../implementation/CW_HLS_effect_ir_and_adc_vertical_slice_2026-12-14.md)
- [Generic effect transition review matrix](../implementation/CW_HLS_generic_effect_transition_review_matrix_2026-12-14.md)
- [Regression recovery checklist](REGRESSION_RECOVERY_2026-12-14.md)
- [Latest detailed status recheck r8](STATUS-recheck-2026-12-14-r8.md)
- [Synthetic RTL run and replay](U4-20261213-rtl.md)
- [Synthetic multi-result MLIR cycle](U4-20261213-mlir.md)
- [U8 prequalification readiness](U8-next-20261213.md)
- [Unified refactoring plan](../roadmap/unified-refactoring/README.md)
