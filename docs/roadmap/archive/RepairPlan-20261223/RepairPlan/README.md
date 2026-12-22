# CircuitWeave 4.0 · RepairPlan

Цель — возобновлять компиляцию по одобренным входам, публиковать выбранный результат с сохранением identity и сравнивать реализации одного BIR по проверяемым данным. Область включает Core, HardwareBridge и Studio UIv2, Integration, ToolProviders и необходимые публичные компоненты. WinUI вне области.

| Репозиторий | Исторический HEAD сборки | Значимые локальные изменения |
|---|---|---|
| Core | 4e6a32c9ca4d949e70b73655143a3c668ab4401d | Локально CompilerWitness, KernelTrace, план, журналы и TEST_TODO, параллельный QA |
| Studio | 577d68a8e3878f578f328fce99f96ddce4bccf54 | Параллельная правка UIv2 |
| HB | 52d98c36af839df07be8c80cdb97e5ab50f52a86 | Локально CscCaptureHost, ScopedExecutionHost, Build.ps1, README и JobV2.sha256 |

HEAD фиксируют координаты чтения. Утверждённая поставка закрепляет отдельно проверенные DLL, CLI и launcher.

## Работа с открытыми ошибками

**Решение принято 22.12.2026 · CW-RP-20.** [ADR-0031](../../adr/ADR-0031-optional-qualification.md) и [очередь 12 пунктов](../RepaiePlanErrorsTask/README.md) заменяют прежний порядок блокировки. Источник — [отчёт](../CircuitWeave_RepairPlanTrustChanges.md). В каждой фазе сначала применять новые критерии local. Старые описания G1–G5, статусы и журналы сохраняют смысл для protected и исторических версий. Строгие обязательства вынесены в [QualificationTrustPlan](../QualificationTrustPlan/README.md). Перенос не закрывает ID.

## Граф исполнения

| Шаг и владелец | Вход и критерий выхода | Зависимые узлы |
|---|---|---|
| 1 · [P1/P2](02-policy.md), Contracts + Studio | Согласовать версии, матрицу и отказы. Сначала bounded reader, затем SDK и CLI writer | H1, X1, U1 могут готовиться параллельно |
| 2 · [H1–H3](01-capture.md), HB + Frontend | Стандартный Roslyn, неизменённый Actual8080, точный compilation context, snapshot и повторный capture | R1, SEM1, X2 |
| 3 · [X1](04-host.md), Host + P1 | Local authority и наблюдаемый lifecycle, фактическая изоляция, атомарный applied-run. Совместное чтение P2 | Обычная публикация и X2 |
| 4 · [R1/R2](03-retention.md), HB + Publishing | R1 удерживает точный набор. X2 требует H3, R1, X1. После X2 повторить admission и публикацию под lease R2 | U2 и COST1 |
| 5 · [U1–U3](05-workspace.md), Studio | U1 открывает корректный результат. U2 проверяет доставку X2. U3 после R2, U2 и применимой P2 подтверждает исходный commit и защищает last-good | V3 functional |
| 6 · [SEM1/2](06-semantics.md) → [A1/2/3](07-architecture.md), Core | Проверяемые семантика, lowering, ограничения, replay, каналы, intent и mapping | V1 и V2 |
| 7 · [V1–V3](08-variants.md), comparison + Studio | V1 archive, V2 local EDA. После A2, U3 и применимой P2 показать сопоставимые реализации и ограничения, CandidateOnly | Строгий verdict отдельно |
| 8 · [COST1/2](09-cost.md), владелец операции | После R1/R2 собрать серию на одинаковых входах. Изменение принимать по повторным измерениям | Независимая оценка серии отдельно |

Для каждого ID приложить HEAD и локальные изменения, фактические runtime pins, flags, входы, выходы, отказ и границы сборки. Раздельно фиксировать Implemented, ProductionConnected, CrossProjectIntegrated, BuildConfirmed. Нужен production caller и результат одной конфигурации. Сборка, локальная демонстрация или отсутствие требования подписи сами по себе не закрывают функциональную приёмку. До поставки v2 поведение старых клиентов остаётся прежним.

### Точка продолжения G1/G2

