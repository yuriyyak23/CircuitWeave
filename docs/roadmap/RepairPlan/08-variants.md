# 08 · Variants и независимые свидетельства

## V1–V3 · приёмка после ADR-0031

- **V1.** Если готового variant.cw-ram нет, сформировать production archive из штатного RAM flow. В [Validate](../../../src/CircuitWeave.Cli/CSharpHlsOpenRamVariantsCommand.cs) проверить исходные BIR/snapshot, lineage, ordered comparison, фактический runtime и bounded prefix. Не превращать prefix или failed HWIR в полный успешный набор. Принять после воспроизводимого replay и отказа при изменении порядка или входов.
- **V2.** Явно выбрать Actual8080 через ExternalToolStartupSettings. В [physical caller](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) оставить ValidateProfile и CaptureAsync. Записать Yosys, OpenROAD, PDK, libraries, constraints, netlist, команду, exit, отчёты и их digest. Проверять право локального использования и допустимость инструмента. Успех требует реального завершённого запуска. Supplier approval → [PQ-14/15](../QualificationTrustPlan/05-physical.md).
- **V3.** Сопоставлять только версии с общими target, constraints, units и сопоставимой методикой. Studio различает измеренное, provider-reported и неизвестное, запрещает рейтинг по отсутствующим значениям. Выход — функционально проверенная кандидатная реализация CandidateOnly. Независимое заключение G5 → [PQ-16](../QualificationTrustPlan/05-physical.md) и [PQ-17](../QualificationTrustPlan/06-verdict.md).

<a id="v1"></a>
<a id="v2"></a>
<a id="v3"></a>
V3 различает structural, estimated, provider-reported и measured. Сравнение допускается только при одинаковых target, units и constraints; отсутствующий sample не считается нулём. Локальный результат остаётся CandidateOnly до отдельного применимого G5. Подписанный supplier package, SBOM и независимое решение ведутся в PQ-14–17, функциональный V2 требует права использования, точных runtime/collateral pins и реального завершённого запуска.

## Состояние V1–V3 · 2026-12-24

- **V1 — CandidateOnly, проверен один RAM specimen.** Production archive `circuitweave.ram-variant-set/v5` с четырьмя упорядоченными вариантами открыт и сопоставлен; повторная генерация из общего BIR checkpoint сохранила pins вариантов. Изменение порядка и snapshot pin вызвало ограниченный отказ. Исходный manifest SHA-256 `414b565520615c153322a9577adf6643f91283f2c97671d6f88bcf2b16cf58df`, replay manifest `aae5f97a5d1d2ac10a45154d3f3942c8982043abd0e0c81e9d6d3a0b1f799323`. Это evidence относится только к указанному ниже specimen; независимая семантическая проверка и Studio publication остаются `NotRun`.
- **V2 — CandidateOnly, ограниченный локальный запуск.** Данные Actual8080 OpenROAD и их ограничения сохранены в исторической записи ниже. Supplier approval, независимый DRC и G5 не следуют из успешного запуска.
- **V3 — CandidateOnly, локальная сравнительная серия.** Для трёх различных RTL указанного V1 specimen выполнены сопоставимые placement и detailed route с общими target, collateral и constraints. OpenROAD сообщил ноль router DRC; это не независимый DRC. Raw inventory SHA-256 `1538d0652f5a1ab395fa7eeeb85b94413d2ade26b520cfb27892cb1aa69a0a50`. Timing в нижеследующей серии является оценочным; extracted timing, независимый DRC, Studio admission и G5 остаются `NotRun`. Отсутствующие samples не участвуют в сравнении.

## Актуальность и оставшаяся работа

Действующая очередь и межпроектные зависимости: [CURRENT.md](CURRENT.md). Верхние разделы этого документа сохраняют acceptance contract; формулировки исходного предложения не означают, что перечисленная реализация всё ещё отсутствует. Статус устанавливается по CURRENT и свежим handoff.

Полная прежняя хронология, исходные ID/заголовки, точные pins и runtime evidence сохранены в [архиве](../archive/RepairPlan-refresh-20261224/RepairPlan/08-variants.md) и [индексе](../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md). Исторические результаты действуют только для своих входов; не переносятся на новый runtime.

## V1 текущий production reader · 2026-12-25

