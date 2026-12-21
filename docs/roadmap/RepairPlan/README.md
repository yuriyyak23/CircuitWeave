# CircuitWeave 4.0 · План модернизации production-кода

## Сверка внешнего аудита от 21 декабря 2026 года

Источник пользователя — файл CircuitWeave_4_0_Delta_Audit_f09c4eac_2026-12-21.md, SHA-256 7271edc1d8b0c69e18f84e300b7549f3df17e95dc375330a5482e91483bdc3e6. [Исторический аудит](../CircuitWeave_4_RU.md) сохраняется отдельно. База нового отчёта — Core f09c4eacbc6725f531fda897dc2edcb24dcb23b5, Studio ca96ad2def56c04e147725c47394a05e91d77c24, HB 4f464621160539522c2f07d40134b8a19c8b6cf8. Проверены текущие Core 5090d7faafd11019e8905f24dfce3ca3ce1d65c2, Studio 858fb74045a250144362ef450261c000c2ad3ff0 с локальными изменениями, HB без смены HEAD. Метаданные CI из отчёта относятся к его базе. Сырые логи не проверялись. Сохраняются G1–G5 и исходный граф зависимостей.

| AUD-Δ | Production и решение по плану |
|---|---|
| 01 | [P1/P2](02-policy.md) · CSharpHlsCompileService возвращает AppliedRunAuthorityUnavailable. Нужны isolation receipt, применимые lock и отдельные решения. LegacyStrict сохранён. |
| 02, 03, 17, 18 | [U1/U3](05-workspace.md) · StudioWorkspaceLoader.OpenCoreAsync → StudioRoot.TryAccept через accepted workspace. Локальные Release ToolProviders и UIv2 x64 win-x64 без bridge flags собраны. Это не воспроизводит CI обычного импорта, schema и consumer. Причина casing не установлена. |
| 04, 05, 08, 11 | [H1–H3](01-capture.md) и [X1/X2](04-host.md) · ExactEvaluationV1 сохраняет ordered-update-match-trace как недостающий вход. Нужны утверждённые SDK и парные DLL, допущенный capture и живой executor. Причина HB CI не выведена из старого лога. |
| 06, 09 | [COST1/2](09-cost.md) · LatestOperation и cumulative metrics недостаточны для сопоставимого A/B/A. Сначала R1/R2 и одинаковые pins, операция, applied policy. |
| 07, 13, 16, 19 | [SEM1/2](06-semantics.md) и [A1/A2](07-architecture.md) · сверить CFG, latch и backedges с materializer до расширения modulo lowering. |
| 10, 14, 22 | [V1–V3](08-variants.md) · bounded replay сохраняет CandidateOnly. Нет независимых G5, сравнимых физических измерений и утверждённой EDA-поставки. |
| 12 | [R1/R2](03-retention.md) и [U3](05-workspace.md) · у исходного Core commit есть проверка identity под lock, у Studio есть владелец попытки. Диагностическое чтение не разрешает admission. Race acceptance NotRun. |
| 15 | [P15](../../../.github/workflows/cw-p15-doc-audit.yml) получает только Core. В TEST_TODO и unified-refactoring/README восемь ссылок требовали соседнего checkout Studio. Заменены на закреплённые файлы ca96ad2, наличие проверено по Git tree. QA подтвердил P15 на c1a77a3, см. [N13](#baseline). |
| 20, 21 | [A3](07-architecture.md) · структурная привязка портов по пути экземпляра доступна. Для mapping физических операций вне top, protocol и внешнего IP нужны явные контракты Core. |

## Срез R2 и U3 · 21.12.2026

Исходный HEAD Core `c1eed4df9e4cf289093d2080fbbb46f2cd70b516`, Studio `dea1a5c480e7b95f4acd7a723527ad7f0ea8b795`, HB `60c8e7fb1a560923266113466f0fede3abf89923`. До работы в Core изменена фаза 05, в Studio изменён WorkspaceReload.Smoke/Program.cs. В запрошенных production-путях Studio и HB исходный git status --short пуст.

Во время работы внешние коммиты сменили HEAD на Core `d3f4b61ae67ad8e53350dbe03ae638ff6041769b`, Studio `431bc2186155c2e870168dfaeb6a42c1bc845fe9`, HB `4f464621160539522c2f07d40134b8a19c8b6cf8`. В этих ревизиях присутствуют изменения [Core publisher и variant set](03-retention.md) и [Studio RAM catalog](05-workspace.md). В HB между указанными ревизиями изменены только тесты. Ревизии не являются утверждёнными pins.

Все сборки ниже выполнены с `dotnet build <проект> -c Release --no-restore` на рабочем дереве. C означает CLI Core с зависимостями без bridge flags, H означает HardwareBridge.CSharpCapture, S означает Studio ToolProviders с Integration и UIv2 без bridge flags, для UIv2 дополнительно `-p:Platform=x64 -r win-x64`. Запись в BuildConfirmed относится только к перечисленной части конфигурации. Защищённые сборки Blocked до независимого утверждения DLL и SHA-256. В колонке интеграции учитывается передача между репозиториями для заявленного сценария. Предыдущие статические подтверждения ниже сохранены как исторические.

| ID | Implemented | ProductionConnected | CrossProjectIntegrated | BuildConfirmed | Владелец, недостающий вход и зависимые задачи |
|---|---|---|---|---|---|
| H1 | Частично | Проверка pins | Blocked | H | Поставка HB и governance, G1 с подписью и lock → H3 |
| H2 | Частично | Проверка SDK и импортов | Blocked | H, C без SDK | HB и Core, полный порядок updates и совместимый codec → H3 |
| H3 | Частично | Диагностика | Blocked | H, C без SDK | HB и Core, G1 и допущенный G2 с Csc/generator receipt → X2 |
| P1 | Частично | Отказ explicit | Нет | C | Core, isolation receipt и atomic applied writer → P2 |
| P2 | Reader | LegacyStrict и отказ explicit | Нет для explicit | S | Studio, применённый P1, lock и независимое решение по режиму → U3, V3 |
| R1 | Частично | Retention при наличии SDK | Blocked | H, C без SDK | HB и Core, проверенная живая аренда и поставка → X2, COST1 |
| R2 | Частично | Обычная публикация и сверка | Нет для resume | C, S | Core и HB, resumed result из X2 и G4 → U3, COST1 |
| X1 | Частично | Проверки host | Blocked | C, S без SDK | Владельцы host и HB, launcher, challenge и изоляция G3 → X2 |
| X2 | Частично | Нет доверенного сквозного запуска | Blocked | Blocked | Core и Studio, H3, R1, X1 и G3 → U2, R2 |
| U1 | Да для open | Loader и last-good | Не подтверждено на новом комплекте | S | Studio, обычное открытие и гонки G4 → U3 |
| U2 | Частично | Доставка обычных результатов | Нет для X2 | S без SDK | Studio, точный ответ X2 → U3 |
| U3 | Частично | RAM save, HB reconcile, pinned open и claim | Локальный private-file/v2 v8 подключён; защищённая интеграция Blocked | S без SDK, C | Studio и HB: утверждённые DLL/SHA-256, G4 и применимая P2; U2/R2 → V3. Native/race NotRun |
| SEM1 | Частично | BIR и interpreter | Не подтверждено | C | Core, сопоставление переходов с materializer → SEM2 |
| SEM2 | Частично | Поддерживаемые схемы snapshot | Не подтверждено | C | Core, подтверждённое подмножество SEM1 и replay → A3 |
| A1 | Частично | Ограниченный календарь | Не подтверждено для расширения | C | Core, подтверждение legality новых циклов → A2 |
| A2 | Частично | Поддерживаемый lowering и replay | Статически для прежнего подмножества | C, S | Core, verifier и materializer для новых форм → A3, V3 |
| A3 | Частично | Graph v2 и fixed-bindings | Только прежние схемы | C, S | Core, export mapping, clock/reset, protocol и IP provenance → Studio reader |
| V1 | Частично | Bounded comparison и replay | Статически для ограниченного пути | C, S | Studio и Core, точный replay с U3 и P2 → V3 |
| V2 | Частично | Диагностический импорт | Нет для выпуска | S | Поставка EDA, SBOM, lock, LEF и единый measured baseline → V3 |
| V3 | Нет для verdict | CandidateOnly | Blocked | Blocked | Независимый владелец G5, V1, V2, A2, U3 и применимая P2 → квалификация |
| COST1 | Счётчики | Частично | Нет выборки | C, H, S без SDK | Core, HB и Studio, R1/R2 и одинаковые pins, входы, операция и policy → COST2 |
| COST2 | Нет | Нет | Blocked | NotRun | Владелец измеренной операции, baseline COST1 → повторное измерение |

Native execution и race acceptance остаются NotRun. Для независимых решений, provenance поставки и G5 сохраняется EvidenceUnavailable. [U3](05-workspace.md) удерживает исходное HB proposal и staging до одноразовой сверки в той же сессии; повторный CAS исключён. Защищённая сборка с утверждёнными DLL и SHA-256 и отдельная проверка G4 остаются недоступны. Core private-file/v2 в локальном профиле и Studio receipt v5–v8 обеспечивают доставку и сверку результата одной исходной попытки: v6 поддерживает пустой stdout, v7 — строгий префикс, v8 — подтверждённый ответ при ограниченном nonzero exit с пустым stderr и проверкой inventory. Профили v2–v4 используют stderr/v1; чтение v5–v7 сохранено. Core после ошибки Move сверяет установленный файл с дескриптором исходной попытки; при временном отказе чтения удерживает результат и блокировку для одной сверки без повторного Move. UIv2 удерживает CommitUnknown в текущем контексте для одноразовой диагностики. Отказ Core и отмена сохраняют fail-closed. Подробности ограничений приёма в [фазе U3](05-workspace.md). Статус G3/G4 не изменён.

Цель — возобновлять компиляцию по одобренным входам, публиковать выбранный результат без потери identity и сравнивать реализации одного BIR по проверяемым данным. [Аудит от 20.12.2026](../CircuitWeave_4_RU.md) описывает исходную точку. Исторический срез ниже сохранён для трассировки. Текущее состояние исполнения приведено далее.

<a id="execution-a2-v3"></a>
## Срез исполнения A2–A3 и V1–V3 · 20.12.2026

| Область | HEAD и значимые локальные изменения |
|---|---|
| Core | `0649430c8800d00fe0d704cd9648bb1398921c61`. Изменены CLI `CSharpHlsCompileService{,.Ram}`, `CSharpHlsProduceCommand.Transition`, `Program`, orchestration `HardwareCompiler.Writeback` и `RamWritebackHeaderFusion`. Добавлен `HardwareCompiler.FoldedSearch.cs`. |
| Studio | `8d069ef1ac35f3e4ad0c3bc08c59e143b3dcce8a`. Изменены Integration, ToolProviders и UIv2, включая `RamVariantComparisonV1`, `StudioHierarchyValidator`, `CSharpHlsProducerHost`, `CSharpHlsRamCatalog`, `StudioRoot`, `CSharpHlsBuildCoordinator`, диалоги и inspector. Добавлен `StudioRamFoldedSearchV1.cs`. |
| HB | `60c8e7fb1a560923266113466f0fede3abf89923`. `git status --short -- Compilers/HybridCPU_Compiler/HardwareBridge` пуст. Изменения HB в этом срезе не заявлены. |

Это рабочие деревья, а не утверждённые deployment pins. Для воспроизведения сверить `git rev-parse HEAD` и `git status --short -- <область>`. Локальные изменения Studio также включают `CompiledDesignCatalog`, `StudioArchitectureCapabilities`, `CSharpHlsPartialRamStages`, `SavedRamVariants` и `WorkspaceLoadCoordinator`.

| Узел | Маршрут и файлы | Граница и следующий вход |
|---|---|---|
| A1/A2 | Общий календарь и ограниченный RAM modulo lowering подключены к verifier и materializer. Folded writeback v6–v9 проверяет certificate, HWIR и для v7/v9 mapping pins. [Core folded search](../../../src/CircuitWeave.Orchestration/HardwareCompiler.FoldedSearch.cs), [writeback](../../../src/CircuitWeave.Orchestration/HardwareCompiler.Writeback.cs). | Совместимость подтверждена статической сверкой Core → Studio для opt-in путей. Реальное исполнение RTL и race acceptance — `NotRun`. Общие циклы за пределами поддерживаемого подмножества остаются закрытыми. |
| A2 search / V1 | [Studio reader](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioRamFoldedSearchV1.cs) и [host](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs) согласуют opt-in folded v1/v2. V2 отдаёт упорядоченный непубликуемый префикс при истечении бюджета и кооперативной остановке. Полный результат допускает отдельный выбор и replay. [Каталог v5](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsRamCatalog.cs) сохраняет точный отчёт и родительские pins. | Кнопка остановки основного поиска появляется при подтверждённых capabilities Core `ram-folded-search-cancellation-v1` и `ram-folded-search-stop-file-v1`. ToolProviders владеет маркером остановки в приватном каталоге вызова и принимает `Cancelled` с exit 130 после проверки доступных checkpoint. Закрытие окна и жёсткая отмена используют прежний cleanup. Native execution и race acceptance остаются `NotRun`. |
| A3 | Graph v2 и fixed-bindings/v4 согласуют точный HWIR, root и source pins. [Hierarchy validator](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.Integration/StudioHierarchyValidator.cs) проверяет occurrence, port и channel facts; [inspector](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/Panels/ObjectInspectorProjection.cs) показывает принятые данные. Opt-in RAM graph требует финальный unranked cyclic publication. | Core/Studio соединены для указанных ограниченных маршрутов. Общая cross-instance source→physical mapping, channel protocol и независимая IP implementation authority остаются открытыми. Владелец Core export должен предоставить новый контракт и доказуемую provenance до подключения Studio. |
| V1–V3 | V1 показывает bounded structural comparison и `CandidateOnly`. V2 проверяет точного принятого кандидата, исходные bytes binding v3 и манифеста и полный набор исходных файлов отчёта для сравнений с общим контекстом измерений. | Локальные файлы Actual8080 совпали с pins runtime и collateral. В HybridCPU отсутствует OpenROAD lock и расходятся обе LEF. Для выпуска V2 нужны утверждённые provenance/SBOM и сопоставимый measured baseline. Для V3 нужны независимые semantic/reset/hold и physical evidence по G5. [Матрица V2](08-variants.md#v2). |

`BuildConfirmed` относится только к выполненным production-конфигурациям. Подтверждены Core Orchestration и CLI с `--no-restore -p:TargetFramework=net11.0`, Studio Integration и ToolProviders с `-c Release --no-restore`, UIv2 с `-c Release --no-restore -p:Platform=x64 -r win-x64`. Защищённые bridge flags, deployment approval, native execution и race acceptance этим не подтверждены. Команды и условия выбора проектов приведены в [разделе сборок](#build). Сборка с утверждёнными HB pins остаётся отдельной проверкой.

| Маршрут | Implemented | ProductionConnected | CrossProjectIntegrated | BuildConfirmed |
|---|---|---|---|---|
| A2, поддерживаемый folded lowering, выбор и точный replay | Да | Да | Да | Да |
| A3, Graph v2 и поддерживаемая публикация fixed-binding/RAM | Да | Да | Да | Да |
| V1, истечение бюджета и кооперативная остановка folded v2 в основном диалоге RAM | Да | Да | Да | Да |

Для этих маршрутов `CrossProjectIntegrated` означает статически проверенную цепочку Core → Studio. Native execution и race acceptance — `NotRun`.

Фактически подтверждённые команды ниже. Ссылочные команды раздела сборок с bridge flags требуют отдельного утверждения.

~~~powershell
# Core
dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj --no-restore -p:TargetFramework=net11.0
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj --no-restore -p:TargetFramework=net11.0
# Studio
dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore
dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64 -r win-x64
~~~

В текущей сессии выполняются статическая сверка и выборочные production-сборки с `--no-restore`. Тесты для Core и HardwareBridge по [TEST_TODO.md](../../TEST_TODO.md) создают и запускают только субагенты. Основной исполнитель ведёт production-изменения и статическую сверку. Внешние receipts остаются самостоятельными условиями приёмки. Проект CircuitWeave.Studio.WinUI полностью исключён. В HybridCPU разрешена область HardwareBridge, зависимости Companion перечислены в [H2](01-capture.md#h2).

### Повторная сверка V2

На входе сверены Core `c6f8abec76a4af9311d105e4ff654e64895ac5f5`, Studio `d2fbf8732db4fc2d4a6f9b5cf9850062466f1aa7` и HB `60c8e7fb1a560923266113466f0fede3abf89923`. До начала сверки были локальные изменения в фазе 07 и UIv2 (`StudioRoot`, `RamArchitecturePresentation`). При итоговой сверке Studio HEAD `672f86246c1cb5aa82a0482de71f7a0c1a119663` включает прежние изменения UIv2 и лимит V2. Область HB чиста. В V2 повторно проверены digest обоих Yosys inventories, длина и digest файлов OpenROAD из lock Actual8080, а также Liberty и обе LEF обоих профилей. Для повторной сверки поставки и точных входов от независимого измерителя см. [фазу 08](08-variants.md#v2).

Граница A2 → V2: Studio проверяет capability финальной публикации и replay mapping, затем добавляет `--writeback-memory-mapping-sha256` из одобренной альтернативы один раз после проверки capability. Core принимает его вместе с certificate и HWIR pins. Старые replay-вызовы без mapping pin используют прежнюю ветвь. Статическая сверка подтверждает передачу; native replay остаётся `NotRun`.

## Срез и порядок чтения

| Репозиторий | HEAD, к которому привязаны номера строк | Локальные изменения до плана |
|---|---|---|
| [Core](../../../) | `2304b5c847697fe818a7d8794050d376d90101a0` | Неотслеживаемый пользовательский [аудит](../CircuitWeave_4_RU.md). В production изменений нет |
| [Studio UIv2](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/) | `024f22bec015e79a05c6df1d57cea29d4cf90cf6` | В UIv2, Integration, ToolProviders, Contracts, Model и docs изменений не найдено |
| [HybridCPU Compilers · HB](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/) | `05b103b3c2c9ddb862abd23b13515d1632e6f725` | В HardwareBridge изменений не найдено |

[Инструкция Core](../../../AGENTS.md) отделяет долг проверок от функционального развития. [Очередь](../../TEST_TODO.md) остаётся без правок. В проверенных родительских и рабочих каталогах Studio и HB дополнительных AGENTS.md не найдено. Старые базы в [Core status](../../current/STATUS.md#L3), [Core handoff](../../current/CORE_AD_HANDOFF_20261219.md#L3) и [Studio status](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md#L3) отличаются от HEAD. Приоритет имеют текущие вызовы. Упомянутое в [§I](../CircuitWeave_4_RU.md#L24) приложение Cxx/Hxx/Sxx отсутствует в локальном аудите, который заканчивается [§XIV](../CircuitWeave_4_RU.md#L524). Эти метки не использовать как подтверждённые ссылки или идентификаторы стадий.

1. Найти задачу ниже и проверить только её входы. Из соответствующего корня выполнить `git rev-parse HEAD` и `git status --short -- <пути из задачи>`. Проверить перечисленные объявления и прямые вызовы. При расхождении строк найти символ в том же файле, при изменении схемы пересмотреть producer и непосредственные consumers этой границы. Не перезаписывать рабочие изменения.
2. Брать первый доступный узел. Номер файла определяет порядок чтения и последовательность при одном исполнителе. Независимые части поздних фаз можно начинать сразу. Владелец контракта фиксирует поля и пределы до раздачи consumer-задач. У каждого общего файла один редактор на время интеграции, особенно CLI, CSharpHlsProducerHost и StudioRoot. Остальные готовят свои непересекающиеся методы в отдельных файлах либо передают изменения владельцу.
3. Для каждого узла отмечать отдельно `Implemented` (реализация есть), `ProductionConnected` (назван достижимый production-вызов и его условия), `CrossProjectIntegrated` (согласованные поставки и подтверждённая передача), `BuildConfirmed` (успешная сборка конкретной конфигурации с ревизиями и pins). В текущем срезе первые две оценки применимы только к указанным существующим путям. Для новой сквозной цепочки CrossProjectIntegrated и BuildConfirmed не установлены. Native execution и race acceptance — `NotRun`. Недостающие независимые свидетельства — `EvidenceUnavailable`.

## Граф и владельцы

| Файл и задачи в порядке исполнения | Старт, передача результата и параллельность |
|---|---|
| 01 · [H1](01-capture.md#h1) / [H2](01-capture.md#h2) → [H3](01-capture.md#h3) | HB governance и evaluation независимо. HB Csc и Core admission соединяются после согласования closure. Положительный вход требует G1 |
| 02 · [P1](02-policy.md#p1) → [P2](02-policy.md#p2) | Core и Studio готовят контракт независимо от capture. После фиксации схемы P1 параллельно готовить reader P2 и publisher R2 |
| 03 · [R1](03-retention.md#r1) → [R2](03-retention.md#r2) | HB и Core готовят retention сразу. R2 реализует recovery и публикацию, её подключение к resumed result после X2 |
| 04 · [X1](04-host.md#x1) → [X2](04-host.md#x2) | Core host и ToolProviders готовят X1 независимо. Включение X2 после H3, R1, X1. UI caller принадлежит U2 |
| 05 · [U1](05-workspace.md#u1) → [U2](05-workspace.md#u2) → [U3](05-workspace.md#u3) | UIv2 начинает с обычного open и read-only представления. U2 требует X2, U3 требует U2, P2 и R2 |
| 06 · [SEM1](06-semantics.md#sem1) → [SEM2](06-semantics.md#sem2) | Независимая линия Core. Сначала фиксировать семантику ограниченного CFG на общем interpreter/materializer, затем обобщать |
| 07 · [A1](07-architecture.md#a1) → [A2](07-architecture.md#a2) → [A3](07-architecture.md#a3) | После SEM2. Подготовка solver параллельна календарю ресурсов, подключение после A1. Mapping и hierarchy после A2 параллельно V3 |
| 08 · [V1](08-variants.md#v1) / [V2](08-variants.md#v2) → [V3](08-variants.md#v3) | Сразу доступны сравнение текущих кандидатов и проверка поставки EDA. Полный поток после A2, подключение к принятой публикации после U3 и P2. Независимые решения даёт G5 |
| 09 · [COST1](09-cost.md#cost1) → [COST2](09-cost.md#cost2) | После R1/R2 параллельно архитектуре. Оптимизировать только при наличии сопоставимых данных |

**Критический путь** проходит через H1 + H2 → H3 → активация R1 → X2 → U2 → подключение R2 → U3 → V3. Подготовка R2 не требует готового X2. Таким образом, взаимные ссылки [N02](../CircuitWeave_4_RU.md#L450) и [N07](../CircuitWeave_4_RU.md#L455) относятся к разным моментам. SEM1 → SEM2 → A1 → A2 входит в V3 со стороны синтеза. Ни G5, ни Qualification не являются входом для разработки кандидатов.

<a id="gates"></a>
## Условия входа и текущие исправления

| Условие | Состояние, ответственный и недостающее подтверждение | Зависимые узлы |
|---|---|---|
| [G1](../CircuitWeave_4_RU.md#L467) | Blocked · независимый владелец HB deployment и сборщик Core. Требуются защищённый ref, раздельные governance и observer, проверенная подпись для фактических DLL, runtime, manifest, capabilities, SID и selection. Локальный HEAD не доказывает защиту ref | H1, H3, активация R1 и X2 |
| [G2](../CircuitWeave_4_RU.md#L468) | Blocked · HB и Core. Нет нового допущенного неизменённого Actual8080 ADC с closure, независимыми Csc/generator и isolation receipts, подтверждённой неизменностью исходников. Нужен также разобранный отказ codec/importer | H3, X2, U2–U3 для этого маршрута |
| [G3](../CircuitWeave_4_RU.md#L469) | Blocked · Core host, HB authority и Studio ToolProviders. Отсутствует согласованный выдающий challenge launcher с проверяемой изоляцией, живой вызов и его exact stage receipt. [Состояние потребителя](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsBridgeWorkspace.cs#L224) | X2, U2, окончательная интеграция R2 |
| [G4](../CircuitWeave_4_RU.md#L470) | Partial · HB, Core Publishing и Studio. Требуются действующая authority, согласованная публикация, внешнее подтверждение обычного открытия и сохранения last-good при stale, cancel, разрыве после CAS, конкурентной записи, restart и GC | U3, долговременная привязка V1–V3. COST1 может измерять реализацию без утверждения приёмки |
| [G5](../CircuitWeave_4_RU.md#L471) | Blocked · независимые владельцы семантической проверки, RTL и физических результатов. Нет решений для одного unchanged MAC, трёх вариантов и одного target/constraints/toolchain | V3 и утверждения о корректности, качестве, Qualification |
| [Явные режимы](../CircuitWeave_4_RU.md#L320) | Blocked · Core policy и deployment owner. Нет атомарного applied-run, Engineering lock и отдельного qualification verdict по применимости. Предложенный [ADR-0023](../../adr/ADR-0023-validation-modes.md#L3) требует согласования | P1/P2 и U3 только в явных режимах. LegacyStrict остаётся доступен по текущим правилам |

<a id="baseline"></a>
### Исторические отказы и N13

N13 как работа над документацией и QA вынесен из production-фаз. Владелец HB передаёт разбор инвентаря в H2 до заявления G2. Core закрыл замечание о локальных ссылках P15 отдельно от фаз 01–09. Не препятствует подготовке H2.

[§VIII.2](../CircuitWeave_4_RU.md#L337) — исторические результаты. Доли 7/8, 0/3 и 0/2 не перенесены на текущие HEAD. Для смены статуса нужен уже существующий независимый результат на совместимых revisions. Здесь не выполнять указанные проверки.

* **Studio, N01.** Windows first commit, обычный open, S03 rename и ALU duplicate manifest требуют подтверждения через [U1](05-workspace.md#u1). Три policy baseline зависят от P2. Для ConsumerE2E, ReadOnlyProjectGateway, No-EDA и CS0117/CS0234/CS0246 владелец Studio должен предоставить актуальное подтверждение совместимости. В production существуют [CSharpHlsProducerRun](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L518), [вызовы helpers](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L3461), private [RequestUsesGeneratorAttestation](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L3628) и [ValidateRequestToolchain](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/External/CSharpHlsProducerHost.cs#L3662). ReadCapturedArtifacts в разрешённой production-области не найден. Не открывать private API ради старого потребителя. Исправление проверочных проектов OutOfScope. Закрытие общей Studio baseline остаётся Blocked для заявления G4.
* **HB, N03/N13.** Для HB-INT-05 владелец projection сверяет утверждённые blob IDs, роли и семантический diff инвентаря (60,20) и (60,21). Исходная пара манифестов и её одобрение отсутствуют. Не менять ожидание. Для HB-INT-06 нужны точный отказ codec и protected importer. Для R0-01 причина no-source-write не установлена, нужен привязанный к тому же корню receipt [H3](01-capture.md#h3). Изменения проверок OutOfScope.
* **Core, N13.** [Ссылка Studio в unified-refactoring](../unified-refactoring/README.md#L10) разрешается в этой локальной раскладке. После закрепления Studio ca96ad2 [QA](../../current/REPAIRPLAN_QA_HANDOFF_20261221.md) подтвердил изолированный checkout Core c1a77a3e69e5871b8b0c42eb4deb4e727ea6ea37 без соседних репозиториев. Live audit PASS, unit 2/2 PASS. Доступность удалённых ссылок этим прогоном не проверялась.

## Матрица покрытия

Closed означает закрытие ровно названного дефекта по локальному коду. Partial оставляет ограничение в рабочем пути. Open означает требуемое изменение. Blocked требует указанного внешнего факта или контракта. OutOfScope выводит действие за границы разрешённой работы. Прямая ссылка задачи ведёт к вызовам, файлам и критериям. [§XI](../CircuitWeave_4_RU.md#L409) не даёт оснований автоматически закрывать старые группы.

| Замечание | Статус | Основание | Задачи |
|---|---|---|---|
| [AUD-Δ01](../CircuitWeave_4_RU.md#L415) | Partial | Чтение отказа Closed в узком объёме. В CLI при policy options до сих пор выбирается refusal, applied binding отсутствует. | [P1](02-policy.md#p1) · [P2](02-policy.md#p2) |
| [AUD-Δ02](../CircuitWeave_4_RU.md#L416) | Partial | Есть loader seal, gates и TryAccept, нет подтверждённой Windows приёмки первого открытия, reload и last-good. | [U1](05-workspace.md#u1) · [U3](05-workspace.md#u3) |
| [AUD-Δ03](../CircuitWeave_4_RU.md#L417) | Blocked | Исторические CS0117/CS0234/CS0246. Совместимость проверочных проектов не подтверждена. Изменения этих проектов OutOfScope. | [условие N01/N13](#baseline) |
| [AUD-Δ04](../CircuitWeave_4_RU.md#L418) | Blocked | Проверка approval реализована. Независимое подтверждение protected ref отсутствует. | [H1](01-capture.md#h1) |
| [AUD-Δ05](../CircuitWeave_4_RU.md#L419) | Blocked | Нет рассмотренной пары blob inventories для HB-INT-05. Разница tuple не определяет дефект producer. | [условие N01/N13](#baseline) |
| [AUD-Δ06](../CircuitWeave_4_RU.md#L420) | Partial | Есть слабый кэш по ключу и сравнение manifest. Экономия и повторное извлечение при restart не измерены. | [R1](03-retention.md#r1) · [COST1](09-cost.md#cost1) |
| [AUD-Δ07](../CircuitWeave_4_RU.md#L421) | Partial | Elastic ограничен fixed parent и GlobalStall. Нет общего replay и доказанного backpressure. | [R1](03-retention.md#r1) · [A2](07-architecture.md#a2) |
| [CWHLS3001](../CircuitWeave_4_RU.md#L422) | Partial | Exact revision и selection обязательны, живой переход через Studio отсутствует. | [R1](03-retention.md#r1) · [X2](04-host.md#x2) |
| [CWHLS3011](../CircuitWeave_4_RU.md#L423) | Open | Evaluation и SDK import оставляют closure неполной, Update наблюдается частично. | [H2](01-capture.md#h2) · [H3](01-capture.md#h3) |
| [CWHLS1017](../CircuitWeave_4_RU.md#L424) | Blocked | Недостаёт независимого подтверждения фактического Csc и цепочки генераторов, включая нулевой выход. | [H3](01-capture.md#h3) |
| [CWHLS2010](../CircuitWeave_4_RU.md#L425) | Open | Нет единой фиксации applied policy и результата. Отказ с null сохраняется. | [P1](02-policy.md#p1) · [P2](02-policy.md#p2) |
| [R4-F12/17/20/23](../CircuitWeave_4_RU.md#L426) | Partial | CFG и memory Phi исполнимы в subset. Общий alias, calls, fault/commit не установлены. | [SEM1](06-semantics.md#sem1) · [SEM2](06-semantics.md#sem2) |
| [R4-F22/23/27](../CircuitWeave_4_RU.md#L427) | Partial | Typed outcome и отдельный publisher существуют. Нет сквозного host и проверенной доставки. | [X2](04-host.md#x2) · [R2](03-retention.md#r2) · [U3](05-workspace.md#u3) |
| [R4-F24–26](../CircuitWeave_4_RU.md#L428) | Partial | Есть reconcile, но нет внешней приёмки retention, GC, restart и A→B→A. | [R1](03-retention.md#r1) · [R2](03-retention.md#r2) · [COST1](09-cost.md#cost1) |
| [R4-F28–36](../CircuitWeave_4_RU.md#L429) | Partial | Групповая оценка. Ограничены общие FU, расписание, overlap и измеренное сравнение. | [A1](07-architecture.md#a1) · [A2](07-architecture.md#a2) · [V3](08-variants.md#v3) |
| [AUD-Δ08](../CircuitWeave_4_RU.md#L430) | Blocked | Роль generated-source совпадает в writer и importer. Отсутствует конкретный отрицательный вход и причина выхода codec 1. | [H2](01-capture.md#h2) |
| [AUD-Δ09](../CircuitWeave_4_RU.md#L431) | Open | Общий ledger и проверки SDK есть. Не установлены длительность lock, объём повторных чтений и доля конфликтов. | [COST1](09-cost.md#cost1) · [COST2](09-cost.md#cost2) |
| [AUD-Δ10](../CircuitWeave_4_RU.md#L432) | Partial | Есть поток и структурный Pareto. Сопоставимых измеренных вариантов нет. | [V1](08-variants.md#v1) · [V3](08-variants.md#v3) |
| [AUD-Δ11](../CircuitWeave_4_RU.md#L433) | Partial | Защищённый API в Core условный. Studio остаётся в InvocationUnavailable. | [X1](04-host.md#x1) · [X2](04-host.md#x2) |
| [AUD-Δ12](../CircuitWeave_4_RU.md#L434) | Partial | LastConfirmedPin и refresh есть. Окно после CAS до Claim и crash recovery не приняты. | [R2](03-retention.md#r2) · [U3](05-workspace.md#u3) |
| [AUD-Δ13](../CircuitWeave_4_RU.md#L435) | Partial | Несколько заголовков и ограниченный helper подключены, внешнего решения об эквивалентности нет. | [SEM1](06-semantics.md#sem1) · [V3](08-variants.md#v3) |
| [AUD-Δ14](../CircuitWeave_4_RU.md#L436) | Open | Хеши runtime есть. Не подтверждены происхождение, лицензии, SBOM, воспроизводимость и откат поставки. | [V2](08-variants.md#v2) |
| [AUD-Δ15](../CircuitWeave_4_RU.md#L437) | Closed | P15 PASS в изолированном checkout Core c1a77a3 по журналу QA. | [условие N01/N13](#baseline) |
| [AUD-Δ16](../CircuitWeave_4_RU.md#L438) | Partial | Консервативный бюджет и отдельный отказ overlap сохранены. Нет общей границы для каждого допустимого CFG. | [SEM1](06-semantics.md#sem1) · [A2](07-architecture.md#a2) |
| [AUD-Δ17](../CircuitWeave_4_RU.md#L439) | Partial | Admission привязан к loader instance. Причина исторических отказов synthetic DTO не доказана. | [U1](05-workspace.md#u1) |

| [§XII](../CircuitWeave_4_RU.md#L443) | Статус | Граница | Исполнение |
|---|---|---|---|
| [N01](../CircuitWeave_4_RU.md#L449) | Partial | Studio admission и last-good, внешняя baseline в условиях выше | [U1](05-workspace.md#u1) · [U3](05-workspace.md#u3) |
| [N02](../CircuitWeave_4_RU.md#L450) | Blocked | Нет защищённого вызова | [X1](04-host.md#x1) · [X2](04-host.md#x2) · [U2](05-workspace.md#u2) |
| [N03](../CircuitWeave_4_RU.md#L451) | Blocked | Не подтверждён свежий допуск | [H1](01-capture.md#h1) · [H2](01-capture.md#h2) · [H3](01-capture.md#h3) |
| [N04](../CircuitWeave_4_RU.md#L452) | Open | Реализован только отказ для явного режима | [P1](02-policy.md#p1) · [P2](02-policy.md#p2) |
| [N05](../CircuitWeave_4_RU.md#L453) | Partial | Общий BIR пока ограничен | [SEM2](06-semantics.md#sem2) |
| [N06](../CircuitWeave_4_RU.md#L454) | Partial | Общий календарь и lowering неполны | [A1](07-architecture.md#a1) · [A2](07-architecture.md#a2) |
| [N07](../CircuitWeave_4_RU.md#L455) | Partial | Недостаточно данных recovery и GC | [R1](03-retention.md#r1) · [R2](03-retention.md#r2) |
| [N08](../CircuitWeave_4_RU.md#L456) | Partial | Структурный поиск без measured frontier | [V1](08-variants.md#v1) · [V3](08-variants.md#v3) |
| [N09](../CircuitWeave_4_RU.md#L457) | Open | Нет базы измерений | [COST1](09-cost.md#cost1) · [COST2](09-cost.md#cost2) |
| [N10](../CircuitWeave_4_RU.md#L458) | Partial | Скалярные roots без общей иерархии | [A3](07-architecture.md#a3) |
| [N11](../CircuitWeave_4_RU.md#L459) | Partial | Нет независимого решения по MAC | [SEM1](06-semantics.md#sem1) · [V3](08-variants.md#v3) |
| [N12](../CircuitWeave_4_RU.md#L460) | Partial | Поставщик есть, цепочка поставки не принята | [V2](08-variants.md#v2) |
| [N13](../CircuitWeave_4_RU.md#L461) | OutOfScope | Отдельная документация и QA, вне production-изменений | [условие N01/N13](#baseline) |

### Трассировка нормативных решений

[Стратегия](../unified-refactoring/STRATEGY_V4.md), [пять пакетов](../unified-refactoring/07_EXECUTION_PACKAGES.md#L6), [потоки M1–M4](../unified-refactoring/03_CIRCUITWEAVE_CORE.md#L13), [M5 и старые R4-F](../../current/CORE_ARCHITECTURE_DELTA_20261218.md#L22), [сводка C1–C6](../../current/CORE_C1_C6_HANDOFF.md#L81) и [аудит §II](../CircuitWeave_4_RU.md#L37) задают разные разрезы одних работ. Идентификаторы без префикса R4 не приравнивать к R4-F.

| Норма и граница | Статус и фактический предел | Задача |
|---|---|---|
| AD-01, AD-02 · DEV-04/05/24 · M2 · C4 · R4-F09/22/23/24/27 | Partial для результата и SDK, M2 Blocked по G2–G4. Общий compilation result отсутствует на части путей | [X1](04-host.md#x1), [U3](05-workspace.md#u3) |
| AD-03 · DEV-01/02/03/08/19 · M1 · C2 · R4-F12/17/20 | Partial, ограничены receiver, helper, независимые объекты и порядок эффектов | [SEM2](06-semantics.md#sem2) |
| AD-03/04 · DEV-09/10/12/23 · M3 · R4-F13/17/18/20/23 | Partial, SSA по банкам не охватывает общий alias и RAW/WAR/WAW | [SEM1](06-semantics.md#sem1), [SEM2](06-semantics.md#sem2) |
| AD-04/05 · DEV-10/11/13/19B/21/23 · M4 · ARCH-01/02 · C3 · R4-F02/07/15/21/25/28/29/31/33/34/35/36 | Partial, нет общей проверенной материализации multi-op FU и циклических расписаний | [A1](07-architecture.md#a1), [A2](07-architecture.md#a2) |
| AD-06/07 · DEV-06/07/15/20 · C1/C5 · R4-F16/19/22/24/25/26 | Partial, production admission Blocked и reuse ограничен authority | [H3](01-capture.md#h3), [R1](03-retention.md#r1), [COST1](09-cost.md#cost1) |
| DEV-14/15/16/17/18/22 · M5 · C6 | Partial, fixed-bindings/v2 и memory map не дают общего instance, channel, IP | [A3](07-architecture.md#a3) |
| ADR-0023, F06/RF6-F03, F11/F12 | Blocked по [Studio handoff](../../../../CircuitWeave-Studio-main/docs/current/UIV2_CONSUMER_20261219.md#L27), нет связанной policy и native acceptance | [P2](02-policy.md#p2), [U1](05-workspace.md#u1) |

Для R4-F01/03–06/08/10/11/14/30/32 статус отдельных критериев **Blocked**, EvidenceUnavailable. [Локальная оговорка](../../current/CORE_ARCHITECTURE_DELTA_20261218.md#L30) не задаёт их отдельного содержания. Владелец Core должен предоставить первичное соответствие до индивидуального закрытия. F30/32 входят только в групповую оценку R4-F28–36. Это не задерживает известные задачи.

**Studio.** [Потребительские срезы handoff](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/STUDIO_CORE_HB_HANDOFF_20261218.md#L48) S1 и S5 — Partial, ordered inventory и receipt [U1](05-workspace.md#u1), S2 — Blocked по [H3](01-capture.md#h3), S3 — Partial, saved pins и reload [U3](05-workspace.md#u3), S4 и связанный S6 — Partial, выбор вариантов и frozen context [V1](08-variants.md#v1). Стадии [S01–S08](../../../../CircuitWeave-Studio-main/docs/current/UIV2_CONSUMER_20261219.md#L29) рассматриваются отдельно. S01–S05 Partial для кандидатных представлений, S06–S08 Blocked для утверждений о trace, verification и физическом результате. Основания — [DECISIONS](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/DECISIONS.md#L6), [UIv2 roadmap](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/README.md#L5), [acceptance](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/docs/unified-refactoring-v2/08_EXECUTION_AND_ACCEPTANCE.md#L14) и [границы Core/Studio](../unified-refactoring/09_UIV2_V2_CROSSWALK.md#L4). Последняя таблица историческая, текущие RAM readers учтены в V1.

**Классы и автоматизация.** В [§IX](../CircuitWeave_4_RU.md#L357) ALU, CRC/FIR, vector/matrix, FIFO/register file, RAM-loop, multi-header, helper, alias-rich, controller и complex HybridCPU остаются Partial на уровне возможностей [SEM1](06-semantics.md#sem1), [SEM2](06-semantics.md#sem2) и [A3](07-architecture.md#a3). Для конкретных неизменённых программ EvidenceUnavailable. Actual8080 ADC Blocked уже на [G2](#gates). Ни один последующий этап не считается пройденным по аналогии. В [§X](../CircuitWeave_4_RU.md#L390) преобразование управления и memory layout ведут SEM1/SEM2, FU, binding, lifetime и регистры — A1, scheduling, pipeline и stalls — A2, интерфейсы — A3, alternatives — V1, incremental — R1/R2, target optimization и verification — V2/V3. Все Partial в указанных узких профилях, независимая оценка Blocked. [§XIII](../CircuitWeave_4_RU.md#L502) — критерий [V3](08-variants.md#v3), без создания примера или запусков в этом задании.

<a id="build"></a>
## Совместимая поставка и выборочные сборки

Три исходных HEAD — координаты для чтения. Они не образуют подтверждённый минимальный комплект запуска. На каждом переходе поставщик сохраняет строгий старый формат и вводит отдельно согласуемую версию. После подключения reader включается новый writer для согласных клиентов. При неизвестной версии — отказ без повторной попытки через менее строгий путь. Старую запись отключать только после обновления всех разрешённых поставок, сохранения чтения архивов и подтверждения совместимости. Не выдавать совместимость за счёт добавления полей в закрытую схему.

* HB → Core → ToolProviders. Владелец HB фиксирует commit, ABI, SHA-256 и MVID DLL, Core фиксирует commit, сборочные флаги, CLI hash и capabilities, Studio — commit и потребляемые версии. Governance независимо связывает этот набор с фактическим runtime и manifest. До этого допустимо только диагностическое чтение и поддерживаемые старые маршруты. Не брать SHA из произвольной локальной сборки как approval.
* Core → Studio. P1/P2 владеют форматом policy, X1/X2 — вызовом и stage, R2/U3 — publication и admission, A3/V1 — mapping и выбором. Studio посылает только одобренный intent. Семантика, scheduling и legality остаются в Core. ToolProviders → UIv2 передаёт неизменяемые результаты, V3 отдельно проверяет независимого поставщика evidence. Один общий статус Success запрещён.
* При исполнении брать только относящиеся к задаче строки ниже. [Core SDK](../../../global.json#L3) и [Studio SDK](../../../../CircuitWeave-Studio-main/global.json#L3) закрепляют 11.0.101. [HB SDK](../../../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj#L3) — net11.0. Для [Core CLI](../../../src/CircuitWeave.Cli/CircuitWeave.Cli.csproj#L22) и [ToolProviders](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj#L12) переменные PowerShell `$dll` и `$sha` должны уже содержать абсолютный путь и независимо утверждённые 64 hex SHA-256 того же HardwareBridge.CSharpCapture.dll. [UIv2](../../../../CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj#L5) — Windows x64, win-x64. Отсутствие pins, assets или подходящего SDK означает Blocked для соответствующей сборки. Не выполнять restore, solution build или неявную замену DLL.

~~~powershell
# HybridCPU Compilers
dotnet build Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj -c Release --no-restore
# Core, защищённый SDK
dotnet build src/CircuitWeave.Cli/CircuitWeave.Cli.csproj -c Release --no-restore "-p:BridgeCaptureAssembly=$dll" "-p:BridgeCaptureAssemblySha256=$sha" -p:BridgeProjectPinV1=true -p:BridgeTransitionReuseV1=true -p:BridgeProtectedDeploymentV1=true
# Studio
dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore
dotnet build src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj -c Release --no-restore "-p:BridgeCaptureAssembly=$dll" "-p:BridgeCaptureAssemblySha256=$sha"
dotnet build src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -c Release --no-restore -p:Platform=x64 -r win-x64 "-p:BridgeCaptureAssembly=$dll" "-p:BridgeCaptureAssemblySha256=$sha"
~~~

В отчёте исполнителя оставить ревизии и локальные отклонения, выбранную конфигурацию, подключённые production-вызовы, владельца каждого перехода и отдельно недостающие доказательства. Сборка без bridge flags проверяет лишь доступную часть кода.

**H3/X1 · Studio.** [Проверка всех узлов generator evidence](01-capture.md) выполняется до согласования и запуска. [Раздельная передача snapshot](04-host.md) сохраняет исходный pin запроса и проверяет оба файла до вызова Core. Локальные Release-сборки подтверждены. Независимые G1–G3 и приёмка native execution остаются открытыми.

**H3/X1 · запросы генераторов.** Подключена передача generator-request-pins/v1 для bind-companion, request-from-capture и produce. [Фаза 01](01-capture.md) фиксирует минимальный комплект и ограничения. До утверждения обновлённого driver и runtime pins запуск не подтверждён.

## Последующие локальные интеграции · 21.12.2026

Последний наблюдавшийся HEAD Core 786a0dd2fef9e45e2b284955489db39fdf743e69 с изменениями CLI, Orchestration и документации, Studio 474edeb732518f7a9b7ac661c5b707dea2c18ac1, HB c04b4ed114ba175d3e79ca4be13e06246a327f61. Текущие отдельные QA edits сохранены. Детали конфигураций приведены в фазах.

| Маршрут | Implemented | ProductionConnected | CrossProjectIntegrated | BuildConfirmed |
|---|---|---|---|---|
| [H1/H3 и X1](04-host.md), staged input и runtime inventory | Да | Да | Для локального host | S |
| [A2](07-architecture.md), ProfileLimitRefused для ветвлений и суммарного календаря | Да | Да | Прежний формат outcome | Orchestration, CLI Release |
| [A3](07-architecture.md), matching Clock/Reset | Да | Да | Graph v2 | Export Release |
| [U3](05-workspace.md), verified file delivery и v8 same-session reconciliation | Да | Да | Локально v2/v5–v8; защищённая интеграция Blocked | CLI Release, Integration, ToolProviders, UIv2 x64 win-x64 |
| [HB legacy](01-capture.md), обычное решение без внешних Core проектов | Да | Да | Только default portable | HWIR, Capture, Companion, Compiler Debug |

Это срез отдельных маршрутов. Защищённые комплекты, G1–G5, фактическое исполнение, race acceptance и COST1 measured baseline требуют указанных в фазах входов и независимой проверки. Native execution и race acceptance NotRun. U3 v8 ограничивает admission подтверждённым receipt при перечисленных в фазе 05 process outcomes; отмена и усечение сохраняют отказ.
