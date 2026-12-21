# 01 · Capture и admission

<a id="h1"></a>
## H1 · Утверждённая поставка

HB проверяет закреплённые deployment identity, SDK и runtime. Governance должен независимо связать protected ref, HB DLL (SHA-256 и MVID), Core CLI, manifest, capabilities, SID и selection. Observer отделён от governance. G1 остаётся `Blocked` до получения от HB deployment/governance утверждённого комплекта и независимых подписей.

<a id="h2"></a>
## H2 · SDK/import closure

HB `ExactEvaluationV1` и `SdkImportClosureV1.Open` проверяют pinned evaluation, imports, package assets и ProjectReference graph. Core reader подготовлен для `hardwarebridge.exact-evaluation/v3` и сохраняет чтение v2. Оба режима допускают `Incomplete`. В v2 `Packages` и `UpdateEffects` пусты. В v3 строки сверяются с корневым узлом `hardwarebridge.item-observations/v1`. Reader проверяет pinned archive SHA-256, имя архива, identity пакета и SHA-256 `project.assets.json`, последовательность Update/Remove, источник, позицию и границы количества элементов. Смешанное покрытие узлов наблюдениями отклоняется. Опциональный `--exact-evaluation-index` требует digest и сверку с принятым графом. Бюджет индекса — 1 МиБ, 65 536 строк суммарно и 4096 символов на текстовое поле.

HB проверяет SHA-512 архива NuGet. `ItemOperationTrace.Observe` инструментирует оценку Update/Remove в item groups проекта и импортов, включая выбранные ветви Choose и условия групп и items. Маркеры сохраняют порядок и пустые снимки. `VerifyReplay` сверяет последовательность импортов и digest итоговых items с метаданными с исходной оценкой. Расхождение блокирует наблюдения. Лимиты пробы — 4096 операций и 65 536 элементов снимков. Операции внутри targets остаются за границей evaluation. `CaptureNode` передаёт наблюдения в диагностический v3, сохраняя проверку pinned входов.

`SdkImportClosureV1.Verify` добавляет `sdkImportClosure.evaluationEvidence` версии `hardwarebridge.evaluation-evidence/v1`. Core и HB проверяют pinned MSBuild, process и environment, упорядоченные уникальные negative probes и SDK resolution для каждого SDK import. Бюджет блока — 65 536 строк и 4096 символов на поле, графа — 64 МиБ. Старые графы читаются без блока. `EvaluationFileSystem` фиксирует наблюдаемые обращения оценки. После ReaderReady подключён writer диагностического графа. Маршрут `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` статически сверяет digest графа, manifest, run и index. Полнота отрицательных probes и resolver input требует независимого observer в пределах интервала выполнения. Неоднозначный root, дубликат inventory и импорт без pinned файла отклоняются.

Выборочные сборки SDK 11.0.101 Release `--no-restore` без bridge flags дали C 5911/0 до writer, H 0/0, HG 2/0 (`NU1902`/`NU1903`, Pkcs 8.0.1), HP 0/0, где указаны предупреждения и ошибки. C собирался для net11.0. Native/race — `NotRun`. G2 ждёт утверждённую изоляцию и независимое подтверждение эквивалентности и полноты наблюдений.

<a id="h3"></a>
## H3 · Csc и генераторы

Core `CSharpHlsRequestV2` и `CSharpHlsGeneratorAttestationVerifierV1` требуют точного покрытия графа, включая генераторы с нулевым выходом. Штатный `VerifyGeneratorAttestations` доходит до `HasUnconfirmedWithPinnedRequests`. `CorrelateCsc` и `ReviewExecution` сохраняют диагностический `NotAdmitted`. Generator-request-pins передаются через bind-companion, request-from-capture и produce. Защищённая активация требует G1 и G2 с точным compiler invocation, неизменёнными исходниками и isolation receipt. H2 и подготовку H3 можно вести параллельно. Защищённая сборка и исполнение не подтверждены.

Core `ReviewExecution` и HB `CoreHlsExecutionEvidenceV1` связывают evaluation evidence с observer interval и target receipts v1/v2. Target v2 сверяет пути, длины и SHA-256 входов Csc, включая Analyzer/AnalyzerDependency, с SDK inventory. Полнота target-time входов, authority observer и изоляция требуют независимого подтверждения G2. G1 ждёт утверждённый deployment tuple, G3 — launcher/issuer и live stage receipt. Native/race — `NotRun`, независимые evidence — `EvidenceUnavailable`.

В диагностическом v3 reader Core и `ScopedExecutionHost.CheckStatement` предшествовали writer `hardwarebridge/execution-evidence/v3`. HB `PrepareEvidenceCore` связывает scope с `cscInputs` и `compilerInput` после `launchLog`. Core повторно проверяет raw ETW files/v1, runtime/v2, authenticated snapshot и generated outputs. Лимиты — 16 МиБ на cscInputs, 64 МиБ на файл, 256 входов и 128 МиБ на узел, 4096 raw и 1 ГиБ уникальных байтов, 1 МиБ на statement. v1/v2 сохраняются для диагностики. WriterReady подтверждён статически. Нужны утверждённые G1/G2, независимые callback evidence и полнота OS events. Фактически возвращённые Csc байты и их потребление остаются `NotEstablished`; защищённое admission не подтверждено.