На 22.12.2026 повторная проверка HKLM64 ExecutionV2 дала 0 значений и 0 подразделов. В доступных каталогах передачи для AttemptId 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d найдены только подготовительные документы. Статус Proposed. У черновика плана 12 незаполненных полей. Повторная сверка 4462 путей выявила 51 изменённый SHA-256 в EvaluatedProjectGraph. Владелец G1 должен передать прежние байты или утвердить обновлённый комплект. После поступления подписанных входов сверить их с [manifest и планом](handoff-core-hb.md#actual8080-manifest-plan), проверить точный комплект и выполнить выдачу через issuer. G2 требует живой интервал той же попытки. Параллельно доступны подготовка P1, SEM1/SEM2 и согласование X1.

Срез документации Core 87eec2b7d892e6e989de5d60f065db0e6c17280e, HB 3993446a1efdefc3f2c8b0169edf0e769ecc19e7, Studio 1b4c45ebb4e8ed44f69b037ffbff7345a9af917e. Сборочные результаты ниже относятся к собственным ревизиям.

<a id="gates"></a>
## Ворота приёмки

Ниже — отдельная строгая приёмка PQ. Функциональные части G4 (lifetime, отмена, конкуренция, restart, GC) и G5 (корректность сравнения) обязательны в графе выше.

| Gate | Статус | Владелец и недостающий вход |
|---|---|---|
| G1 | Blocked | HB deployment и governance · доверенная политика ExecutionV2, подписанный protected ref и exact DLL/runtime/manifest/selection |
| G2 | Blocked | HB, Core и независимый observer · approved unchanged Actual8080, полный SDK/import closure, signed Csc/generator и isolation receipts |
| G3 | Blocked | Core host, HB authority и Studio · утверждённые launcher, challenge issuer, peer identity, IPC/изоляция и live stage receipt |
| G4 | Partial | HB, Core Publishing и Studio · полномочная живая конфигурация и приёмка open/recovery, cancellation, stale, конкуренции, restart и GC |
| G5 | EvidenceUnavailable | Независимые владельцы семантики, RTL и physical evidence · точные реализации с общими target, constraints и toolchain |

<a id="execution-a2-v3"></a>
## Состояние узлов

Историческая матрица до ADR-0031. Колонка «Следующий вход» относится к прежнему объёму. Для текущей работы применять граф выше.

Сборки указаны для выбранных локальных конфигураций из раздела ниже. Охват проверок указан в [QA-очереди](../../TEST_TODO.md). Статический маршрут и защищённое совместное исполнение учитываются отдельно.

| Узел | Implemented | ProductionConnected | CrossProjectIntegrated | BuildConfirmed | Следующий вход |
|---|---|---|---|---|---|
| H1 | Проверки pins | HB deployment | Blocked | H | G1 → H3, R1, X2 |
| H2 | SDK resolution, negative probes, runtime и повторная сверка ETW files/images | Verify → ScopedExecutionEtw.Project → CheckIntervalIndex → ReviewKernelTraces | ReaderReady и WriterReady, совместимость прежних графов | C, H, HG, HP | Независимый observer подтверждает покрытие resolver и OS на approved SDK → G2/H3 |
| H3 | Ключ ETW после проверки Job, чтения analyzer до Initialize, actions v2, runtime v3 и подпись v4 | RunCompiler → RunWitnessed, MatchSamples и Core ReviewExecution | ReaderReady и WriterReady для diagnostic, protected Blocked | H, HP, C, HC callbacks v2 | G1 deployment, G2 независимый observer, подписанная попытка unchanged Actual8080 → X2 |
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

Связь с потребителями и условия live X2, P2, U3, A3, V3 и COST1 ведутся в [handoff Studio](handoff-studio.md#studio-recheck).

<a id="baseline"></a>
## Трассировка

- AUD-Δ01 → P1/P2. Δ02/03/12/17/18 → U1/U3 и R1/R2. Δ04/05/08/11 → H1–H3 и X1/X2.
- AUD-Δ06/09 → COST1/2. Δ07/13/16/19 → SEM1/SEM2 и A1/A2. Δ10/14/22 → V1–V3. Δ20/21 → A3.
- Источники требований и независимых результатов: [внешний аудит](../CircuitWeave_4_RU.md), [пакеты исполнения](../unified-refactoring/07_EXECUTION_PACKAGES.md), [QA handoff](../../current/REPAIRPLAN_QA_HANDOFF_20261221.md) и [TEST_TODO](../../TEST_TODO.md). [Нумерованные открытые пункты Core/HB](../RepaiePlanErrorsTask/README.md).

<a id="build"></a>
## Выборочные сборки и границы

H2/H3 на исторических HEAD с локальными изменениями. SDK 11.0.101, Release net11.0, --no-restore без bridge flags. Проверены транзитивные ссылки и assets C/H/HP. Последняя выборочная сборка C 895 предупреждений и 0 ошибок, HP 0/0, H 0/0 и HC 0/0. HC win-x64 использует локальные reference assemblies и H, подавлен RSEXPERIMENTAL006. Все шесть файлов совпали с JobV2.sha256. Предыдущие комплекты сохранены с LocalBuild.sha256 и CallbacksV2.sha256. G1/G2 и live X2 Blocked. [Передача G2](handoff-core-hb.md#hc-job).

HC собран дважды в разных каталогах с одинаковыми SHA-256 шести файлов по HB Tools/RoslynWitness/LocalBuild.sha256. Release net11.0 win-x64, 0 предупреждений и 0 ошибок с подавлением RSEXPERIMENTAL006. Локальный unsigned witness не даёт admission.

SDK Core/Studio — 11.0.101. Последние локальные результаты относятся к указанным проектам и флагам. Native execution и race acceptance — `NotRun`; независимые свидетельства отмечены отдельно. Тесты в проходе документации не запускались.

| Код | Конфигурация Release с `--no-restore` |
|---|---|
| C | `src/CircuitWeave.Cli/CircuitWeave.Cli.csproj`, net11.0 без bridge flags |
| H | `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj` от корня репозитория HybridCPU Compilers |
| HC | `C:/Users/Yuriy/Desktop/CW-HC-job-v2-52d98c3/Witness.proj`, Release net11.0 --no-restore, локальные reference assemblies 11.0.1, Roslyn a8dd230136b9707f97901fe1ace580a8f8e5eaa5 и H |
| HG | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/EvaluatedProjectGraph.csproj` от корня репозитория HybridCPU Compilers, production-производитель SDK closure для H2 |
| HP | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/CscLaunchProbe.csproj` от корня репозитория HybridCPU Compilers, production observer H2/H3, net11.0, ссылка только на H, TraceEvent 3.0.2 |
| O | `src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj`, net11.0 |
| F | `src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj`, net11.0 |
| E | `src/CircuitWeave.Visualization.Export/CircuitWeave.Visualization.Export.csproj`, net11.0 |
| S | `src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj` без bridge flags; Integration отдельно доступен по `src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj` |
| UI | `src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -p:Platform=x64 -r win-x64` без bridge flags |

Для каждой строки команда — `dotnet build <проект> -c Release --no-restore`. Для выборочного net11.0 добавляется `-p:TargetFramework=net11.0`. Перед сборкой проверить transitive project references и имеющиеся assets. Для защищённого комплекта использовать `-p:BridgeCaptureAssembly=$dll` и `-p:BridgeCaptureAssemblySha256=$sha` с независимо утверждённой DLL. Для Core CLI дополнительно `-p:BridgeProjectPinV1=true -p:BridgeTransitionReuseV1=true -p:BridgeProtectedDeploymentV1=true`.

Зафиксированные результаты относятся к своим срезам и флагам. C до writer v4 дал 5911 предупреждений и 0 ошибок, включая F, O и E. H и HP дали 0/0. HG дал 2 предупреждения NU1902/NU1903 и 0 ошибок. Studio на срезе `c5bc7a64193b84dd53604c013c5b27826b771450` с локальными правками U3/V1/COST1 дала 0/0 для ToolProviders и Integration и 154 предупреждения без ошибок для UIv2. Для защищённого совместного запуска требуется утверждённый deployment tuple. Native/Race `NotRun`.
