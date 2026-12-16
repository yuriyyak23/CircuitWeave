# Очередь проверок CircuitWeave, HardwareBridge и Studio

Проверки и исправления регрессий ведёт отдельный агент. Очередь сформирована 16.12.2026 из [функционального TODO](TODO.md) и [плана M1–M5](roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md). Для новых изменений все пункты ниже имеют статус NotRun. Прежние результаты относятся только к их исходным ревизиям и входам.

| ID | Проверка | Условие принятия |
|---|---|---|
| T01 · CW-AUD-37/50, F02c | Разные экземпляры с одинаковым полем, вложенные getter/setter и helper, используемый и неиспользуемый object formal | Версии независимы для доказанно разных путей. Возможный alias и выход ссылки за границы контракта вызывают отказ. |
| T02 · CW-AUD-53 | Ранний возврат, несколько вложенных ветвей с разными записями, результат после последней записи, удержание полей | Один и тот же путь выбирает scalar return и все регистры. Сопоставить C#, BIR, HWIR и RTL на reset, enable и hold. Неполные выходы и неподдержанные CFG отклоняются. |
| T03 · CW-AUD-49/51/55 | HB writer → Core → Studio → Host для v1/v2/v3 | Проверить shared и individual reset, null/отсутствие полей, receiverDomain, CLR type, returnPort, generic arity, повторные ключи и несовместимые версии. |
| T04 · CW-AUD-38/39, DEV-06/07 | Один snapshot, два roots, новый запуск, конкурирующие lease, release, byte budget и отмена | Смена root сохраняет snapshot, меняет request. Устаревший lease отклоняется. Проверить PID и время создания, response, источники, metadata, analyzers и зависимости, configs, additional/embedded files, параметры, generated outputs. Неполное наблюдение сохраняет DiagnosticOnly. |
| T05 · CW-AUD-40/41/42 | Terminal latency и multi-output, включая Clocked/packed/RAM/scheduled результаты | Сверить SHA реальных retained bytes с внешним pin, stdout, provenance и request. Покрыть 1 и 64 стадии, неверный II, latency, отсутствующий provenance, повреждённые assignments, RAM image и порты. Подтвердить прежний null/отсутствующий SHA у clocked и packed. |
| T06 · F06, F11, RF6-F03 | Cancellation, Receipt, policy, Catalog и explicit Prototype | Сверить manifest, toolchain, policy, root ID, HWIR, RTL и evidence. Подмена процесса или receipt блокирует запуск. Сохранить последнюю принятую версию при ошибке публикации или отмене. |
| T07 · CW-AUD-32/33 | Свежий unchanged stateful C# project до UIv2 | Один комплект run/request/snapshot pins, точный символ, BIR, расписание при наличии, HWIR, RTL и загруженный design. Зафиксировать границы CandidateOnly и независимой проверки. |
| T08 · CW-AUD-25/28/44/47 | Legality, ROM, RAM, loop-carried dependencies, forwarding | Сопоставить interpreter, event projector и materializer, проверить отсутствие мутаций ROM, bounds, alias, read-during-write, stage-valid, reset, II и конфликт ресурсов. |
| T09 · F12, CW-AUD-52, S06–S08 | Отмена, cleanup, Yosys timeout, simulation/waveform, OpenROAD | Зафиксировать owner, timeout, design identity, runtime closure и отдельные результаты каждой стадии. |
| T10 · RF6-F04, CW-INT-01/06, CW-AUD-45/60 | Незакрытые сборочные, checkout и hosted regressions из основного TODO | Указать точный ref, ОС, исходную диагностику, состояние индекса и ссылку на результат каждого job. Старый отказ не переносить автоматически на новое дерево. |
| T11 · DEV-14–18 | Иерархия, инвалидация кэша, stall/flush и выбор варианта | При смене цели или ограничений исключить повторное использование несовместимых артефактов. Сохранить порядок транзакций и единственность commit. |

## Журнал передачи

- T04, T05, T06 · Core 2e32b03e, HB 93ffb208 · заняты для проверки async compile, publication и конкурентного отзыва lease.

