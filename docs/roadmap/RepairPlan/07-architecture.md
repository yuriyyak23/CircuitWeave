# 07 · Ресурсы, расписание и mapping

<a id="a1"></a>
## A1 · Календарь

`FunctionalUnitReservation.Calendar` учитывает binding, lanes, порты и occupancy. `ModuloScheduling` классифицирует recurrence и resource bounds отдельно от исчерпания поиска и отказа фиксированной позиции. Новые сочетания требуют проверки legality на точном BIR и resource schema.

<a id="a2"></a>
## A2 · Поддерживаемое modulo lowering

`ModuloScheduling`, `ScheduleCertificateVerifier` и RAM materializer используют ограниченный профиль. Exact replay связывает BIR, certificate, mapping и HWIR. Календарь проверяет зависимости, iteration distance и resource occupancy. II ограничен 1–1024, до 64 II в диапазоне и 100 000 попыток.

Mixed-use replay, граничные лимиты и общий overlap остаются открытыми. Core Architecture/Orchestration подтверждает legality новых feedback/control и initiation semantics через calendar, verifier и materializer. Elastic путь проверяется отдельно. Требуемые положительные и отказные replay сценарии — QA `NotRun`.

<a id="a3"></a>
## A3 · Core → Studio export

`HwirStudioHierarchyProjection.ProjectValidated` экспортирует Graph v2. Прямой Studio-путь `StudioWorkspaceLoader.OpenCoreAsync` → `StudioHierarchyValidator.Validate` проверяет pinned HWIR до показа и admission. Проверяются exact paths, edges и типизированные связи портов. В каждом из максимум 32 clock domains проверяются edge и optional `resetName`, прежде чем UI ограничит показ первыми восемью доменами. Для каждого register проверяются reset signal, kind и polarity. Лимиты — 4096 occurrences, 65 536 bindings/channels суммарно, глубина 128 и segment 1024 байта. Graph v1/v2 чтение сохраняется. Канальный control проверяется структурно. Доказательство stall semantics не заявляется.

Core Orchestration через `ProjectGraph` отклоняет связь внешнего экземпляра с нетипизированным родительским сигналом. Типизированная связь, требующая внешнего контракта, возвращает `ExternalContractUnavailable`. Export собран транзитивно в CLI Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags, 5911 предупреждений и 0 ошибок. Native/race — `NotRun`.

Расширение mapping остаётся `Proposed`. Core Architecture/Export должен передать версию, схему, лимиты, pins canonical HWIR/intent и export, mapping и clock/reset по `InstancePathId`, protocol по `ModuleId/ChannelNodeId`. Core `CanonicalHwirCodec` и `HardwareSemantics` остаются authoritative источниками canonical bytes и семантики. Studio Graph v2 reader production-connected и сверяет HWIR-bound projection. Текущий контракт не предоставляет отдельный external IP identity/digest и authority provenance для независимой проверки. Поставщик IP должен передать эти pins и authority provenance. Stall semantics и provenance остаются `EvidenceUnavailable` до согласованного расширения mapping и независимого решения.
