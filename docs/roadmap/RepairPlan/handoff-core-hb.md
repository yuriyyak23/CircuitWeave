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

## QA · A2 schedule-verifier boundaries и SEM1 rerun · 21.12.2026

Редактор QA. Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. `RamVariantPipelineChecks.CheckModuloVerifierBounds` добавляет точный ScheduleCertificateVerifier boundary test: 1024 ops и 16384 dependences допустимы; 1025/16385 дают bounded-input refusal. Команда `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Это consumer verifier boundary; full-BIR `RamWritebackSchedule.Project` profile refusal остаётся NotRun.

SEM1 rerun: `--memory-access-analysis` PASS для unknown-bound и conditional-ref fail-closed cases; `--sem1-conditional-helpers` PASS для for/while receiver helpers с interpreter/HWIR/oracle/stall checks. Обе команды запускались с `--no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false`, exit 0. Полный suite не запускался; WinUI исключён.

## QA · exact enabled-modulo verifier limits · 21.12.2026

Редактор QA; Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `RamVariantPipelineChecks.cs` operation/dependence excess cases теперь проверяют точный refusal reason (не только `Feasible=false`). Boundary 1024 ops/16384 dependences принимается; 1025/16385 отвергается. Команды `--ram-straight-projection`, `--memory-access-analysis` и `--sem1-conditional-helpers`, каждая с `--no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false`, завершились PASS, exit 0.

Граница относится к `ScheduleCertificateVerifier.VerifyEnabledModuloCycles`. Full-BIR `RamWritebackSchedule.Project` ProfileLimitRefused/SearchExhausted и exact materializer/replay — NotRun. Защищённые G1/G2 и Studio WinUI не затрагивались.

## QA · full-BIR phase-transfer ProfileLimitRefused · 21.12.2026

Редактор QA. Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `RamVariantPipelineChecks.cs` valid synthetic latch-write state/allocation дополняется только oversized transfer inventory и подаётся в full-BIR `RamWritebackSchedule.Create` с `reportProfileRefusal=true`. Число 16385 отказывает точным `RamWritebackProfileLimitException: Full BIR writeback exceeds the phase transfer bound.` Адресный `--ram-straight-projection` с `--no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` завершился PASS, exit 0.

Отказ возникает на count guard до проверки synthetic transfer graph; это не подтверждает принятие 16384 связанных BIR transfers. Full-BIR operation overflow, `SearchExhausted` и exact replay/materializer остаются NotRun. ScheduleCertificateVerifier boundaries 1024/1025 ops, 16384/16385 dependences покрыты отдельно и не приравниваются к full-BIR projection.

## QA · A2 full-BIR refusal paths и SearchExhausted · 21.12.2026

Редактор QA. Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `RamVariantPipelineChecks.cs` проверены guards на действующей synthetic latch-write базе: 1025 phase operations -> `Full BIR writeback requires bounded checked phase dataflow.`; 16385 phase transfers -> `RamWritebackProfileLimitException: Full BIR writeback exceeds the phase transfer bound.` Объёмные synthetic rows идут только на ранний consumer count guard. Также фиксированный one-attempt `ModuloScheduling.ScheduleModulo` test получает `SearchExhausted`, один attempt, без certificate.

Адресный `--ram-straight-projection` с `--no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, exit 0. Остаются 1024 linked full-BIR operation aggregate, принятие 16384 связанных phase transfers и exact retained replay/materializer — NotRun. Не приравнивать verifier operation/dependence boundaries к full-BIR Project. Полный suite не запускался; WinUI/production не затрагивались.

## QA · текущая сверка A2/SEM1/SEM2/U3/A3

