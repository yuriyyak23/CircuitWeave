# 08 · Variants и независимые свидетельства

## V1–V3 · приёмка после ADR-0031

<a id="v1"></a>
<a id="v2"></a>
<a id="v3"></a>

- **V1.** Core CLI и Studio связывают variant.cw-ram с production source, общими BIR/snapshot, stage lineage и ordered comparison. [Validate](../../../src/CircuitWeave.Cli/CSharpHlsOpenRamVariantsCommand.cs) проверяет pins, порядок и bounded prefix. Частичный prefix и BackendFailed остаются частичными. При изменении порядка, snapshot или SDK exact replay даёт отказ; fresh capture допустим по явному запросу с новой attempt identity. Сравнить fresh/resumed BIR, schedule, HWIR и RTL по exact bytes/length/SHA на одинаковых входах и утверждённом профиле. Исторический Opened/Compared относится только к своим входам.
- **V2.** Physical/EDA и Studio закрепляют выбранный RTL, runtime/tool versions, PDK, libraries, constraints, netlist, команду, права использования, raw reports и digest. [Physical caller](</C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs>) сохраняет ValidateProfile и CaptureAsync. Требуется фактический завершённый запуск на согласованных target и units.
- **V3.** Core и Studio сравнивают кандидатов только при одинаковых target, constraints, units и методике. Structural, estimated, provider-reported и measured различаются. Неизвестное значение не равно нулю. Результат локальной проверки остаётся CandidateOnly.

## Текущая работа

Изменения backend и измеряемого DSE ведутся в [FG-13/14](../CWFunctionalGapPlan/08-ppa-backends.md). Reader проверяет выбранный RTL/netlist, runtime/collateral, target/corner/units, report digest и исходную попытку. При отсутствии approved tuple и stage verdict сохранять EvidenceUnavailable или CompletedUnqualified.

Supplier approval и независимое решение относятся к [PQ-14–17](../QualificationTrustPlan/05-physical.md) и [PQ-17/20](../QualificationTrustPlan/06-verdict.md). Локальный запуск не выдаёт независимого signoff. Текущие владельцы и условия возобновления — [CURRENT](CURRENT.md) и [Core/HB](handoff-core-hb.md), [Studio](handoff-studio.md).
