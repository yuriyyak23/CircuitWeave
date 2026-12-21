# 07 · Ресурсы, расписание и mapping

<a id="a1"></a>
## A1 · Календарь

Core учитывает binding, lanes, порты и occupancy в `FunctionalUnitReservation.Calendar`. Новые комбинации требуют проверки legality на точном BIR и resource schema. Бюджет поиска и превышение инвентаризации различаются с невозможностью расписания.

<a id="a2"></a>
## A2 · Поддерживаемое modulo lowering

`ModuloScheduling`, `ScheduleCertificateVerifier` и RAM materializer используют ограниченный профиль. Exact replay связывает BIR, certificate, mapping и HWIR. Календарь проверяет зависимости, iteration distance и resource occupancy. Диапазон поиска II — 1–1024, до 64 II в диапазоне и 100 000 попыток. Для расширения требуются доказанные feedback/control и initiation semantics; elastic путь проверяется отдельно. Mixed-use replay, граничные лимиты и общий overlap остаются открытыми.

<a id="a3"></a>
## A3 · Core → Studio export

`HwirStudioHierarchyProjection.ProjectValidated` и `StudioHierarchyValidator` связаны Graph v2. Сверяются exact paths, связи, типы, Clock/Reset, управляющие сигналы каналов и ширина портов по pinned HWIR. Пределы — 4096 occurrences, 65 536 bindings/channels суммарно, глубина 128, segment 1024 байта. Обычный Open и admission новых артефактов используют эту проверку.

Для следующей версии Core нужны cross-instance physical mapping и явная связь canonical HWIR и intent по `ModuleId/ChannelNodeId`, развёрнутая по `InstancePathId`. `HwSequentialIntentPreflight` предоставляет структурную декларацию. Протокольное поведение при stall и provenance внешнего IP требуют независимых свидетельств. Согласовать bounded reader до активации writer и сохранить чтение Graph v1/v2. [Граф](README.md) · [QA](../../TEST_TODO.md).

Studio продолжает использовать `StudioHierarchyValidator.Validate` при проверке pinned HWIR из `CSharpHlsProducerHost`. Вызов проверен статически для Graph v2. Расширение mapping и protocol ожидает схему Core с лимитами и pins. Независимые свидетельства stall и IP остаются открытыми.

Core `ProjectGraph` вызывает `ProjectValidated`, который отклоняет соединение внешнего экземпляра с нетипизированным родительским сигналом. Для типизированного сигнала сохраняется `ExternalContractUnavailable`. CLI Release net11.0 без bridge flags, `--no-restore`, SDK 11.0.101 собрал Export транзитивно, 5911 предупреждений и 0 ошибок. Native/race и provenance внешнего IP остаются `NotRun` и `EvidenceUnavailable` соответственно.

Свежий handoff Core/HB сохраняет A3 `Proposed` для расширения. Studio `StudioWorkspaceLoader.OpenCoreAsync` и `CSharpHlsProducerHost` используют `StudioHierarchyValidator.Validate` для Graph v2. Для нового reader Core Architecture/Export должны передать версию, схему, лимиты и правила отказа, pins canonical HWIR/intent и export, mapping и clock/reset по `InstancePathId`, protocol по `ModuleId/ChannelNodeId`. Для внешнего IP поставщик предоставляет независимые identity/digests и authority provenance. Поведение при stall ожидает независимых свидетельств. SEM2 сохраняет проверку snapshot/provenance; QA synthetic codec не подтверждает архивный replay v2/v3 с историческими source/metadata pins.
