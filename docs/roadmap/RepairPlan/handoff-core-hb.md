# RepairPlan handoff · Core и HardwareBridge

## H3 · compiler-witness/v1 · проверка происхождения выходов

Владелец Core/HB. WriterReady для прежнего execution-evidence/v4. Integrated Blocked. Core `85a54ad528bc5fae6382657f6ed16531a0223972`, HB `37829c71353362b0a3b6da423554883a21495c01`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. HB PrepareEvidenceCore → CompilerWitnessReader.Match проверяет projectId, projectSha256 и соответствие analyzerSha256, type, hint и SHA каждого выхода замороженному запросу до RawRootReady. Лимиты и формат v4 прежние. SDK 11.0.101 H/HP Release net11.0 --no-restore без bridge flags 0/0. Native/Race NotRun, G1/G2 EvidenceUnavailable.

Фактические SHA-256 SDK 11.0.101 для идентификации локальной установки. csc.exe `66a4b08bb735117af8009749b55c9f00ece75529249d8ce1e63247c276c72433`, csc.dll `92fb38c7fb870452872733c4a52e99bc8541a31645db47966b3f7d3533c78cb5`. G2 требует исходники и утверждённую сборку Csc с событиями из мест потребления. Создание HKLM ExecutionV2 вернуло AccessDenied. Владелец G1 отвечает за deployment, независимые principals и ключи.

Actual8080 Studio solution.cwsolution указывает на локальный черновик `77bfaf7d85b0a8e64e5a8adcbf2ee4fe9a2948affd622613bb69de684d170b62`. Включены 10 исходников Core, Game, CpuTester. Содержимое Game1.cs сохранено с #if DEBUG. Профиль условной компиляции ожидает G2. Изменён файл решения в корне эмулятора, для запуска требуется актуальная baseline этого корня.

Стартовые HEAD Core `9098c1719438cec825f9c0d08298ad03a6987bb7`, HB `268be107df9be1609ef531d71ab64b3b2451563c`, Studio как выше. HB и разрешённая область Studio чисты. Core git status --short на входе

```text
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs
```

## H2/G2 → H3 · execution-evidence/v4 · WriterReady

После ReaderReady подключён writer HB. Срез Core `9098c1719438cec825f9c0d08298ad03a6987bb7`, HB `268be107df9be1609ef531d71ab64b3b2451563c`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Для C/H/HP подтверждены Release net11.0 SDK 11.0.101 `--no-restore -p:TargetFramework=net11.0` без bridge flags. Предупреждения/ошибки C 5911/0, H 0/0, HP 0/0. Статическая связка диагностического маршрута. Native/Race `NotRun`, G1/G2 `EvidenceUnavailable`.

**HB execution**. В режиме `--telemetry-index-v1` совместимый ProjectIndex принимает предложение `hardwarebridge/telemetry-index-input/v2` с rawImportSha256, compilerWitnessSha256 и compilerWitnessKeySha256. Контрольный источник размещает в `RawRoot/incoming/<rawImportSha256>` JSON с полями schema, attemptId, issuedSha256, buildRunId, files. Каждая строка задаёт path относительно incoming, sha256 и byteLength. Импорт сверяет канонические имена, ACL, ссылки, длины и SHA-256. Входной manifest SDK нужен до выдачи challenge. Владелец запуска предоставляет исходные capture, observation, pins, semantic context, evaluation, Csc logs, target, response, cscInputs, outputs, receipts и run manifest. Индекс и трассы создаёт observer. HB извлекает compilerInput из привязанного снимка, разбирает записи ссылочных проектов и копирует недостающие утверждённые файлы по digest из живого lease. VerifyRawRoot повторно читает роли, отклоняет лишний импорт и сверяет суммарный бюджет. RawRootReady возможен только после записи индекса. После прерывания могут остаться отдельные файлы по SHA, частичный набор не получает подтверждения.

