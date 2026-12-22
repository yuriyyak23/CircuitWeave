# 01 · Capture и admission

## Действующая приёмка H1–H3 · Standard Roslyn

[ADR-0031](../../adr/ADR-0031-optional-qualification.md) заменяет обязательность G1/G2 и HC для обычного маршрута. Строгие процедуры и история ниже относятся к [PQ-03/04/09–11](../QualificationTrustPlan/03-deployment-capture.md). Реализация Proposed. Владелец HB отвечает за наблюдаемые данные, Core Frontend за соответствие семантическому входу. Работать в HardwareBridge. Ссылки HB рассчитаны на checkout пользователя.

### H1 · HB-RP-01, 02, 06–10 · выбор компилятора и inventory

**H1 · Implemented, ProductionConnected в действующей VerifyDeployment.** `ReadDeploymentImageSha256` хеширует файл в пределе 512 МиБ и проверяет EOF. После сверки с независимым SHA pin `ReadManagedDeploymentImageIdentity` читает MVID и assembly version через тот же открытый `OpenPinnedRead` handle. Оба значения сверяются с уже загруженным образом. Условия пути, reparse, независимые pins, `AcquireDeploymentLease` и строки provider capability действуют по прежнему контракту.

`ScopedExecutionHost.RunCompiler` использует HKLM policy, challenge и reservation. Штатный SDK route и полный inventory открыты до появления Host scope для выбранных SDK/MSBuild/tasks/ref packs и наблюдаемого lifecycle дерева компилятора. Условия protected deployment относятся к действующему защищённому caller.

Assets проверены под `artifacts/HardwareBridge/BuildCache/obj/<project>/project.assets.json`. Release net11.0, SDK 11.0.101, `--no-restore` без RID, legacy fixtures выключены. H и прямой consumer HP собраны с 0 предупреждений и ошибок. HG не имеет транзитивной ссылки на H в этом варианте. Native/Race и tests `NotRun`.

**H1 · in-process Standard Roslyn.** `LocalCompilerHost.Issue → RunStandardRoslyn → CscCaptureHost.RunStandardRoslyn` использует выбранные host `dotnet.exe` и `sdk/<version>/Roslyn/bincore/csc.dll`, очищенное окружение, прямой `dotnet exec` и Windows AppContainer/Job. Shared compiler switches и response files отклоняются. `/noconfig` выключает неявный `csc.rsp`. Host удерживает dotnet, csc, deps/runtimeconfig, Roslyn assemblies и отдельно объявленные runtime files до завершения дерева. Completion фиксирует PID, время создания, exit code и факты проверенных файлов, включая managed MVID/version. Состав фактов ограничен объявленными pins. Фактический MSBuild resolver, выбранные tasks/ref packs, полный runtime closure, входы компиляции и generated output остаются H1–H3. `ScopedExecutionHost.RunCompiler` сохраняет protected маршрут.

### H2 · HB-RP-03, 05, 11–13 · соответствие проекту

Local MSBuild IPC v1 связывает scope с одним project/TFM/RID/configuration, указанным SDK, фактическими процессами MSBuild/probe/csc и exact UTF-8 response до 2 МиБ. Host держит исходный файл и его проверенную приватную копию до конца Csc. Штатный Roslyn разбирает эти байты сам. Профиль допускает один response, без вложенных файлов, и отвергает текст с `@`, чтобы закрыть неоднозначное раскрытие. Для exact admission ещё нужны наблюдённый SDK/import/resolver graph, ordered source/reference/analyzer inputs и ключи инвалидации.

- [ExactEvaluation](</C:/Users/Yuriy/Desktop/HybridCPU Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/CSharpCapture/CoreHlsExactEvaluationV2.cs>) → [SDK closure reader](../../../src/CircuitWeave.Cli/CSharpHlsSdkImportClosureV1Reader.cs). Сохранить graph по project/TFM/configuration/RID, порядок imports и SDK resolution, global properties, влияющее окружение без секретов, ref pack, assets, NuGet lock и действующие проверки пакетов. Зафиксировать glob, Update/Remove, отрицательные пробы и конечные списки непосредственно перед Csc. Отрицательную зависимость перепроверять при reuse. Не выдавать snapshot списка известных файлов за полную трассу ОС.
- Привязать порядок source, содержимое и encoding, defines, nullable, language version, checked/unsafe, path map, aliases, embed interop, modules, analyzers, additional files и analyzerconfig. Развернуть response по правилам конкретного SDK с лимитом размера, глубины и циклов. Сравнить фактические bytes references, а не только assembly name. Выявленное расхождение блокирует exact admission. Если вход текущей компиляции определён, но нет полного ключа будущей инвалидации, разрешить только текущий результат с запретом reuse и обязательным fresh capture.
- В [stager](../../../src/CircuitWeave.Frontend.Roslyn/Bridge/HardwareBridgeRawCaptureStagerV2.cs) и [importer](../../../src/CircuitWeave.Frontend.Roslyn/Bridge/HardwareBridgeCscCaptureImporterV2.cs) обеспечить проверку размера и digest до разбора и после помещения в content-addressed store. Удерживать lease до фиксации project pin. Удалять только недостижимые объекты после окончания lease. Критерий H2 — точный вход восстановим, смена reference, SDK либо результата glob исключает ложное попадание в cache.

