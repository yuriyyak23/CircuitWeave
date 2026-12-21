# 01 · Capture и admission

<a id="h1"></a>
## H1 · Утверждённая поставка

HB проверяет закреплённые deployment identity, SDK и runtime. Governance должен независимо связать protected ref, HB DLL (SHA-256 и MVID), Core CLI, manifest, capabilities, SID и selection. Observer отделён от governance. G1 остаётся `Blocked` до получения от HB deployment/governance утверждённого комплекта и независимых подписей.

<a id="h2"></a>
## H2 · SDK/import closure

HB `ExactEvaluationV1` и `SdkImportClosureV1.Open` проверяют pinned evaluation, imports, package assets и ProjectReference graph. Core reader подготовлен для `hardwarebridge.exact-evaluation/v3` и сохраняет чтение v2. Оба режима допускают `Incomplete`. В v2 `Packages` и `UpdateEffects` пусты. В v3 строки сверяются с корневым узлом `hardwarebridge.item-observations/v1`. Reader проверяет pinned archive SHA-256, имя архива, identity пакета и SHA-256 `project.assets.json`, последовательность Update/Remove, источник, позицию и границы количества элементов. Смешанное покрытие узлов наблюдениями отклоняется. Опциональный `--exact-evaluation-index` требует digest и сверку с принятым графом. Бюджет индекса — 1 МиБ, 65 536 строк суммарно и 4096 символов на текстовое поле.

HB проверяет SHA-512 архива NuGet. Для v3 нужны наблюдения инструментированной оценки с подтверждением эквивалентности итоговых элементов и импортов. Равные снимки фиксируют no-op. Готовность reader подтверждена выборочными C/H сборками Release `--no-restore`, SDK Core 11.0.101, без bridge flags. C — 895 предупреждений и 0 ошибок, H — 0 предупреждений и 0 ошибок. Активацию writer фиксировать после согласованной проверки маршрута `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` с digest графа, manifest, run и index. G2 ждёт утверждённую изоляцию и независимое подтверждение точности наблюдений. Native/race — `NotRun`. Неоднозначный root, дубликат inventory и импорт без pinned файла отклоняются.

<a id="h3"></a>
## H3 · Csc и генераторы

Core `CSharpHlsRequestV2` и `CSharpHlsGeneratorAttestationVerifierV1` требуют точного покрытия графа, включая генераторы с нулевым выходом. Штатный `VerifyGeneratorAttestations` доходит до `HasUnconfirmedWithPinnedRequests`. `CorrelateCsc` и `ReviewExecution` сохраняют диагностический `NotAdmitted`. Generator-request-pins передаются через bind-companion, request-from-capture и produce. Защищённая активация требует G1 и G2 с точным compiler invocation, неизменёнными исходниками и isolation receipt. H2 и подготовку H3 можно вести параллельно. Защищённая сборка и исполнение не подтверждены.

Проверки и ворота — [индекс](README.md#gates).
