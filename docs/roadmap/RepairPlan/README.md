# CircuitWeave 4.0 · RepairPlan

Цель — возобновлять компиляцию по одобренным входам, публиковать выбранный результат с сохранением identity и сравнивать реализации одного BIR по проверяемым данным. Область включает Core, HardwareBridge и Studio UIv2, Integration, ToolProviders и необходимые публичные компоненты. WinUI вне области.

| Репозиторий | HEAD на момент сверки | Значимые локальные изменения |
|---|---|---|
| Core | `85a54ad528bc5fae6382657f6ed16531a0223972` | Reader v4 в HEAD. Локально план и handoff |
| Studio | `58d3b4f8d4248c0fe8cc3c6a784f262da8901030` | В разрешённой области чисто |
| HB | `37829c71353362b0a3b6da423554883a21495c01` | Проверка происхождения generated outputs v4 вошла в HEAD. Рабочее дерево чисто |

HEAD фиксируют координаты чтения. Утверждённая поставка закрепляет отдельно проверенные DLL, CLI и launcher.

## Граф исполнения

- [H1/H2 → H3](01-capture.md). HB governance и SDK closure можно готовить параллельно. Core admission активируется после G1 и G2.
- [P1 → P2](02-policy.md). Core связывает решение с фактическим запуском и атомарной публикацией. Studio подключает reader согласованного формата.
- [R1/R2](03-retention.md) и [X1/X2](04-host.md). R1 и X1 готовятся независимо. X2 требует H3, R1, X1 и G3. После X2 подключаются U2 и R2 к resumed result.
- [U1–U3](05-workspace.md). Обычное открытие и подготовка recovery идут параллельно. Сквозной U3 требует U2, R2, применимую P2 и G4.
- [SEM1/SEM2](06-semantics.md) → [A1/A2/A3](07-architecture.md). Сначала семантика и календарь, затем verifier/materializer и mapping export.
- [V1/V2 → V3](08-variants.md). V3 также требует A2, U3, применимую P2 и G5.
- [COST1 → COST2](09-cost.md). Сопоставимые измерения после R1/R2. Оптимизация после baseline.

<a id="gates"></a>
## Ворота приёмки

| Gate | Статус | Владелец и недостающий вход |
|---|---|---|
| G1 | Blocked | HB deployment и governance · независимая подпись exact DLL/runtime/manifest/selection, protected ref |
| G2 | Blocked | HB и Core · допущенный unchanged Actual8080 capture, полный SDK/import closure, Csc/generator и isolation receipts |
| G3 | Blocked | Core host, HB authority и Studio · утверждённые launcher, challenge issuer, peer identity, IPC/изоляция и live stage receipt |
| G4 | Partial | HB, Core Publishing и Studio · полномочная живая конфигурация и приёмка open/recovery, cancellation, stale, конкуренции, restart и GC |
| G5 | EvidenceUnavailable | Независимые владельцы семантики, RTL и physical evidence · точные реализации с общими target, constraints и toolchain |

<a id="execution-a2-v3"></a>
## Состояние узлов

Сборки указаны для выбранных локальных конфигураций из раздела ниже. История проверок и точный охват отдельных результатов доступны в QA. Статический маршрут и защищённое совместное исполнение учитываются отдельно.

