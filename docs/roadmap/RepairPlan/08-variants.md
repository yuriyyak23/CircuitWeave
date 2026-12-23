# 08 · Variants и независимые свидетельства

## V1–V3 · приёмка после ADR-0031

- **V1.** Если готового variant.cw-ram нет, сформировать production archive из штатного RAM flow. В [Validate](../../../src/CircuitWeave.Cli/CSharpHlsOpenRamVariantsCommand.cs) проверить исходные BIR/snapshot, lineage, ordered comparison, фактический runtime и bounded prefix. Не превращать prefix или failed HWIR в полный успешный набор. Принять после воспроизводимого replay и отказа при изменении порядка или входов.
- **V2.** Явно выбрать Actual8080 через ExternalToolStartupSettings. В [physical caller](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) оставить ValidateProfile и CaptureAsync. Записать Yosys, OpenROAD, PDK, libraries, constraints, netlist, команду, exit, отчёты и их digest. Проверять право локального использования и допустимость инструмента. Успех требует реального завершённого запуска. Supplier approval → [PQ-14/15](../QualificationTrustPlan/05-physical.md).
- **V3.** Сопоставлять только версии с общими target, constraints, units и сопоставимой методикой. Studio различает измеренное, provider-reported и неизвестное, запрещает рейтинг по отсутствующим значениям. Выход — функционально проверенная кандидатная реализация CandidateOnly. Независимое заключение G5 → [PQ-16](../QualificationTrustPlan/05-physical.md) и [PQ-17](../QualificationTrustPlan/06-verdict.md).

<a id="v1"></a>
<a id="v2"></a>
<a id="v3"></a>
V3 различает structural, estimated, provider-reported и measured. Сравнение допускается только при одинаковых target, units и constraints; отсутствующий sample не считается нулём. Локальный результат остаётся CandidateOnly до отдельного применимого G5. Подписанный supplier package, SBOM и независимое решение ведутся в PQ-14–17, функциональный V2 требует права использования, точных runtime/collateral pins и реального завершённого запуска.

## Текущая проверка V1–V3 · 2026-12-23

- **V1 — EvidenceUnavailable.** В доступном Core/HB scope не найден production archive `variant.cw-ram` и не подтверждён воспроизводимый replay через `CSharpHlsOpenRamVariantsCommand`. Поэтому lineage, ordered comparison, bounded prefix и отрицательная проверка изменения порядка/входов остаются `NotRun`. Prefix или failed HWIR не повышаются до полного результата.
- **V2 — ранее подтверждённый локальный результат, scope ограничен.** В Studio handoff зафиксирован завершённый Actual8080 OpenROAD запуск для `scalar_addw_preview`: Yosys `fee39a3284c90249e1d9684cf6944ffbbcbb8f90`, OpenROAD `26Q2-1164-g08f67ee5ec5`, Ubuntu 24.04, SKY130 HD TT, 25 °C, 1.80 V, exit 0, 150 mapped/placed, 0 placement failures, 982.192 µm² cell area, sample-only slack −1.454103 ns, router-reported 0 DRC, independent DRC `NotRun`. ZIP SHA-256 `63447b2efc9fb3e06e4b76d652b578a79430674318ca489227cddf6f5251b56d`; netlist SHA-256 `2fed2acc16409746ae071b98611647775a81cdf190869ab11d02c6319a838a34`; SDC SHA-256 `2f10047cf7231acfd4c7679245b9ba0b048db832fcc20c0720a11b2a92d445a8`; DEF SHA-256 `47d8caddcaaa98d10514f68bb2898e4a1662f809e84d148646652ffb67201ace`. Этот результат остаётся `CandidateOnly`, supplier/G5 и production Core/HB tuple — `EvidenceUnavailable`.
- **V3 — NotRun.** Сопоставимая серия с общими target, units и constraints для нескольких вариантов не подтверждена. Рейтинг и выводы по отсутствующим samples запрещены. Structural, estimated, provider-reported и measured должны оставаться раздельными до независимого G5.

Прямой production caller для V2 и его UI-связь принадлежат Studio. Core/HB не меняет этот контракт и не активирует capability. Следующий разрешённый вход для интеграции — production channel-bearing HWIR и закреплённый project intent для A3, после чего pins и команда должны быть переданы в Core/HB handoff. Тесты, native/race проверки и новый OpenROAD запуск в этом проходе `NotRun`.