После проверки добавить строку с ID, ревизиями и локальными изменениями, входными SHA, способом запуска, результатом, путём к первичным данным и незакрытым риском. Passed относится к указанному запуску. IndependentlyVerified требует независимого источника подтверждения. При Blocked указывать препятствие и стадию.

- T04 · Core 0bef0bf7 + локальные изменения · Частично проверено. Roslyn emit в памяти, tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CompilationReuseChecks.cs (SHA-256 dfb1a28e1ffa58fc293ab0931e2b6ec684596092aeb0d0aade2897b7a5353b4a). Прошли восемь вызовов Compile с одним набором входов, два метода, изоляция другого набора, отмена до и после заполнения кеша. Отдельно проверить Csc v2, граф ProjectReference, отмену ожидающего и повтор после отказа владельца. HB lease не проверялся.
- T05/T06 · Core ce68f08 + локальные изменения · Частично проверено. Roslyn emit в памяти и вызов tests/CircuitWeave.CWINT05.Cli/CompileServiceChecks.cs → Run (SHA-256 871a28d9702cf4438b13dba5c198ec63a74c3fa39bf777db1828ebb0b27a219a). Два выхода, reset/enable, задержки 1/3/64, отказ 65, отмена до чтения запроса прошли. Сохранение manifest при отмене в процессе публикации и CIRCT не проверялись.

- AD-01 / T06 · Core 50f791b5 + локальные изменения. Roslyn emit и CompileServiceChecks.Run (SHA-256 540368cbe6f208dd013906f3f208bd7940b32c8e7101c87de6d3fe17645aa732) прошли. Проверены корректная кандидатная публикация, отказы при подмене companion SHA и HWIR SHA дополнительного root и сохранение байтов manifest. Live cancellation, SDK и UIv2 остаются открыты.

## Actual8080 ADC

- Воспроизвести на неизменённом `emu8080.Core/Ops.cs` путь ADC от свежего capture до canonical HWIR, RTL и принятой публикации в Studio UIv2. Закрепить точные pins проекта, запроса и артефактов. Включить ветви с carry и без carry, обновление флагов и счётчика команд, возвращаемый байт и чтение таблицы parity.
- Проверить автоматический layout для типа с неиспользуемым нескалярным полем и отказ при обращении метода к такому полю.
- После подключения общего сервиса к Host проверить одинаковую admission→compile→publish цепочку, версию `CompilationResult`, передачу отмены до scheduler/publisher и сохранение последней принятой публикации при отмене или отказе.
- Проверить параллельные вызовы `Compile` с разными roots, что ни один вызов не меняет display root/состояние другого, и повторное использование одной компиляции HardwareBridge для нескольких roots.
- CWHLS1017: поручить отдельному агенту штатное подписанное наблюдение генераторов на Linux с зафиксированными входными pins; проверить admission, подпись, наблюдаемые выходы и отказ при недействительном/отсутствующем подписанном входе. Запуск заблокирован отсутствием Linux host и подписанного входа в текущем окружении.
- Studio UIv2: отдельный текущеревизионный сквозной replay при наличии результата ADC; проверить загрузку и принятие именно опубликованных HWIR/RTL и точные artifact pins. Результат пока NotRun.


- AD-06 · HB 11c1088d + локальные изменения. Release/Dispose отзывает lease немедленно; retained bytes остаются, пока CreateRequest использует snapshot. Roslyn emit 10 syntax trees, 444416 bytes прошёл. Concurrent replay и SDK build NotRun.
- AD-01/04 · Core 50f791b5 + локальные изменения. CompilationResult/v1 scheduledArchitecture содержит per-root inputs/outputs, timing, resources, problemDigest и certificate assignments. Core 887167e8 + локальные изменения. Roslyn emit CLI прошёл. CompileServiceChecks отклонил ссылку RTL на HWIR с совпадающим SHA и подтвердил сохранение manifest. Сквозная scheduled-публикация и reader Studio NotRun.
