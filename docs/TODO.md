# Действующий TODO Core / HardwareBridge / Studio
Обновлено 16.12.2026 по production-коду. Статусы отражают отдельно наличие механизма, подключение и подтверждённое исполнение.

## P0
| ID | Владелец | Реализованная часть | Следующий результат |
|---|---|---|---|
| CW-AUD-37/50 | Core | Полный PackedStateFieldBindingV1 key с receiver path вместо IFieldSymbol; PairStep читает и пишет отдельные Left/Right Cell.Word, включает helper, CFG joins, versions и typed return. Межпроектный replay сравнен с исполнением исходного C# и прошёл 50 HWIR vectors | Расширять модель за пределы явно закреплённых packed locations; доказуемый alias analysis для ссылочных объектов и dynamic receiver paths остаётся ограничением. См. [receipt](current/PACKED-INTEROP-2026-12-16.md) |
| CW-AUD-53 | Core | Typed scalar return вместе с state results, v3 returnPort и clocked output register. Исходный Pair.Step компилируется и исполняется как oracle для direct production CLI request, возвращаемое значение сверяется с v3 return port на 50 векторах | Расширить поддержанные return CFG за пределы проверенного if/else fixture и подтвердить unchanged stateful method на полном captured-host route. См. [receipt](current/PACKED-INTEROP-2026-12-16.md) |
| F02c | Core | Доказанно неиспользуемые object formals | Используемые object parameters с явной областью эффектов и alias |
| CW-AUD-51 | HB / Core / Studio | v1/v2/v3 decoder, request/result projection, receiverDomain и returnPort | Завершить совместимость Host orchestration и publication admission |
| CW-AUD-38 | HB / Core | Csc launch identity, immutable snapshot, request binding, OS observation с проверкой PID/creation и input pins | Один execution context для всех compiler inputs, metadata references, analyzer dependencies, generated outputs. Доказательство consumption остаётся NotEstablished |
| CW-AUD-40/41/42 | Core / Studio | Clocked/packed readers, retained schedule SHA, RAM/scheduled producer | Полные request/result/admission routes RAM и scheduled с чтением закреплённых artifact bytes |
| F06 | Core / Studio | Кандидатная публикация и отдельные receipts/pins | Общий versioned receipt с manifest/request/toolchain/policy/artifact pins |
| RF6-F03 | Core / Host | Проверка связанного isolation receipt и отказ CWHLS2010 при отсутствии | Штатное получение receipt и активация explicit Prototype через Host |
| CW-AUD-32/33 | Все | Отдельные исторические capture/semantic/loader результаты | Свежая единая цепочка unchanged stateful C# project до принятой UIv2 публикации |
| CW-AUD-45 | HB | 17 indexed cache entries удалены; текущий index не содержит TempEnv SDK/telemetry/cache files, .dotnet и .nuget ignored, probe source и исторические receipts сохранены | Повторно проверять index/ignore при последующем добавлении TempEnv fixtures. См. HardwareBridge STATUS R45 |

## P1
| ID | Владелец | Осталось |
|---|---|---|
| CW-AUD-47 | Core | Расширять общую legality с явной семантикой faults и effects. Interpreter/event projector/materializer уже используют общий допуск |
| CW-AUD-28/44 | Core | Общая Memory SSA, immutable storage proof, alias и динамические bounds. ROM execution и bounded RAM уже существуют |
| CW-AUD-25 | Core | Соединить scheduler с typed value/state/memory dependence graph и существующим multistage materializer |
| F11 | Core / Studio | Подтвердить Catalog admission direct packed/RAM. Design index и стабильный root ID уже публикуются |
| CW-AUD-39 | HB | Разделить capture adaptation, immutable snapshot, store, codec и request factory без дублирования |
| F12 | Studio | Декомпозиция StudioRoot, единое ownership, cancellation и cleanup для оставшихся маршрутов |
| CW-AUD-52 | Studio | Локализовать заявленный 20-секундный Yosys timeout по actual operation, revision и runtime config |
| S08 | Studio | Восстановить pinned OpenROAD runtime closure и подтвердить physical flow synthetic ALU8080 |
| S06–S07 | Studio | Simulation/waveform и независимая functional/temporal verification с точной design identity |

## Правила статусов
Implemented означает наличие кода. Integrated означает вызов из production entry point. Passed требует результата конкретного запуска с входами и ревизией. NotRun обозначает отсутствие такого запуска. Blocked требует указанного препятствия. IndependentlyVerified требует независимого evidence.

Исторические счётчики проверок и прежние ошибки сборки находятся в архиве. Их результаты не переносятся на новый метод или revision.

[Единый план](roadmap/unified-refactoring/README.md) · [Core STATUS](current/STATUS.md) · [Studio STATUS](../../CircuitWeave-Studio-main/docs/current/STATUS.md)
