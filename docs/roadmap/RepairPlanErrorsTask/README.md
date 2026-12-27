# Открытые пункты RepairPlan · Core и HardwareBridge

По [ADR-0031](../../adr/ADR-0031-optional-qualification.md) это функциональная очередь. Все пункты открыты до проверки соответствующей конфигурации. [Индекс и сборки](../RepairPlan/README.md) · [отдельный план PQ](../QualificationTrustPlan/README.md).

1. **H1** · HB фиксирует фактический runtime, права и lease штатного SDK без HC. Подписанный deployment → PQ-03/04. [Задачи](../RepairPlan/01-capture.md)
2. **H2** · HB и Core сверяют SDK, imports, graph и конечные inputs. Неполная инвалидация запрещает reuse. Внешний observer → PQ-09. [Задачи](../RepairPlan/01-capture.md)
3. **H3** · Actual8080 на штатном Roslyn, generated trees, references, точный snapshot и повторяемость. Свидетельство callbacks → PQ-10. [Задачи](../RepairPlan/01-capture.md)
4. **P1/P2** · Согласовать SDK, CLI и reader Studio. Атомарно принять local applied-run без CA с честными статусами. Защищённый G3 → PQ-07/08. [Задачи](../RepairPlan/02-policy.md)
5. **R1/R2** · Retention и возобновление под локальным lease с точными pins, restart, GC и конкурентными writers. Независимые pins → PQ-11. [Задачи](../RepairPlan/03-retention.md)
6. **X1/X2** · Управляемый host, изоляция, остановка и exact retained-stage/v1. Подписанная доставка → PQ-12. [Задачи](../RepairPlan/04-host.md)
7. **U1–U3** · Open/reopen, stale, cancel, one claim и recovery исходной попытки без повторного CAS. Защищённая часть G4 → PQ-20. [Задачи](../RepairPlan/05-workspace.md)
8. **SEM1/SEM2** · CFG, alias/effects, source/metadata и production replay одной версии BIR остаются обязательными. [Задачи](../RepairPlan/06-semantics.md)
9. **A1/A2** · Проверить календарь, lowering, verifier, materializer, mixed use, overlap и пределы. [Задачи](../RepairPlan/07-architecture.md)
10. **A3** · Проверить каналы, спецификацию протокола и mapping по точному HWIR. Независимый intent/IP → PQ-13. [Задачи](../RepairPlan/07-architecture.md)
11. **V1–V3** · Архив и replay, фактический OpenROAD, инженерное сравнение CandidateOnly. Supplier и G5 → PQ-14–17. [Задачи](../RepairPlan/08-variants.md)
12. **COST1/COST2** · После R1/R2 измерить сопоставимую серию, затем оптимизировать. Независимая приёмка серии → PQ-20. [Задачи](../RepairPlan/09-cost.md)

## Очередь следующей разработки

1. **R1 Local store admission.** Implemented и ProductionConnected для ordinary fresh scalar: Actual8080 с GeneratedRegex проходит Host → HG → Core → Local store. Ledger атомарно удерживает capture и lease исходной попытки. Readback проверяет bytes и актуальный head, Host освобождает lease при выходе. Подтверждён и повторный запуск после простоя workspace более часа. Local resume и приёмка гонок остаются открытыми.
2. **U3 mutation-bound CAS.** Ordinary Local CAS теперь подтверждён live-проходом Core/HB → Studio. `LocalPublicationScope` проверил исходный claim, active lease, predecessor, ledger, staged workspace и commit под AuthorityLock, после чего Studio принял тот же six-document bundle. Recovery после lost ACK теперь подтверждена live через `ReconcileLocalPublication` без повторного CAS. Для machine authority подтверждены restart после lost ACK, восстановление после неопределённого Advance, отмена до и после CAS и отказ stale predecessor. GC сохранил активный capture и удалил освобождённый. Remote authority и resumed execution остаются открытыми.
3. **P2 live ExpectedContext и Studio admission.** Исторический ordinary Local Standard run был записан как прошедший Core CompilePipeline, Local store admission, один CAS, commit delivery и `StudioTrustedPublicationAdapter` reader admission; capability `circuitweave.csharp-hls-applied-run-capability/v1` тогда содержала `WriterReady=true` и `Integrated=true`. Это не текущий cross-project статус. Последняя сверка от 2026-12-27 не подтверждает `WriterReady`/`Integrated` для текущих ревизий: отсутствуют live Host `ExpectedContext`, независимые raw receipt/observation pins, approved bridge DLL/SHA и durable ACK. ExtendedLocal с `Incomplete`, Native `NotRun`, typed refusal без Host ticket и отдельные resumed/recovery, Native/Race и PQ границы сохраняются в истории.

