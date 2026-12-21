# RepairPlan handoff · Core и HardwareBridge

## H2/G2 → H3 · compiler-witness/v1 · HC

Редактор Core/HB. Последний зафиксированный комплект Core `d49edb2c38f78e7c3fc497a10a69bd71a6696096`, HB `37829c71353362b0a3b6da423554883a21495c01`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Core/HB v4 readers сохранены. HC Implemented и ProductionConnected в локальном Csc. HB diagnostic writer `WriterReady`, cross project protected `Blocked`. H/HP Release net11.0, SDK 11.0.101, `--no-restore` дали 0/0. HC дважды собран win-x64 с 0/0 и `NoWarn=RSEXPERIMENTAL006`. Native/Race `NotRun`, G1/G2 `EvidenceUnavailable`.

### H2 · exact-evaluation/v3 · WriterReady

Core reader принимает v2 и v3. HB `CoreHlsExactEvaluationV2.Encode` сохраняет v2 при отсутствии `observations` и выдаёт v3, копируя `packages`/`updateEffects` в общий бюджет. H2 v3 индекс ограничен 1 МиБ, 65 536 строк и 4096 символов на поле. HB `ValidateGraphClosure` проверяет optional per-node observations, archive SHA-256 и имя, assets pin, последовательные эффекты и source/position. Поддерживаемые v2 и v3 читаются, смешанные узлы отклоняются. Direct route `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` статически сверена. Обе версии остаются `Incomplete`. G2 требует независимой валидации инструментированных наблюдений и утверждённой изоляции.

### H3 · execution-evidence/v4 · ReaderReady/WriterReady diagnostic

HB `CoreHlsExecutionEvidenceV1` выпускает v4 только с compiler witness; v1–v3 читаются по прежним веткам. Core `ReviewExecution` проверяет подпись ECDSA P-256 по внешнему SHA-256 ключа и связывает attempt/nonce/run/compiler, process, response, consumed inputs и callbacks. ETW files/v1, runtime/v2, target receipts v1/v2 и generated receipt имеют bounded raw roles. Для graph с `evaluationEvidence` Core повторно проверяет target artifacts против SDK inventory и replay-ит evaluator images, probes, file reads и process samples. Witness до 16 МиБ, raw 4096 файлов/1 ГиБ, statement 1 МиБ. `compilerWitnessKeySha256` pin должен быть независим от observer key.

HB direct path `telemetry-index-input/v2` → `CollectRawRoot` → `CollectBoundInputs`/`CollectReferencedInputs` → `PrepareEvidenceCore` → `VerifyRawRoot` → `RawRootReady`. Manifest pinned по SHA, из `incoming`, до 2 МиБ. Импорт до 4096 файлов и 1 ГиБ. Compiler witness и ETW trace должны входить в approved raw import или быть доступны как разрешённые raw inputs. Любой отсутствующий или лишний artifact отказывает до RawRootReady.

Локальный HC build: SDK 11.0.101, Release net11.0 win-x64 `dotnet build Witness.proj --no-restore -c Release -p:TargetFramework=net11.0`, 0 warnings/0 errors с `NoWarn=RSEXPERIMENTAL006`, два совпадающих результата для шести файлов. HC не развёрнут и не исполнялся на approved deployment. `CW_CSC_WITNESS_V1` задаёт абсолютный путь к локальному запросу JSON до 2 МиБ на узел. Результат — unsigned witness. Полный LocalBuild.sha256 обязателен для идентификации комплекта. Локальный hook охватывает `Program.Main → CwWitness.Start → Consume / LoadAnalyzer / GeneratorDriver.RunGeneratorsCore → CompilerWitnessCaptureV1.Finish`. Incremental generator output nodes могут повторно использовать сохранённые results, поэтому hook сам не доказывает запуск каждой action в текущем проходе.

H3 остаётся `Blocked` для защищённого admission. G1/HB deployment владеет внешними principals, governance, подписанным deployment, signer pins и ACL. G2/observer владеет доверенной выдачей child process identity, полной OS trace, unchanged Actual8080 capture и независимым witness signer. Пустая локальная ExecutionV2 machine policy не задаёт эти полномочия. Native/Race `NotRun`, независимые evidence `EvidenceUnavailable`. H3 нужен X2.

### Pins компилятора

Исходный локальный SDK 11.0.101 до HC: csc.exe SHA-256 `66a4b08bb735117af8009749b55c9f00ece75529249d8ce1e63247c276c72433`, csc.dll `92fb38c7fb870452872733c4a52e99bc8541a31645db47966b3f7d3533c78cb5`. Witness build ревизии `a8dd230136b9707f97901fe1ace580a8f8e5eaa5`: csc.exe `d607c45916ace7ead28cec073a13da00378bff81b0e85945e7c262a815c3eb81`, csc.dll `e3eee83082a1306145e0c9134136f3ba7412278dae55250bf83e49a64fe407ee`. Это идентификаторы разных локальных файлов, ни один не утверждает deployed tuple.

## X2/v1 · Передача Studio