`open-ram-variants` на pinned Release CLI `net11.0` был запущен для исходного и replay manifest. Оба реальных исхода `Opened`, exit 0. Исходный manifest 33,082 bytes, SHA-256 `414b565520615c153322a9577adf6643f91283f2c97671d6f88bcf2b16cf58df`; replay manifest 33,074 bytes, SHA-256 `aae5f97a5d1d2ac10a45154d3f3942c8982043abd0e0c81e9d6d3a0b1f799323`. CLI `src/CircuitWeave.Cli/bin/Release/net11.0/CircuitWeave.Cli.dll`, 3,510,272 bytes, SHA-256 `403c92b8a1dbf44597f5140916ac75aa538294a971c304fb4e7fcb40e1e4452c`; SDK 11.0.101; Core HEAD `538588f15e695e72e47d45712e971058dcbc9da5`. Raw output logs were reread and matched inventory: `accepted-reader.log` 33,365 bytes, SHA-256 `bcb63ce75ac1a84522e0553208298a7c01e5f1de85a268a2a9f855646306516c`; `replay-reader.log` 33,355 bytes, SHA-256 `6cc22f60bd1f417c6430add692c0edc9f9ded751023056214761cb85dd2010d8`. Evidence directory [v1-current-reader-20261225](</C:/Users/Yuriy/Desktop/CW-S2/v1-current-reader-20261225>) includes runtime-result.json and inventory.json. Scope is current production V1 reader open/replay only. CandidateOnly acceptance, semantic verification and publication remain unassessed.

## V1 and local HWIR reader · current pinned Core CLI · 2026-12-25

`readers.json` records actual invocations from the new Core CLI output. Both `open-ram-variants` invocations exited 0 and returned `Opened`: replay manifest SHA-256 `aae5f97a5d1d2ac10a45154d3f3942c8982043abd0e0c81e9d6d3a0b1f799323` produced 33,355 bytes with log SHA-256 `6cc22f60bd1f417c6430add692c0edc9f9ded751023056214761cb85dd2010d8`; original manifest SHA-256 `414b565520615c153322a9577adf6643f91283f2c97671d6f88bcf2b16cf58df` produced 33,365 bytes with log SHA-256 `bcb63ce75ac1a84522e0553208298a7c01e5f1de85a268a2a9f855646306516c`. The same CLI ran `verify-local-hwir` on staged HWIR SHA-256 `e31f4e8542bdb2245df0a272a89af58ece05f58a0bbbfc5f7c05dcfc0a2764e1`, exit 0. Raw output is `CandidateOnly`, structuralValidation `Passed`, independentVerification and publication `NotRun`. Evidence is [readers.json and raw logs](</C:/Users/Yuriy/Desktop/CW-S2/repair-capture-20261225>). These are reader/structural outcomes only and do not establish independent semantic equivalence, Studio acceptance, or publication.

### V1 structural comparison on the current reader

On 2026-12-25 the Core Release CLI from the compiler input order build returned Compared and exit 0 for both exact historical V1 manifests. Request, snapshot, canonical BIR and checkpoint pins agree across the two reports. This result covers the structural comparison of the retained variant sets. New generation, semantic execution and publication remain NotRun. [Commands and evidence](</C:/Users/Yuriy/Desktop/CW-S2/repair-ram-compare-current/inventory.json>)

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

V1 structural rank consistency v1 · Core. В RamExploration.cs путь HardwareCompiler.CompileRankedRamAsync → RamStructuralComparison.Rank использует проверки физических счётчиков и timing из ValidateRankedSelection для всех строк. Дополнительно проверяются форматы request/snapshot, BIR и stage SHA, optional RTL, общий loop BIR и logical edge budget. Лимит MaximumPairs плюс BaseSelections сохранён. Исторический Opened/Compared относится к прежнему specimen. Новые replay, synthesis, measured physical и publication остаются NotRun.

Core · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo · exit 0, 2981 предупреждение. CircuitWeave.Orchestration.dll 1363456 байт, SHA-256 FA6CA88FBCA4459B161097E155EC3A9FB31581936963CC8B49B38AE0D9F0175B. Итог retention/build3.log уточняет ранние статусы только для копии Orchestration с R1, SEM/A1 и V1. Reopen.cs в сборку не входит.

Runtime NotRun. Корень evidence C:/Users/Yuriy/Documents/ChatGPT/CircuitWeave/TempEnv/Repair26. Preflight и pins находятся в каталогах retention, hb, capture, studio, core и variants рядом с соответствующими patch. Изменений схем, DTO и лимитов нет. Новых Integrated, ReaderReady или WriterReady нет. При несовпадении pins патчи не применять.