**G2 compiler collector**. На стороне утверждённого Csc нужен вызов BeginNode, ObserveInput по фактическим буферам, BeginGenerator, ObserveGeneratedOutput, CompleteGenerator даже для пустого выхода, CompleteNode и FinishSigned. Внешний signer подписывает SHA-256 payload, P1363 64 байта. В RawRoot поступает JSON envelope с publicKey (DER SPKI), payload и signature в base64. Весь envelope до 16 МиБ. Дубликат identity, неполное покрытие, analyzer без наблюдаемых callbacks на узле и неподтверждённый ключ блокируют v4. Ключ закрепляется по попытке машинным REG_BINARY `CompilerWitnessKeySha256.<attemptId D>` (32 байта) и отдельно параметром Core. При несовпадении профилей понижение версии запрещено.

**Blocked для Integrated и H3 → X2**. На локальной машине не найден HKLM\SOFTWARE\CircuitWeave\HardwareBridge\ExecutionV2. G1 deployment владеет утверждёнными pins и машинной политикой. G2 владеет подключением к фактическому Csc и независимой подписью. Этот hook и одобренный набор unchanged Actual8080 отсутствуют. Телеметрия ETW и staged файлы не устанавливают фактическое потребление байтов. Внешняя запись Studio сохранена. После параллельных коммитов HB и разрешённая область Studio чисты. Итоговый срез Core `git status --short`

```text
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
```

Редактор Core/HB. Старт Core `df58b9c4b52e79a07074d2e23bd4d42d7d534061`, HB `7c48d14b224359b2e81e4039e51665707f9e71e4`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030` чиста в разрешённой области. Сохраняются правки прошлого прохода и параллельные изменения. Стартовый `git status --short`

```text
Core
 M docs/TEST_TODO.md
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/01-capture.md
 M docs/roadmap/RepairPlan/07-architecture.md
 M docs/roadmap/RepairPlan/08-variants.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs
?? tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs
HB
 M Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsExecutionEvidenceV1.cs
 M Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/ScopedExecutionEtw.cs
 M Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/ScopedExecutionHost.cs
```

Core CSharpHlsExactCaptureBindingV1.ReviewExecution → HB CoreHlsExecutionEvidenceV1.PrepareEvidenceCore и ScopedExecutionHost.ProjectIndex. В v4 один raw compilerWitness до узлов, 16 МиБ, подписанный hardwarebridge/compiler-witness/v1 с отдельным ECDSA P-256 SPKI SHA-256, attempt, nonce, run, compiler, process, response, consumed inputs и callbacks. До 65 узлов, 256 входов, 4096 callbacks на узел. Пины интервала compilerWitnessSha256 и compilerWitnessKeySha256, обязательный внешний Core --compiler-witness-key-sha256. Без этих полей прежние v1–v3 сохраняются. HB telemetry-index-input/v2 и raw-root-import/v1 ограничивают staging 4096 файлами, 1 ГиБ и manifest 2 МиБ. C/H/HP Release net11.0 SDK 11.0.101 без bridge flags. Нужны независимый доверенный источник событий в Csc, ключ, G1/G2 и unchanged Actual8080. Studio wire без изменений.

## H2/G2 → H3 · execution-evidence/v3 · WriterReady

После ReaderReady подключён HB writer. Срез Core `df58b9c4b52e79a07074d2e23bd4d42d7d534061`, HB `7c48d14b224359b2e81e4039e51665707f9e71e4` с локальными уточнениями CoreHlsExecutionEvidenceV1, ScopedExecutionHost и ScopedExecutionEtw. Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Core и HB связывают ordered Csc operands и manifest, Core сверяет ETW reads, PID/creation, digest команды и выходы с проверенным запросом. H и HP 0/0, HG 2/0 (NU1902/NU1903), C 5911/0, предупреждения/ошибки. SDK 11.0.101 Release net11.0 `--no-restore` без bridge flags. Native/Race `NotRun`. Для Integrated нужны независимые deployment, isolation, trace и generator callback receipts владельцев G1/G2. Статус `EvidenceUnavailable` блокирует protected H3 → X2.

Уточнение H2 для observer-interval/v1 в этом профиле. Open/Present каталога сверяется с directoryMembership.sha256, Enumerate обязателен отдельно. Лимиты и формат probes сохраняются. Редактор Core/HB меняет CheckObserverInventory, CheckIntervalIndex и ScopedExecutionEtw.Project в порядке reader → writer.

Core reader собран до подключения writer. SDK 11.0.101, C Release net11.0 без bridge flags, 5911 предупреждений и 0 ошибок. Добавлен совместимый reader ScopedExecutionHost. После новых ролей сохраняются compilerOutput0 и опциональный compilerOutput1.

Редактор Core/HB. Core `bb78fcfb106964cf708f0492c8ee48bcc64f6710`, HB `8632fe449e059bcda87890e9653f412bdce84287`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. HB и разрешённая область Studio чисты на входе. Стартовый Core `git status --short`

```text
 M docs/TEST_TODO.md
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
 M tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs
