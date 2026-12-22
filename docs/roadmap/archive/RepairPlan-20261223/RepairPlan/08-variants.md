# 08 · Variants и независимые свидетельства

## V1–V3 · приёмка после ADR-0031

- **V1.** Если готового variant.cw-ram нет, сформировать production archive из штатного RAM flow. В [Validate](../../../src/CircuitWeave.Cli/CSharpHlsOpenRamVariantsCommand.cs) проверить исходные BIR/snapshot, lineage, ordered comparison, фактический runtime и bounded prefix. Не превращать prefix или failed HWIR в полный успешный набор. Принять после воспроизводимого replay и отказа при изменении порядка или входов.
- **V2.** Явно выбрать Actual8080 через ExternalToolStartupSettings. В [physical caller](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/OpenRoadWslPhysicalRun.cs) оставить ValidateProfile и CaptureAsync. Записать Yosys, OpenROAD, PDK, libraries, constraints, netlist, команду, exit, отчёты и их digest. Проверять право локального использования и допустимость инструмента. Успех требует реального завершённого запуска. Supplier approval → [PQ-14/15](../QualificationTrustPlan/05-physical.md).
- **V3.** Сопоставлять только версии с общими target, constraints, units и сопоставимой методикой. Studio различает измеренное, provider-reported и неизвестное, запрещает рейтинг по отсутствующим значениям. Выход — функционально проверенная кандидатная реализация CandidateOnly. Независимое заключение G5 → [PQ-16](../QualificationTrustPlan/05-physical.md) и [PQ-17](../QualificationTrustPlan/06-verdict.md).

Далее сохранены подробности и история строгой приёмки.


<a id="v1"></a>
## V1 · Bounded comparison и exact replay

