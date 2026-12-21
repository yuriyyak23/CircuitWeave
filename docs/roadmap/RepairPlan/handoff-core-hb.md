# RepairPlan handoff · Core и HardwareBridge

Владелец записи — направление Core/HB. Ответы Studio ищи в [handoff-studio.md](handoff-studio.md). Источники статуса — [граф и ворота](README.md), [открытые пункты Core/HB](../RepaiePlanErrorsTask/README.md).

Исходные HEAD этой передачи: Core `6554e312228cd16a1e266ab2db5f12f2fb02a538`, HardwareBridge `9b90fd997b6067b28d89f098292625eb2ff079f7`. До настройки handoff в проверенных областях исходников и плана локальных изменений не было. Эти ревизии фиксируют чтение, утверждённые pins поставки указываются отдельно.

| ID / версия | Статус передачи | Готовый вход и следующий шаг |
|---|---|---|
| H1–H3 · capture | Blocked для защищённого admission | HB/Core: диагностический индекс `Incomplete` доступен. Нужны G1, ordered Update trace, package digests и допущенный G2 с Csc/generator и isolation receipts. Передать Studio approved tuple и возможности Core после проверки. |
| X1/X2 · resumed stage | Blocked | Core `ResumeApprovedAsync` доступен как API. Владелец Core/HB должен передать G3 launcher/issuer с peer identity, bounded IPC и isolation receipt; X2 также ждёт H3/R1. Результат закрепляет request, selection, lease и stage identity. |
| P1/P2 · applied-run/v1 | Blocked для явных режимов | Core `CompileCoreAsync` сохраняет typed refusal. Нужны authoritative isolation receipt и atomic applied writer. Согласовать точный формат и ограничения с reader Studio до активации. |
| R1/R2 · retained/resumed | Blocked для защищённой цепочки | HB/Core retention, проверка lease и reopen доступны локально. Нужны живая authority, G4 и точный результат X2; проверить cancellation, competing writers, restart/GC. |
| U3 · pipe-v3 / v7 / receipt v9 | WriterReady по статической сверке; protected Blocked | Core `CSharpHlsProduceCommand` даёт exact capability и один attempt-bound stderr frame после подтверждённого commit, если файловая доставка не удалась и оба имени свободны. 512 КиБ суммарно с READY, тегом, MAC и payload; пустой stdout и exit 2. Повторного CAS нет. Штатный private-file/v2 сохранён. Историческая сборка CLI Release net11.0 без bridge flags зафиксирована в [плане](README.md#build). Для Integration нужны совместимые approved DLL/SHA, runtime и launcher pins и G4. |
| SEM1/SEM2, A1/A2 · replay | Proposed для следующего подмножества | Core уточняет CFG, alias/effect ordering и календарь, сохраняет snapshot binding. Архив v2/v3 и mixed-use replay ожидают QA evidence. Не менять consumer до согласования version/limits. |
| A3 · Graph v2 и расширение export | Proposed для расширения | Текущий Graph v2 сверяется с pinned HWIR. Core должен согласовать cross-instance physical mapping и явный channel protocol с точной связью module/channel/occurrence. Для внешнего IP нужны независимые pins и authority. |
| V1–V3, COST1–COST2 | Blocked для verdict и baseline | Bounded prefix и exact replay существуют. Нужны approved EDA provenance, distribution digest, лицензии, SBOM, runtime lock и G5. COST1 ждёт R1/R2 и общий ключ корреляции для одинаковых входов, pins и applied policy. |

При новом обмене добавляй ID, владельца/редактора, тип передачи, схему, pins, лимиты, подтверждение другой стороны и точную проверенную конфигурацию. QA-запросы ведутся в [TEST_TODO.md](../../TEST_TODO.md). Native execution и race acceptance — `NotRun`.

## X2 · Передача typed stage v1

Редактор Core CLI/host. Core `6554e312228cd16a1e266ab2db5f12f2fb02a538`, HB `9b90fd997b6067b28d89f098292625eb2ff079f7`, Studio `c5bc7a64193b84dd53604c013c5b27826b771450`. В Core на входе локальны AGENTS, TEST_TODO, fixture Roslyn QA и оба журнала. В HB и доступной части Studio локальны AGENTS. Core владеет `CSharpHlsCompileService.Reopen.cs`.

**Proposed** для сверки существующей схемы. `ResumeApprovedAsync` → `ReopenCoreAsync` → `ReopenedStageReceiptV1.Encode` → предполагаемый вызов `CSharpHlsReopenedStage.Inspect` в ToolProviders. `AttachReopenedCatalog` уже читает probe `circuitweave.reopened-stage-capabilities/v1`. Receipt `circuitweave.reopened-stage/v1` закрепляет approved revision и input pins, request/transition digest, run и invocation, snapshot, формат и stop, artifact и payload digests. У результата `CandidateOnly` или `BackendFailed` нет live handle. Publication, verification — `NotRun`. У scalar selection отдельный approved SHA-256, 2 МиБ JSON и до 1 МиБ schedule. У receipt 1 МиБ целиком, до 512 КиБ decoded payload и до 96 КиБ inline composition. Для неизвестной схемы, неверного pin, большого payload, stale и пропавшей authority сохраняется отказ. Для отмены возвращается `Cancelled`. Автоматического retry нет.

**Blocked** для защищённого вызова. Нужны подтверждение Studio по X2/v1, G1/G2 и R1, а от владельцев Core host/HB authority/Studio — G3 с exact launcher/runtime, challenge issuer, peer identity и живым stage delivery. Флаги Core `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`, вместе с approved HB DLL/SHA. U2 и R2 зависят от защищённого вызова.

## QA · активная проверка A2 и SEM1

Редактор: QA. Core HEAD `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Заняты тестовые fixtures полной RAM проекции и Roslyn helper. Межпроектные контракты не меняются, пользовательские изменения сохраняются. Явный запрос пользователя разрешает тесты.

## QA · A2 и SEM1, дополнительная проверка

Редактор QA. Core HEAD `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Результат | Остаток |
|---|---|---|
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлен synthetic `while` с условным чтением `memory[i]`; прямой reflection-вызов `TryInductionExtent` возвращает extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Промежуточный вариант fixture с ошибкой области видимости и ожиданием отказа после цикла был исправлен до финального прогона. | Это локальная CFG проверка, она не подтверждает сквозной helper-вызов через interpreter и lowering. Эти сценарии и оставшиеся отказные случаи — NotRun, владелец Core frontend QA. |
| A2 | Новых тестов и запусков нет. Существующий BIR/state/allocation fixture имеет branched loop и получает отказ `Writeback requires a straight-line loop body` до полной проекции. | Нужен валидный straight-line state с согласованным allocation и header/latch plan. Положительная проекция и границы 1024/1025 и 16384/16385 — NotRun, владелец Core architecture QA. |

Тесты в этой сессии разрешены прямым запросом пользователя. Межпроектный контракт и production-код не менялись. WinUI не читался, не собирался и не запускался.
