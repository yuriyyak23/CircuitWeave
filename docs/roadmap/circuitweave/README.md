# Roadmap v0.2

Архив. Действующий план и приоритеты перенесены в [Стратегию 3.0](../unified-refactoring/STRATEGY_V3.md).

Original HybridCPU Hardware Compiler P0–P10 plan represented as CircuitWeave-independent implementation work.

- [Manifest-first, golden-preserving delivery](00_Roadmap_Strategy.md)
- [P0–P10 milestones](01_Milestones.md)
- [Work packages](02_Work_Packages.md)
- [Acceptance and refusal gates](03_Acceptance_Matrix.md)
- [Risks](04_Risk_and_Dependencies.md)
- [Release gates](05_Releases.md)
- [.NET 11 host and SDK migration](06_NET11_Migration_and_CI.md)
- [Migration matrix from CloseToHSL](07_HybridCPU_Porting_Matrix.md)

**Historical R0 scaffold:** it originally retained NotImplementedException. P00–P14 subsequently implemented bounded candidate adapters; this historical R0 claim is not a current method inventory. Acceptance still requires independent proof.

## Audit follow-up

- [Audit remediation gates G0–G8](08_Audit_Implementation_Gates.md)
- [External-tools-first adoption: keep / adopt / freeze / provider PR gates (2026-11-10)](09_External_Tool_Adoption_2026-11-10.md)

- [Studio visualization producer-side integration gates](10_Studio_Integration.md)

## P15 post-merge requirement traceability

[Source-anchored G0–G8/P0–P10 matrix](P15_Traceability.md) records exact implementation/test Git blobs and negative gates. The full original v0.2 ZIP remains unavailable: `UNVERIFIED_MISSING_SOURCE`. P0–P10 milestones are not P00–P17 parallel PR pools.

## External EDA workstream (additive, not a change of proof authority)

The [external-tools-first roadmap](09_External_Tool_Adoption_2026-11-10.md) assigns capabilities to CIRCT, Verilator/cocotb, Yosys/SBY/EQY/MCY, slang/Verible, FuseSoC/Edalize/Bender, PeakRDL/PULP and target tools. It preserves CircuitWeave-owned Roslyn/HWIR/Bindings/provenance and independent verification authority. Provider discovery or an external successful exit is **never** accepted RTL. This is a 2026-11-10 source review at `a7b031f0f4525da898b9df640944574e870ab332`, not a CI PASS.

## Full compiler automation integration

- [Golden C# → RTL → Physical Design: owner/seam architecture and release gates](11_Compiler_Pipeline_Automation_Master_Plan.md)
- [16 dependent CW-INT work packages: exact owners, change points, DoD and negative/mutation tests](12_CW_INT_Execution_Packages.md)
- [Historical CW-INT dependency proposal](CW_INT_Backlog.v1.json) and [current local execution matrix](../../../artifacts/processor-20261114/integration-20261121/integration-matrix.json)

These additions do not grant RTL/Physical acceptance and do not supersede P02/P06 proof authority or the existing P0–P10/P15 traceability.

## Единый план рефакторинга · 2026-12-06

[Prototype / Engineering / Qualification и пофазные планы трёх проектов](../unified-refactoring/README.md) — новый предложенный порядок реализации и разделение экспериментального маршрута и строгой приёмки. Не отменяет семантические контракты, независимую квалификацию, прежние ID и исторические свидетельства; изменения runtime требуют отдельных ADR/PR.