Точные попытки, версии, конфигурации и границы подтверждений ведутся в [handoff Core/HB](../RepairPlan/handoff-core-hb.md). [Handoff Studio](../RepairPlan/handoff-studio.md) фиксирует состояние consumer. Наличие внутренних API не закрывает пункты 4–7.

H1–H3 доводятся в той же попытке и с фактическими входами. SEM/A/V могут продвигаться независимо. COST начинается после приёмки retention/resume. Строгая независимая квалификация выполняется отдельно в PQ и не блокирует обычный Local из-за отсутствия CA или HC.

Закрытие каждой группы требует прямого production caller, версии/pins, реального прохождения её контракта и раздельных статусов Implemented, ProductionConnected, CrossProjectIntegrated, BuildConfirmed. Сценарии, Native/Race и тесты остаются NotRun до отдельного выполнения. Исторический archive target `../archive/RepairPlan-20261223/RepaiePlanErrorsTask/README.md` отсутствует в текущем checkout; отдельно упоминаемый `../archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md` тоже не найден. Не восстанавливать ID→source/artifact mapping из неполных patch-файлов: Core RepairPlan archive maintainer должен передать точные архивные файлы и относительные source/artifact SHA inventory. Возобновить mapping после проверки всех указанных файлов и pin-ов.




### 2026-12-23 — live queue reconciliation

R1/R2 now includes a production-connected bounded Local store lease renewal in the same Host session as CAS and Studio applied-run/v2 acceptance. U3 now includes live cancellation-after-CAS recovery with `casRepeats=0`. These slices are recorded in RepairPlan handoffs. Remaining open work includes negative resumed-output pin evidence, remote authority, Native/Race and independent qualification profiles.

### 2026-12-25 — current production scope reconciliation

Observed Core HEAD is `deab998271cced411f2f8340c099d11c70246021`. The build inventories below were produced at their recorded earlier revisions; this HEAD is not claimed as built. This update supplements the older queue and does not replace its history or acceptance criteria.