### H3 · HB-RP-04, 14–18 · generated sources и фактическая приёмка

Local MSBuild IPC v1 требует закреплённый пустой generated root для этой компиляции. После успешного выхода и завершения дерева тот же caller сохраняет bounded generated inventory с digest receipt и файлов, до 4096 файлов, 16 МиБ на файл и 64 МиБ суммарно. Успешный пустой inventory имеет receipt; failed compilation оставляет generated output неподтверждённым. Это наблюдение каталога, generator identity, порядок callbacks, final Analyzer items и production Core snapshot binding остаются отдельными входами.

1. Получить из того же вызова штатного компилятора generated sources в пустом каталоге попытки с контролем успешного завершения и полноты вывода. Альтернатива для host-owned compilation — публичный GeneratorDriver с использованием именно возвращённой Compilation, diagnostics и RunResult. Второй независимый прогон не восполняет данные первого. Не дублировать генерацию при replay готового набора.
2. Сопоставить final Analyzer items с реальными аргументами, ролями, зависимостями и конфигурацией. Учитывать generator identity, hint name, путь, порядок и SHA generated bytes. Пустая папка не подтверждает нулевой вывод. Различать отсутствие генераторов, подтверждённый пустой набор и неизвестный набор. Ошибка генератора, коллизия пути или неизвестный набор требуемых деревьев запрещают точное принятие.
3. В [capture binding](../../../src/CircuitWeave.Cli/CSharpHlsExactCaptureBindingV1.cs) и [request consumer](../../../src/CircuitWeave.Cli/CSharpHlsProduceCommand.Capture.cs) выделить общую проверку фактических входов и отдельный versioned local reader до HB writer. Сохранить CWHLS1017 для прежнего строгого binding. Исторический разрыв двух ранних и десяти фактических Analyzer rows из [ADR-0023](../../adr/ADR-0023-validation-modes.md) не исправляется снятием подписи. Нужна сверка final graph на новой попытке.
4. На неизменённом Actual8080 записать revision и локальный diff, SDK/root, входы, manifest, selected symbol, snapshot, BIR, diagnostics и исход. Для повторной попытки сравнить упорядоченные входы и семантические выходы, исключив только документированные volatile execution fields. Разницу объяснить или запретить reuse. Callback coverage и ETW передать внешнему adapter без ложных Enter/Return. H3 закрывается по production capture → Core admission → replay, не по сборке.