Редактор QA (общие fixtures, Program и документация); группы A2, SEM1, replay/SEM2 и U3/A3 распределены независимым субагентам. Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`; исходный `git status --short`: `M docs/TEST_TODO.md`, `M docs/roadmap/RepairPlan/02-policy.md`, `M docs/roadmap/RepairPlan/handoff-core-hb.md`, `M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs`. Studio HEAD `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`, `git status --short` пуст. Существующие изменения сохраняются. Межпроектный контракт и production не меняются.

## H2/H3 · повторная проверка execution-evidence/v4 · Proposed

Редактор Core/HB. Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66, HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5. Исходный status Core — M docs/TEST_TODO.md, M docs/roadmap/RepairPlan/handoff-core-hb.md, M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs (параллельный QA). HB чист. Заняты Core CSharpHlsExactCaptureBindingV1.{KernelTrace,Execution}.cs и HP ScopedExecutionSources.cs. ReviewExecution → ReviewKernelTraces и ProjectIndex → MatchSamples. Без смены схемы, активации и bridge flags. Сверяем исходный attempt/nonce/run, runtime/v2, files/v1, compiler image, probe, process keys, PID/creation, до 512 процессов и 65 запусков. Нужны G1 deployment и G2 независимый collector/signature unchanged Actual8080. Ответ Studio X2/v1 ReaderReady только для исторического receipt.

Результат QA: `Sem1ConditionalHelperChecks.cs` проверяет reset завершённого interpreter-состояния, повторный запуск и неизменность входных массивов. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0 (два запуска, в том числе после уточнения reset). Транзитивные project references проверены до сборки; WinUI отсутствует. Это не HWIR reset replay и не полная alias/effect матрица. Открытые входы и владельцы приведены в последней записи `TEST_TODO.md`: связный BIR и exact replay для A2/SEM2, approved live pins для U3, pinned external-instance Graph v2 для A3; независимое G5 — EvidenceUnavailable. Изменение Studio handoff, появившееся параллельно, не затрагивалось.

<a id="etw-replay"></a>
## H2/H3 · execution-evidence/v4 · ReaderReady → WriterReady diagnostic

Редактор Core/HB. Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66 и HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с локальными изменениями из Proposed. Studio 58d3b4f8d4248c0fe8cc3c6a784f262da8901030 отвечает ReaderReady для исторического X2/v1 и локального COST1. Параллельные QA и Studio правки сохранены.

- Implemented и ProductionConnected. В Core CSharpHlsExactCaptureBindingV1.KernelTrace.cs метод ReviewKernelTraces проверяет дерево от executor, набор ключей всех загрузок compiler image, согласованность worker SID, окно probe и завершённый Open в том же процессе до чтения/перечисления. В CSharpHlsExactCaptureBindingV1.Execution.cs ReviewExecution сравнивает verifiedProbePath с ETW родителя до запуска, PID/FILETIME пары и времена response-snapshot → child creation → live sample → result. HP ScopedExecutionSources.cs MatchSamples проверяет ту же пару и окно в ProjectIndex и при прямой сверке. Действующий CompilerWitnessReader.Match связывает sample через observation с подписанными узлами v4. Внешние key pins, attempt/nonce/run, response и input digests обязательны. Схемы и пределы прежние. Files/v1 не переносит FileObject, его проверяет живой HP.
- CrossProjectIntegrated только по статической сверке diagnostic. G1/HB governance требует утверждённые principals, signer pins, deployment, ref и selection. G2/observer должен передать HC фактический ChildProcessKey при старте и независимо подтвердить OS coverage, resolver, Update/Remove, signed NuGet, isolation, callbacks и подписать unchanged Actual8080. HC получает ключ из запроса, источник полномочий этим не установлен. До G1/G2 и применимого G3 admission и live X2 Blocked. Stage, подтверждение публикации и admission отдельны.
- BuildConfirmed на SDK 11.0.101, Release net11.0 --no-restore без bridge flags. H и HP по 0/0, C 5911/0 и после сверки FILETIME инкрементально 895/0. Существующий HC production/bin совпал с шестью pins LocalBuild.sha256. Native/Race NotRun, независимые evidence EvidenceUnavailable. Сценарии H2/H3 и P1 в TEST_TODO.md.
- Субагенты проверили G1 и фазу 01, P1 и фазу 02, R1 ownership/GC, SEM2 checkpoint и V1 OpenBound/Rank. У P1 нет production-вызова Encode, authority receipt и атомарного applied writer. LegacyStrict и typed refusal сохранены. Для R1/R2 нужны live lease и X2. U3 PublicationAttempt.ClaimAsync по-прежнему расходует pending через Interlocked.Exchange и проверяет исходные bytes под lock без повторного CAS. Для SEM2 → A1–A3 нужны архивы v2/v3 с exact pins, для V2/V3 поставка EDA и G5. CandidateOnly сохраняется.

## COST1 · Retain/Replace · Proposed

Ответ Studio COST1 v1 учтён. Для будущей серии предлагаем отдельный UUID на вызов Retain или Replace, созданный инициатором до входа в HB и возвращаемый в локальном измерении. Повторное чтение результата сохраняет этот UUID. Для сравнения фиксировать operation, request/project, snapshot/capture/graph, исходную revision, selection/runtime/stage и applied policy pins. Итоговые generation/ledger и доставку lease проверять отдельно для каждого вызова. UUID не даёт права на claim. Схема не активирована. Нужен ответ Studio и владельцев R1/R2 до baseline и COST2.

## G2/H3 · HC process-key/v1 и launch-probe/v1 · Proposed

Редактор Core/HB. Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66 с локальными Execution/KernelTrace, документацией и параллельным QA. HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с локальным ScopedExecutionSources. Заняты Core ExactCaptureBindingV1.Execution/CompilerWitness/KernelTrace, H CscCaptureHost, CompilerWitnessReader, CoreHlsExecutionEvidenceV1, HP ScopedExecutionHost/Sources/Etw, проект HP и новый транспорт. RunCompiler → suspended Job → HC. Получатель проверяет одноразовый локальный pipe по SID и PID, frame 40 байт (UInt64 LE ключ и SHA-256 контекста issuance/reservation/parent/child), 30 секунд максимум. Только при machine CompilerWitnessKeySha256 и scoped issuance. HC request v1 прежний, до 2 МиБ и 256 inputs. Сначала оба reader для дополнительного result.compilerWitnessNodeSha256 в launch-probe/v1, SHA-256 точного unsigned однозначного узла compiler-witness/v1 до 12 МиБ, затем writer. Без поля прежний архив читается. Для текущей телеметрии с ключом поле обязательно. Схема execution-evidence/v4, G1/G2 и отказ admission сохраняются. Нужны независимые pins полного HC, live observer/signature и unchanged Actual8080.

## QA · сверка текущего HEAD и адресные результаты · 22.12.2026

Редактор Core/HB. Core HEAD `2ae4fe88396d0cd45c878df65b3c657d0c5d02c4`, исходный status чист. В HEAD присутствуют усиленные SSA Sequence/read/write assertions `PackedHelperAliasChecks` и новые A2 guard fixtures. На текущем HEAD `--ram-straight-projection`, `--memory-access-analysis` и `--sem1-conditional-helpers` PASS, exit 0. Полный `dotnet run` того же PublicFrontend.Tests проекта завершается FAIL, exit 1 в `RamControlBinding.ValidatePhysical`: `Transaction control differs from the BIR loop witness`, из `RamVariantPipelineChecks.Run` line 156. A2 доступный latch projection base и отказ guards проходят адресно, однако связанные Project boundary 1024 operations/16384 transfers отсутствуют. SEM1 alias state SSA order и versions проверены, full interpreter/HWIR effect replay отсутствует. Точные остатки и владельцы зафиксированы в последней записи TEST_TODO.md. Это не production defect triage и не изменение production. WinUI не тронут.

### G2/H3 · уточнение перед активацией диагностической ветви

Core HEAD продвинулся до 2ae4fe88396d0cd45c878df65b3c657d0c5d02c4 с обоими Core reader и предыдущим replay. Остались локальные правки QA документации. HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5. Редактор Core/HB. Дополнительно заняты TargetInputCapture.cs (BeforeCoreCompile → HoldProjectInputs), WindowsAppContainerV1.cs (VerifyLiveToken) и InputLease в CoreHlsExecutionEvidenceV1.cs. Только live HC при machine pin. Проверяем шесть файлов в уже утверждённом manifest, SID, LPAC, Job, зависимости AnalyzerDependency под lease. Новых wire полей сверх Proposed нет. Оба reader компилируются. Автоматического допуска нет.

## QA · SEM1 packed producer assertions · 22.12.2026

Редактор Core/HB. HEAD на начало — `2ae4fe88396d0cd45c878df65b3c657d0c5d02c4`; `TEST_TODO.md` и этот журнал содержали прежние незакоммиченные записи. `PackedHelperAliasChecks.cs` теперь сверяет `ExtractPackedClockedTransition` outputs по реальным `ClockedStateWriteV1` semantics: две версии X/Y v1, отсутствие reads у X, ровно один incoming Y/v0 read у Y и конкретный packed RegisterInput `packed_value_6`; прежние SSA sequence/version dependency checks остаются. Адресного selector у файла нет, поэтому PublicFrontend.Tests запущен целиком. Alias checks прошли; позже проект упал в существующем RAM flow на `Transaction control differs from the BIR loop witness` (RamVariantPipelineChecks.Run line 156). Это producer record validation, не RTL execution/equivalence.

A2 connected Project boundary не закрыта: текущий доступный synthetic latch fixture доказывает базовую положительную проекцию и early guards, не boundary-sized connected CFG/SSA/allocation. Нужен валидный boundary witness от Core Architecture QA. Production не изменён; WinUI исключён.

## QA · SEM1 source-pinned read trace · 22.12.2026

Core HEAD `2ae4fe88396d0cd45c878df65b3c657d0c5d02c4` до локальной тестовой и документальной правки. `PackedHelperAliasChecks.cs` проверяет accepted packed producer records: X/v1 и Y/v1, zero source reads для X, ровно один Y/v0 read на `State.cs` с положительным span и непустой lowered Y register input. Отказавшее недействительное ожидание равенства Y packed input и X register input исключено; уровни контракта различаются. SSA check продолжает доказывать alias read-after-write через executable operand. Два SEM1 selectors после финальной правки PASS. Full PublicFrontend.Tests повторно FAIL после ранних PASS checks в A2 `RamControlBinding.ValidatePhysical`, `Transaction control differs from the BIR loop witness`. A2 connected 1024/16384 Project witness остаётся NotRun; нужен валидный извлечённый boundary fixture с согласованным CFG/SSA/allocation от Core Architecture QA. Production не изменён; WinUI исключён.

<a id="hc-process-key"></a>
## G2/H3 · HC process-key/v1 · ReaderReady → WriterReady diagnostic

Редактор Core/HB. Core 2ae4fe88396d0cd45c878df65b3c657d0c5d02c4, HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5. Исходный Core 5ae486cd1de04d572b48b4533fb0ad7b1f310c66 сменился параллельно, reader CheckLaunchDigest уже вошёл в HEAD. Локально Core CLI CSharpHlsExactCaptureBindingV1.Execution.cs и KernelTrace.cs, фаза 01, индекс, QA очередь и журнал. Параллельное изменение PackedHelperAliasChecks.cs сохранено. Studio U3 ReaderReady не изменяет G2.

**Implemented и ProductionConnected** в диагностическом профиле. CscCaptureHost.RunWitnessed, TargetInputCapture.AnalyzerDependencies, WindowsAppContainerV1.VerifyToken, InputLease.RequireWitnessCompilerBundle и CompilerWitnessReader.CheckLaunchDigest. HP ScopedExecutionHost.RunCompiler → ScopedExecutionCompilerKey.ReceiveCompilerKey при удержании Job, ScopedExecutionSources.Collect → ScopedExecutionEtw.TryLiveKey → OfferCompilerKey. ScopedExecutionStore.LeaseInputs проверяет apphost по challenge и пять соседних файлов по manifest. Новый файл включён в CscLaunchProbe.csproj. Условие — действующий issued attempt с независимым CompilerWitnessKeySha256. Контекст 40-байтового кадра включает governance, issuance, worker binding reservation, PID/FILETIME обоих процессов и ключ. Проверка peer SID, image и ACL обязательна. Хеш контекста не заменяет авторизацию pipe. Таймаут стороны 30 секунд в пределах deadline. Протокол отказа и границы описаны в [фазе 01](01-capture.md#h3).

**CrossProjectIntegrated** статически для launch-probe/v1 и execution-evidence/v4. Оба reader принимают прежний архив без compilerWitnessNodeSha256. Live HP с ключом требует полный набор. Core CheckWitnessAccess и HP RequireWitnessAccess сверяют обращения к файлам HC, чтение запроса и результата. CheckLaunchDigest связывает точные упорядоченные входы, callbacks и outputs из подписанного агрегата с SHA-256 исходного HC payload. Сверка не доказывает запуск каждой incremental action. Job membership и LPAC отдельно от подтверждения параметров конкретного Job в probe. Субагенты проверили G1 и installer/reader, callbacks, replay evaluator Open и обновили фазу 01. Повторный набор путей Open удалён при ревью, поскольку уже действует проверка каждого события с multiplicity.

**BuildConfirmed** SDK 11.0.101 Release net11.0 --no-restore без bridge flags. Компиляция Core C 895 предупреждений и 0 ошибок, итоговый инкрементальный проход C/H/HP по 0/0. Локальные SHA-256 C DLL f9017cd361bf40b969a16c4a3eaf23ba9202676d497eb7dbb91fb643e5f37a8a, H DLL f1368a82b7439c5c4d0b28d36a6be57d87e74e2e32ca75190ccdfec99204a678, HP DLL 1e212e817bdf0fe1bbb07ca5dd459c80f5252565620a320ab15ba79a68c23f64, HP exe 9597afa8879aba1e0cf6572f07c0fdaf91f361396f795cdae748950812bb79b5. H в HP совпадает с H Release. HC сохранён целиком с собственной прежней DLL по LocalBuild.sha256. Это локальные идентификаторы без утверждения G1.

**Blocked**. В HKLM64 ExecutionV2 0 значений. HB governance должен предоставить утверждённые Principals, Signers, Deployment, ключи, точные deployment/manifest/selection, инфраструктуру и ACL. G2 требует живой попытки unchanged Actual8080, независимого подтверждения ETW/OS coverage, isolation, resolver, Update/Remove, signed NuGet, callbacks и независимой подписи. Нужны также подтверждение обмена до resume и ACL ролей. Без этого H3/X2 закрыты. Native/Race NotRun, EvidenceUnavailable. Запрос HC process-key/v1 добавлен в TEST_TODO.md.

## QA · SEM1 отдельный alias/effect selector · 22.12.2026

Добавлен `--packed-helper-alias` в общий test router `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs`, чтобы отдельно исполнять `PackedHelperAliasChecks.Run` до RAM integration fixture. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --packed-helper-alias` — PASS, exit 0. Проверены SSA sequence/version dependency, fail-closed alias cases и exact packed producer write/source-read records. Это не full interpreter↔HWIR execution и не independent G5. A2 connected limits остаются NotRun до валидного producer-generated boundary witness с CFG/SSA/allocation. Production и WinUI не затрагивались.