- **H1–H3:** HB packed SourceLink v3 preparation and candidate compile reached `CandidateOnly`; the current Studio transition reader accepts v2 and refuses this v3 envelope. The strict external EditorConfig reader has a Release build, and the ToolProviders adapter source is present, but that adapter is `BuildNotRun`: the approved `BridgeCaptureAssembly` path and independent `BridgeCaptureAssemblySha256` are absent. No live caller supplies the independent full `ExpectedContext`; staging, projected compiler launch, Roslyn grammar/path equivalence and compiler acceptance remain `NotRun`. See [capture](../RepairPlan/01-capture.md) and [Studio handoff](../RepairPlan/handoff-studio.md).
- **R1/R2:** HB exact read-only reconciliation for the original uncertain Local admission and the fixed original Host deadline are `BuildConfirmed` under the recorded Release `--no-restore` configurations. Lost-ACK reconciliation, expiry/refusal, reader/GC race and restart outcomes remain `NotRun`; reconciliation does not retry admission or perform publication CAS. Core `CSharpHlsCompileService.Reopen.cs` is gated by `BRIDGE_PROJECT_PIN_V1`; its build is `NotRun` until HB supplies an approved SDK DLL path and independent `BridgeCaptureAssemblySha256`. Consumer code that ignores cancellation may keep the existing callback scope alive; no detached callback or bounded side-effect claim is made. See [retention](../RepairPlan/03-retention.md) and [Host](../RepairPlan/04-host.md).
- **U1–U3:** HB recovery/readback and live-scope checks reached `BuildConfirmed`, with runtime and accepted Studio outcome still `NotRun`. The new claim-bound wrapper has no current Studio caller. Durable post-restart UI acknowledgement remains blocked on a Host-owned secure authority-key reference/provider and its custody, rotation and recovery contract. See [workspace](../RepairPlan/05-workspace.md).
- **SEM1/SEM2:** cancellation-aware owned projection/checkpoint copies and streaming request/binding digest changes reached the recorded Orchestration Release `--no-restore` build (SDK 11.0.101, net11.0, RID unset, exit 0, 0 errors, 2650 warnings). Runtime cancellation, concurrent mutation, exact byte compatibility and independent semantic equivalence remain `NotRun`. This build does not qualify channel-bearing or whole-CPU behavior. See [semantics](../RepairPlan/06-semantics.md).
- **A1–A3:** `architecture-checkpoint/v1` reopen now decodes and freezes an owned plan, then requires a complete byte-identical re-encode. Orchestration Release `--no-restore` passed at Core HEAD `364aeae34c6ac2ba55509861e739def6c33d70fa`, SDK 11.0.101, net11.0, RID unset, with 0 errors and 2650 warnings; inventory is recorded in [architecture](../RepairPlan/07-architecture.md). Runtime reopen, independent equivalence, publication authority and caller outcomes remain `NotRun`. The pass journal remains identity/candidate evidence only; immutable publication and Studio acceptance are not integrated.
- **COST1/COST2:** no approved, pinned production batch workload or original correlation UUID is available in this scope. Do not start a pilot or treat a build as a distribution; the batch encoding cost and comparable cohort remain `NotRun`.

The named inventories and exact commands are retained in the linked RepairPlan sections and handoffs. Ordinary Local historical acceptance, CandidateOnly results, BuildConfirmed source changes and strict/PQ qualification remain separate outcomes.

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

Подготовлены шесть патчей для H2, R1/R2/X2, U3/P2, SEM1/SEM2, A1 и V1. Результаты сборок относятся только к изолированным копиям. Оригинальные checkout не изменены.

Core f90cf480b9fb8763def171ef6c4dac4bd6a73f92, HB 7ad54033173b6ed54ea01b9980ee511544235ba5, Studio 50bcd2d48fc17e47c7f9d58bf7f0946dc1e5b4ac. На старте у Core локально изменён промпт Core-Studio-HWBridge, у Studio пять файлов Actual8080, HB чист. Владельческие деревья Desktop доступны только для чтения.

Core · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Orchestration/CircuitWeave.Orchestration.csproj -c Release --no-restore -m:1 -p:UseSharedCompilation=false --nologo · exit 0, 2981 предупреждение. CircuitWeave.Orchestration.dll 1363456 байт, SHA-256 FA6CA88FBCA4459B161097E155EC3A9FB31581936963CC8B49B38AE0D9F0175B. Итог retention/build3.log уточняет ранние статусы только для копии Orchestration с R1, SEM/A1 и V1. Reopen.cs в сборку не входит.

HB · SDK 11.0.101, net11.0, RID unset. После отказа доступа к registry в telemetry повтор с DOTNET_CLI_TELEMETRY_OPTOUT=1 и DOTNET_NOLOGO=1 прошёл. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo · exit 0, 6 CA1416. HardwareBridge.CSharpCapture.dll 1604608 байт, SHA-256 955ECC586F4ADB44313A7D465B84ED20E581A70438C30866E3E336DD9EF5C2D0.