Сборки H, HG, HP и C согласно [индексу](README.md#build) по реально затронутым caller. HC не входит в local prerequisites. Actual8080, повторяемость и Native/Race NotRun.

## Строгий маршрут и исторические срезы


<a id="h1"></a>
## H1 · Утверждённая поставка

[Очередь, пункт 1](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** В ExecutionV2 нет доверенной поставки для AttemptId. Локальные хеши могут относиться к другому HEAD.

**Исправление.** HB governance сверяет protected ref, Core/HB commits, manifest, selection, sdkDirectories, invocation, SID и независимые pins ключей. После проверки ACL администратор применяет подписанный комплект через provision-execution-v2.ps1.

**Критерий закрытия.** ReadPolicy и ReadSigners принимают комплект для одного ID. Сохранить digest подписанного deployment и результат проверки. До этого H3, R1 и X2 закрыты.

### Текущее состояние H1

G1 `Blocked`. ExecutionV2 подготовлен для первоначальной установки через `provision-execution-v2.ps1`: проверяются principals/signers, подпись governance, защищённый ref, Core/HB commits и deployment pins manifest, selection, SDK directories и invocation. Установщик записывает deployment и signer pins в HKLM64 и не выдаёт admission. Повторная сверка HKLM64 ExecutionV2 не обнаружила значений политики. Утверждённые inputs для новой попытки не предоставлены. Установка `NotRun`.

Новый локальный комплект `CW-HC-callbacks-v2-9d79fd6/SHA256SUMS` и `Tools/RoslynWitness/CallbacksV2.sha256` содержит шесть pins. По сравнению с `Tools/RoslynWitness/LocalBuild.sha256` изменены `HardwareBridge.CSharpCapture.dll` и `Microsoft.CodeAnalysis.dll`; четыре остальных файла совпадают. Для G1 требуется независимо утвердить весь новый комплект HC, Core/HB и runtime/manifest/selection/invocation pins, подписанный protected deployment, principals, signer pins и ACL. Для G2 отдельно требуется подтверждение callbacks в фактической попытке. Локальный manifest остаётся идентификатором сборки.

Для новой попытки JobV2.sha256 закрепляет локальный HC CW-HC-job-v2-52d98c3. G1 ждёт утверждённые PrincipalsPath, GovernancePath, SignersPath, независимые GovernanceKeySha256 и CompilerWitnessKeySha256, новый AttemptId от issuer. Governance должен связывать точные commits и pins manifest/selection/SDK directories/invocation с protected refs/heads/master. Администратор проверяет выделенные NTFS-каталоги и ACL inbox/nonceRoot/controlRoot/witnessRoot. Установщик требует PowerShell 7.6 и повышенных прав. Локальный manifest остаётся идентификатором сборки. G2 отдельно подтверждает исходную попытку Actual8080; новая попытка не восстанавливает историческое свидетельство.

Повторная проверка для предложенной попытки подтверждает отсутствие значений и подразделов HKLM64 ExecutionV2. G1 Blocked. ID остаются Proposed, выдачи и резервации нет.

<a id="h2"></a>
## H2 · SDK/import closure

[Очередь, пункт 2](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Расположение проекта меняет imports. Внутри Core возникает NU1008. Для standalone изменились 10 analyzer и 176 reference pins.

**Исправление.** HB и Core сверяют standalone root, SDK 11.0.101, ref pack 11.0.1, assets, signed NuGet и порядок Update/Remove. Observer сопоставляет sdkResolutions, runtime images, environment и отрицательные пробы внутри и вне EvaluationContext с kernel events по evaluator key и времени.

**Критерий закрытия.** Приложить evaluation digest и обе трассы без потерь. Каждое обязательное отсутствие подтверждено завершённым Open с соответствующим status. Расхождение с inventory или пропуск события блокирует G2.

### Текущее состояние H2

`SdkImportClosureV1.Verify` пишет diagnostic `sdkImportClosure.evaluationEvidence` v1. HB `CoreHlsCaptureEngineV1.ValidateGraphClosure` и Core `CSharpHlsSdkImportClosureV1Reader.Read` сверяют pinned MSBuild, process/environment, negative probes и SDK resolution по каждому SDK import. Для прежних graph v2 без evidence блока действует прежняя проверка. Граф до 64 МиБ, блок до 65 536 строк и 4096 символов на поле.

Core exact-evaluation reader принимает v2 и v3. v2 сохраняет пустые `packages` и `updateEffects`. Для v3 строки `hardwarebridge.item-observations/v1` каждого graph node проверяются с inventory в исходном порядке. Проверяются SHA-256 и имя nupkg, package identity, assets pin, непрерывные sequence, source imports, позиция и count/digest переходы Update/Remove. Legacy графы допускаются, смешанное покрытие nodes отклоняется. `--exact-evaluation-index` опционален и требует внешнего digest. Индекс ограничен 1 МиБ, 65 536 строками и 4096 символами на поле.

HB `ItemOperationTrace.Observe` охватывает Update/Remove в item groups проекта и imports, включая активные Choose/conditions. Snapshot markers сохраняют пустые состояния, `VerifyReplay` сверяет imports и итоговые items. Пределы HB — 4096 операций и 65 536 элементов снимков. Операции внутри targets остаются за границей evaluation. Прямой путь `Verify → EvaluateLinuxCaptureAsync → Encode → ReadDiagnostic` статически проверен по graph, manifest, run и index digest. Оба формата сохраняют `Incomplete`.

**H2** Core reader и HB writer статически согласованы. Локальные выборочные результаты на SDK 11.0.101, Release, `--no-restore` без bridge flags: C net11.0 до последнего writer 5911 warnings/0 errors, H 0/0, HG 2/0 (`NU1902`, `NU1903`, Pkcs 8.0.1), HP 0/0. Эти сборки не подтверждают утверждённые SDK/deployment pins. G2 требует независимой проверки точности replay, полноты OS observations и изоляции. Native/race `NotRun`.

### G2 · binding proposal для standalone Actual8080

Предложенные AttemptId 8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d и BuildRunId d2e10ce6b7b3474a1de273158d384ad1 связаны с standalone SDK 11.0.101 и pack 11.0.1 только в плане. Артефакт CW-HC-job-v2-52d98c3/Actual8080-8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d.binding-proposal.json, SHA-256 e9fb0f908528408a1269b0e114089e352ad7bee4f16eda78c7cc6a3650793b29.

Проекция MSBuild Compile с SkipCompilerExecution=true содержит 220 аргументов, 176 refs, 10 analyzers и 9 sources, включая 2 generated. Из 33 локальных кандидатов probes 31 отсутствует. Live evidence для этой проекции отсутствует. Требуются подписанный execution plan, утверждённая машинная политика, новый nonce и live lease. Независимый observer должен подтвердить фактическую closure в исходной попытке.

Финальная standalone proposed опись рядом с binding содержит 4462 pins, 669020304 байта входов и 1012634 байта JSON. SHA-256 JSON 46d349c895d7a318ed03f4c8f1313eb269e28c4d0a19e490f6f3fc9cb74fc378. SHA-256 draft 84af60f6a53c1ca3aac968efba9e50357c04c7a9b634fe55fb9231cdf60e4444. exact-evaluation-v1.schema.json выбран как кандидат нормативного контракта.

G1 остаётся Blocked с пустой машинной политикой. Подписанный план и live lease отсутствуют. Actual evidence остаётся EvidenceUnavailable. Опись и draft сохраняют Proposed статус.

<a id="h3"></a>
## H3 · Csc и генераторы

[Очередь, пункт 3](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Пустой generated output допускает вызов без файлов, пропуск или reuse. События от разных попыток могут иметь одинаковый PID.

**Исправление.** HP связывает reservation, ChildProcessKey, PID/FILETIME, LPAC, Job и TID. Core сверяет response, чтения всех входов, включая generated и dependencies, и полное чтение analyzer до Initialize. Учитывать Enter/Return отдельно от CachedNode, CachedTable и CachedEntry.

**Критерий закрытия.** Нужны подписанный v4, точный digest каждого HC node и независимое подтверждение observer в том же интервале H2. При утрате live Job/TID архив runtime/v3 недостаточен для нового admission.

### Текущее состояние H3

Core `CSharpHlsRequestV2` требует полного покрытия project graph, включая нулевой generator output. `CSharpHlsCompileService.VerifyGeneratorAttestations` вызывает `HasUnconfirmedWithPinnedRequests`; exact Csc binding проходит через `CSharpHlsSdkImportClosureV1Reader.CorrelateCsc` и `CSharpHlsExactCaptureBindingV1.ReviewExecution`. Generator request pins передаются через bind-companion, request-from-capture и produce.

Для scoped evaluationEvidence Core повторно читает target receipts v1/v2, raw ETW files/v1, runtime/v3 и `compilerWitness`. Target v2 pin-ит target-time inputs, включая Analyzer/AnalyzerDependency, с graph inventory. ETW replay сверяет headers, interval, process lifetimes, images, evaluator probes и file operations. `hardwarebridge/execution-evidence/v4` поддерживает `compiler-witness/v2` и `windows-etw-runtime/v3`, сохраняя чтение прежних форматов. Внешний ECDSA P-256 witness связывает attempt, nonce, run, compiler, response, consumed inputs и generator callbacks. Witness до 16 МиБ, до 65 узлов, 256 входов и 4096 callbacks на узел. Старые execution-evidence v1–v3 и target receipts v1/v2 сохраняются.

HB `telemetry-index-input/v2` передаёт pins raw import, compiler witness и witness key. `CollectRawRoot` проверяет manifest и staged bytes под live lease; bound inputs и referenced nodes добавляются из привязанного capture. Staging ограничен manifest 2 МиБ, 4096 файлами и 1 ГиБ. `VerifyRawRoot` повторно проверяет digest и отказывает при лишних imported files. `CompilerWitnessReader.Match` связывает process/response, consumed input bytes и callbacks с frozen project SHA и output pins. `CscCaptureHost.RunWitnessed` создаёт запрос в private temp до resume процесса, фиксирует Csc response и pinned inputs, затем записывает hash unsigned HC node. `TargetInputCapture` удерживает входы проекта и зависимости анализаторов; `InputLease.RequireWitnessCompilerBundle` повторно проверяет его до выдачи. Прямая доставка требует утверждённые G1 principals/policy, deployment tuple, signer pins, ACL и внешние witness/trace artifacts в approved raw import.

Core `ReviewExecution → ReviewKernelTraces` сверяет дерево процессов, image path probe, Csc launch records и границы capture. Для `files/v1` проверяются завершённые file operations с process key, path и временем в пределах наблюдаемого интервала. HC launch связывается с kernel process sample, pinned compiler companions и чтением request/output. Формат `files/v1` не содержит FileObject identity, поэтому сам по себе не доказывает объектную непрерывность. Callback inventory в подписанном witness сверяется по identity и digest. Новые события действий проверяются в live diagnostic профиле, описанном ниже. Incremental generator может повторно использовать сохранённые результаты.

**Implemented и ProductionConnected** в диагностическом профиле. RunCompiler → RunWitnessed → AttachAndResume удерживает Csc приостановленным в Job. ScopedExecutionSources.Inspect и ScopedExecutionEtw.TryLiveKey связывают PID, FILETIME, образ, родителя и ключ ETW. ScopedExecutionCompilerKey.OfferCompilerKey → ReceiveCompilerKey передаёт ключ через локальный pipe с проверкой обеих сторон и исходной reservation. В канале 40 байт, ожидание каждой стороны до 30 секунд в пределах deadline. При отказе нет перехода на обычный запуск. BeforeCoreCompile добавляет закреплённые AnalyzerDependency отдельно от argv. Наблюдатель проверяет SID, LPAC, отсутствие capabilities и принадлежность Job. Параметры конкретного Job контролирует probe.

Core CSharpHlsExactCaptureBindingV1.Run → ReviewExecution → CheckWitnessAccess и HB MatchSamples → RequireWitnessAccess требуют чтение запроса дочерним процессом и результата родителем после выхода Csc, а также наблюдаемое обращение к пяти файлам рядом с csc.exe из утверждённого комплекта. В обоих CompilerWitnessReader.CheckLaunchDigest сравнивается SHA-256 исходного payload HC для одного узла с тем же узлом в независимом подписанном агрегате. Сохраняется порядок входов, callbacks и outputs. Текущий HP при machine pin требует result.compilerWitnessNodeSha256 на всех узлах. Архив без поля поддерживается, смешанный набор отклоняется.

`CallbackActions.patch` добавляет в HC наблюдение действий. `CheckActions` и `ReviewEvents` сверяют последовательность `Enter/Return`, `CachedTable/Node/Entry` и пустой вход. `ScopedExecutionEtw` использует отдельную сессию для событий HC. Эти события фиксируют наблюдаемые действия HC в пределах hook, включая повторное использование результатов. Произвольный код генератора и внутренние transforms остаются за пределами доказательства. Внешняя подпись попытки Actual8080 отсутствует. `compiler-witness/v1` и runtime/v2 остаются доступны для поддерживаемых архивов.

**CrossProjectIntegrated** только статически для diagnostic. **BuildConfirmed** для C/H/HP/HC в [индексе](README.md#build). Новый HC комплект закреплён в `Tools/RoslynWitness/CallbacksV2.sha256` и `CW-HC-callbacks-v2-9d79fd6/SHA256SUMS`. G1 ждёт утверждённые principals, подписанный deployment, независимые signer pins, ACL и exact tuple. G2 ждёт утверждённого observer и подписанного unchanged Actual8080, включая независимую проверку OS coverage и callbacks. Protected admission и X2 Blocked. Native/Race NotRun, независимые свидетельства EvidenceUnavailable.

Поставка SDK `11.0.101` до HC имела csc.exe SHA-256 `66a4b08bb735117af8009749b55c9f00ece75529249d8ce1e63247c276c72433` и csc.dll `92fb38c7fb870452872733c4a52e99bc8541a31645db47966b3f7d3533c78cb5`. Witness test build от `a8dd230136b9707f97901fe1ace580a8f8e5eaa5` имел другие csc hashes, `d607c45916ace7ead28cec073a13da00378bff81b0e85945e7c262a815c3eb81` и `e3eee83082a1306145e0c9134136f3ba7412278dae55250bf83e49a64fe407ee`. Эти локальные pins не утверждают production deployment. Находка HC: incremental output nodes могут повторно использовать сохранённые результаты, поэтому hook сам по себе не доказывает запуск каждой пользовательской generator action в текущем проходе.

Подготовка G1 описана в [handoff-core-hb.md](handoff-core-hb.md). Для проверок и ворот см. [индекс](README.md#gates).

### H1/H3 · G1/G2 · текущая проверка

G1 остаётся Blocked. В HKLM64 ExecutionV2 нет значений политики. Установщик provision-execution-v2.ps1 требует утверждённые principals, подписанный governance, signers, независимые pins ключей, AttemptId и elevated administrator. Локальный CallbacksV2.sha256 идентифицирует сборку. Для deployment нужны утверждённые точные Core/HB/HC, manifest, selection, SDK и invocation pins, ACL и signer authority. Установка NotRun.

В diagnostic профиле HP RequirePrimaryThread проверяет PID, единственный поток и отсутствие impersonation до выдачи ключа. ETW ThreadStart/Stop ограничены 131072 интервалами. Enter/Return должны попадать в тот же интервал TID без посторонних потоков до проверки. Core и HP проверяют порядок process sample, чтения запроса и start. Проверка TID выполняется live, runtime/v3 не хранит TID для независимого повторного воспроизведения. Ограничения Job независимо не подтверждены. Полнота OS events и isolation для исходной попытки остаются EvidenceUnavailable.

Исторический appcontainer-8080-build-receipt.json имеет CandidateOnly и Execution NotEstablished. SHA-256 журнала 945c383590070fc06cc69dedb0b9f66a5259fd83e11c39f0560a6408eecb195a. Raw ETW, identity и actions исходной попытки отсутствуют. Новая попытка не заменяет исходную. Фактические callback-вызовы и reuse на unchanged Actual8080 остаются неподтверждёнными.

Implemented и ProductionConnected для live diagnostic проверок. CrossProjectIntegrated статически для Core/HP. BuildConfirmed для Core CLI и HP, Release net11.0 --no-restore без bridge flags, предупреждения/ошибки 895/0 и 0/0. Protected H3 и X2 Blocked до G1 и G2. Native/Race NotRun. Владелец G2 independent observer должен предоставить свидетельства исходной попытки с полной трассой, identity, isolation и действиями.

### H1/H3 · новая попытка G2 · Job v2

Core HEAD 4e6a32c9ca4d949e70b73655143a3c668ab4401d, HB HEAD 52d98c36af839df07be8c80cdb97e5ab50f52a86. Локально Core CompilerWitness/KernelTrace, HB CscCaptureHost, ScopedExecutionHost, Build и JobV2.sha256. Original нашёл совпадающий проект и 7 исходников. Timing подключил проверку времени чтения analyzer в Core. Редактор этого раздела сверил G1 и обновил H1/H3.

hc-process-key/v2 связывает выдачу ключа с независимым открытием Job только для QUERY по worker binding и parent. Проверяются ограничения 0x2208, 32 и 4 ГиБ x64, accounting 1/1 до выдачи ключа. Core сверяет чтение байтов одного analyzer по SHA и пути между start и первым Initialize:Enter для каждой assembly. Полный срок жизни Job этим наблюдением не подтверждён.

Новый HC CW-HC-job-v2-52d98c3 закреплён в JobV2.sha256. Изменился только H. BuildConfirmed для C/H/HP/HC, Release net11.0 --no-restore, предупреждения/ошибки 895/0, 0/0, 0/0, 0/0. Implemented и ProductionConnected для диагностического пути. CrossProjectIntegrated статически для Core/HB/HC.

G1 Blocked. В ExecutionV2 нет политики. Для новой попытки нужны утверждённые principals, подписанный deployment, signers, независимые pins ключей, ACL и новый AttemptId. G2 EvidenceUnavailable. Нужны AttemptId, nonce, build run, live lease, approved observer и подписанный aggregate на unchanged Actual8080. Live Job/TID отсутствуют в архиве. Историческая попытка остаётся Execution NotEstablished. Новая попытка не заменяет её. Protected H3 и X2 Blocked. Native/Race NotRun.

### H2 · Actual8080 SDK closure · диагностическая проверка

MSBuild 18.12.4 из SDK 11.0.101 вычислил 7 Compile, 2 Analyzer и 0 AdditionalFiles в исходной папке. Импортируются Core Directory.Build.props и Directory.Packages.props. Изолированный offline restore с отдельным obj завершился NU1008 из-за явной версии Microsoft.Extensions.Logging.Abstractions при включённом CPM. При прежнем расположении ResolveTargetingPackAssets также отказал NETSDK1004 из-за отсутствия assets.

Побайтовая копия проекта и исходников вне дерева Core разрешила зависимости из локального NuGet-кэша. ResolveReferences дал 176 ReferencePath, 10 Analyzer и 7 Compile. Диагностический снимок фиксирует SHA-256 135 файлов из preprocessing, assets, MSBuild и разрешённых входов. Все 7 исходников совпали с историческими pins. Все 186 бинарных зависимостей отличаются. Два analyzer принадлежат SDK, остальные восемь и все 176 references относятся к ref pack. Старый ref pack 11.0.0 отсутствует в проверенных расположениях. Для отдельной попытки требуется утвердить standalone source root, 11.0.101/11.0.1 и сверить closure в той же попытке через SdkImportClosureV1.Verify → ValidateGraphClosure → CSharpHlsSdkImportClosureV1Reader.Read. G2 EvidenceUnavailable для OS probes и target-time Csc. G1/H3/X2 Blocked, Native/Race NotRun.


### H1/G1 · повторная сверка комплектности · 22.12.2026

Владелец проверки Core/HB. Сверка 4462 путей показала 51 изменённый SHA-256: 12 файлов в корне EvaluatedProjectGraph и 39 satellites; отсутствующих путей нет. EvaluatedProjectGraph.dll изменился с ba6295ca5bbe7a7dd6b84fec83d28e68e1bc0a766e044f72dbeba2e095066fbc на 859d521bd07f5299dfcbc2adc4d4dcec12871d88976b116847e38169fb41ab07. Это расхождение блокирует H1 для прежнего точного комплекта. Нужен прежний точный комплект либо заново утверждённые manifest и controller plan, согласованные с текущими pins. Issuer выдачу не выполнял. Состояние registry и подписей остаётся как в предыдущей проверке G1. G1 Blocked, H2/H3/X2 Blocked, EvidenceUnavailable, Native/Race NotRun.

### 2026-12-22 · H1/G1 · восстановление 51 HG pins · Blocked

Редактор фазы — Core/HB. Поиск нашёл все 51 исходных файла HG (8 BuildCache/obj/<project>/release и 43 SDK 11.0.101) в `C:\Users\Yuriy\Desktop\CW-HC-job-v2-52d98c3\Actual8080-8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d.hg-recovery-candidate`, общий объём 12,537,960 байт. `origins.csv` SHA-256 `7b8c83720eef9b2432d1017d73ce6314f40a09a5a8333ae17b02f9df2b7ad8dc`. При чтении сверены 4462/4462 файла, 669,020,304 байта с подстановкой этих 51 копий; рабочие пути всё ещё имеют drift. Копии позволяют восстановить прежние pins для review, но не утверждают новый deployment. Подписей и issuer выдачи нет, установка `NotRun`, G1 `Blocked`; H2/H3 остаются заблокированы до утверждённого deployment и независимого наблюдения исходной попытки. Следующий вход — владелец HB deployment/governance передаёт точный подписанный manifest/controller plan, principals/signers и независимые pins, затем одобряется соответствующий комплект. Без тестов и сборок.

### 2026-12-22 · H1/G1 · архив governance review · Proposed

Локальный ZIP на 61 entry проверен по указанному комплекту: `CW-HC-job-v2-52d98c3/Actual8080-8ad27d92-bdc4-480f-b0fd-2e4c52f7e41d.governance-review.zip`, SHA-256 `299482e88932c18d43a77ace3c1935845a97237481fc08508e4b48cfac6fedcd`. Включены 51 восстановленных HG-файл и материалы review. По исходным рабочим путям совпадают 4411 из 4462 файлов; 51 восстановлены только в candidate. Двенадцать полей ждут controller. Архив не утверждён и не подписан, issuer не вызывался; H1/G1 остаётся `Blocked`, установка `NotRun`.

### 2026-12-22 · H1/H2 · кандидат новой поставки и варианты manifest · Proposed

Static candidate `Actual8080-HG-H2-manifest-candidate.json` (SHA-256 `2f47f80214ff779905c39b5e637c2dd8c7dff216a29fdd273dc657ae428b73b`) совпал по размеру и SHA-256 для 4458/4458 входов, 669020468 байт: 4324 штатных файла, 19 entries `Actual8080-original-root-inputs.zip` и 115 entries `HG-H2-bounded-read-candidate.zip`. Кандидат заменяет 8 HG pins и исключает четыре отсутствующих `runtimeconfig.dev.json`; предложенная карта размещения `Actual8080-HG-H2-candidate-placement.csv` имеет SHA-256 `23f356e48042d1dc40ea8cbc94ca655ee74ddfda0cfcf2e3a0edeeee75fc0865`.

Остаются два governance-варианта: восстановить exact исторические bytes по утверждённым исходным путям и заново сверить комплект на месте; либо утвердить новый manifest, selection и root tuple, затем подписать controller plan для их точных pins. Ни placement, ни manifest, ни plan не утверждены; подписи и issuer выдачи отсутствуют. Установка и live observer NotRun; H1/G1, H2 и H3 Blocked, EvidenceUnavailable, Native/Race NotRun. См. последний H1/H2 блок в `handoff-core-hb.md`; нужен вход HB deployment/governance с решением и подписанным deployment/controller plan.

### 2026-12-22 · H2 · сверка лимитов item observations в Core

Core reader `CSharpHlsSdkImportClosureV1Reader.ValidateObservations` теперь соблюдает лимиты HB writer на каждый node: до 4096 emitted Update/Remove effects и до 65 536 items суммарно во всех before/after snapshots. Общая граница rows сохранена. Старые графы без observations читаются прежним путём. Core `fbf80bef58be0f89535d5d7ac4d7686a569c6afa` с локальными изменениями; C Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 19 transitive project/assets, 895 warnings и 0 errors. H1/G1 ждёт утверждённые deployment/controller plan, H2/G2 и H3 ждут независимое наблюдение одной исходной попытки. EvidenceUnavailable; Native/Race и tests NotRun.

### 2026-12-22 · H3 · measured runtime witness binding

Core ReviewExecution для `compiler-witness/v2` и `runtime/v3` теперь связывает `CheckLaunchDigest` с длиной canonical signed aggregate node, спроецированного в exact unsigned HC payload. После выхода child требуется gap-free успешное чтение ETW от того же parent process в пределах observed interval; прежний profile по-прежнему проверяет только наличие. Wire не изменён. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс локальные изменения; C Release `net11.0`, SDK 11.0.101, `--no-restore`, без flags, 19 projects/assets, 895 warnings, 0 errors. H3 acceptance ждёт signed G1 и независимый H2 interval; file-object continuity не подтверждена. Native/Race и tests `NotRun`.

2026-12-22 · H3 · bounded compiler input/output hashing. HB `CscCaptureHost` хеширует exact pinned sampled length 16 KiB буфером с cancellation, EOF и length verification для compiler inputs/outputs и unsigned node pin. HB `2ef8f4b28b6bf0bcc47e6f62d3306bb3084edd81` плюс R1/COST1 и H3. H Release `net11.0`, SDK 11.0.101, `--no-restore`, 0 ProjectReference, verified assets, 0 warnings/errors. Signed deployment/plan и независимый interval остаются pending; acceptance не подтверждена. Tests и Native/Race `NotRun`.

### 2026-12-22 · H1 · governance-transfer pin reconciliation

Loose manifest/controller/placement files beside governance-transfer ZIP относятся к более раннему кандидату `2f47f802…`; ZIP `d7e99775…` содержит manifest `6cb5841592d65510f839898970dad93fa9767b3eea101bf4c032d53aeded6c1c` и plan `0b9f8a340530929faa91046588854199581f45a1ca6d8473db1b19220dc9a34c`. Exact документы извлечены в `artifacts/repairplan-review-20261222/Actual8080-HG-H2-governance-transfer-d7e99775`, без перезаписи прежних файлов. Проверены 134 overlay entries и 4324 live paths; HKLM64 ExecutionV2: 0/0. Approved deployment/controller signatures и issuance отсутствуют, поэтому H1 остаётся Blocked. Сборки, тесты и Studio/WinUI не запускались.

### 2026-12-22 · H3 · ограниченное чтение Csc response

HB `CscCaptureHost.Run` теперь использует один снятый размер response от 1 байта до 2 МиБ, читает ровно этот объём и сверяет EOF и длину. Копия sibling проверяется по закреплённой длине через `HashPinnedLength` с буфером 16 КиБ и отменой. Wire и pins не менялись. HB `2ef8f4b28b6bf0bcc47e6f62d3306bb3084edd81` с локальными правками `CoreHlsCaptureEngineV1.cs`, `CscCaptureHost.cs`, `CoreHlsSdkProjectCaptureAdapterV1.cs`. H Release net11.0, SDK 11.0.101, `--no-restore`, 0 ProjectReference и verified assets, 0 warnings и 0 errors (1.04 s). Локальная DLL SHA-256 `9a3217f36fd05533e9048458d4d1af320ac72575a2d7043929e3ad3b4283d308`, deployment approval отсутствует. H3 ждёт подписанные H1/G1 и один independent H2/G2 interval. Native/Race и tests `NotRun`.
