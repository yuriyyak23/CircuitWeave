# 01 · Capture и admission

<a id="h1"></a>
## H1 · Утверждённая поставка

G1 `Blocked`. HB deployment/governance должны предоставить protected ref и независимо подписанный комплект HB DLL SHA-256/MVID, Core CLI, manifest, capabilities, SID и selection. Observer и governance остаются разными полномочиями.

<a id="h2"></a>
## H2 · SDK/import closure

`SdkImportClosureV1.Verify` пишет diagnostic `sdkImportClosure.evaluationEvidence` v1. HB `CoreHlsCaptureEngineV1.ValidateGraphClosure` и Core `CSharpHlsSdkImportClosureV1Reader.Read` сверяют pinned MSBuild, process/environment, negative probes и SDK resolution по каждому SDK import. Для прежних graph v2 без evidence блока действует прежняя проверка. Граф до 64 МиБ, блок до 65 536 строк и 4096 символов на поле.

Core exact-evaluation reader принимает v2 и v3. v2 сохраняет пустые `packages` и `updateEffects`. Для v3 строки `hardwarebridge.item-observations/v1` каждого graph node проверяются с inventory в исходном порядке. Проверяются SHA-256 и имя nupkg, package identity, assets pin, непрерывные sequence, source imports, позиция и count/digest переходы Update/Remove. Legacy графы допускаются, смешанное покрытие nodes отклоняется. `--exact-evaluation-index` опционален и требует внешнего digest. Индекс ограничен 1 МиБ, 65 536 строками и 4096 символами на поле.

HB `ItemOperationTrace.Observe` охватывает Update/Remove в item groups проекта и imports, включая активные Choose/conditions. Snapshot markers сохраняют пустые состояния, `VerifyReplay` сверяет imports и итоговые items. Пределы HB — 4096 операций и 65 536 элементов снимков. Операции внутри targets остаются за границей evaluation. Прямой путь `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` статически проверен по graph, manifest, run и index digest. Оба формата сохраняют `Incomplete`.

**H2** Core reader и HB writer статически согласованы. Локальные выборочные результаты на SDK 11.0.101, Release, `--no-restore` без bridge flags: C net11.0 до последнего writer 5911 warnings/0 errors, H 0/0, HG 2/0 (`NU1902`, `NU1903`, Pkcs 8.0.1), HP 0/0. Эти сборки не подтверждают утверждённые SDK/deployment pins. G2 требует независимой проверки точности replay, полноты OS observations и изоляции. Native/race `NotRun`.

<a id="h3"></a>
## H3 · Csc и генераторы

Core `CSharpHlsRequestV2` требует полного покрытия project graph, включая нулевой generator output. `CSharpHlsCompileService.VerifyGeneratorAttestations` вызывает `HasUnconfirmedWithPinnedRequests`; exact Csc binding проходит через `CSharpHlsSdkImportClosureV1Reader.CorrelateCsc` и `CSharpHlsExactCaptureBindingV1.ReviewExecution`. Generator request pins передаются через bind-companion, request-from-capture и produce.

Для scoped evaluationEvidence Core повторно читает target receipts v1/v2, raw ETW files/v1, runtime/v2 и `compilerWitness`. Target v2 pin-ит target-time inputs, включая Analyzer/AnalyzerDependency, с graph inventory. ETW replay сверяет headers, interval, process lifetimes, images, evaluator probes и чтения. `hardwarebridge/execution-evidence/v4` добавляет внешний ECDSA P-256 witness с attempt, nonce, run, compiler, response, consumed inputs и generator callbacks. Witness до 16 МиБ, до 65 узлов, 256 входов и 4096 callbacks на узел. Старые execution-evidence v1–v3 и target receipts v1/v2 сохраняются.

HB `telemetry-index-input/v2` передаёт pins raw import, compiler witness и witness key. `CollectRawRoot` проверяет manifest и staged bytes под live lease; bound inputs и referenced nodes добавляются из привязанного capture. Staging ограничен manifest 2 МиБ, 4096 файлами и 1 ГиБ. `VerifyRawRoot` повторно проверяет digest и отказывает при лишних imported files. `CompilerWitnessReader.Match` связывает process/response, consumed input bytes и callbacks с frozen project SHA и output pins. Прямая доставка требует, чтобы утверждённый raw import содержал все внешние witness/trace artifacts.

**Статус и блокеры**. H3 v4 reader и диагностический writer статически связаны. Local HC SDK 11.0.101 Release net11.0 win-x64 `--no-restore`, `NoWarn=RSEXPERIMENTAL006`, собран дважды с 0 warnings/0 errors; hash повторился для шести файлов. Это локальная конфигурация HC. Shared/protected запуск, Actual8080 и native/race не выполнялись. G1 ждёт утверждённые principals, governance, deployment tuple, signer pins и ACL. G2 ждёт утверждённый observer с полной OS event coverage, фактическое потребление compiler inputs, независимую подпись одной попытки и принятый unchanged Actual8080 capture. Protected admission и X2 остаются `Blocked`; independent evidence `EvidenceUnavailable`.

Поставка SDK `11.0.101` до HC имела csc.exe SHA-256 `66a4b08bb735117af8009749b55c9f00ece75529249d8ce1e63247c276c72433` и csc.dll `92fb38c7fb870452872733c4a52e99bc8541a31645db47966b3f7d3533c78cb5`. Witness test build от `a8dd230136b9707f97901fe1ace580a8f8e5eaa5` имел другие csc hashes, `d607c45916ace7ead28cec073a13da00378bff81b0e85945e7c262a815c3eb81` и `e3eee83082a1306145e0c9134136f3ba7412278dae55250bf83e49a64fe407ee`. Эти локальные pins не утверждают production deployment. Находка HC: incremental output nodes могут повторно использовать сохранённые результаты, поэтому hook сам по себе не доказывает запуск каждой пользовательской generator action в текущем проходе.

Подготовка G1 описана в [handoff-core-hb.md](handoff-core-hb.md). Для проверок и ворот см. [индекс](README.md#gates).
