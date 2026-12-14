# CircuitWeave HLS current status

Last consolidated from verified records on 2026-12-14. This page is the short status index. Dated run notes and receipts retain command lines, pins, byte inventories, and historical outcomes.

## Repository snapshot

- Core HEAD `7625ca084984ce6994398da4736949217fba56b8`; [r11–r14 typed state, backing-region, finite-memory and SSP checks](STATUS-recheck-2026-12-14-r11.md), with earlier receipts retained. R11/R12 ran on `5b3d0bb`; R13 ran on this HEAD plus two uncommitted code changes. R14 adds uncommitted diagnostic alias-view work on the same HEAD; its runner printed PASS markers and awaits final process exit confirmation. [Local r9 commands and pins](STATUS-recheck-2026-12-14-r9.md).
- Studio HEAD `b782acda82c23d69aee692152b20397c485bd2cb`. HardwareBridge HEAD `ba528927d97096fc4146be41cdca0dab5d6954dd` includes the validated r10 session-binding fixture. The standalone HB adapter graph passed two-root, intent, target, replay and capture mutation checks. R10 additionally passed run-ID and request binding within one diagnostic session. Actual same-run Csc consumption remains NotEstablished.
- SDK baseline is `11.0.101`. Clean-host reproducibility and complete compiler closure remain unestablished.

## HLS and EDA

- **Synthetic six-output ALU:** SyntheticOnly/CandidateOnly. The pinned six-output RTL sample passed independent 131,072-vector replay. Earlier diagnostic BIR/HWIR runs exercised the synthetic multi-result boundary. This demonstrates the synthetic slice only.
- **Effect and memory model:** DiagnosticOnly. The r10 join passed 64 comparisons. R11 byte field read/modify/write passed 44,032 bitwise checks. R12 shared backing regions pass exact-alias write visibility, disjoint projection preservation, key-collision and version-boundary checks. R13 adds ordered typed byte `ReadMemory`/`WriteMemory`, signed int32 indexing, versioned read-after-write and explicit bounds faults, with 4,096 independent array-oracle cases. R14 adds bounded memory views over a shared backing region: all views share bytes and a version chain; windows are pairwise proved from declared geometry; overlapping initial images must agree; bounds remain view-relative. The final targeted build and runner exited 0; 256 aliased-view and 4,096 single-view oracle cases passed. This is a clockless sequential diagnostic interpreter with a mandatory initial image and extent ≤16. Memory CFG joins, ports/timing and source-derived provenance remain unsupported. ADR-0020 still leaves memory outside admission (`HwMemoryNode` remains HWI0306); canonical HWIR/RTL are NotRun. See [R11–R14 receipt](STATUS-recheck-2026-12-14-r11.md).
- **Actual emu8080 / ADC:** source-semantic extraction, exact helper closure, ordered effects, and captured Csc consumption are NotEstablished. ADR-0028 and ADR-0030 remain Proposed/Pending. Actual ADC lowering and production integration remain gated by the documented owner decisions and evidence.
- **RTL, publication, and Studio:** actual RTL and ordinary Design Set publication are NotRun. Source→RTL lineage is Unmapped. Actual project import through Studio UIv2 and native acceptance are NotRun. The historical SyntheticOnly UIv2 import is StructuralOnly evidence.
- **Qualification:** M0-Q Blocked; M6-Q/M8-Q NotRun; overall NotEstablished. The current r7 evidence-index check fails because the generic effect review matrix changed after its pin was recorded. Do not rewrite the historical index.

## CI and stabilization

- Local CIRCT 1.160.0 SSP verifier passed acyclic, one-resource and modulo feasibility fixtures. This is CLI evidence only, not a Core scheduling adapter.

- CW-INT-09 managed publisher and Studio boundary smoke passed last-good retention after refusal and cancellation on separate controls. No same-run Actual ADC handoff or native GUI acceptance.

- Three HardwareBridge Stage A reader contract suites passed on the recorded Core/HB revisions with locked restore and build/test runs. These are structural/diagnostic reader checks, not emitter or qualification acceptance.
- The nine-item regression recovery checklist remains proposal-only and does not alter the official GitHub backlog. Its current verified findings and owners are in [REGRESSION_RECOVERY_2026-12-14.md](REGRESSION_RECOVERY_2026-12-14.md).
- Frozen ADC diagnostics passed 917504 vectors and rejected a changed source pin. The ROM feasibility checks passed 256 entries. GetParity remains NotEligible. Studio runtime audit exited 2 without repair.

## Next route

Advance the shared typed effect model from the one-target finite byte-array diagnostic toward source-derived memory provenance/alias ranges and explicit memory phis before scheduling. Then establish actual ADC semantics from an exact-symbol capture under accepted policy. Reuse shared BIR/SSA, canonical HWIR, ToolBridge, publication, and Studio loader paths. Do not introduce ADC-specific BIR, materializer, ToolBridge, Studio workspace, or qualification infrastructure.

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