```

Core CSharpHlsExactCaptureBindingV1.ReviewExecution и partial readers → HB ScopedExecutionHost.CheckStatement и CoreHlsExecutionEvidenceV1.PrepareEvidenceCore. Для scoped evaluationEvidence подключён hardwarebridge/execution-evidence/v3. Под подписанным scope после launchLog каждого узла идут cscInputs (16 МиБ) и compilerInput (64 МиБ на файл) в порядке observation.inputs без уже переданного responseFile. Максимум 256 входов и 128 МиБ на узел, 4096 raw и 1 ГиБ уникальных байтов, statement 1 МиБ. Повторно проверяются ETW files/v1, runtime/v2 и generated receipt. Прежние v1/v2 только diagnostic. SDK 11.0.101, C/H/HG Release без bridge flags. Studio контракт не меняется. Нужны внешние утверждённые G1/G2 и callback evidence.

Срез `git status --short` после реализации. Последние две строки Core принадлежат параллельной работе. В разрешённой области Studio изменений нет.

```text
Core
 M docs/TEST_TODO.md
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/01-capture.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
 M tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs
?? tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs
HB
 M Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsExecutionEvidenceV1.cs
 M Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/ScopedExecutionEtw.cs
 M Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/EvaluatedProjectGraph/TaskTimeObserver/CscLaunchProbe/ScopedExecutionHost.cs
```

## H2/H3 · evaluation-evidence/v1 · WriterReady

Core `bb78fcfb106964cf708f0492c8ee48bcc64f6710`, HB `8632fe449e059bcda87890e9653f412bdce84287`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. Core reader вошёл в HEAD в ходе прохода. HB writer и обе проверки HB вошли в HEAD. Рабочее дерево HB чисто. Studio не требуется менять reader для этого внутреннего обмена.

После ReaderReady подключён `Project.FromFile` с изолированным `EvaluationContext`. Повторная сверка отсутствующих путей выполняется на границе сериализации. В подписанной диагностике обязательны соответствующие события Open/Missing, подтверждённые открытия проектов, imports, assets и .nupkg, точный process и loaded images, неизменный environment digest. Сохраняются `Incomplete` и `NotAdmitted`. C Release net11.0 инкрементально 895 предупреждений, H 0, HG 2 (NU1902/NU1903), везде 0 ошибок, SDK 11.0.101, `--no-restore` без bridge flags. Native/Race `NotRun`. Для Integrated и H3 → X2 требуются утверждённые G1/G2, полная трасса и проверка реального запуска. Independent evidence `EvidenceUnavailable`.

H3 scoped review для нового блока требует сверки fullPath, byteLength и SHA-256 всех Analyzer/AnalyzerDependency и корней Csc с тем же SDK inventory. Прежний граф сохраняет проверку по raw pins. Полноту общего набора target inputs подтверждает независимый владелец выполнения.

До подключения writer собраны C (5911 предупреждений) и H (0 предупреждений), ошибок 0. Новый наблюдатель EvaluationFileSystem.cs принадлежит HB evaluation. Текущий target v2 проверяется на границе raw receipts, v1 остаётся диагностическим в Core.

Редактор Core/HB. Старт Core `d0baed754e6c1bf5a304cec20a36bdd7aef511fd`, HB `31fdf391885109bc3c5bae6873ee7390d17e9a20`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`. HB и разрешённая область Studio чисты. Core `git status --short` на входе:

```text
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
```

Итоговый срез Core перед завершением документации (`git status --short`)

```text
 M docs/TEST_TODO.md
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
```

Core CSharpHlsSdkImportClosureV1Reader и HB CoreHlsCaptureEngineV1 читают опциональный блок sdkImportClosure.evaluationEvidence в графе v2. HB SdkImportClosureV1.Verify пишет после reader. Схема hardwarebridge.evaluation-evidence/v1, msbuildPath, sdksPath, processSha256, environmentSha256, negativeProbes (уникальные абсолютные отсутствующие пути по ordinal), sdkResolutions (project, order, name, version, path для каждого SDK import по порядку узлов и импортов). До 65 536 строк суммарно, 4096 символов на поле, 64 МиБ на граф. Старые графы без блока сохраняют прежнюю проверку. Неизвестная версия, неполное покрытие, несовпадение pins и конфликт probes дают отказ. Core ReviewExecution и HB CoreHlsExecutionEvidenceV1 связывают наблюдения с observer interval и действующими target receipts v1/v2. SDK 11.0.101, C/H/HG Release без bridge flags. Независимые G1/G2 и полный набор runtime/target receipts требуются для H3 → X2.

## H2 · exact-evaluation/v3 · WriterReady

Редактор Core/HB. В начале H2 Core `b6a060cf5ae0c1509aa8940d49afc6379c143863` с локальными документами предыдущего среза, HB `5ac03380d89be64209c98ca8fc552a7631e4f531` и Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0` с локальной правкой HardwareSourceExportDialog.cs в Studio. После параллельных коммитов и перед финальной записью `git status --short` пуст в трёх разрешённых областях. Core `d0baed754e6c1bf5a304cec20a36bdd7aef511fd`, HB `31fdf391885109bc3c5bae6873ee7390d17e9a20`, Studio `58d3b4f8d4248c0fe8cc3c6a784f262da8901030`.

**Implemented** и **ProductionConnected** для диагностического пути. `SdkImportClosureV1.Verify` формирует операции каждого узла и package pins. `ExactEvaluationV1.CaptureNode` получает их для sidecar. `EvaluateLinuxCaptureWithIndexAsync` вызывает `CoreHlsExactEvaluationV2.Encode` после проверки графа. Core сверяет sidecar и индекс до `ValidateAdmissionScope`. **CrossProjectIntegrated** только по статической сверке. **BuildConfirmed** C/H/HG, SDK 11.0.101, Release net11.0, `--no-restore` без bridge flags. Финальные предупреждения C 5911, H 0, HG 2 (NU1902/NU1903), ошибок 0. Native/Race `NotRun`, G2 `EvidenceUnavailable`.

При активном условии и одинаковых снимках наблюдается отсутствие эффекта. Различить ноль совпадений и установку прежнего значения по одному digest невозможно. Ложное условие пропускает маркер. Снимки содержат упорядоченные include и metadata, на провод передаются count и SHA-256. Внутри targets операции не выполняются. Для ProjectReference по-прежнему требуется literal preflight. Проверка G2 принадлежит HB evaluation/Core Capture, H3 и X2 зависят от неё.

Дополнение H2, редактор Core/HB. В `CSharpHlsExactCaptureBindingV1` диагностическая корреляция графа и индекса до отказа по неполноте. Для нового блока `observations` требуются точное равенство `updateProvenance` и `updateEffects`, а также всех полей packageIdentities и packages. `ExactEvaluationV1.CaptureNode` получает тот же список снимков через callback Verify. В режиме SDK используется поддерживаемый sidecar v2, включая пустой generator input. Прежняя схема без observations сохраняет прежнюю проверку. Порядок включения — сборка reader, затем callback HB.

Reader Core и валидатор HB собраны до включения writer. C — 895 предупреждений, 0 ошибок. H — 0 предупреждений, 0 ошибок. Новый файл HB ItemOperationTrace.cs ведёт Core/HB. Наблюдения относятся к отдельной инструментированной оценке с проверкой эквивалентности итоговых элементов и импортов.

Владение Core — CSharpHlsSdkImportClosureV1Reader и CSharpHlsExactEvaluationIndexV2. HB — SdkImportClosureV1, CoreHlsCaptureEngineV1 и CoreHlsExactEvaluationV2. Studio читает статус H3.

В узле графа опциональный блок observations со схемой hardwarebridge.item-observations/v1, packages и updateEffects. На пакет — id/version/target, archivePath, contentSha256 по pinned .nupkg и assetsSha256 по project.assets.json. На операцию — sequence с нуля, operation Update/Remove, kind, source, line, column, expression, beforeCount/afterCount и beforeSha256/afterSha256. Равные снимки означают отсутствие эффекта. Индекс hardwarebridge.exact-evaluation/v3 копирует строки корневого узла. Бюджет 1 МиБ, 65 536 строк, текст до 4096 символов. Старые графы читаются с v2. Оба режима Incomplete. SDK 11.0.101, без bridge flags. Путь Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic по digest графа, manifest, run и index. Активация после сборки reader. G2 ждёт утверждённую изоляцию и независимое подтверждение точности наблюдений.

Владелец записи — направление Core/HB. Ответы Studio ищи в [handoff-studio.md](handoff-studio.md). Источники статуса — [граф и ворота](README.md), [открытые пункты Core/HB](../RepaiePlanErrorsTask/README.md).

Предыдущий срез X2/U3: Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HardwareBridge `5ac03380d89be64209c98ca8fc552a7631e4f531`, Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`. Утверждённые pins поставки учитываются отдельно.

