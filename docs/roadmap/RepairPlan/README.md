> **CURRENT BASELINE (2026-12-30).** Active status is governed by [CURRENT.md](CURRENT.md), the Core/HB and Studio handoffs, and [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md). Core `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`, Studio Integration `0376e142a9f7635104bd4014ded0eb942082192e`, HB `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`. Historical claims below apply only to their recorded attempt and pins. Current CW-S2 Host custody/export, runtime, `WriterReady`, `Integrated` and qualification remain unconfirmed; WinUI is excluded.`n`n# CircuitWeave 4.0 · функциональный RepairPlan

Начинай с [открытых направлений](CURRENT.md), [реестра ошибок и блокеров](../RepairPlanErrorsTask/README.md) и [единого промпта](../Prompts/RepairPlan-Core-Studio-HWBridge.md). Разделы 01–09 содержат критерии и историю отдельных задач. Handoff используются как журналы доказательств. Ищи в них свежие записи по нужному ID и сверяй применимость к текущей конфигурации.

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) определяет инженерный маршрут Standard/ExtendedLocal, стандартный Roslyn и внутреннюю Local authority. Основная разработка сосредоточена здесь. [QualificationTrustPlan](../QualificationTrustPlan/README.md) ведёт отдельное направление строгой независимой квалификации.

## Приоритет и порядок

1. [H1–H3](01-capture.md) закрепляют фактические SDK/runtime, import closure, ordered Csc inputs и generated output одной попытки Host. Диагностическое наблюдение и CompilerReported не подтверждают независимые callbacks.
2. [R1/R2](03-retention.md) регистрируют Local capture в постоянном store с активной lease исходной попытки. Архив evidence не заменяет store admission.
3. [X1/X2](04-host.md) удерживают scope, containment и deadline через capture, compilation и retained stage.
4. [U3](05-workspace.md) проверяет исходный claim, predecessor, ledger и scope непосредственно перед commit под общей CAS lock. Отдельная read-only проверка не авторизует более позднюю запись.
5. [P1/P2](02-policy.md#applied-run-v2-draft-1) передают live ExpectedContext и подтверждённый commit Studio. Исторические ordinary Local Standard/ExtendedLocal claims относятся только к названным попыткам и pins; текущая cross-project сверка не подтверждает WriterReady/Integrated, пока отсутствуют live ExpectedContext, independent receipt pins и same-attempt evidence. Protected, reopened X2 и другие маршруты оцениваются по собственному runtime evidence.
6. [SEM1/SEM2](06-semantics.md), [A1–A3](07-architecture.md) и [V1–V3](08-variants.md) продвигаются независимо в своих границах. [COST1/COST2](09-cost.md) требуют работающего R1/R2.

<a id="gates"></a>
<a id="execution-a2-v3"></a>
## Критерий функциональной приёмки

Один реальный Local запрос проходит Host → HB/HG → Core CompilePipeline → store admission → CAS → Studio reader. Сохраняются C# semantics, CFG/SSA/BIR, типы/ширины, порядок эффектов, alias, scheduling, allocation, интерфейсы, identity/integrity, cancellation, isolation и freshness. Неполные дополнительные evidence отмечаются Incomplete. Отзыв lease и нарушение обязательных условий запрещают commit. Ordinary, protected, resumed и recovery принимаются раздельно.

Независимые deployment, CA, witness, supplier approval и verdict требуются соответствующим профилем PQ. Standard не зависит от отсутствующей инфраструктуры PQ. Явный strict без обязательного provider возвращает typed refusal. Совместимость прежних клиентов и чтение сохранённых архивов остаются обязательными.

<a id="baseline"></a>
## Передача и доказательства

[Открытая очередь](../RepairPlanErrorsTask/README.md) содержит следующий шаг и владельца. [Core/HB handoff](handoff-core-hb.md) фиксирует текущую границу реализации, [Studio handoff](handoff-studio.md) принадлежит агенту Studio. Сверять ответы по ID/версии. Proposed → ReaderReady → WriterReady → Integrated. BuildConfirmed относится только к названной конфигурации; Integrated требует реального прохождения контракта. Проценты внешнего отчёта не являются критерием закрытия.

## F41 · актуальность ID и архива

Для текущего статуса приоритетны `CURRENT.md`, последняя reconciliation запись в [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md) и свежие handoff записи по тому же ID. Старые `WriterReady`/`Integrated` сообщения сохраняются как attempt-scoped history и не переносятся на новый Core/Studio HEAD без совпадающих raw pins и подтверждения контракта.

Упомянутые archive targets `../archive/RepairPlan-20261223/...` и `../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md` в этом checkout отсутствуют; каталог `docs/roadmap/archive` пуст. Точный ID→source/artifact mapping не восстановлен. Владелец восстановления — Core RepairPlan archive maintainer; Studio handoff остаётся под владельцем Studio. Продолжить после передачи точных архивных файлов, относительных путей и проверяемого source/artifact SHA inventory. Host-local absolute paths и существование файлов сами по себе не подтверждают архивный ID или evidence.

Исторический archive target `../archive/RepairPlan-20261223/RepairPlan/README.md` отсутствует в checkout. Если архив будет восстановлен, его срезы и сборочные журналы не зададут текущий порядок блокировки.

<a id="build"></a>
## Выборочные production-сборки

Тесты не создавать, не менять и не запускать. Сценарии записывать в [TEST_TODO](../../TEST_TODO.md) как NotRun. WinUI исключён из чтения, правок, сборки и запуска, включая транзитивные ссылки. Перед сборкой проверить применимые AGENTS, references, assets, SDK, RID и условные flags. Отсутствие assets фиксировать как блокер, restore не выполнять. Старый результат сборки не подтверждает новый срез.

| Код | Конфигурация Release с `--no-restore` |
|---|---|
| C | `src/CircuitWeave.Cli/CircuitWeave.Cli.csproj`, net11.0 без bridge flags |
| H | `Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/HardwareBridge.CSharpCapture.csproj` от корня репозитория HybridCPU Compilers |
| HG | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/EvaluatedProjectGraph.csproj` от корня репозитория HybridCPU Compilers, production-производитель SDK closure для H2 |
| HP | `Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/CscLaunchProbe.csproj` от корня репозитория HybridCPU Compilers, production observer H2/H3, net11.0, ссылка только на H, TraceEvent 3.0.2 |
| O | `src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj`, net11.0 |
| F | `src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj`, net11.0 |
| E | `src/CircuitWeave.Visualization.Export/CircuitWeave.Visualization.Export.csproj`, net11.0 |
| S | `src/CircuitWeave.Studio.ToolProviders/CircuitWeave.Studio.ToolProviders.csproj` без bridge flags; Integration отдельно доступен по `src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj` |
| UI | `src/CircuitWeave.Studio.UIv2/CircuitWeave.Studio.UIv2.csproj -p:Platform=x64 -r win-x64` без bridge flags |

Для каждой строки команда — `dotnet build <проект> -c Release --no-restore`. Для выборочного net11.0 добавляется `-p:TargetFramework=net11.0`. Перед сборкой проверить transitive project references и имеющиеся assets. Для защищённого комплекта использовать `-p:BridgeCaptureAssembly=$dll` и `-p:BridgeCaptureAssemblySha256=$sha` с независимо утверждённой DLL. Для Core CLI дополнительно `-p:BridgeProjectPinV1=true -p:BridgeTransitionReuseV1=true -p:BridgeProtectedDeploymentV1=true`.
