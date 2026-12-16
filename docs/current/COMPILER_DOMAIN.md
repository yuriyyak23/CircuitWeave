# Compiler domain · C# HLS

## Границы вызова

После проверки запроса и attestations CLI создаёт `HardwareCompiler` на одну пару request / snapshot. Вызывающая сторона владеет временем жизни managed scheduler. Для scalar используется `CompileAsync(source, binding, token)`. Для RAM доступен `Memory.ExtractBoundedRamAsync`. RAM, packed и explicit-clocked затем передают результат извлечения в `CompileAsync(ClockedCompilationRequest, token)`. Это API допускает получение кандидата без создания Studio publication. Ответственность за привязку входного clocked design к запросу лежит на вызывающем адаптере. Clocked stage повторно проверяет HWIR.

Для scheduled вызывающая сторона передаёт в `AnalyzeAsync` до 16 разрешённых roots одного snapshot и toolchain. Один граф можно передать в `Variants(...).CompileVariantsAsync` с набором до 64 запросов. Варианты имеют отдельные invocation. Равенство содержимого не переносит свидетельства запуска. Источником расписания служит один из трёх вариантов — переданный certificate, решатель или открываемая запись. Остановки на BIR и Architecture допускают отсутствие источника.

## Transaction FSM: временной контракт и граница BIR

После fail-closed проверки замороженного HWIR Core выводит `HwTransactionFsmInterface` и переносит его в `TransactionFsmTiming` на `ClockedCandidate`. Интерфейс содержит conservative minimum/maximum разрешённых фронтов, включая запуск и завершение, и имена clock/enable/completion портов. Публичная модель помечает длительность как `BoundedVariable`, запуск — `WhenIdleOnEnabledEdge`, завершение — `RegisteredValid`, а stall — `HoldUnlessReset`. Это bounds, не фиксированная latency или II; при enable=0 состояние удерживается, reset прерывает транзакцию и имеет приоритет.

CLI включает типизированное `transactionTiming` в compilation-v1 и transition provenance только для допущенного transaction-FSM кандидата; legacy `transactionCompletion` сохраняется как совместимое поле. Финализация результата требует согласованности профиля и timing, а HWIR digest/transition provenance закреплены артефактами результата. Статус результата остаётся `CandidateOnly`: publication и наличие RTL не означают admission, эквивалентность или независимую проверку. Host/Integration должны сверять typed contract с закреплёнными candidate HWIR и provenance; их production-consumer проверка остаётся отдельным пунктом [TEST_TODO](../TEST_TODO.md).

Общий typed BIR для обычного bounded-RAM и cyclic transaction-FSM ещё не достигнут. Текущий `TransactionFsmBir` строится из Roslyn `ControlFlowGraph`/`IMethodSymbol`, хранит `IOperation`, а `TransactionFsmMaterializer` принимает Roslyn symbols/operations. Поэтому FSM projection и materialization остаются frontend-specific; наличие FSM-specific BIR не подтверждает общий versioned BIR или parity memory effects/CFG с RAM. Следующий срез должен перенести обе стратегии на общие typed CFG, operations, value/memory effects и provenance, сохранив Roslyn как source adapter. До этого не заявлять единый semantic representation для RAM и FSM.

## Стадии и повторное использование

`--stop-after bir|architecture|schedule|hwir|rtl` требует `--schedule` с закреплённым SHA-256 и исключает `--result-format`. Для остановки на RTL нужен `--clocked-rtl CandidateOnly`. При `--compare-forwarding both` обе реализации используют переданный retained schedule, остановка возможна на HWIR или RTL. Host проверяет равенство ключа Schedule и различие архитектур. Порядок ключей в отчёте не задаёт линейную зависимость.

| Стадия | Непосредственные зависимости |
| --- | --- |
| Semantic | Входы, контракты roots, проекция, toolchain, policy |
| Bir | Semantic и идентичность BIR |
| Architecture | Bir, target, реализация, интерфейсы, ограничения и политика forwarding |
| Schedule | Bir, digest задачи, target, fixed II и назначения |
| Hwir | Architecture и Schedule, содержимое HWIR и latency |
| Rtl | Hwir, emitter context и содержимое RTL |
| Publication | Hwir и при наличии Rtl, request, evidence, inventory, policy |

Для сохранения проверенного расписания передают `--schedule-store` с существующим абсолютным путём к приватному каталогу отдельно от publication. Ключ для повторного открытия берётся из `stages.keys` отчёта остановки, поле `digest` элемента Schedule (step 3). SHA файла ограничений или сертификата для этого не подходит.