QA 22.12.2026: В `CheckLatchWriteProjection` добавлена проверка completeness и измерение extractor-generated checked phase inventories. Адресный `--ram-straight-projection` PASS, exit 0; штатный latch-write fixture даёт 21 phase operation / 18 transfers. Это проверяемая baseline для масштабирования, не connected boundary. Нужен валидный source-generated fixture у порогов `RamWritebackSchedule.Project` с CFG/SSA/allocation; detached transfer overlays остаются только ранним refusal guard.

## G2/H3 · compiler-witness/v2 и windows-etw-runtime/v3 · Proposed

Редактор Core/HB. Core 2ae4fe88396d0cd45c878df65b3c657d0c5d02c4 с локальным HC replay, документами и параллельным QA. HB 7dd59759f91dadd612bc9eb8d4ba76345891c1f5 с локальным G2 process-key/v1. Заняты Core ExactCaptureBindingV1.{CompilerWitness,KernelTrace,Execution}, H CompilerWitnessReader/CoreHlsExecutionEvidenceV1, HP ScopedExecutionEtw/Sources и Tools/RoslynWitness. Прямой вызов RunGeneratorsCore → output nodes, Collect → Finish → MatchSamples, ReviewExecution → CheckLaunchDigest. V2 добавляет к узлу actions (до 65536 коротких строк на узел), runtime/v3 добавляет generatorEvents (pid, time, sequence, text), до 131072 событий и 64 МиБ. ETW provider 3b82631e-6633-4881-a32a-f9db6bc594e1. Start, завершённые пары вход/выход, reuse без входа, end с точным SHA узла. Старые v1/v2 читаются отдельно. Сначала оба reader. Живой профиль с machine key требует новый комплект, отказ при потере событий. Независимые G1 pins, signer и approved unchanged Actual8080 отсутствуют.