Studio · SDK 11.0.101, net11.0, RID unset. dotnet build src/CircuitWeave.Studio.Integration/CircuitWeave.Studio.Integration.csproj -c Release --no-restore -p:UseSharedCompilation=false -m:1 · exit 0, 0 предупреждений. CircuitWeave.Studio.Integration.dll 2727936 байт, SHA-256 5FCC4358840A7474A9E1E9C15DC43676DC6269490D17C1D94A162BA3B3300469. Это уточняет раннюю запись BuildNotRun только для копии Integration.

Для Core CLI и Studio ToolProviders с BridgeLocalPublicationV2=true владелец deployment должен дать согласованные BridgeCaptureAssembly и независимый BridgeCaptureAssemblySha256. HB/Host должен предоставить исходный live handle, активную input lease и утверждённые отдельно scalar selection bytes/SHA. Требуются fresh/resumed comparison, CAS receipt и restart recovery той же попытки. Для packed нужны утверждённые producer/actor/SDK inventory и независимый ExpectedContext. Runtime, отказные сценарии, CAS, durable ACK и PQ остаются NotRun. Новых invocation/attempt/claim, lease и revision нет.

Архив по ссылке индекса docs/roadmap/archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md отсутствует как в Core, так и в CWLEGACY/currentSave/CircuitWeave-main по тому же пути. Владелец Core должен предоставить проверяемую копию архива с относительными путями. Полная сверка acceptance заблокирована.

COST1/COST2 требуют согласованного batch workload, исходного correlation UUID, machine/cache, прогревов и серии повторов. Измерений нет.

### 2026-12-27 · cross-project admission reconciliation

Последняя сверка Core/HB/Studio не подтверждает повышение исторического ordinary-Local claim до текущего `WriterReady`/`Integrated`: отсутствуют live `ExpectedContext`, Host-owned raw receipt/observation с независимыми length/SHA, approved bridge DLL/SHA и durable ACK. Поэтому X2→R1/R2→U3 остаётся частично реализованным и BuildConfirmed только в названных локальных компонентах; P2/ST09 — `CandidateOnly/Blocked`/`Proposed`; COST1/COST2 — `Blocked` до pinned workload и paired cohort. Runtime, tests, smoke и restore — `NotRun`. См. последнюю запись [Core/HB handoff](../RepairPlan/handoff-core-hb.md).

Host-local evidence root `C:/Users/Yuriy/Documents/ChatGPT/CircuitWeave/TempEnv/Repair26` существует на проверенной машине; он не является repository archive. Его `docs` folder содержит `applied.json`, `before.json` и `docs.patch`, но не archive source files или `INDEX.md`. Наличие root/patch не подтверждает ID→source/artifact mapping. Там же и в иных абсолютных путях из исторических handoff нельзя переносить pins без проверки содержимого и SHA. Новых Integrated, ReaderReady или WriterReady нет. При несовпадении pins патчи не применять.

hb-h2-embed-join-20261226-01 v1 · HB. Для packed studio-sourcelink-capture-20261224-01 v1 и csc-input-projection/v1 в LocalCompilerHost.ValidateProjectionResult после всех ordered joins до argv проверяется однозначность original source и точное совпадение staged path, length и SHA у embeddedFile с source независимо от позиции /embed. Grammar и guards сохранены. Studio по-прежнему отказывает для имени с запятой. Нет независимого Host ExpectedContext. Реальное потребление Roslyn, логические пути и cleanup остаются NotRun.

HB · повторная сборка hb/hb.patch вместе с capture/capture.patch, SDK 11.0.101, net11.0, RID unset. dotnet build CSharpCapture\HardwareBridge.CSharpCapture.csproj -c Release --no-restore -p:EnableBridgeHwirLegacyFixtures=false -p:UseSharedCompilation=false --nologo -m:1 · exit 0, 6 предупреждений. HardwareBridge.CSharpCapture.dll 1605632 байт, SHA-256 C53F5533D1A0D3A96088B4976D5F6E379A789C709D41C07AA2B5AF39FB88F6FF. Для совмещённой копии действует этот pin. См. capture/build.log.