В новом вызове указывают тот же каталог, `--resume-schedule` с независимо сохранённым ключом и `--schedule` с закреплённым `circuitweave.schedule-constraints/v1` без сертификата. Опции CIRCT и сравнения в этом режиме исключены. Core заново допускает входы, строит задачу и сверяет зависимости. `FixedPipelinePlan.Build` проверяет сертификат и ограничения II=1. Отсутствующая, несовместимая или повреждённая запись приводит к отказу без запуска решателя. Сохранённый результат стадии может пережить отмену последующих стадий. Он не изменяет указатель на последнюю публикацию.

Каталог ограничен 1024 записями до 256 КиБ каждая. При исчерпании лимита требуется отдельный каталог или внешняя очистка при отсутствии пользователей. Кэш HWIR в открытом графе хранит до четырёх результатов и исключает RTL. Для межпроцессного повторного использования предусмотрено отдельное хранилище графа.

## Checkpoints компиляции

`--stage-store <absolute-private-directory>` сохраняет манифест с ключами и зависимостями пройденных стадий, сертификатом расписания и, при наличии, байтами HWIR и RTL. Записи создаются после Schedule, HWIR и RTL. Сохраняется до 1024 записей, не более 64 МиБ на запись и 1 ГиБ на каталог. После ошибки RTL отчёт содержит `checkpointSha256` последнего сохранившегося HWIR. После успешной остановки адрес указан в `checkpointSha256` отчёта стадии.

Для продолжения укажите `--stage-store`, `--resume-stage <checkpointSha256>` и закреплённые `circuitweave.schedule-constraints/v1` без сертификата. Передавайте SHA-256 из доверенного результата предыдущего запуска. SHA-256 покрывает всю запись `<sha>.cw-stage`. Core заново допускает входы, получает Semantic/BIR, готовит Architecture и проверяет сертификат расписания, зависимости и HWIR. Повторный вызов минует решатель и при наличии совместимого HWIR минует материализацию. RTL из checkpoint используется при совпадении ключа с текущими pins emitter. При изменении emitter вызывается текущий backend.

Для Host exporter и importer включите EnableStageCheckpoints в профиле producer. Host возвращает адрес и bytes в наблюдении стадии. Для продолжения передайте их как CSharpHlsScheduledInput.ResumeCheckpoint вместе с закреплёнными constraints без сертификата. Для наблюдения укажите остановку на Schedule, HWIR или RTL. Для публикации передайте checkpoint с сертификатом, оставьте StopAfter пустым и используйте RunAsync с новым approval. SHA-256 входит в digest approval. Host проверяет закреплённый артефакт constraints и сверяет параметры опубликованного retained schedule с одобренным вводом. Публикация остаётся CandidateOnly.

Новые записи содержат допущенные semantic projections, BIR scheduling projections и исходные HWIR-кандидаты. Запись Architecture и последующие содержат подготовленный дизайн, allocation, проблему расписания и интерфейсы. При повторном открытии сверяются snapshot, toolchain, roots и bindings, затем данные восстанавливаются без вызова Roslyn projection и без повторной композиции Architecture, если она сохранена. Проверка входного envelope, разрешение companion roots и валидация HWIR выполняются и при resume. Кодек сохраняет порядок портов и узлов. Ранняя остановка на BIR или Architecture доступна с --stage-store. Для продолжения раннего checkpoint до Schedule или дальше передайте закреплённый retained certificate либо явно укажите --schedule-circt и constraints. В старых записях Schedule/HWIR/RTL ранние стадии по-прежнему вычисляются при открытии. Checkpoint не переносит approval, свидетельства запуска, независимую проверку или публикацию.

## HardwareBridge

Владелец workspace предоставляет приватный каталог и отдельный ключ authority длиной 32 байта. `PinProject(projectId, run)` требует активную аренду. Повторное закрепление той же пары идемпотентно. Для снятия закрепления `UnpinProject` сверяет project id, snapshot и capture. `CollectUnleasedCaptures` сохраняет активные и закреплённые captures. `Reopen` создаёт новый run без Csc evidence. Замена через ReplaceProjectPin сверяет старую пару snapshot/capture и активную аренду новой пары под одним lock. Снятие закрепления не освобождает использованный run id. Лимиты составляют 4096 project pins, 4096 blobs и 65536 использованных run id. Автоматической ротации authority нет. Восстановление всей доверенной директории из старой копии требует внешней защиты от отката.

`ExportSnapshotAddressed` передаёт callback точное значение snapshot и его digest. В Core передаются небольшой envelope, исходный request pin и абсолютный путь `--snapshot-input`. Reader проверяет graph digest, границы значения и полный request pin, затем выполняет обычный admission. Десериализация и проверка содержимого графа повторяются. Host передаёт snapshot и envelope через read-only guest input. Для wrapped transition, слишком крупного контекста и runtime profile с UseSnapshotAddressedTransport=false используется portable запрос.

Статус компиляции приведён в [STATUS](STATUS.md). Непроверенные сценарии перечислены в [TEST_TODO](../TEST_TODO.md), T14–T18.