Ответ Studio находится в [handoff-studio.md](handoff-studio.md). Сохраняется `Blocked` до H3, R1 и G3. Core `ResumeApprovedAsync` → `ReopenCoreAsync` → `ReopenedStageReceiptV1.Encode` держит retained cleanup ownership и проверяет полный 1 МиБ envelope. Отмена перепроверяется после последней проверки живых inputs. Studio `AttachReopenedCatalog` читает capability. `CSharpHlsReopenedStage.Inspect` доступен, прямого production transport нет. Для защищённой сборки требуются approved HB DLL/SHA и `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`. Обычная CLI сборка без flags не включает X2 protected API.

## Остальные узлы

| ID | Статус и недостающий вход |
|---|---|
| P1/P2 | Explicit applied-run сохраняет typed refusal. Core Policy/Publishing должен подключить atomic writer с authoritative isolation receipt и inventory. Studio reader ждёт совпадающий contract/pins. |
| R1/R2 | Retention/reopen локально доступны. Нужны live workspace authority, exact approved revision и input pins, G4 cancellation/concurrency/restart/GC, X2 result. |
| U3/G4 | pipe-v3/v7/v9 статически согласованы. Нужны approved DLL/SHA/runtime/launcher pins, one-shot live claim и G4 acceptance. CAS не повторяется. |
| SEM1/SEM2, A1/A2 | Существующие ограниченные CFG/BIR/snapshot contracts сохранены. Нужны архивный replay v2/v3, mixed-use и подтверждённая legality lowering. |
| A3 | Graph v2 reader действующий. Расширение ждёт physical mapping, clock/reset, channel protocol, instance identity, HWIR/IP provenance pins и authority. |
| V1–V3 | Bounded prefix и exact replay остаются `CandidateOnly`. Нужны EDA provenance/digest/licences/SBOM/runtime lock, A2, U3/P2 и независимый G5. |
| COST1/COST2 | Baseline ждёт R1/R2 и correlation ID с одинаковыми request/project/capture/snapshot/revision, runtime/selection/stage pins и applied policy. |

QA проверки вести только в [TEST_TODO.md](../../TEST_TODO.md). Native/Race остаются `NotRun`.

## QA · A2 latch-write и SEM1 refusal coverage · 21.12.2026 21:47 UTC

Редактор QA; Core HEAD `d49edb2c38f78e7c3fc497a10a69bd71a6696096`. Пользовательские изменения сохранены. Изменены только test fixtures: `RamVariantPipelineChecks.cs` и `RoslynMemoryAccessAnalysisChecks.cs`.

- A2: synthetic `for` incrementor создаёт принятую запись с фазой latch. Через внутреннюю full-BIR `RamWritebackSchedule.Create` проверены exact reference/allocation и выданный certificate/II. Адресная команда с `--no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` завершилась PASS, exit 0. В том же selector подтверждены отказ non-latch write и неизменность stage store при отказе. II 2/1024 принимаются, 1/1025 отказываются; это не operation/edge limits. Полные 1024/1025 операций и 16384/16385 рёбер, SearchExhausted и end-to-end materializer/replay — NotRun, Core Architecture QA.
- SEM1: адресная helper fixture сверяет for/while interpreter с materialized HWIR и scalar oracle для count 0,1,2,5,10 и stalls. Отдельно добавлены variable-step, noncanonical condition и branch mutation refusal; анализ проверяет HWMEM0002. Оба адресных селектора `--sem1-conditional-helpers` и `--memory-access-analysis` завершились PASS, exit 0, с `--no-restore`. Остались ref-conditional, unknown-bound, archive replay v2/v3 и расширенная alias/effect матрица: NotRun, Core Frontend/Semantics QA.
- Промежуточный do-while fixture отказал штатным `CW-RAM-FE-001` до admission, потому что backedge не сравнивает local induction value; заменён на поддерживаемую for-incrementor форму. Это не production defect и не изменяло пользовательский код.

Полный пакет, независимый G5 и защищённые маршруты не запускались. Studio WinUI не читался, не собирался и не запускался.

Во время записи отчёта рабочий HEAD продвинулся до `5c9e225`; оба test-файла теперь совпадают с прошедшими прогоны версиями. Тестовые изменения уже присутствуют в HEAD, поэтому локальный `git status --short` после обновления отчётов показывает только `docs/TEST_TODO.md` и `docs/roadmap/RepairPlan/handoff-core-hb.md`.

## QA · SEM1 unknown-bound и conditional-ref refusal · 21.12.2026

Редактор QA. Core HEAD `5c9e225dbcced6dd526efdadb5132feff22bc71e`. Добавлены два отказных synthetic helper-loop сценария в `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs`: dynamic bound и conditional-ref array access. Оба дают `HWMEM0002` в `AnalyzeMemorySsa`. Команда `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0; транзитивные предупреждения компилятора сохранены в выводе, ошибок нет.

A2 limits 1024/1025 operations and 16384/16385 dependences remain NotRun: no valid boundary-sized BIR transaction witness is available, and synthetic rows detached from checked CFG/SSA would not verify the consumer contract. Owner: Core Architecture QA. ProfileLimitRefused, SearchExhausted and exact materializer/replay also remain NotRun. Studio WinUI не читался, не собирался и не запускался; production не изменён.

Во время фиксации результатов HEAD продвинулся до `7c0a8bb381bdf0eda534d525d7c688c9444b9154`; отчёт сохраняет HEAD на момент начала запуска. Пользовательские и параллельные изменения не отменялись.