| ID / версия | Статус передачи | Готовый вход и следующий шаг |
|---|---|---|
| H1–H3 · capture | Blocked для защищённого admission | HB/Core: диагностический v3 передаёт трассу и package digests. Нужны G1 и допущенный G2 с независимой проверкой, Csc/generator и isolation receipts. Передать Studio approved tuple и возможности Core после проверки. |
| X1/X2 · reopened-stage/v1 | ReaderReady для исторического receipt; protected Blocked | Studio ответил по X2/v1. Protected transport ждёт H3/R1 и G3. [Точный контракт](#x2-v1). |
| P1/P2 · applied-run/v1 | Blocked для явных режимов | Core `CompileCoreAsync` сохраняет typed refusal. Нужны authoritative isolation receipt и atomic applied writer. Согласовать точный формат и ограничения с reader Studio до активации. |
| R1/R2 · retained/resumed | Blocked для защищённой цепочки | HB/Core retention, проверка lease и reopen доступны локально. Нужны живая authority, G4 и точный результат X2; проверить cancellation, competing writers, restart/GC. |
| U3 · pipe-v3 / v7 / receipt v9 | WriterReady и ReaderReady по статической сверке; protected Blocked | Core `CSharpHlsProduceCommand` даёт exact capability и один attempt-bound stderr frame после подтверждённого commit, если оба имени свободны. При подтверждённом exact pending после сбоя rename возвращается delivery failure. 512 КиБ суммарно с READY, тегом, MAC и payload; пустой stdout и exit 2. Повторного CAS нет. Штатный private-file/v2 и чтение v5–v8 сохранены. Сборка C подтверждает локальный producer. Для Integration нужны approved DLL/SHA, runtime/launcher pins и G4. [Ответ Studio](handoff-studio.md). |
| SEM1/SEM2, A1/A2 · replay | Proposed для следующего подмножества | Core уточняет CFG, alias/effect ordering и календарь, сохраняет snapshot binding. Архив v2/v3 и mixed-use replay ожидают QA evidence. Не менять consumer до согласования version/limits. |
| A3 · Graph v2 и расширение export | Proposed для расширения | Текущий Graph v2 сверяется с pinned HWIR. Core должен согласовать cross-instance physical mapping и явный channel protocol с точной связью module/channel/occurrence. Для внешнего IP нужны независимые pins и authority. |
| V1–V3, COST1–COST2 | Blocked для verdict и baseline | Bounded prefix и exact replay существуют. Нужны approved EDA provenance, distribution digest, лицензии, SBOM, runtime lock и G5. COST1 ждёт R1/R2 и общий ключ корреляции для одинаковых входов, pins и applied policy. |

При новом обмене добавляй ID, владельца/редактора, тип передачи, схему, pins, лимиты, подтверждение другой стороны и точную проверенную конфигурацию. QA-запросы ведутся в [TEST_TODO.md](../../TEST_TODO.md). Native execution и race acceptance — `NotRun`.

<a id="x2-v1"></a>
## X2 · Передача typed stage v1

Редактор Core CLI/host. Core `6554e312228cd16a1e266ab2db5f12f2fb02a538`, HB `9b90fd997b6067b28d89f098292625eb2ff079f7`, Studio `c5bc7a64193b84dd53604c013c5b27826b771450`. В Core на входе локальны AGENTS, TEST_TODO, fixture Roslyn QA и оба журнала. В HB и доступной части Studio локальны AGENTS. Core владеет `CSharpHlsCompileService.Reopen.cs`.

**ReaderReady** для исторического receipt по ответу Studio X2/v1. `HardwareSourceExportDialog.InspectCoreRecordAsync` вызывает `CSharpHlsReopenedStage.Inspect` с независимо закреплёнными байтами. `AttachReopenedCatalog` читает probe `circuitweave.reopened-stage-capabilities/v1`. На стороне producer путь `ResumeApprovedAsync` → `ReopenCoreAsync` → `ReopenedStageReceiptV1.Encode` проверяет весь envelope до cleanup. Receipt `circuitweave.reopened-stage/v1` закрепляет approved revision и input pins, request/transition digest, run и invocation, snapshot, формат и stop, artifact и payload digests. У результата `CandidateOnly` или `BackendFailed` нет live handle. Publication, verification — `NotRun`. У scalar selection отдельный approved SHA-256, 2 МиБ JSON и до 1 МиБ schedule. У receipt 1 МиБ целиком, до 512 КиБ decoded payload и до 96 КиБ inline composition. Для неизвестной схемы, неверного pin, большого payload, stale и пропавшей authority сохраняется отказ. Для отмены возвращается `Cancelled`. Автоматического retry нет.

**Blocked** для защищённого вызова. Нужны G1/G2 и R1, а от владельцев Core host/HB authority/Studio — G3 с exact launcher/runtime, challenge issuer, peer identity и живым stage delivery. Флаги Core `BridgeProjectPinV1=true`, `BridgeProtectedDeploymentV1=true`, для переходов `BridgeTransitionReuseV1=true`, вместе с approved HB DLL/SHA. C и H собраны локально на SDK 11.0.101 в Release net11.0 с `--no-restore` и без bridge flags. Код X2 исключён из C. После получения комплекта Studio подключает живой вызов к U2, Core — к R2. [Ответ Studio](handoff-studio.md).

## Срез рабочей области Core/HB

На входе Core `6554e312228cd16a1e266ab2db5f12f2fb02a538`, `git status --short`:

```text
 M AGENTS.md
 M docs/TEST_TODO.md
 M tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs
?? docs/roadmap/RepairPlan/handoff-core-hb.md
?? docs/roadmap/RepairPlan/handoff-studio.md
```

На входе HB `9b90fd997b6067b28d89f098292625eb2ff079f7` и Studio `c5bc7a64193b84dd53604c013c5b27826b771450` в разрешённых областях оба показали `?? AGENTS.md`.

После локальных сборок Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, `git status --short`:

```text
 M docs/TEST_TODO.md
 M docs/roadmap/RepaiePlanErrorsTask/README.md
 M docs/roadmap/RepairPlan/01-capture.md
 M docs/roadmap/RepairPlan/02-policy.md
 M docs/roadmap/RepairPlan/03-retention.md
 M docs/roadmap/RepairPlan/04-host.md
 M docs/roadmap/RepairPlan/05-workspace.md
 M docs/roadmap/RepairPlan/06-semantics.md
 M docs/roadmap/RepairPlan/07-architecture.md
 M docs/roadmap/RepairPlan/08-variants.md
 M docs/roadmap/RepairPlan/09-cost.md
 M docs/roadmap/RepairPlan/README.md
 M docs/roadmap/RepairPlan/handoff-core-hb.md
 M docs/roadmap/RepairPlan/handoff-studio.md
```

HB `5ac03380d89be64209c98ca8fc552a7631e4f531`: пустой `git status --short`. Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`: ` M src/CircuitWeave.Studio.UIv2/Import/HardwareSourceExportDialog.cs` в разрешённой области. Параллельные правки Studio и пользовательский fixture сохранены. Core production-правки этого прохода вошли в новый HEAD во время работы.

## QA · активная проверка A2 и SEM1

Редактор: QA. Core HEAD `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Заняты тестовые fixtures полной RAM проекции и Roslyn helper. Межпроектные контракты не меняются, пользовательские изменения сохраняются. Явный запрос пользователя разрешает тесты.

## QA · A2 и SEM1, дополнительная проверка

Редактор QA. Core HEAD `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Результат | Остаток |
|---|---|---|
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлен synthetic `while` с условным чтением `memory[i]`; прямой reflection-вызов `TryInductionExtent` возвращает extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Промежуточный вариант fixture с ошибкой области видимости и ожиданием отказа после цикла был исправлен до финального прогона. | Это локальная CFG проверка, она не подтверждает сквозной helper-вызов через interpreter и lowering. Эти сценарии и оставшиеся отказные случаи — NotRun, владелец Core frontend QA. |
| A2 | Новых тестов и запусков нет. Существующий BIR/state/allocation fixture имеет branched loop и получает отказ `Writeback requires a straight-line loop body` до полной проекции. | Нужен валидный straight-line state с согласованным allocation и header/latch plan. Положительная проекция и границы 1024/1025 и 16384/16385 — NotRun, владелец Core architecture QA. |

Тесты в этой сессии разрешены прямым запросом пользователя. Межпроектный контракт и production-код не менялись. WinUI не читался, не собирался и не запускался.

## QA · активная обработка очереди

Редактор QA. Заняты A2 RAM projection, SEM1 helper и отдельная новая проверка из TEST_TODO. Пользовательские изменения сохраняются, межпроектный контракт не меняется. Тесты разрешены текущим запросом пользователя.

## QA · обработка A2, SEM1 и SEM2

Редактор QA. Наблюдавшийся Core HEAD `bb78fcfb106964cf708f0492c8ee48bcc64f6710`. Изменения пользователя сохранены.

| Критерий | Результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлен synthetic straight-line RAM с маскированным индексом, BIR, transaction plan и dedicated HWIR. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Проверены штатный отказ writeback для записи вне latch и отсутствие новых записей в store. | Положительная полная проекция и пределы 1024/1025 и 16384/16385 NotRun. Для неё необходима fixture с записью в latch. Первые попытки отказали по HWMEM0002 (индекс без маски), затем по отсутствующей sharing group, затем по write вне latch. Владелец Core architecture QA. |
| SEM1 | Добавлены synthetic bounded for и while с conditional вызовом static helper. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0, проверяет действующий fail-closed HWMEM0002 на обеих формах. Предыдущий эксперимент с ожиданием admission завершился FAIL на for с HWMEM0002. | Положительный helper interpreter/lowering и соответствие oracle не установлены. На этом API путь VisitHelper может отказать при отсутствующем receivers, поэтому этот отказ не доказывает проверку induction. Владелец Core frontend QA. |
| SEM2 | В `CheckpointInvalidJsonChecks.cs` добавлены вложенные synthetic массивы 250000/250001 элементов. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --checkpoint-invalid-json` — PASS, exit 0 после сборки A2 выше. Подтверждена классификация guard на внутренней границе codec. | Не является подтверждением archive v1/v2/v3 или полного replay. |

Три субагента прерваны лимитом среды, их незавершённые тестовые изменения проверены и доведены до указанных запусков основным агентом. Межпроектный контракт и production-код не менялись. WinUI не читался, не собирался и не запускался.

## QA · активная проверка A2 и SEM1

Редактор QA. Заняты тестовые fixtures RAM и helper CFG, межпроектный контракт не меняется. Текущий пользователь явно разрешил тесты, локальные изменения сохраняются.

## QA · продолжение очереди A2 и SEM1

Редактор QA. Наблюдавшийся Core HEAD `df58b9c4b52e79a07074d2e23bd4d42d7d534061`. Пользовательские изменения сохранены.

| Критерий | Тест и фактический результат | Остаток |
|---|---|---|
| SEM1 | Добавлен `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` с synthetic receiver helpers и циклом for/while. Штатные `ExtractMemoryBir` и `OpenTransactionPlan` допускают fixture; interpreter сверяется с независимым scalar oracle для count 0,1,2,5,10, проверяются два receiver и stall. `dotnet run --project C:/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -- --sem1-conditional-helpers` — PASS, exit 0. | Проверка не сопоставляет materialized HWIR с interpreter и не закрывает все запрошенные отказы induction. Эти сценарии NotRun, Core frontend QA. |
| A2 | В `RamVariantPipelineChecks.cs` добавлен вызов full-BIR `RamWritebackSchedule.Create` через reflection на synthetic straight-line state/allocation с записью вне latch. Ожидается InvalidDataException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. | Положительная full projection и численные пределы 1024/1025 и 16384/16385 NotRun. Перенос записи в for-iterator не создал физическую запись в latch. Требуется валидный latch-write fixture, Core architecture QA. |

Первый SEM1 compile получил CS0103 из-за отсутствующего using, исправлено перед финальным запуском. Межпроектный контракт и production не изменялись. WinUI не читался, не собирался и не запускался.

## QA · активная проверка A2 и SEM1

Редактор QA. Заняты тестовые fixtures latch write и helper interpreter/HWIR. Межпроектный контракт не меняется, пользовательские изменения сохраняются. Тесты разрешены явным запросом.

## QA · продолжение A2 и SEM1

Редактор QA. Core HEAD при начале `9098c1719438cec825f9c0d08298ad03a6987bb7`. В сессии проверены действующие локальные fixtures, пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| SEM1 | Текущая `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` дополнительно сравнивает reference interpreter и materialized HWIR для receiver helper for/while, count 0,1,2,5,10, bank images и stalls. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Новых тестовых изменений в этом ходе нет. | Конкретные оставшиеся отрицательные BranchValue/ref и запись счётчика требуют отдельного охвата. Данная synthetic fixture не является независимым G5 evidence. |
| A2 | `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. В существующей проверке legacy interval 2 и 1024 допустимы, 1 и 1025 отвергаются, non-latch write отказывает с сохранением checkpoint. Попытка заменить исходный for на while не прошла проверку LoopBound и отменена. | Это границы интервала, а не количества операций 1024/1025. Положительная full projection и границы количества операций/рёбер остаются NotRun. Нужен валидный извлечённый latch-write BIR, владелец Core architecture QA. |

Во время параллельной сборки наблюдался временный lock apphost; финальные адресные прогоны завершились успешно. Production и межпроектный контракт не менялись, WinUI не читался, не собирался и не запускался.