### G2/H3 · compiler-witness/v2 и windows-etw-runtime/v3 · ReaderReady

Редактор Core/HB. Оба reader собраны до включения writer. Core/HB CheckActions и ReviewEvents проверяют generator:slot:kind:state, sequence 0 start, end:<sha256>, точную проекцию подписанного узла, PID/ETW key и lifetime. v1/v2 сохранены отдельно. Сборки C 895/0, H/HP 0/0. Предыдущий HC сохраняется в исходной директории. Новый HC собирается только в отдельном каталоге из проверенного архива через Prepare.ps1. Admission закрыт.
<a id="hc-actions"></a>
### G2/H3 · compiler-witness/v2 + windows-etw-runtime/v3 · WriterReady

Владелец Core/HB. Core 8c67871e7fb2511f8c65b8dbfee378be3fda8d47, локально 01-capture, индекс, журнал и TEST_TODO. HB 9d79fd6311023cb027579dee3f42ffd051d374ed, локально HP ScopedExecutionEtw.cs и ScopedExecutionSources.cs, Tools/RoslynWitness/{Build.ps1,README.md,CallbacksV2.sha256}. Studio 6f5b8d9fc26da9a686cdfec1b299848a6c8acde0 без правок в разрешённой области.

**Implemented и ProductionConnected** для diagnostic. RunCompiler → RunWitnessed → AttachAndResume. HP регистрирует PID до OfferCompilerKey. GeneratorDriver → UpdateOutputs и output nodes в CallbackActions.patch вызывают CwWitness.Record/Step. Завершённые Enter/Return считаются отдельно от CachedTable, CachedNode, CachedEntry, Removed, Disabled и пустых посещений. Нулевой выход возможен при исполнении. Только новая инициализация driver. ScopedExecutionEtw.OnGeneratorEvent → ValidateGeneratorEvents → MatchSamples и Core ReviewExecution → ReviewEvents/CheckActions/CheckLaunchDigest требуют непрерывный поток от start до end с SHA узла, тот же процесс, lifetime и исходную попытку. Лимиты 4096 слотов на генератор, 65536 действий по 96 ASCII на узел, 65538 событий на PID, 131072 на попытку, runtime до 64 МиБ, подписанный envelope до 16 МиБ и 65 узлов. Архивная пара v1/v2 сохраняется. Новый machine-pinned профиль требует v2/v3 без понижения версии.

