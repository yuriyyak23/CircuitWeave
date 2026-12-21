# 01 · Capture и admission

<a id="h1"></a>
## H1 · Утверждённая поставка

HB проверяет закреплённые deployment identity, SDK и runtime. Governance должен независимо связать protected ref, HB DLL (SHA-256 и MVID), Core CLI, manifest, capabilities, SID и selection. Observer отделён от governance. G1 ждёт утверждённые артефакты и подписи.

<a id="h2"></a>
## H2 · SDK/import closure

HB `ExactEvaluationV1` и `SdkImportClosureV1.Open` проверяют pinned evaluation, imports, package assets и ProjectReference graph. `CoreHlsExactEvaluationV2.Encode` и Core `CSharpHlsSdkImportClosureV1Reader` согласованы для диагностического индекса. Опциональный `--exact-evaluation-index` требует digest, сверяется с принятым графом и допускает только `Incomplete` с пустыми `Packages` и `UpdateEffects`. Бюджет индекса — 65 536 строк суммарно и 4096 на текстовое поле.

Следующий вход — авторитетный порядок событий MSBuild, включая удалённые items и no-op Update, и SHA-256 исходных байтов пакетов. Итоговые items и predecessors не дают полного порядка. HB и Core согласуют версию и пределы до переключения writer. Неоднозначный root, дубликат inventory и импорт без pinned файла отклоняются.

<a id="h3"></a>
## H3 · Csc и генераторы

Core `CSharpHlsRequestV2` и `CSharpHlsGeneratorAttestationVerifierV1` требуют точного покрытия графа, включая генераторы с нулевым выходом. Generator-request-pins передаются через bind-companion, request-from-capture и produce. Активация требует G1 и G2 с точным compiler invocation, неизменёнными исходниками и isolation receipt. H2 и подготовку H3 можно вести параллельно.

Проверки и ворота — [индекс](README.md#gates).
