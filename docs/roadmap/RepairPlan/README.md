# CircuitWeave 4.0 · функциональный RepairPlan

Начинай с [открытых направлений](CURRENT.md), [реестра ошибок и блокеров](../RepairPlanErrorsTask/README.md) и актуальных записей в журналах [Core/HB](handoff-core-hb.md) и [Studio](handoff-studio.md). Активные журналы индексируют текущие пакеты; исходные записи сохраняются в архиве. Сверяй ID, версию, редактора, ревизии и pins. Критерии фаз 01–09 остаются контрактами приёмки.

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) определяет Standard/ExtendedLocal, стандартный Roslyn и внутреннюю Local authority. [QualificationTrustPlan](../QualificationTrustPlan/README.md) ведёт отдельную квалификацию.

## Приоритет и порядок

Функциональные расширения и актуальные CPU-пакеты ведутся в [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md). RepairPlan связывает их с реальным capture, Host custody, admission и Studio. Начинай с доступного пакета из CURRENT, а не с повторного аудита уже проверенных исходников без изменения ревизии или контракта.

1. [H1–H3](01-capture.md) закрепляют фактические SDK/runtime, import closure, ordered Csc inputs и generated output одной попытки Host.
2. [R1/R2](03-retention.md) регистрируют Local capture в постоянном store под активной lease исходной попытки.
3. [X1/X2](04-host.md) удерживают scope, containment и deadline через capture, compilation и retained stage.
4. [U3](05-workspace.md) проверяет claim, predecessor, ledger и scope непосредственно перед commit под общей CAS lock.
5. [P1/P2](02-policy.md#applied-run-v2-draft-1) передают live ExpectedContext и подтверждённый commit Studio. Ordinary Local, protected, resumed и recovery требуют раздельной приёмки.
6. [SEM1/SEM2](06-semantics.md), [A1–A3](07-architecture.md), [V1–V3](08-variants.md) и [COST1/COST2](09-cost.md) продвигаются в своих границах.

<a id="gates"></a>
<a id="execution-a2-v3"></a>
## Критерий функциональной приёмки

Один реальный запрос проходит штатный маршрут Host → HB/HG → Core CompilePipeline → store admission → CAS → Studio reader. Вся цепочка использует одну попытку, проверенные входы и pins, удерживаемую lease и свежую state/predecessor проверку на commit. Reader получает проверенный результат для тех же artifact bytes. Потеря lease, устаревшее состояние, неполные входы или подмена pins дают отказ. Сборка или локальный CandidateOnly результат не подтверждают сквозную интеграцию.

Обычный Local Standard/ExtendedLocal, protected, reopen/resume и recovery проверяются отдельно. Сохраняются C# semantics, CFG/SSA/BIR, типы и ширины, порядок эффектов, alias, scheduling, allocation, интерфейсы, identity/integrity, cancellation, isolation и freshness. Неполные evidence остаются Incomplete. PQ verdict, независимый witness и supplier approval относятся к соответствующему профилю; Standard от них не зависит. Явный strict без обязательного provider возвращает typed refusal.

<a id="baseline"></a>
## Передача и доказательства

[Открытая очередь](../RepairPlanErrorsTask/README.md) содержит следующий шаг и владельца. Proposed → ReaderReady → WriterReady → Integrated. BuildConfirmed относится только к названной конфигурации; Integrated требует проверенного обмена на конкретном комплекте ревизий, pins и границ проверки. Проценты внешнего отчёта не являются критерием закрытия.

<a id="f41"></a>
## F41 · актуальность ID и архива

Для текущего статуса приоритетны [CURRENT.md](CURRENT.md), последняя reconciliation запись в [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md) и свежие handoff записи по тому же ID. Старые `WriterReady`/`Integrated` сообщения не переносятся на новый baseline без совпадающих raw pins и подтверждения контракта. Упомянутые в старых материалах архивы `RepairPlan-20261223` и `RepairPlan-refresh-20261224` отсутствуют в checkout; их ID→source/artifact mapping не восстановлен. Точные файлы и SHA inventory должен передать владелец архива.

<a id="applied-run-v2-draft-1"></a>
<a id="build"></a>
## Выборочные production-сборки

Основные чаты модернизации не создают, не меняют и не запускают тесты. Адресные запросы передаются в отдельный test-пул через [TEST_TODO](../../TEST_TODO.md). Уполномоченный test owner записывает фактический Pass/Fail/NotRun с областью покрытия. Перед сборкой проверить references, assets, SDK, RID и условные flags. Отсутствие assets фиксировать как блокер, restore не выполнять. Старый результат не подтверждает новый срез. WinUI исключён из чтения, правок, сборки и запуска, включая транзитивные ссылки.

Команда для затронутого проекта: `dotnet build <проект> -c Release --no-restore`. Для выборочного net11.0 добавляется `-p:TargetFramework=net11.0`. Защищённый комплект требует независимо утверждённые `-p:BridgeCaptureAssembly=$dll` и `-p:BridgeCaptureAssemblySha256=$sha`. Для Core CLI дополнительно применяются `-p:BridgeProjectPinV1=true -p:BridgeTransitionReuseV1=true -p:BridgeProtectedDeploymentV1=true`.

| Код | Проект и особые условия |
|---|---|
| C | `src/CircuitWeave.Cli/CircuitWeave.Cli.csproj`, net11.0 без bridge flags |
| H | `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj`, запуск из корня HybridCPU Compilers |
| HG | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/EvaluatedProjectGraph.csproj`, production SDK closure для H2 |
| HP | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/CscLaunchProbe.csproj`, net11.0, ссылка только на H, TraceEvent 3.0.2 |
| O | `src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj`, net11.0 |
| F | `src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj`, net11.0 |
| E | `src/CircuitWeave.Visualization.Export/CircuitWeave.Visualization.Export.csproj`, net11.0 |
| S | `src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj`; Integration отдельно: `src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj` |
| UI | `src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -p:Platform=x64 -r win-x64`, без bridge flags |

## Архив и рабочий порядок

[Рабочий порядок](WORK_PROMPT.md) · [Исторические материалы](archive/README.md). Архив нужен для сверки старого ID или evidence; в текущей работе используй актуальные разделы и TEST_TODO.