Core reader и затем HB writer сверяют `Open/Present` каталога с `directoryMembership` отдельно от `Enumerate`. HB observer проверяет live file object для Read/Enumerate. Core сверяет PID, время создания, digest командной строки и диапазоны ETW. HB и Core сверяют `cscInputs` в порядке leased operands. После writer C Release net11.0 `--no-restore` без bridge flags подтвердил 5911 предупреждений и 0 ошибок. Native/race и QA остаются `NotRun`.

## H2/G2 → H3 · compiler witness v4

После ReaderReady подключён writer `hardwarebridge/execution-evidence/v4`. Core `ReviewExecution` проверяет `compilerWitness` с внешним pin ECDSA P-256 SPKI, attempt, nonce, run, compiler, process, response, consumed inputs и callbacks. `--compiler-witness-key-sha256` обязателен для v4. Лимит witness — 16 МиБ, до 65 узлов, 256 входов и 4096 callbacks на узел. Прежние v1–v3 сохраняют диагностическое чтение. Внешний ключ и подтверждение полноты событий нужны для конкретной попытки.

HB `CollectRawRoot` принимает pinned manifest из выделенного incoming, `CollectBoundInputs` и `CollectReferencedInputs` собирают байты из bound request и закреплённых ссылок. Проверяются SHA-256, длины и live lease. При отсутствии разрешённого входа сохраняется отказ. Staging ограничен 4096 файлами, 1 ГиБ и manifest 2 МиБ. `telemetry-index-input/v2` передаёт внешние pins, машинная политика закрепляет ключ на попытку. Witness consumer связывает подписанные события с raw inventory.

`VerifyRawRoot` повторно читает содержимое по SHA-256, проверяет отсутствие лишних imported файлов и записывает индекс перед статусом `RawRootReady`. Локальный ключ реестра `HKLM\SOFTWARE\CircuitWeave\HardwareBridge\ExecutionV2` отсутствует. Его предоставление и утверждение политики остаются внешним входом владельца deployment. Машинная политика в этом проходе не менялась.

`CompilerWitnessCaptureV1.FinishSigned` предоставляет API завершения подписи. Утверждённый in-process Csc hook отсутствует. Возвращённые Csc байты и фактические generated callbacks остаются `NotEstablished` без независимого witness. Неизменённый Actual8080 не запускался. Для защищённого H3 → X2 нужны утверждённые G1/G2, ключ, доверенный источник событий, isolation и generator callback receipts. Native/race и QA — `NotRun`.

HB `CompilerWitnessReader.Match` также связывает frozen project SHA и projectId, а для `generatedSources` сверяет analyzer SHA, generator type, hint и output pins до `RawRootReady`. Сборки H и HP для SDK 11.0.101 Release net11.0 `--no-restore` дали 0 предупреждений и 0 ошибок. Stock Csc 5.12.0 не предоставляет утверждённого in-process hook. Внешний ключ отсутствует, создание `HKLM\SOFTWARE\CircuitWeave\HardwareBridge\ExecutionV2` запрещено локальными правами. Поставка ключа и machine policy зависит от владельца deployment. Независимая подпись и запуск остаются недоступны.

Выборочные C 5911/0, H 0/0 и HP 0/0 подтверждены для SDK 11.0.101 Release net11.0 `--no-restore` без bridge flags. Независимые evidence — `EvidenceUnavailable`.

## H3 · Roslyn compiler hook · HC pending

В распакованном checkout `CW-Roslyn-a8dd2301` добавлены вызовы `CwWitness.BeginGenerator(ISourceGenerator)` для свежего driver перед инициализацией и `CwWitness.EndGenerator(string?, ImmutableArray<GeneratedSourceResult>)` после успешного pre-compilation и standard pass. Выходы передаются в порядке post-init, pre-compilation, standard. Успешный генератор с нулём output передаётся с пустым массивом. При включённом witness режиме и уже инициализированном driver, пропущенном generator token или ошибке pass выполнение завершается отказом.

Hook не доказывает повторное исполнение каждого incremental action. Внутри свежего driver source output nodes могут использовать сохранённые результаты. Это также не является независимым источником доверия само по себе. Для HC нужна выборочная сборка Roslyn Core `--no-restore` в утверждённой конфигурации с приложенным hook API. Сборка ожидает подтверждения владельца Core Roslyn. Actual8080 не запускался. G1/G2 и независимый подписант остаются обязательными для защищённого admission.

Проверки и ворота — [индекс](README.md#gates).
