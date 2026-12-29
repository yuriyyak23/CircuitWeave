# Architecture 4.0 · историческая архитектурная основа

Этот каталог хранит решения и границы Architecture 4.0. Его receipts, старые revision pins и датированные статусы не являются текущим evidence. Для активной работы используй [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md), [RepairPlan](../RepairPlan/README.md), [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md) и [QualificationTrustPlan](../QualificationTrustPlan/README.md).

| Содержимое | Правило использования |
|---|---|
| `STRATEGY_V4.md`, `01_POLICY.md`, `02_HARDWAREBRIDGE.md`, `03_CIRCUITWEAVE_CORE.md`, `05_TRACEABILITY.md`, `08_SEMANTIC_SLICES.md`, `09_UIV2_V2_CROSSWALK.md`, `RTL_TOOLBRIDGE_PROFILE_V1_PROPOSAL.md` | Справочные архитектурные решения; сверять с текущими handoff перед применением. |
| `RepairPlan/archive/unified-refactoring-legacy-20261230/04_STUDIO.md`, `RepairPlan/archive/unified-refactoring-legacy-20261230/07_EXECUTION_PACKAGES.md` | Архивированные дубликаты активных очередей; новые задачи записывать в RepairPlan/CWFunctionalGapPlan. |
| Датированные receipts и старые current-таблицы | История; не переносить их статусы или hashes в текущий baseline без повторной проверки. |

Текущий критический путь: `Cpu.Step → ProcessOp → semantic reader → BIR → scheduling/retirement → HWIR/RTL`. Production admission, Host custody, runtime и qualification остаются отдельными проверяемыми границами. `CircuitWeave.Studio.WinUI` сюда не входит.
