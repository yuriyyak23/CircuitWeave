# Compiler domain · C# HLS

## Границы вызова

После проверки запроса и attestations CLI создаёт `HardwareCompiler` на одну пару request / snapshot. Вызывающая сторона владеет временем жизни managed scheduler. Для scalar используется `CompileAsync(source, binding, token)`. Для RAM доступен `Memory.ExtractBoundedRamAsync`. RAM, packed и explicit-clocked затем передают результат извлечения в `CompileAsync(ClockedCompilationRequest, token)`. Это API допускает получение кандидата без создания Studio publication. Ответственность за привязку входного clocked design к запросу лежит на вызывающем адаптере. Clocked stage повторно проверяет HWIR.

Для scheduled вызывающая сторона передаёт в `AnalyzeAsync` до 16 разрешённых roots одного snapshot и toolchain. Один граф можно передать в `Variants(...).CompileVariantsAsync` с набором до 64 запросов. Варианты имеют отдельные invocation. Равенство содержимого не переносит свидетельства запуска. Источником расписания служит один из трёх вариантов — переданный certificate, решатель или открываемая запись. Остановки на BIR и Architecture допускают отсутствие источника.

## Transaction FSM: временной контракт и граница BIR

После fail-closed проверки замороженного HWIR Core выводит `HwTransactionFsmInterface` и переносит его в `TransactionFsmTiming` на `ClockedCandidate`. Интерфейс содержит conservative minimum/maximum разрешённых фронтов, включая запуск и завершение, и имена clock/enable/completion портов. Публичная модель помечает длительность как `BoundedVariable`, запуск — `WhenIdleOnEnabledEdge`, завершение — `RegisteredValid`, а stall — `HoldUnlessReset`. Это bounds, не фиксированная latency или II; при enable=0 состояние удерживается, reset прерывает транзакцию и имеет приоритет.

CLI включает типизированное `transactionTiming` в compilation-v1 и transition provenance только для допущенного transaction-FSM кандидата; legacy `transactionCompletion` сохраняется как совместимое поле. Финализация результата требует согласованности профиля и timing, а HWIR digest/transition provenance закреплены артефактами результата. Статус результата остаётся `CandidateOnly`: publication и наличие RTL не означают admission, эквивалентность или независимую проверку. Host разрешает FSM output только для одобренного bounded-RAM запроса и сверяет timing и порты с закреплённым candidate HWIR. Integration сопоставляет типизированные поля stdout и закреплённого provenance, а также SHA-256 RAM companion. Диагностический результат возвращает TransactionCompletion, поле LatencyCycles для FSM отсутствует. Проверка исполнения остаётся отдельным пунктом [TEST_TODO](../TEST_TODO.md).

Ограниченный cyclic RAM/FSM теперь проецируется в существующий BehavioralFunctionBoundary. TransactionBoundaryProjector переводит Roslyn CFG, scalar operations и переходы. TransactionBoundaryMemoryProjection переносит per-region эффекты, версии и Memory Phi по фактическим предшественникам. Обе RAM ветви используют общие типы границы. TransactionFsmMaterializer принимает typed boundary и параметры реализации без Roslyn symbols или IOperation. TransactionFsmBir остаётся внутренним Roslyn adapter для исходного CFG и доказательства ограниченного цикла. Общий внешний versioned BIR и расширение на другие формы циклов остаются задачами плана.

## Стадии и повторное использование

`--stop-after bir|architecture|hwir` для bounded RAM/Transaction FSM требует `--stage-store` и проходит общий memory DAG; `schedule|rtl` остаются scheduled-input режимом с закреплённым расписанием и прежними требованиями. Memory stage-only ответы имеют `CandidateOnly`, invocation/request/snapshot identities и отдельный checkpoint SHA каждой достигнутой стадии. RAM/FSM publication preview в Host сейчас остаётся BIR-only resume; продолжение с Architecture/HWIR и публикация из такого resume ещё не подключены.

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

`--stage-store <absolute-private-directory>` для scheduled compilation сохраняет расписание и, при наличии, HWIR/RTL; для bounded RAM/FSM добавляет отдельные SHA-addressed entries Semantic, typed BIR, Architecture и HWIR. Memory записи сохраняются по завершении стадии и связываются явными dependency keys. Store сохраняет до 1024 записей, не более 64 МиБ на запись и 1 ГиБ на каталог. Отчёт stage-only возвращает SHA terminal checkpoint, а memory stage result дополнительно даёт адреса достигнутых BIR/Architecture checkpoints.

Scheduled resume по-прежнему требует `--stage-store`, `--resume-stage` и закреплённые constraints. Для RAM/FSM `--resume-stage` принимает BIR, Architecture или HWIR checkpoint SHA из предыдущего результата и повторно допускает текущий request, snapshot и memory inputs. Открываются связанные DAG entries с проверкой ключей и зависимостей. На BIR stop Core лишь сохраняет typed BIR; HWIR writer и materializer не вызываются. Architecture checkpoint фиксирует выбранную существующую RAM/FSM strategy и ссылку на BIR, без HWIR bytes. Продолжение до HWIR материализует только после Architecture. Если HWIR checkpoint уже существует, Core заново открывает и валидирует сохранённый HWIR, не вызывает materializer. Legacy memory BIR v1 читается через совместимый decoder; новые checkpoints записывают текущий typed BIR envelope.