**CrossProjectIntegrated** статически в diagnostic. HP собирает ETW отдельно от JSON, оба источника используют инструментированный HC. Внутренние transforms и достоверность произвольного кода внутри HC этим не доказаны. variants сверил прежний Actual8080, где ObservedZeroForThisRun относится к файлам. retention начал сборщик, основной редактор завершил его и сверку readers/writers. deployment сверил G1 и обновил H1/H3.

**BuildConfirmed** SDK 11.0.101 Release net11.0 --no-restore без bridge flags, предупреждения/ошибки C 5911/0, H 0/0, HP 0/0, HC win-x64 0/0. C DLL aab98d8cff75f710bab7ba988dd7b5c60e3255cd49ee37e69975db2f4e050f27, HP DLL 775543466152f264a0f024eb3ea225e7fec727af152edfa886e6f96c2c3af1c2, HP exe 9597afa8879aba1e0cf6572f07c0fdaf91f361396f795cdae748950812bb79b5. HC C:/Users/Yuriy/Desktop/CW-HC-callbacks-v2-9d79fd6/bin, шесть совпадений с CallbacksV2.sha256. H DLL ecfc6df5f7ffe7613cc8ab6cee61bcd73fece0274a7a2baf0e3da0a43b744907.

**Blocked** для защищённого H3 → X2. G1 deployment ожидает утверждённые pins всего комплекта, principals, ACL и подписанную политику ExecutionV2. Ключ HKLM64 пуст. G2 independent observer ожидает отдельное подтверждение OS coverage, isolation и действий на неизменённом Actual8080 с подписанным агрегатом исходной попытки. Native/Race NotRun. EvidenceUnavailable.

### H2/H3 G2 · runtime/v3 · Proposed
Редактор Core/HB. HEAD и локальные правки по hc-actions. Core KernelTrace.CheckWitnessAccess и HP ScopedExecutionEtw, ScopedExecutionSources, ScopedExecutionCompilerKey. Схемы, pins HC и размеры wire сохраняются. ReviewKernelTraces и MatchSamples требуют порядок live sample → чтение запроса → start. Для live Collect планируется сверка ETW ThreadStart/Stop с потоком HC, ограничение 131072 интервалов и проверка первичного потока при выдаче ключа. Архив v2 без callback-потока сохраняется. Исходная попытка без raw ETW остаётся EvidenceUnavailable.

### H2/H3 G2 · runtime/v3 · ReaderReady
Core KernelTrace проверяет временные границы запроса HC по sample и start. C Release net11.0 --no-restore 895/0. Время и PID уже входят в runtime/v3. Локальная сверка потоков HP не добавляет полей в архив.

<a id="hc-threads"></a>
### G2 H2/H3 · runtime/v3 · WriterReady для live observer

Редактор Core/HB. Core 8c67871e7fb2511f8c65b8dbfee378be3fda8d47, добавлены локальные изменения CSharpHlsExactCaptureBindingV1.KernelTrace.cs, индекса, фазы, handoff и TEST_TODO. HB 9d79fd6311023cb027579dee3f42ffd051d374ed, поверх hc-actions изменены ScopedExecutionEtw.cs, ScopedExecutionCompilerKey.cs и ScopedExecutionSources.cs. Studio 6f5b8d9fc26da9a686cdfec1b299848a6c8acde0 параллельно ведёт X2 ToolProviders и свои документы. g1check проверил G1 и обновил H1/H3. original сопоставил артефакты Actual8080.

**Implemented и ProductionConnected** в диагностическом профиле. Collect → OfferCompilerKey → RequirePrimaryThread проверяет единственный поток приостановленного HC, его PID и отсутствие impersonation token до выдачи ключа. RegisterWitness отклоняет раннее событие того же PID, лимит 4096 незарегистрированных PID. KernelEvents → ValidateGeneratorEvents связывает каждый callback с ThreadStart/Stop и обе стороны синхронного вызова с одним интервалом TID, до 131072 интервалов на дерево. CachedTable/Node/Entry не добавляют вызовов. HP RequireWitnessAccess и Core ReviewKernelTraces → CheckWitnessAccess проверяют чтение после live sample и до события start. HP применяет более позднюю границу непосредственно перед выдачей ключа. TID и проверка impersonation доступны только live. Схемы и архивный профиль сохранены.

**CrossProjectIntegrated** статически для временных границ. **BuildConfirmed** после проверки references и assets, SDK 11.0.101 Release net11.0 --no-restore без bridge flags. C 895 предупреждений, 0 ошибок, DLL 8a6741fe4cea88633cb61d08f22c32000245e2f34738bcfac7fb7bd280788062. HP 0/0, DLL 7c4de15296393592e4818489ce53c3c16e415fd53dcf960b899ab8628c1c2fa7. HP exe и H совпадают с hc-actions. HC прежний по CallbacksV2.sha256.

**EvidenceUnavailable** для исходной попытки. Core artifacts/csharp-hls/appcontainer-8080-build-receipt.json SHA-256 e5c8f9050a09f349a936abe2abeca166899da12550f1e2dcf81e98d43cff3aea, request 2febb0da971d03bb71c1be4d4656862cc8cf0f9d9534ac2d109aed7e61d99cd5. Нет исходных raw ETW, привязки ChildProcessKey и подписанных действий. G2 observer должен предоставить современный той попытке комплект, включая независимые данные isolation, Job limits и исполнения callbacks. Новый запуск получает отдельную identity. Проверка событий инструментированного HC не доказывает полноту исполнения произвольного кода. G1 deployment ожидает утверждённые principals, подписанную поставку, ACL и внешние pins для обновлённых C/HP. ExecutionV2 пуст. H3 и X2 Blocked. Native/Race NotRun.