## 2026-12-27 · актуальная сверка оставшихся блокеров и недоработок

Этот раздел дополняет очередь выше по последним handoff и фактическим результатам RepairPlan. Пункт считается закрытым только при наличии production caller, pin-ов входов и результатов, привязанных к одной попытке. BuildConfirmed без runtime-прохождения не закрывает контракт.

### H1–H3 · packed v3, SourceLink и embedded files

- Studio reader использует owner-bound document navigation, fail-closed проверку `JsonElement`, scoped `companionCopy` и sparse index для крупных строк. Raw имена JSON-свойств ограничены 1536 bytes до материализации `BoundProperty.Name`; Studio handoff фиксирует Integration Release `--no-restore` с 0 ошибками и 0 предупреждений для этого среза. Runtime не подтверждён; синхронные `JsonDocument.Parse` и `Utf8JsonReader.Read` на длинных токенах остаются без жёсткой границы задержки отмены.
- Packed v3 остаётся `CandidateOnly`. Нет утверждённых producer/actor/SDK inventory, независимого `ExpectedContext`, фактического Roslyn invocation, staging evidence, cleanup evidence и проверки quoted/unquoted путей по живому compiler call.
- BridgeCaptureAssembly и независимый `BridgeCaptureAssemblySha256` для включения production bridge отсутствуют. Интеграция HB и Studio не имеет `ReaderReady`/`WriterReady` для этой попытки.

### A1–A3 · immutable binding и Source→RTL lineage

- Journal получил cancellation, streaming schema preflight и ранние ограничения строк. Осталась materialization amplification для допустимых, но больших числовых токенов и синхронные длинные токены.
- Pass journal остаётся identity/candidate evidence. Immutable publication, Studio consumer, producer journal и Source→RTL mapping не интегрированы.
- Не предоставлены authoritative root resolver, исходный snapshot, шесть независимых ID/length/SHA pins, same-commit receipt, selected-root `hardwareBindings` и независимый verifier receipt.

### SEM1/SEM2 · replay и RAM semantics

- Cancellation и bounded reads усилены, legacy vectors и argument bounds проверяются до canonicalization. Research P06→P02 mapping не имеет общего подтверждённого cap для authority payload, кроме отдельных provider limits.
- Runtime cancellation, concurrent mutation, exact byte compatibility и independent semantic equivalence не выполнены. Canonical graph с provenance, RAM binding policy, qualified oracle и stage gates отсутствуют. Все четыре RAM-варианта остаются `CandidateOnly`.

### V1–V3 · variants, recovery и physical evidence

- Публикация получила проверки retained identity, owner lifecycle, ambiguous rename и сохранение recovery markers. Не выполнены deployment-authority recovery, полный inventory pointers, FS/ACL и retention policy.
- Lost-ACK reconciliation, expiry/refusal, reader/GC race, restart outcomes и remote authority остаются `NotRun`.
- Для выбранных кандидатов отсутствуют physical owner, candidate-bound constraints, routed timing, CTS, extracted RC, DRC/G5 verdict и supplier provenance.

### P1/P2 и ST03/05/06/07 · receipts и policy

- Ordinary Local исторически прошёл отдельные live slices, но строгая same-attempt привязка отказов и receipts для ST05/ST06 не подключена.
- Нет независимого Host request/selection/invocation/attempt/deadline context, immutable ST05 manifest, ST06 verifier verdict с независимыми pins и согласованных receipt transport/lifetime.
- ST07 raw transport contract подготовлен, но production channel не выбран. Текущий stdout frame меняет байты через построчное чтение, CRLF normalization и `Trim()`, поэтому исходный DEF SHA не восстанавливается. Пример Run07 5,120,232 байта превышает capture 1,048,576 и DEF 524,288.
- Callback может выполнить побочный эффект до повторной проверки deadline. Host не определил pure callback или atomic reconciliation semantics.

