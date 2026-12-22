# 08 · Variants и независимые свидетельства

## V1–V3 · приёмка после ADR-0031

- **V1.** Если готового variant.cw-ram нет, сформировать production archive из штатного RAM flow. В [Validate](../../../src/CircuitWeave.Cli/CSharpHlsOpenRamVariantsCommand.cs) проверить исходные BIR/snapshot, lineage, ordered comparison, фактический runtime и bounded prefix. Не превращать prefix или failed HWIR в полный успешный набор. Принять после воспроизводимого replay и отказа при изменении порядка или входов.
- **V2.** Явно выбрать Actual8080 через ExternalToolStartupSettings. В [physical caller](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) оставить ValidateProfile и CaptureAsync. Записать Yosys, OpenROAD, PDK, libraries, constraints, netlist, команду, exit, отчёты и их digest. Проверять право локального использования и допустимость инструмента. Успех требует реального завершённого запуска. Supplier approval → [PQ-14/15](../QualificationTrustPlan/05-physical.md).
- **V3.** Сопоставлять только версии с общими target, constraints, units и сопоставимой методикой. Studio различает измеренное, provider-reported и неизвестное, запрещает рейтинг по отсутствующим значениям. Выход — функционально проверенная кандидатная реализация CandidateOnly. Независимое заключение G5 → [PQ-16](../QualificationTrustPlan/05-physical.md) и [PQ-17](../QualificationTrustPlan/06-verdict.md).

<a id="v1"></a>
<a id="v2"></a>
<a id="v3"></a>
V3 различает structural, estimated, provider-reported и measured. Сравнение допускается только при одинаковых target, units и constraints; отсутствующий sample не считается нулём. Локальный результат остаётся CandidateOnly до отдельного применимого G5. Подписанный supplier package, SBOM и независимое решение ведутся в PQ-14–17, функциональный V2 требует права использования, точных runtime/collateral pins и реального завершённого запуска.