### G2 H2/H3 · hc-process-key/v2 · Proposed
Редактор Core/HB. HEAD и локальные правки по hc-threads. HP ScopedExecutionHost, ScopedExecutionCompilerKey, новый ScopedExecutionJob, csproj. H CscCaptureHost.WitnessLaunch → CompilerJob.Create. Новый локальный канал v2, 40 байт, deadline до 30 секунд. Имя Job закреплено за issued pin, reservation binding, PID и FILETIME родителя. Отдельный WitnessSourceSid получает только JOB_OBJECT_QUERY. До выдачи ключа требуются точное членство HC, limits 0x2208, 32 процесса, 4 GiB x64 и accounting 1/1. Новый witnessed launcher без этих данных отказывает. Старые архивы и обычный запуск сохраняются. Редактор timing ведёт только Core ExactCaptureBindingV1.{KernelTrace,CompilerWitness,Execution} для привязки чтения analyzer к Initialize. Новый запуск ждёт подписанные G1 pins, отдельные AttemptId/nonce/build run от issuer и approved observer. Схемы архива не меняются.

## QA · A2 связная граница операций · 22.12.2026

Core `8c67871e7fb2511f8c65b8dbfee378be3fda8d47`. Генератор latch fixture через штатные extractor и allocation подтвердил Project на 1015 phase operations. При 1023 Project выдаёт точный periodic operation bound refusal. При 127 и 128 statements extractor отказывает раньше. Адресный `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` завершился PASS, exit 0. Transfer boundary 16384 и end-to-end materializer остаются NotRun. Подробности и владельцы в TEST_TODO.md.

### H3 · hc-process-key/v2 · ReaderReady
HP RequireCompilerJob и KeyFrame собраны до подключения named Job. HP 0/0 Release net11.0 --no-restore. Только query handle до выдачи ключа. Отказ при отсутствии объекта, неверном составе или лимитах. Новый launcher требует согласованные H/HP.

### QA · A2 placement handoff · 22.12.2026

Core `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. Связные extracted BIR/CFG/SSA/allocation fixtures проходят Create → Verify → RequirePendingImagePlacement; изменённые pin и capture отклонены. Адресный `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. При 1015 phase operations Project принят, при 1023 отказ по periodic operation bound. Transfers равны 18. Передача в фактический materializer и связная граница 16384 transfers — NotRun, Core Architecture QA. Полный SEM1 alias/effect runtime replay — NotRun, Core Frontend/Semantics QA. Подробности в TEST_TODO.md.

<a id="hc-job"></a>
### G2 H2/H3 · hc-process-key/v2 · WriterReady

Редактор Core/HB. Во время работы HEAD изменились. Сборочный срез Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d, локально ExactCaptureBindingV1.CompilerWitness/KernelTrace и документы, параллельные QA и Studio. HB 52d98c36af839df07be8c80cdb97e5ab50f52a86, локально CscCaptureHost.cs, ScopedExecutionHost.cs, Tools/RoslynWitness/{Build.ps1,README.md,JobV2.sha256}. В этом HEAD уже находятся ScopedExecutionJob, изменения CompilerKey и csproj. Studio 577d68a8e3878f578f328fce99f96ddce4bccf54 с параллельными UIv2/ToolProviders. original сверил исторические входы, timing подключил проверку analyzer в Core, g1check проверил G1 и обновил фазу.

**Implemented и ProductionConnected** в диагностическом профиле. RunCompiler → BoundLaunch → RunWitnessed → CompilerJob.CreateObserved. Имя нового Job вычисляется обеими сторонами по issued/governance/worker binding и PID/FILETIME родителя. Отказ при существующем объекте. WitnessSourceSid получает JOB_OBJECT_QUERY. OfferCompilerKey → RequireCompilerJob независимо сверяет членство того же PID/FILETIME, flags 0x2208, 32 процесса, 4 GiB x64, accounting total=active=1 и terminated=0. Query handle закрывается до выдачи ключа. Канал v2 сохраняет 40 байт и deadline до 30 секунд. Live Job/TID не восстанавливаются по runtime/v3.

Core ReviewExecution → ReviewEvents → CheckWitnessAccess → CheckAnalyzerReads связывает SHA и единственный путь analyzer с полным диапазоном успешных чтений HC в промежутке от start до первого Initialize:Enter для этой assembly. Неоднозначный путь или неполный диапазон исключают подтверждение. События HC по-прежнему зависят от инструментированного компилятора. Проверка не гарантирует полноту всех OS events и произвольных transforms. Схемы архива прежние.

**CrossProjectIntegrated** статически для Core/HB/HC. **BuildConfirmed** SDK 11.0.101 Release net11.0 --no-restore без bridge flags после повторной сверки references и assets. C 895/0 DLL 013750e04d68e70c1d2c2b8efa775727993b5ed9ea5ccbfd32a910c54ec4393b. H 0/0 DLL 391700ca70752cb7dbd874b5bde7c41cf9ac66c74e1c0f6ebcb5f6eec41bc367. HP 0/0 DLL ba0fd8ad1d4d1796caf26d963344f07826431f6a3f10f2eccfa51f2f45ea1189, exe 9597afa8879aba1e0cf6572f07c0fdaf91f361396f795cdae748950812bb79b5. HC 0/0 win-x64, 6/6 JobV2.sha256, предыдущие комплекты сохранены.

### G2 · новая попытка Actual8080 · Proposed

