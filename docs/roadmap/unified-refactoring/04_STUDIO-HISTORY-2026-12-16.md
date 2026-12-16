# План Studio и Host

По [Стратегии 3.0](STRATEGY_V3.md) потоки D и F используют единый CompilationResult. Host передаёт ограничения в Core, получает проверенное расписание и его SHA-256 вместе с HWIR. Catalog сохраняет root identity для всех профилей. Для source navigation различать подтверждённую связь с HWIR, координату сигнала RTL и функциональную эквивалентность. Отмена операции не заменяет последнюю принятую публикацию.

[Действующий план Studio](../../../../CircuitWeave-Studio-main/docs/roadmap/STUDIO_CORE_REFACTORING_ROADMAP.md) · [STATUS](../../../../CircuitWeave-Studio-main/docs/current/STATUS.md)

Приоритеты CW-AUD-51, CW-AUD-40/41/42, F06 и RF6-F03.
- Провести v3 receiverDomain/returnPort через Host и ordinary import.
- Распространить единый контракт публикации на clocked, packed, RAM и scheduled.
- Связать общий versioned receipt с manifest, request, toolchain, policy и artifact bytes.
- Получать isolation receipt штатным маршрутом explicit Prototype.
- Довести direct packed/RAM design index до immutable Catalog admission.
- Сохранять last-good result при отказе и отмене.

F12 продолжает operation ownership, cancellation/cleanup и декомпозицию StudioRoot. Native GUI и свежий stateful E2E требуют отдельного результата запуска. WinUI исключён из текущего scope.

## Сверка внешних рекомендаций на 16.12.2026

Studio checkout проверен на revision `253f4aeca67edbc10d5f5252f9665fb6b8e9fba9`. Оценка ограничена production `CircuitWeave.Studio.Integration` и связанными разрешёнными reader/catalog компонентами. Проект WinUI не проверялся.

| Направление | Подтверждённое состояние | Приоритет и следующий шаг |
|---|---|---|
| Packed v3, CW-AUD-51 | Request и diagnostic result readers понимают packed v3 с `receiverDomain`, mixed register controls и `returnPort`. Внешний result envelope остаётся packed candidate v1. | P0. Довести contract через Host ordinary import и связать точный source/root identity. Сохранять wire v1/v2. |
| Scheduled profile, CW-AUD-40/41/42 | Host передаёт retained schedule. WorkspaceLoadCoordinator вызывает CSharpHlsScheduledPublication.Bind для проверки запроса, provenance, manifest, индекса, HWIR и RTL. Catalog хранит latency и SHA расписания. | P0. Заменить раздельные адаптеры общим publication receipt. Диагностический reader сохраняет CanAdmitPublication=false. Исполнение NotRun. |
| RAM profile | Production request/result admission до immutable Catalog этим чтением не подтверждены. | P0. Согласовать RAM schema, pins initialization/ports и result artifact с Core producer и Catalog. |
| F06 общий receipt | Scalar receipt reader имеется. Transition reader сверяет ограниченный stdout/provenance pins, но `CanAdmitPublication` остаётся `false`. | P0. Ввести общий versioned receipt для request, manifest bytes, toolchain, policy и всех artifact bytes, затем подключить его к Catalog. |
| RF6-F03 Prototype | Bound isolation receipt требуется защитной проверкой. Обычная передача и валидация receipt через Host не подтверждены. | P0. Подключить штатное получение и проверку receipt до explicit Prototype admission. |
| F11 Catalog roots | Core PublishTransition формирует стабильный root ID и design index для direct packed/RAM. CompiledDesignCatalog читает индекс. | P1. Подтвердить привязку опубликованных root, HWIR и RTL по digest при загрузке и сохранение последней принятой версии при отказе или отмене. |
| F12 operations | Operation coordination и lifecycle компоненты существуют. Полное единое ownership/cancellation/cleanup покрытие маршрутов не подтверждено. | P1. Свести Host, ToolProviders и StudioRoot к единому owner с await, cancellation, cleanup и commit-last publication. |
| Единый workflow | Все профили не подтверждены в одном production flow открытия, выбора root, конфигурации, compilation и загрузки design. | P1. Свести профили к единому API и многокорневому Design Catalog. |
| Incremental compilation | Повторное использование snapshot по неизменным inputs и invalidation по изменённому root/profile/target в Studio не подтверждены. | P1. Возобновлять compilation с первого затронутого этапа. |
| Physical and verification operations | Полный OpenROAD closure, Yosys timeout diagnosis, simulation/waveform и independent temporal verification не проверялись. | P2 и отдельная очередь verification. Сохранять точные design/run identities и cancellation. |

### Verification debt для отдельного агента

- Проверить совместимость request/result v1, v2 и v3, включая optional fields, duplicate/unknown fields и mixed reset/enable.
- Проверить schedule digest на цепочке retained bytes, Core provenance, Studio reader и Catalog.
- Проверить RAM image, ports, publication bytes и pinned artifact loading.
- Проверить cancellation, cleanup, timeout и last-good retention во всех Host operation routes.
- Проверить Prototype isolation receipt при корректном и mismatched process identity.
- Провести свежий non-WinUI workflow от захваченного C# request до immutable Catalog load.
- Проверить invalidation/reuse по source, root, profile, latency/II, constraints, target и RTL options.

Сборка Studio.Integration после изменения scheduled reader завершена без ошибок и предупреждений. Проверки T03, T05–T07 и T09 переданы в [общую очередь](../../TEST_TODO.md). Наличие reader или DTO само по себе не подтверждает production admission.
