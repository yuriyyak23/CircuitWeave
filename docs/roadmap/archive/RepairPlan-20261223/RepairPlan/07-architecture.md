# 07 · Ресурсы, расписание и mapping

## A1–A3 · приёмка после ADR-0031

CW-RP-14. На production channel-bearing HWIR получить исходный BIR, snapshot и явную ожидаемую спецификацию от проекта. До генерации закрепить digest спецификации в host request. [ReadPinned](../../../src/CircuitWeave.HWIR/HwSequentialIntentReader.cs) и [preflight](../../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs) проверяют соответствие дизайну. Запретить вывод intent из проверяемого результата. При отсутствии intent оставить protocol unavailable, при противоречии отклонить соответствующий экспорт.

В [PublicationContracts](../../../src/CircuitWeave.Visualization.Publishing/PublicationContracts.cs) проверить семантику WithPinnedChannelIntent. Если она требует независимого источника, выделить typed local binding и общий валидатор без повышения статуса. Сохранить Graph v2 и отдельный bounded sidecar. Передать Studio artifact IDs, SHA исходных байтов, domain-separated HWIR SHA, provenance и scope. Reader проверяет обе привязки и disclosure до отображения protocol. Неизвестный scope скрывает утверждение. Mapping, порты и handshake проверяются функционально. Независимый intent и внешнее IP → [PQ-13](../QualificationTrustPlan/05-physical.md). A1/A2 и ограничения ниже сохраняются.


<a id="a1"></a>
## A1 · Календарь