AttemptId 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d и BuildRunId d2e10ce6b7b3474a1de273158d384ad1 предложены для плана. Выдачи, резервации, nonce и запуска не было. Локальная опись C:/Users/Yuriy/Desktop/CW-HC-job-v2-52d98c3/Actual8080-8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d.inventory.json SHA-256 7aaf1cf548e032af1ffffd04c29b2c0a2bf5c272e6f8a983ca188626afdb5ee3. Не передавать её как signed plan или evaluated manifest. В TempEnv/ci-status-verify-20261214/actual8080-fixture совпали проект и семь исходников. На диске также Cpu.cwtemplate.json. Влияние на evaluation и два generated-msbuild файла требуют наблюдения. При сравнении с appcontainer-8080-csc-inputs.json отличаются 10/10 analyzer и 176/176 reference pins для путей SDK 11.0.101 / ref 11.0.1 вместо 11.0.100 / 11.0.0. Это сравнение кандидатов до evaluation.

**Blocked**. G1 deployment owner должен утвердить точные production pins с защищёнными refs, principals, signer keys и ACL. HKLM64 ExecutionV2 без политики. G2 controller и issuer должны утвердить фактический closure, подписать execution-plan/v1 и выдать отдельную попытку с новым nonce. Далее broker резервирует попытку, независимый observer собирает события под lease и предоставляет подписанный aggregate. Protected H3 → X2 Blocked. Native/Race NotRun. EvidenceUnavailable.

### QA · SEM1 receiver alias replay · 22.12.2026

Core `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. `Sem1ConditionalHelperChecks.cs` расширен общим receiver для двух ветвей. Interpreter/HWIR и oracle согласованы для for/while, count 0/1/2/5/10, stalls и reset. Адресный `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. RAM inputs disjoint. Полная alias/effect матрица остаётся у Core Frontend/Semantics QA, независимое G5 ожидает отдельные свидетельства.

### QA · A2 public materializer

Core `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. Dedicated full-BIR pipeline и pinned HWIR/certificate replay прошли, подмена certificate отказала без checkpoint write. Адресный `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Граница 16384 связных transfers и public typed search refusals — NotRun, Core Architecture QA.

<a id="actual8080-sdk-closure"></a>
### G2 H2 · Actual8080 SDK closure · Proposed

Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d, HB 52d98c36af839df07be8c80cdb97e5ab50f52a86. Локально фаза и журнал. Production-ветка SdkImportClosureV1.Verify → ValidateGraphClosure → CSharpHlsSdkImportClosureV1Reader.Read. Форматы без изменений. Диагностический Actual8080-standalone-closure.json в CW-HC-job-v2-52d98c3, SHA-256 9d637885ab94cc28ea39ab3c2090b16c0a803fad609dac761cc29c0d6e4a127a. AttemptId из hc-job остаётся Proposed. MSBuild 18.12.4, SDK 11.0.101, ref pack 11.0.1, Release net11.0. Оригинальный путь fixture наследует CPM и получает NU1008. Standalone copy с тем же SHA проекта и семи исходников дала 135 imports включая проект, 10 analyzer, 176 reference, 0 AdditionalFiles. Хеши всех 186 бинарных входов отличаются от прежнего SDK/ref pack. Cpu.cwtemplate.json не попал в AdditionalFiles. Отдельно нужны generated MSBuild inputs, SDK resolver и OS negative probes той же попытки. original сверил исторические пути и кэши, g1check проверил G1 и обновил H1.

BuildConfirmed относится к ранее собранному срезу hc-job. Production код в этом проходе не менялся. Выполнены MSBuild evaluation, preprocessing, GenerateRestoreGraphFile и ResolveReferences без компиляции, а также offline restore в диагностической области. G1 Blocked без подписанного deployment, G2 EvidenceUnavailable без approved evaluation и live closure evidence. Владелец G1 утверждает deployment tuple и фактический source root. Independent observer H2 собирает closure, включая resolver и отрицательные пробы, связывает с Csc inputs по identity новой попытки. H3 и X2 зависят от результата. Native/Race NotRun.

### QA · A2 folded search negative path