Для Host exporter и importer включите EnableStageCheckpoints в профиле producer. Host возвращает адрес и bytes в наблюдении стадии. Для продолжения передайте их как CSharpHlsScheduledInput.ResumeCheckpoint вместе с закреплёнными constraints без сертификата. Для наблюдения укажите остановку на Schedule, HWIR или RTL. Для публикации передайте checkpoint с сертификатом, оставьте StopAfter пустым и используйте RunAsync с новым approval. SHA-256 входит в digest approval. Host проверяет закреплённый артефакт constraints и сверяет параметры опубликованного retained schedule с одобренным вводом. Публикация остаётся CandidateOnly.

Новые записи содержат допущенные semantic projections, BIR scheduling projections и исходные HWIR-кандидаты. Запись Architecture и последующие содержат подготовленный дизайн, allocation, проблему расписания и интерфейсы. При повторном открытии сверяются snapshot, toolchain, roots и bindings, затем данные восстанавливаются без вызова Roslyn projection и без повторной композиции Architecture, если она сохранена. Проверка входного envelope, разрешение companion roots и валидация HWIR выполняются и при resume. Кодек сохраняет порядок портов и узлов. Ранняя остановка на BIR или Architecture доступна с --stage-store. Для продолжения раннего checkpoint до Schedule или дальше передайте закреплённый retained certificate либо явно укажите --schedule-circt и constraints. В старых записях Schedule/HWIR/RTL ранние стадии по-прежнему вычисляются при открытии. Checkpoint не переносит approval, свидетельства запуска, независимую проверку или публикацию.

## HardwareBridge

Владелец workspace предоставляет приватный каталог и отдельный ключ authority длиной 32 байта. `PinProject(projectId, run)` требует активную аренду. Повторное закрепление той же пары идемпотентно. Для снятия закрепления `UnpinProject` сверяет project id, snapshot и capture. `CollectUnleasedCaptures` сохраняет активные и закреплённые captures. `Reopen` создаёт новый run без Csc evidence. Замена через ReplaceProjectPin сверяет старую пару snapshot/capture и активную аренду новой пары под одним lock. Снятие закрепления не освобождает использованный run id. Лимиты составляют 4096 project pins, 4096 blobs и 65536 использованных run id. Автоматической ротации authority нет. Восстановление всей доверенной директории из старой копии требует внешней защиты от отката.

`ExportSnapshotAddressed` передаёт callback точное значение snapshot и его digest. В Core передаются небольшой envelope, исходный request pin и абсолютный путь `--snapshot-input`. Reader проверяет graph digest, границы значения и полный request pin, затем выполняет обычный admission. Десериализация и проверка содержимого графа повторяются. Host передаёт snapshot и envelope через read-only guest input. Для wrapped transition, слишком крупного контекста и runtime profile с UseSnapshotAddressedTransport=false используется portable запрос.

Статус компиляции приведён в [STATUS](STATUS.md). Непроверенные сценарии перечислены в [TEST_TODO](../TEST_TODO.md), T14–T18.

## RAM/FSM BIR persistence status
### Core API и Host lifecycle

Core предоставляет `HardwareCompiler.CompileMemoryBirAsync(HardwareMemoryBirRequest, CompilerStageStore, resumeSha256, token, stopAfter)`. Для bounded RAM и CandidateOnly Transaction FSM extraction создаёт typed BIR checkpoint без предварительной materialization. Отдельные content-addressed entries сохраняют BIR, Architecture strategy и валидированный HWIR; их stage keys и dependency graph проверяются при повторном открытии. Architecture выбирает одну из существующих bounded-RAM/FSM реализаций и содержит только strategy плюс BIR address. BIR-only stop не вызывает HWIR materializer/writer. Resume до Architecture открывает BIR без повторной frontend projection, а resume до HWIR открывает уже сохранённые HWIR bytes, повторяет текущую fail-closed validation и не rematerializes. Decoder продолжает принимать legacy BIR v1; новые записи используют typed envelope текущей схемы. Stage keys пока отражают текущие request/snapshot/toolchain/memory inputs и выбранную implementation strategy; это не общий multi-variant synthesis API.

Host exporter/importer пока поддерживает только RAM/FSM BIR checkpoint: PrepareAsync с `CSharpHlsMemoryBirInput(StopAfterBir: true)`, затем RunStageAsync экспортирует checkpoint SHA/bytes. Host resume пока ограничен BIR checkpoint. Дальнейшее продолжение до Architecture/HWIR и CandidateOnly publication через Host после resume остаётся долгом; CLI/Core умеет отдельные Architecture/HWIR остановки, но это не означает подключённый Host lifecycle.