[Очередь, пункт 9](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Новая форма lowering может нарушить зависимости или занять один ресурс дважды.

**Исправление.** Core Orchestration строит календарь по зависимостям, latency, доступности портов и ограничениям ресурсов, проверяет границы до выделения структур.

**Критерий закрытия.** Сохранить календарь и заключение verifier для принятой формы. Для конфликта указать ресурс, цикл и причину отказа до A2.

### Текущее состояние A1

`FunctionalUnitReservation.Calendar` учитывает binding, lanes, порты и occupancy. `ModuloScheduling` классифицирует recurrence и resource bounds отдельно от исчерпания поиска и отказа фиксированной позиции. Новые сочетания требуют проверки legality на точном BIR и resource schema.

<a id="a2"></a>
## A2 · Поддерживаемое modulo lowering

[Очередь, пункт 9](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Mixed-use и overlap могут изменить порядок RAM effects между итерациями.

**Исправление.** Core сверяет календарь, verifier и materializer для одной allocation. Проверяет конфликтующие обращения, переходы через период и границы лимитов.

**Критерий закрытия.** Нужны воспроизводимый schedule и replay с теми же state/effects. При неподтверждённой legality отказаться до A3/V3.

### Текущее состояние A2

`ModuloScheduling`, `ScheduleCertificateVerifier` и RAM materializer используют ограниченный профиль. Exact replay связывает BIR, certificate, mapping и HWIR. Календарь проверяет зависимости, iteration distance и resource occupancy. II ограничен 1–1024, до 64 II в диапазоне и 100 000 попыток.

Mixed-use replay, граничные лимиты и общий overlap остаются открытыми. Core Architecture/Orchestration подтверждает legality новых feedback/control и initiation semantics через calendar, verifier и materializer. Elastic путь проверяется отдельно. Требуемые положительные и отказные replay сценарии — QA `NotRun`.

<a id="a3"></a>
## A3 · Core → Studio export

[Очередь, пункт 10](../RepaiePlanErrorsTask/README.md)

**Риск или наблюдаемый сбой.** Одинаковые имена сигналов в разных instances допускают ошибочную физическую привязку.

**Исправление.** Core export передаёт mapping и clock/reset по InstancePathId, protocol по ModuleId/ChannelNodeId и pins HWIR/intent/export. Studio проверяет целостность ссылок. Поставщик IP подтверждает digest и provenance.

**Критерий закрытия.** Для каждого endpoint есть однозначная связь, домен и протокол. Неполная provenance сохраняет ограничение на квалификацию внешнего IP.

### Текущее состояние A3

`HwirStudioHierarchyProjection.ProjectValidated` экспортирует Graph v2. Прямой Studio-путь `StudioWorkspaceLoader.OpenCoreAsync` → `StudioHierarchyValidator.Validate` проверяет pinned HWIR до показа и admission. Проверяются exact paths, edges и типизированные связи портов. В каждом из максимум 32 clock domains проверяются edge и optional `resetName`, прежде чем UI ограничит показ первыми восемью доменами. Для каждого register проверяются reset signal, kind и polarity. Лимиты — 4096 occurrences, 65 536 bindings/channels суммарно, глубина 128 и segment 1024 байта. Graph v1/v2 чтение сохраняется. Канальный control проверяется структурно. Доказательство stall semantics не заявляется.

Core Orchestration через `ProjectGraph` отклоняет связь внешнего экземпляра с нетипизированным родительским сигналом. Типизированная связь, требующая внешнего контракта, возвращает `ExternalContractUnavailable`. Export собран транзитивно в CLI Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags, 5911 предупреждений и 0 ошибок. Native/race — `NotRun`.

Расширение mapping остаётся `Proposed`. Core Architecture/Export должен передать версию, схему, лимиты, pins canonical HWIR/intent и export, mapping и clock/reset по `InstancePathId`, protocol по `ModuleId/ChannelNodeId`. Core `CanonicalHwirCodec` и `HardwareSemantics` остаются authoritative источниками canonical bytes и семантики. Studio Graph v2 reader production-connected и сверяет HWIR-bound projection. Текущий контракт не предоставляет отдельный external IP identity/digest и authority provenance для независимой проверки. Поставщик IP должен передать эти pins и authority provenance. Stall semantics и provenance остаются `EvidenceUnavailable` до согласованного расширения mapping и независимого решения.

Статическая сверка на 2026-12-22: Core `HwirStudioHierarchyProjection.ProjectValidated` и Studio `StudioHierarchyValidator.Validate` согласованы по exact ordered instance, binding и channel rows. Для внешних binding producer выдаёт `ExternalContractUnavailable`, reader проверяет это состояние и связанные signal/port facts. Channel export несёт valid/ready, clock domain и тип payload, однако текущая HWIR schema не декларирует explicit channel protocol. Loader выполняет валидацию до freeze графа, а UI показывает полученные clock/reset declarations в `ObjectInspectorPanel`. Отдельные external IP identity/digest и authority provenance остаются отсутствующим входом. Это статическая сверка, без runtime evidence и закрытия A3. Build не обновлялся; Native/Race `NotRun`.


2026-12-22 · Studio ReaderReady для отдельно закреплённого channel intent/v1. Прямой путь `StudioWorkspaceLoader.OpenCoreAsync` → `StudioChannelIntentPublication.CaptureAsync` захватывает `csharp-hls-channel-intent` и `csharp-hls-sequential-intent` из pinned inventory в `StudioWorkspaceSession` и неизменяемом Admission; ObjectInspector показывает `EvidenceUnavailable` до получения независимого source SHA. `StudioChannelIntentReader.Read` сверяет полный упорядоченный channel set sidecar с отдельно закреплённым sequential intent и canonical HWIR, включая clock/payload/valid/ready ports. Raw HWIR artifact SHA проверяется отдельно от domain-separated canonical prefix identity, source SHA передаётся независимым владельцем. Лимиты sidecar/intent 256 КиБ, JSON depth 8, 512 channels, 81 modules, identifier 1024 UTF-8 bytes. `HwirStudioHierarchyProjection.ProjectDeclaredChannels` подготовлен Core как detached producer; publisher ещё не активирован. До его активации writer сохраняет согласованный прежний режим без protocol disclosure. Graph v1/v2 читаются прежним reader. Implemented/ProductionConnected для Studio closed capture/read отказа, CrossProjectIntegrated Blocked, runtime evidence unavailable, Native/Race NotRun. BuildConfirmed для UIv2 SDK 11.0.101 Release x64 win-x64 без bridge flags — 154 предупреждения, 0 ошибок; финальная инкрементальная после row-count guard — 0 предупреждений, 0 ошибок (7.68 s). Тесты не запускались.
A3 structural preflight отклоняет многобитный valid или ready до admission через общий HWIR validator. Graph v2 не менялся. E Release net11.0 SDK 11.0.101, 301 предупреждение, 0 ошибок. Explicit protocol, mapping и external IP provenance открыты. [Передача A3](handoff-core-hb.md).

2026-12-22 · A3 channel intent kind parity. Core HwSequentialIntentPreflight теперь отклоняет Clock/Reset для valid, ready и payload и принимает только Data/Channel/Memory signal kinds, согласуясь со Studio ValidateChannel. E Release net11.0, SDK 11.0.101, --no-restore, 498 warnings, 0 errors, четыре project/assets. Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813 + локальная правка. Studio без изменений. Reader contract статически согласован, writer и live evidence ждут исходный BIR, canonical HWIR и независимо закреплённый intent. ProductionConnected для локального Core reader, CrossProjectIntegrated Blocked, Native/Race и тесты NotRun.

2026-12-22 · A2 folded lowering limit. RamWritebackHeaderFusion теперь использует общий предел BoundedHwirSemanticValidator в 2048 nodes+instances при расчёте бюджета двух latch edges. Folded search возвращает NodeBudgetRefused при превышении. Допустимые canonical bytes не изменились. Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813, O Release net11.0 SDK 11.0.101 --no-restore без bridge flags, 8 references/assets, 2645 warnings, 0 errors. Connected mixed-use/overlap replay остаётся NotRun.

2026-12-22 · A1 · отказ фиксированной позиции. `Calendar.TryReserve` conflict теперь сохраняет operation/resource/lane/periodic slot в `PlacementRefusal`; прямой `HardwareCompiler.Writeback` → `CreateCertificate` → `ScheduleEnabledModulo` → `RamWritebackScheduleRefusedException` отображает детали в существующем message CWHLS2003. При отказе verifier по dependence placement передаётся его reason. ReasonCode, bounds, certificate и folded report/schema не изменены. Core `7f0b8fb32ba6bf1fdfc74cd936b244be2147c8a8` + локальный A1; O Release net11.0, SDK 11.0.101, `--no-restore`, 8 production references/assets, 2956 warnings, 0 errors, 7.22 s. CLI call site проверен по коду. Сквозной connected BIR witness и A2 mixed-use/controlled overlap — `EvidenceUnavailable`; Native/Race `NotRun`.

### 2026-12-22 · A2 · отказ при отсутствующем resource ID

`ScheduleCertificateVerifier.VerifyEnabledModuloCycles` теперь возвращает отказ для null/пустого resource ID до обращения к словарю descriptors. Цикл ресурсов проверяет отмену. Вызов `VerifyProjection` выполняется до создания `VerifiedHeaderFusionPlacement` и materializer; корректные typed RAM pool ID и digest не меняются. Core `fbf80bef58be0f89535d5d7ac4d7686a569c6afa` с локальными правками P1/R1/V1/A2. O Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 8 production references/assets, 460 предупреждений и 0 ошибок. Mixed-use, folded и controlled-overlap exact witness остаются `EvidenceUnavailable`. Native/Race и tests `NotRun`.

### 2026-12-22 · A3 · declared channel identifier bounds

`ProjectDeclaredChannels` теперь проверяет до sidecar формирования все canonical HWIR module IDs и все имена портов в channel modules: каждое значение непустое и не превышает 1024 UTF-8 bytes, включая имена вне intent. Ограничение согласовано с Studio reader. Сборка E Release `net11.0`, SDK 11.0.101, `--no-restore`, без flags, 4 production projects/assets: 30 warnings, 0 errors. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` плюс A3 и параллельные правки. Существующий opt-in путь сохранён; live A3 заблокирован до получения exact production HWIR/BIR/snapshot и независимо закреплённого intent. Physical IP mapping согласуется отдельно. Тесты, дополнительные сборки и WinUI не запускались.

### 2026-12-22 · A2 · один ResourceId на backing pool

Периодический scheduler и независимый verifier отклоняют второй `ResourceId` для пары `(Kind, BackingId)` до lower bounds, digest и occupancy. Другой `Kind` для того же backing сохраняется как отдельный порт. Формат сертификата и лимиты не менялись. Прямой путь `RamWritebackSchedule.CreateCertificate` → `ScheduleEnabledModulo` и `VerifyProjection` → `VerifyEnabledModuloCycles` проверяет placement до `VerifiedHeaderFusionPlacement`, materializer и replay. Core `f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f` с локальными правками `ModuloScheduling.cs` и `ScheduleCertificateVerifier.cs`. O Release net11.0, SDK 11.0.101, `--no-restore`, без bridge flags, 8 production references/assets, 1498 предупреждений и 0 ошибок (2.08 s). Exact snapshot-bound mixed-use и controlled-overlap evidence недоступно. Native/Race и tests `NotRun`.

### 2026-12-22 · A3 · Studio consumer state

Studio `StudioChannelIntentReader.Read` requires an independently supplied SHA-256 for the exact sequential-intent bytes. The bounded reader validates the ordered channel set against the canonical HWIR, including clock, payload, valid and ready ports. `StudioWorkspaceLoader.OpenCoreAsync` captures both intent artifacts from admitted inventory into the immutable session/admission; `ObjectInspectorPanel` keeps protocol disclosure unavailable without the independent intent pin. Core's `ProjectDeclaredChannels` and `WithPinnedChannelIntent` prepare the opt-in pair, but no production caller activates that writer. The current local inputs lack an exact production channel-bearing HWIR/BIR/snapshot and independently pinned project intent, so live cross-project integration remains blocked. Independent intent/IP qualification remains in PQ-13.
