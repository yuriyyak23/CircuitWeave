# 01 · Capture и admission

<a id="h1"></a>
## H1 · Утверждённая поставка

HB проверяет закреплённые deployment identity, SDK и runtime. Governance должен независимо связать protected ref, HB DLL (SHA-256 и MVID), Core CLI, manifest, capabilities, SID и selection. Observer отделён от governance. G1 остаётся `Blocked` до получения от HB deployment/governance утверждённого комплекта и независимых подписей.

<a id="h2"></a>
## H2 · SDK/import closure

HB `ExactEvaluationV1` и `SdkImportClosureV1.Open` проверяют pinned evaluation, imports, package assets и ProjectReference graph. Core reader подготовлен для `hardwarebridge.exact-evaluation/v3` и сохраняет чтение v2. Оба режима допускают `Incomplete`. В v2 `Packages` и `UpdateEffects` пусты. В v3 строки сверяются с корневым узлом `hardwarebridge.item-observations/v1`. Reader проверяет pinned archive SHA-256, имя архива, identity пакета и SHA-256 `project.assets.json`, последовательность Update/Remove, источник, позицию и границы количества элементов. Смешанное покрытие узлов наблюдениями отклоняется. Опциональный `--exact-evaluation-index` требует digest и сверку с принятым графом. Бюджет индекса — 1 МиБ, 65 536 строк суммарно и 4096 символов на текстовое поле.

HB проверяет SHA-512 архива NuGet. `ItemOperationTrace.Observe` инструментирует оценку Update/Remove в item groups проекта и импортов, включая выбранные ветви Choose и условия групп и items. Маркеры сохраняют порядок и пустые снимки. `VerifyReplay` сверяет последовательность импортов и digest итоговых items с метаданными с исходной оценкой. Расхождение блокирует наблюдения. Лимиты пробы — 4096 операций и 65 536 элементов снимков. Операции внутри targets остаются за границей evaluation. `CaptureNode` передаёт наблюдения в диагностический v3, сохраняя проверку pinned входов.

WriterReady подтверждён статической сверкой маршрута `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` с digest графа, manifest, run и index. Выборочные сборки Release `--no-restore` дали C 5911 предупреждений и 0 ошибок (SDK 11.0.101, `-p:TargetFramework=net11.0`, без bridge flags), H 0/0 и HG 2/0 (`NU1902`/`NU1903`, Pkcs 8.0.1). Подтверждение эквивалентности наблюдений на утверждённой конфигурации и независимая изоляция остаются входами G2. Защищённое admission не подтверждено. Native/race — `NotRun`. Неоднозначный root, дубликат inventory и импорт без pinned файла отклоняются.

`SdkImportClosureV1.Verify` добавляет `sdkImportClosure.evaluationEvidence` версии `hardwarebridge.evaluation-evidence/v1`. Core и HB проверяют pinned MSBuild, process и environment, упорядоченные уникальные negative probes и SDK resolution для каждого SDK import. Бюджет блока — 65 536 строк и 4096 символов на поле, графа — 64 МиБ. Старые графы читаются без блока. `EvaluationFileSystem` фиксирует наблюдаемые обращения оценки. Полноту отрицательных probes и resolver input подтверждает независимый observer в пределах интервала выполнения. После reader подключён writer диагностического графа. Последняя инкрементальная сборка C Release net11.0 `--no-restore` без bridge flags дала 895 предупреждений и 0 ошибок, H 0/0, HG 2/0 (`NU1902`/`NU1903`).

<a id="h3"></a>
## H3 · Csc и генераторы

Core `CSharpHlsRequestV2` и `CSharpHlsGeneratorAttestationVerifierV1` требуют точного покрытия графа, включая генераторы с нулевым выходом. Штатный `VerifyGeneratorAttestations` доходит до `HasUnconfirmedWithPinnedRequests`. `CorrelateCsc` и `ReviewExecution` сохраняют диагностический `NotAdmitted`. Generator-request-pins передаются через bind-companion, request-from-capture и produce. Защищённая активация требует G1 и G2 с точным compiler invocation, неизменёнными исходниками и isolation receipt. H2 и подготовку H3 можно вести параллельно. Защищённая сборка и исполнение не подтверждены.

Core `ReviewExecution` и HB `CoreHlsExecutionEvidenceV1` связывают evaluation evidence с observer interval и target receipts v1/v2. Target v2 сверяет пути, длины и SHA-256 входов Csc, включая Analyzer/AnalyzerDependency, с SDK inventory. Полнота target-time входов, authority observer и изоляция требуют независимого подтверждения G2. G1 ждёт утверждённый deployment tuple, G3 — launcher/issuer и live stage receipt. Native/race — `NotRun`, независимые evidence — `EvidenceUnavailable`.

Проверки и ворота — [индекс](README.md#gates).