[Очередь, пункт 11](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Усечённый prefix или перестановка вариантов может исказить сравнение при reopen.

**Исправление.** Core и Studio проверяют границы, порядок, причины остановки, исходный BIR, semantic snapshot и identity каждого варианта.

**Критерий закрытия.** Совпадают байты exact replay и строки сохранённого сравнения. Отдельно указать покрытие prefix и непроверенный остаток.

### Текущее состояние V1

Host передаёт в Core CLI согласованный intent и bounded budget. `SynthesizeRamAsync` удерживает проверенный префикс через awaited callback. После поиска оставшийся budget ограничивает разбор и проверку prefix. Studio сверяет request, semantic snapshot и исходный BIR, затем каждый row с architecture и HWIR lineage и schedule identity для поддерживающего её профиля до передачи в `PartialRamSearch`. `StudioRoot` и `HardwareSourceExportDialog` показывают только эти проверенные rows, publication остаётся NotRun. Folded replay сохраняет exact certificate и mapping. Structural report ограничен 8 МиБ, exploration — 300 секундами. Количество вариантов и портов ограничивают профили Core.

Studio открывает prefix через `StudioRamSearchPrefixV1.Read`. Для exact HB comparison путь сохраняет входной BIR и требует byte comparison при reopen. `SavedRamVariants.RevalidateAsync` сверяет полную identity pinned comparison, порядок строк и structural metrics. Core `RamEvidenceImport.OpenBound*` и `RamTargetComparison.Rank` связывают candidate, BIR, target, tool и measurement context. CLI Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags собран, 5911 предупреждений и 0 ошибок. Exact replay, отмена и reopen acceptance остаются `NotRun`.

<a id="v2"></a>
## V2 · Поставка EDA

[Очередь, пункт 11](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Совпадение версии инструмента допускает другой дистрибутив или технологические файлы.

**Исправление.** Поставщик EDA передаёт provenance/version, digest, лицензии, SBOM, runtime lock и collateral. Studio сверяет выбранное окружение с pins.

**Критерий закрытия.** Для каждого измерения доступны digest инструмента, библиотек и ограничений технологии. Расхождение исключает перенос результата между поставками.

### Текущее состояние V2

`OpenRoadWslPhysicalRun.RunRamCandidateAsync` и `OpenRoadWslRuntimeSnapshot` связывают candidate с runtime, lock, collateral и технологическими файлами. Локальный proposed lock не подтверждает поставку. Владелец EDA предоставляет provenance исходников и версии, digest дистрибутива, лицензии, SBOM с digest компонентов и утверждение точного runtime lock. G5 evidence пока `EvidenceUnavailable`.

2026-12-22 · Studio UIv2 V2/V3 presentation audit: `HardwareSourceExportDialog.InspectRamTargetAsync` now labels admitted numeric review values as provider-reported target values and displays estimate/measurement classification as `EvidenceUnavailable`; `FormatMeasurementComparison` applies the same notice. Three UI surfaces label `comparison.TargetMeasurements` as target evidence status. Cycle metric names are not used to infer measurement kind: Core `RamEvidenceImport.OpenBoundTarget` v2 requires an observed cycle pair. Producer/target/tool/context comparison gates remain unchanged, and Core review admission remains `EvidenceUnavailable` / `NotRun`. UI presentation change is Implemented and ProductionConnected in the Studio path; cross-project measured evidence, approved EDA provenance/SBOM, and independent G5 qualification remain EvidenceUnavailable/Blocked. V2 and V3 closure criteria remain open. No wire or evidence verdict changed. Tests and Native/Race are NotRun. BuildConfirmed для этого изменения — Studio 6e1c3e6f2c3a8126d17e80b8c0339a677f7a98f2 с локальными A3 guard и тремя presentation-файлами V2/V3, SDK 11.0.101, UIv2 Release x64 win-x64 --no-restore без bridge flags, 154 предупреждения и 0 ошибок (15.52 s). Прежние сборки сохраняют исходные HEAD и флаги.

<a id="v3"></a>
## V3 · Независимое решение

[Очередь, пункт 11](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Решение квалификатора может относиться к другой реализации или окружению.

**Исправление.** После V1/V2, A2, U3 и применимой P2 независимый квалификатор сверяет точные реализации, входы, applied policy и evidence.

**Критерий закрытия.** Сохранить CandidateOnly до G5. Приложить решение с областью действия и pins. Изменение identity требует нового решения.

### Текущее состояние V3

V3 зависит от V1, V2, A2, U3, применимой P2 и независимого G5 по точным реализациям на одинаковых входах, target, toolchain и constraints. Владелец квалификации хранит отдельные correctness и physical verdict. Structural и estimated metrics остаются отдельными от измеренных. Core и Studio сохраняют `CandidateOnly` до независимого решения. Защищённые U3/P2 и необходимые входы G5 не готовы, поэтому verdict остаётся `Blocked`.

V1 folded v2 producer checks complete row count and prefix lineage before serialization. BuildConfirmed CLI SDK 11.0.101 Release net11.0 --no-restore, 5060 warnings / 0 errors. Archived exact replay and Native/Race remain NotRun. See Core/HB handoff.

V2 22.12.2026: production OpenROAD WSL lock/runtime paths remain missing. Adjacent experimental lock has a stale apt package-inventory pin. See exact digests and supplier/Studio acceptance in handoff Core/HB. V2 Blocked, V3 CandidateOnly, no native execution.

2026-12-22 · V3 duplicate implementation guard: `RamTargetComparison.Rank` now rejects repeated HWIR/RTL digest pairs across the full candidate inventory, including non-first rows. Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813 with existing local changes; SDK 11.0.101 Release net11.0 `--no-restore`, 8 production references/assets, 1038 warnings and 0 errors. No CLI or Studio production caller is connected; G5 remains Blocked and CandidateOnly is retained. Tests and Native/Race NotRun.

### 2026-12-22 · V1 · cancellation before result emission

`CSharpHlsOpenRamVariantsCommand.Run` checks cancellation after manifest validation and before writing open/compare output. Exact archive closure still requires the production `variant.cw-ram` input with BIR and pins. Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813, CLI Release net11.0, SDK 11.0.101, --no-restore, no bridge flags, 19 references/assets, 1692 warnings and 0 errors. Native/Race NotRun.`

### 2026-12-22 · V2 · OpenROAD snapshot с ограниченным чтением

Studio ограничивает выделение буфера lock проверенной длиной. Runtime и collateral хешируются по точной длине с проверкой EOF, чтобы изменение файла при чтении давало отказ до private staging. Lock schema и pins сохраняются. V2 ждёт утверждённые поставщиком package/runtime lock, provenance, лицензии, SBOM и collateral. Provider-reported данные сохраняют прежний статус, V3 остаётся CandidateOnly до G5. Native/Race NotRun.

### 2026-12-22 · V1 · повторная сверка kind в inventory

В Core `CSharpHlsOpenRamVariantsCommand.Validate` добавлена проверка kind для variant-set/v5. Reader сверяет camelCase kind дочернего manifest с enum kind в публикации и проверяет ожидаемые типы для transition-design, transition-rtl, ram-architecture-lineage, ram-allocation, ram-loop-bound и transition-provenance. Проверка выполняется при open/compare и через `ValidatePending` перед commit. Формат не менялся, v1–v4 сохраняют прежний маршрут. Core `fbf80bef58be0f89535d5d7ac4d7686a569c6afa` с локальными V1 и P1/U3 изменениями; C Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 19 transitive project/assets, 895 предупреждений и 0 ошибок. Exact архив `variant.cw-ram` с BIR и pins остаётся `EvidenceUnavailable`; replay и comparison acceptance — `NotRun`. Native/Race и тесты `NotRun`.

### 2026-12-22 · V3 · rank checks before incomplete evidence

V3 SDK API теперь ранжирует distinct exact issued HWIR/RTL по полному candidate inventory даже при отсутствующем target observation; недостаток observation фиксируется после rank checks как incomplete evidence. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс локальные изменения; O Release `net11.0`, SDK 11.0.101, `--no-restore`, без flags, 8 project/assets, 1038 warnings, 0 errors. G5 и `CandidateOnly` без изменений; V1/V2 открыты. Native/Race и tests `NotRun`.

### 2026-12-22 · V1 · проверка дочернего inventory v5

Core `CSharpHlsOpenRamVariantsCommand.Validate` для variant-set/v5 сверяет case-insensitive уникальность путей дочернего inventory, отклоняет зарезервированный `studio.project.json` и сверяет точную длину файла до выделения и чтения. Проверка подключена к open, compare и `ValidatePending`; чтение v1–v4 сохраняется. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальными правками; C Release net11.0, SDK 11.0.101, `--no-restore`, 19 references/assets, 895 warnings и 0 errors (3.87 s). Exact replay ждёт `variant.cw-ram` с BIR/snapshot/runtime pins, ordered comparison и bounded prefix. V2 ждёт supplier approval, V3 — G5; `CandidateOnly` сохраняется. Native/Race и тесты `NotRun`.

### 2026-12-22 · V2 · Actual8080 OpenROAD tuple

Studio `7303b17881eb6da90ee337e1c50950369e63e03b` содержит отдельный proposed профиль `samples/Actual8080`. Static inventory сверяет 458 файлов и 233367374 байта, zero drift. Lock SHA-256 `fe1f321f1b93f922200968146c8725835bebceb0d1bbb7a6546e9873eb4ef78b`, profile identity `db3d3dc20fa3edd2c97a02102da6bb2ba6906f01dff658db9732f76d8739aa4`; три collateral pins совпали. Этот tuple уточняет историческое отсутствие путей в другом sample. Approval package/provenance, licenses, SBOM и native evidence ждём от supplier. V2 Blocked, V3 сохраняет `CandidateOnly` до G5. Сборки не выполнялись; Native/Race и тесты `NotRun`.

### 2026-12-22 · V2 · локальный запуск со стороны Studio

Явный startup profile Actual8080 использован со штатным UIv2 маршрутом `OpenRoadWslPhysicalRun.RunAsync` на `scalar_addw_preview` из HybridCPU. Tcl metrics-only завершается штатно, Base64 выдаётся через закрытые файлы guest tmpfs после завершения обоих OpenROAD процессов. Изолированный запуск Ubuntu-24.04 дал `CompletedUnqualified`, 150 mapped/placed, experimental slack −1.454103 ns, router-reported 0 DRC. У GetLow отсутствует SKY130 cell mapping. Independent DRC и G5 остаются NotRun. ZIP со входами и отчётами `artifacts/repairplan-review-20261222/actual8080-profile-scalar-addw-openroad.zip`, SHA `63447b2efc9fb3e06e4b76d652b578a79430674318ca489227cddf6f5251b56d`; 21 entry digest и длина подтверждены по receipt. Exact tuple и scope в handoff Studio.
