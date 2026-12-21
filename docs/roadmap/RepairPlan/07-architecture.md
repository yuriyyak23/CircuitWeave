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

`HwirStudioHierarchyProjection.ProjectValidated` экспортирует Graph v2, а `StudioHierarchyValidator.Validate` проверяет pinned HWIR при обычном Open и admission новых артефактов. Сверяются exact paths, связи, типы, Clock/Reset, управляющие сигналы каналов и ширина портов. Лимиты — 4096 occurrences, 65 536 bindings/channels суммарно, глубина 128 и segment 1024 байта. Graph v1/v2 чтение сохраняется.

Core Orchestration через `ProjectGraph` отклоняет связь внешнего экземпляра с нетипизированным родительским сигналом. Типизированная связь, требующая внешнего контракта, возвращает `ExternalContractUnavailable`. Export собран транзитивно в CLI Release net11.0, SDK 11.0.101, `--no-restore` без bridge flags, 5911 предупреждений и 0 ошибок. Native/race — `NotRun`.

Расширение mapping остаётся `Proposed`. Core Architecture/Export должен передать версию, схему, лимиты, pins canonical HWIR/intent и export, mapping и clock/reset по `InstancePathId`, protocol по `ModuleId/ChannelNodeId`. Studio reader для Graph v2 уже production-connected. Для внешнего IP поставщик предоставляет identity/digests и authority provenance. Stall semantics и provenance остаются `EvidenceUnavailable`.