На том же Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d` публичный ExploreFoldedRamAlternativesWithPrefixAsync возвращает ordered UnsupportedLoop для fixture с неeligible header. Отмена до старта возвращает пустой cancelled prefix, изменённый request pin отклоняется. Положительный folded route и ProfileLimitRefused/SearchExhausted на нём остаются NotRun. Владелец Core Architecture QA. Повторный адресный запуск --ram-straight-projection с командой выше PASS, exit 0.

<a id="actual8080-binding-proposal"></a>
### G2 H2/H3 · Actual8080 · Proposed

Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d, HB 52d98c36af839df07be8c80cdb97e5ab50f52a86. Локально фаза, журнал и TEST_TODO поверх ранее зафиксированных правок. original сверил цепочку выдачи и чтения evidence. g1check проверил G1 и обновил фазу. Схемы и production-код сохранены.

AttemptId 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d и BuildRunId d2e10ce6b7b3474a1de273158d384ad1 связаны с standalone source root и диагностическим closure в Actual8080-8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d.binding-proposal.json, SHA-256 e9fb0f908528408a1269b0e114089e352ad7bee4f16eda78c7cc6a3650793b29. Артефакт в C:/Users/Yuriy/Desktop/CW-HC-job-v2-52d98c3. Повторно сверены 135 файлов preprocessing, assets и все 193 прежних входа. MSBuild 18.12.4, SDK 11.0.101, ref pack 11.0.1, Release net11.0. Compile с SkipCompilerExecution=true, ProvideCommandLineArgs=true, UseSharedCompilation=false дал проекцию 220 аргументов и точное покрытие 176 references, 10 analyzers, 9 Compile, включая два generated MSBuild files. AdditionalFiles и AnalyzerConfigFiles пусты в данном проходе. Фактический target-time input capture может добавить материалы через утверждённые targets, его сверяют отдельно.

В описи четыре pin resolver/pack candidates и 33 локальных кандидата на файловые пробы, из них 31 путь отсутствует. Локальная доступность не выражает результат OS-пробы во время evaluation. Production SdkImportClosureV1.Verify → ScopedExecutionEtw.Project → CheckObserverInventory/ReviewKernelTraces требует наблюдённый evaluator key, интервал, resolver/runtime images и завершённые Open/Enumerate с результатами и inventory pins. В том же observer interval RunCompiler → RunWitnessed → MatchSamples → RequireInputReads → Core ReviewExecution связывает Csc response и consumed inputs с ChildProcessKey и capture receipt. Лимиты production 65536 probe rows и 16 МиБ observer index. Closure, проекция и proposal не подписаны, nonce не выдан.

G1 Blocked. В HKLM64 ExecutionV2 отсутствуют значения и subkeys. Governance должен предоставить утверждённый deployment tuple, signer pins, ACL и independent manifest pins. Controller/issuer должны выдать подписанную попытку с точным standalone root и новым nonce. Broker и independent observer связывают lease, resolver, OS traces и Csc evidence в одном запуске. G2 EvidenceUnavailable для live resolver, negative probes и Csc. H3/X2 Blocked, Native/Race NotRun. BuildConfirmed и статически CrossProjectIntegrated относятся к предыдущему диагностическому комплекту hc-job.

### QA · SEM1 shared RAM read/write replay

Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. `Sem1ConditionalHelperChecks.cs` дополнен записью state после helper и режимами AllSameStorage/Disjoint. Oracle читает актуальное значение общей памяти на каждой итерации. Проверяются один/два физических банка, результат и содержимое после interpreter/HWIR, stalls и reset. Отдельно варьируется alias receiver objects и for/while.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Прежняя отметка о неподтверждённом RAM alias уточнена этим прогоном. Полная матрица порядка эффектов и частичных ExplicitGroups остаётся NotRun, Core Frontend/Semantics QA. Независимое G5 — EvidenceUnavailable.

<a id="actual8080-manifest-plan"></a>
### G2 H2 · Actual8080 manifest и issuance · Proposed

Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d, HB 52d98c36af839df07be8c80cdb97e5ab50f52a86. Локально фаза и handoff поверх текущих правок. g1check проверил G1 и обновил фазу. Production-код и схемы сохранены.

Для 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d / d2e10ce6b7b3474a1de273158d384ad1 в CW-HC-job-v2-52d98c3 подготовлены manifest-candidate.json и plan-draft.json с префиксом Actual8080-<AttemptId>. Manifest SHA-256 46d349c895d7a318ed03f4c8f1313eb269e28c4d0a19e490f6f3fc9cb74fc378, 4462 уникальных путей, 669020304 байта входов и 1012634 байта JSON. Полное файловое перечисление SDK 11.0.101 повторно сверено с manifest по пути и размеру. SHA standalone closure и известных входов проверены при построении. Включены 11.0.1 ref/runtime, локальный HG, HC и probe, NuGet package files с архивом и sidecar. Кандидат contractPath — exact-evaluation-v1.schema.json. Результат Open/Verify и точный перечень загруженных модулей ждут исполнения под утверждёнными pins. Globals Release, net11.0, EnableInternalTestHooks=false.

Draft SHA-256 84af60f6a53c1ca3aac968efba9e50357c04c7a9b634fe55fb9231cdf60e4444. ManifestSha256, identity и локальные HC/probe pins закреплены. Пусты UTC окно, ExecutorPath/SHA, EnvironmentSha256, BaselineSha256, Owner, SessionSha256, SelectionSha256, AppContainerSid, RawRoot и EvidenceRoot. Controller заполняет по approved deployment, подписывает exact UTF-8 plan, issuer через --issue-scoped-hls выдаёт случайный nonce. Broker резервирует nonce, независимый collector через --telemetry-index-v1 начинает observation до evaluator и Csc. После этого Scope/Interval и Core ReviewExecution сверяют raw ETW, resolver, отрицательные пробы, target-time Csc и HC witness одной попытки. Подписанный inbox ограничен 96 КиБ, payload до 64 КиБ.

G1 Blocked, HKLM64 ExecutionV2 без значений и подразделов. Владелец G1 утверждает deployment, manifest/selection/invocation и независимые pins ключей. Controller и issuer предоставляют подписанный план и issued receipt. Без них resolver, отрицательные OS-пробы и фактические Csc inputs остаются EvidenceUnavailable для H2/H3/X2. BuildConfirmed и CrossProjectIntegrated относятся к предыдущему диагностическому комплекту. Native/Race NotRun.

### G1/G2 · standalone Actual8080 · Blocked на выдаче

Для AttemptId 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d перечитаны все 4462 pin-файла. Расхождений по SHA-256 и размеру нет. Manifest сохраняет SHA-256 46d349c895d7a318ed03f4c8f1313eb269e28c4d0a19e490f6f3fc9cb74fc378. g1check подтвердил отсутствие policy values и subkeys в HKLM64 ExecutionV2. Нет подтверждённых подписей governance/controller. Владелец G1 должен передать подписанные deployment и независимые pins ключей, controller должен передать подписанный план для этой identity. Production Issue требует оба входа. Утверждение в чате не подставляет подпись или registry authority. Issued receipt и lease отсутствуют. Все три live-критерия G2 остаются EvidenceUnavailable для H2/H3/X2. Core 4e6a32c9ca4d949e70b73655143a3c668ab4401d, HB 52d98c36af839df07be8c80cdb97e5ab50f52a86. Изменён только журнал, статусы Implemented, ProductionConnected, CrossProjectIntegrated и BuildConfirmed из hc-job сохраняют диагностический scope. Native/Race NotRun.