| Узел | Implemented | ProductionConnected | CrossProjectIntegrated | BuildConfirmed | Следующий вход |
|---|---|---|---|---|---|
| H1 | Проверки pins | HB deployment | Blocked | H | G1 → H3, R1, X2 |
| H2 | SDK resolution, negative probes, runtime и повторная сверка ETW files/images | Verify → ScopedExecutionEtw.Project → CheckIntervalIndex → ReviewKernelTraces | ReaderReady и WriterReady, совместимость прежних графов | C, H, HG, HP | Независимый observer подтверждает покрытие resolver и OS на approved SDK → G2/H3 |
| H3 | RawRoot и проверка независимой подписи v4, API сбора событий | ProjectIndex → PrepareEvidenceCore → CheckStatement → ReviewExecution | ReaderReady и WriterReady для diagnostic. Подключение hook и protected Blocked | H, HP, C | G1 deployment, G2 collector в Csc, ключ и подписанная попытка unchanged Actual8080 → X2 |
| P1 | Typed refusal | Core refusal | Applied writer открыт | C | Core: isolation receipt и atomic applied-run → P2 |
| P2 | Bounded reader | LegacyStrict и отказ explicit | Explicit Blocked | S, UI | Studio/Core: P1, lock и независимое решение → U3, V3 |
| R1 | Retention и lease | Core/HB SDK route | Protected Blocked | H, O | Core/HB: live authority, restart/GC → X2, COST1 |
| R2 | Reopen и проверка receipt | Core API и обычная публикация | Resumed publication Blocked | C без protected ветви | Core/HB: X2, G4 → U3, COST1 |
| X1 | Runtime и staged input checks | ToolProviders | Protected Blocked | C, S | Host/HB: доверенный issuer и G3 → X2 |
| X2 | Bounded typed stage v1 | Core host API и исторический inspector UIv2 | Live Blocked | S, UI для исторического reader; защищённая сборка Blocked | Core/HB/Studio: H3, R1, X1, G3 и live транспорт → U2/R2 |
| U1 | Open и last-good | Loader/StudioRoot | Статически для Graph v2 | S, UI | Studio: приёмка G4 |
| U2 | Обычная доставка | Host/UIv2 | Live resumed result Blocked | S, UI | Studio: X2 → U3 |
| U3 | Одноразовая сверка, общий лимит pipe-v3 и pending/ready outcome | Core/HB/Host и UI v7 | Статически для pipe-v3/v9; protected Blocked | C, H, S, UI | Core/HB/Studio: approved pins, U2/R2/P2 и G4 → V3 |
| SEM1 | Ограниченный CFG/BIR | Interpreter и materializer | Core | F | Core: equivalence расширяемых переходов → SEM2 |
| SEM2 | BIR persist, snapshot binding и отмена при сравнении RAM image | Replay/materialization | Статически для BIR envelope | C транзитивно F; S исторически | Core: архив v2/v3 и общий state/effect contract → A1/A3 |
| A1 | Bounded calendar | Core scheduling | Core | O | Core: legality новых форм → A2 |
| A2 | Ограниченный lowering/replay | Verify и materialize | Статически для текущего профиля | C, O, S | Core: mixed-use, границы и controlled overlap → A3/V3 |
| A3 | Graph v2, fixed-bindings и typed external parent signals | Core export и Studio validation | Статически для Graph v2 | C транзитивно E; S исторически | Core: physical mapping, protocol и IP provenance |
| V1 | Bounded comparison/prefix и полная сверка при reopen | Core CLI и Studio | Статически для opt-in | C, S, UI | Core/Studio: exact replay acceptance → V3 |
| V2 | Pinned runtime и candidate identity | Structural EDA route | Поставка Blocked | S | EDA: provenance, digest, лицензии, SBOM, runtime lock → V3 |
| V3 | CandidateOnly | Candidate delivery | Verdict Blocked | Не применимо | Независимый G5 и входы графа |
| COST1 | Локальные измерения, включая Retain/Replace | Core/HB/Studio | Baseline Blocked | O, H, S, UI без protected ветви Studio | Владельцы R1/R2: correlation ID, одинаковые входы, pins, applied policy → COST2 |
| COST2 | Открыт | Открыт | Blocked | NotRun | Владелец операции: measured baseline |

