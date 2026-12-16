# Compiler domain · C# HLS

## Границы вызова

После проверки запроса и attestations CLI создаёт `HardwareCompiler` на одну пару request / snapshot. Вызывающая сторона владеет временем жизни managed scheduler. Для scalar используется `CompileAsync(source, binding, token)`. Для RAM доступен `Memory.ExtractBoundedRamAsync`. RAM, packed и explicit-clocked затем передают результат извлечения в `CompileAsync(ClockedCompilationRequest, token)`. Это API допускает получение кандидата без создания Studio publication. Ответственность за привязку входного clocked design к запросу лежит на вызывающем адаптере. Clocked stage повторно проверяет HWIR.

Для scheduled вызывающая сторона передаёт в `AnalyzeAsync` до 16 разрешённых roots одного snapshot и toolchain. Один граф можно передать в `Variants(...).CompileVariantsAsync` с набором до 64 запросов. Варианты имеют отдельные invocation. Равенство содержимого не переносит свидетельства запуска. Источником расписания служит один из трёх вариантов — переданный certificate, решатель или открываемая запись. Остановки на BIR и Architecture допускают отсутствие источника.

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

Каталог ограничен 1024 записями до 256 КиБ каждая. При исчерпании лимита требуется отдельный каталог или внешняя очистка при отсутствии пользователей. Произвольные стадии между процессами не восстанавливаются. Кэш HWIR живёт только в открытом графе, хранит до четырёх результатов и исключает RTL.

## HardwareBridge

Владелец workspace предоставляет приватный каталог и отдельный ключ authority длиной 32 байта. `PinProject(projectId, run)` требует активную аренду. Повторное закрепление той же пары идемпотентно. Для снятия закрепления `UnpinProject` сверяет project id, snapshot и capture. `CollectUnleasedCaptures` сохраняет активные и закреплённые captures. `Reopen` создаёт новый run без Csc evidence. Снятие закрепления не освобождает использованный run id. Лимиты составляют 4096 project pins, 4096 blobs и 65536 использованных run id. Автоматической ротации authority нет. Восстановление всей доверенной директории из старой копии требует внешней защиты от отката.

`ExportSnapshotAddressed` передаёт callback точное значение snapshot и его digest. В Core передаются небольшой envelope, исходный request pin и абсолютный путь `--snapshot-input`. Reader проверяет graph digest, границы значения и полный request pin, затем выполняет обычный admission. Десериализация и проверка содержимого графа повторяются. Portable export сохраняется, в том числе для внешнего transition envelope.

Статус компиляции приведён в [STATUS](STATUS.md). Непроверенные сценарии перечислены в [TEST_TODO](../TEST_TODO.md), T14–T18.