### X2 → R1/R2 → U3 · bridge, lease, ACK и recovery

- Обработка исходных исключений, identity checks и lost-ACK guards усилены. Атомарное поколение ключа, manifest и metadata не определено при фиксированных путях и параллельных writers.
- Нужны Studio generation/legacy migration/retention decisions, Host security key custody and durable ACK provider, deployment-approved SDK DLL с независимым SHA, live scope/lease, scalar approval, same-attempt `ExpectedContext` и proof после UI assignment.
- Remote authority, resumed execution, durable post-restart UI acknowledgement и полноценный production caller остаются открытыми.

### ST09/10 и COST1/COST2 · diagnostics и cohort

- Opt-in consumer ограничивает JSON, проверяет schema, execution/invocation/attempt identity и повторный SHA. Новый output добавляет identity fields, но HB receiver, cap, lifetime и exception policy не согласованы, а текущий caller сбрасывает stdout.
- Нет deployment-approved observed graph provider, durable authority, reviewed predecessor, workload, paired baseline/follow-up, machine/cache setup, warm/cold режимов и correlation identity. Сопоставимые production metrics не получены.

### AUD-N15–18 и cross-cutting gaps

- Cleanup staging сохраняется при неопределённом process/lease state, подтверждённого локального дефекта не найдено. Для ST07 и physical signoff отсутствуют descriptor SHA, chunk integrity, per-artifact/aggregate budgets, attempt receipt и candidate-specific routed evidence.
- Runtime, отказные сценарии, CAS, durable ACK, Native/Race, независимая qualification и PQ-профили остаются `NotRun`.
- Архив по пути `docs/roadmap/archive/RepairPlan-refresh-20261224/RepairPlan/INDEX.md` отсутствует в проверенных checkout. Нужна проверяемая копия архива с относительными путями для полной сверки acceptance.

## Приоритетный пул закрытия

1. **Host/Deployment** выдаёт approved SDK DLL и независимые SHA, live lease, scalar approval, authoritative root, full ExpectedContext и durable ACK/key custody.
2. **Studio/HB** согласует packed v3 generation, raw transport, callback semantics, receipt DTO/lifetime и reader/writer readiness.
3. **Core/Verifier** завершает bounded journal numbers, authority payload cap, independent graph/provenance, RAM policy и четыре verdict.
4. **V1/Recovery** проводит restart, lost-ACK, expiry, GC race и remote authority с одной attempt identity и без повторного CAS.
5. **Physical/Release** выдаёт candidate-specific routed timing, CTS, RC, DRC/G5, budgets и supplier provenance.
6. **COST** получает paired pinned cohort и только после этого запускает сопоставимые wall/CPU/RAM/I/O measurements.
7. **Independent qualification** закрывает Native/Race, rejection paths, durable ACK и PQ gates отдельными evidence.

### F41 · docs/traceability result · 2026-12-27

Historical P2 `WriterReady=true`/`Integrated=true` language is kept as a claim about its recorded attempt; current cross-project status remains unconfirmed and is aligned with the later 2026-12-27 reconciliation above. `docs/roadmap/archive` has no files in this checkout; the 2023 queue archive target and 2024 RepairPlan `INDEX.md` are absent. `CWLEGACY/currentSave` contains U3-named material, but the archive mapping does not establish how many artifact groups or which entries belong to this queue. The host-local Repair26 docs directory contains only `applied.json`, `before.json` and `docs.patch`, not archive source files or an index. No archive ID→source/artifact mapping was restored. Owner: Core RepairPlan archive maintainer. Resume after exact archive files and verifiable relative-path/source/artifact SHA inventory are supplied. Handoff Studio remains Studio-owned and was read-only in this audit.