Повторная сверка Studio после передачи H3 `execution-evidence/v3`: статическая готовность reader/writer Core/HB сохраняет диагностический admission. Живой X2/U2/R2 ждёт H3 с независимыми G1/G2, R1 и G3. Условия P2, U3/G4, расширения A3, V3/G5 и COST1 подтверждены по свежему handoff. [Актуальные блокеры и владельцы Studio](handoff-studio.md#studio-recheck).

<a id="baseline"></a>
## Трассировка

- AUD-Δ01 → P1/P2. Δ02/03/12/17/18 → U1/U3 и R1/R2. Δ04/05/08/11 → H1–H3 и X1/X2.
- AUD-Δ06/09 → COST1/2. Δ07/13/16/19 → SEM1/SEM2 и A1/A2. Δ10/14/22 → V1–V3. Δ20/21 → A3.
- Источники требований и независимых результатов: [внешний аудит](../CircuitWeave_4_RU.md), [пакеты исполнения](../unified-refactoring/07_EXECUTION_PACKAGES.md), [QA handoff](../../current/REPAIRPLAN_QA_HANDOFF_20261221.md) и [TEST_TODO](../../TEST_TODO.md). [Нумерованные открытые пункты Core/HB](../RepaiePlanErrorsTask/README.md).

<a id="build"></a>
## Выборочные сборки и границы

SDK Core/Studio — 11.0.101. Последние локальные результаты относятся к указанным проектам и флагам. Native execution и race acceptance — `NotRun`; независимые свидетельства отмечены отдельно. Тесты в проходе документации не запускались.

| Код | Конфигурация Release с `--no-restore` |
|---|---|
| C | `src/CircuitWeave.Cli/CircuitWeave.Cli.csproj`, net11.0 без bridge flags |
| H | `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj` от корня HB |
| HC | `C:/Users/Yuriy/Desktop/CW-Roslyn-a8dd2301/Witness.proj`, Release net11.0 --no-restore, локальные reference assemblies 11.0.1, Roslyn a8dd230136b9707f97901fe1ace580a8f8e5eaa5 и H |
| HG | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/EvaluatedProjectGraph.csproj` от корня HB, production-производитель SDK closure для H2 |
| HP | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/CscLaunchProbe.csproj` от корня HB, production observer H2/H3, net11.0, ссылка только на H, TraceEvent 3.0.2 |
| O | `src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj`, net11.0 |
| F | `src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj`, net11.0 |
| E | `src/CircuitWeave.Visualization.Export/CircuitWeave.Visualization.Export.csproj`, net11.0 |
| S | `src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj` без bridge flags; Integration отдельно доступен по `src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj` |
| UI | `src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -p:Platform=x64 -r win-x64` без bridge flags |

Для каждой строки команда — `dotnet build <проект> -c Release --no-restore`. Для выборочного net11.0 добавляется `-p:TargetFramework=net11.0`. Перед сборкой проверить transitive project references и имеющиеся assets. Для защищённого комплекта использовать `-p:BridgeCaptureAssembly=$dll` и `-p:BridgeCaptureAssemblySha256=$sha` с независимо утверждённой DLL. Для Core CLI дополнительно `-p:BridgeProjectPinV1=true -p:BridgeTransitionReuseV1=true -p:BridgeProtectedDeploymentV1=true`.

Под SDK 11.0.101 сборка C в Release net11.0 без bridge flags дала 5911 предупреждений и 0 ошибок перед подключением writer v4, включая F, O и E транзитивно. В конфигурации C 19 production projects с net11.0 assets. H в Release net11.0 прошла с 0 предупреждений и 0 ошибок; project references отсутствуют, assets найдены в `artifacts/HardwareBridge/BuildCache/obj/HardwareBridge.CSharpCapture/project.assets.json`. HP прошёл с 0 предупреждений и 0 ошибок. В предыдущем проходе HG прошёл с 2 предупреждениями NU1902/NU1903 и 0 ошибок. Для защищённого Core/X2 и совместной сборки требуется утверждённая HB DLL/SHA и exact deployment tuple. Native/Race — `NotRun`; независимые свидетельства G1–G5 — `EvidenceUnavailable` в отмеченных строках.

На wire/API границе сначала согласовать версию, лимиты и правила отказа, затем подключить reader и активировать writer. Сохранять поддерживаемое чтение архивов и отказ для неизвестной схемы. HB/Core/Studio закрепляют точные совместимые ревизии, capabilities и runtime pins.

Срез Studio `c5bc7a64193b84dd53604c013c5b27826b771450` с локальными правками U3, V1 и COST1 собран SDK 11.0.101. ToolProviders и Integration в Release net11.0 с `--no-restore -p:TargetFramework=net11.0` завершились с 0 предупреждений и 0 ошибок. UIv2 в Release с `--no-restore -p:Platform=x64 -r win-x64` завершился со 154 предупреждениями и 0 ошибок. Все три сборки без bridge flags. Условное тело COST1 под HB SDK сверено статически. [Срез и условия передачи Studio](handoff-studio.md).
