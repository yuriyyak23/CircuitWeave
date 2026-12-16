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

- T01 · Core 37caf353 · занято для сверки порядка эффектов на границе helper.

Исходный Core — `2e32b03e`. Повторная проверка проведена на Core `26c5c4ee` с локальными изменениями; HEAD после этого движется. HB проверялся на `93ffb208` с локальными изменениями.

После проверки добавить строку с ID, ревизиями и локальными изменениями, входными SHA, способом запуска, результатом, путём к первичным данным и незакрытым риском. Passed относится к указанному запуску. IndependentlyVerified требует независимого источника подтверждения. При Blocked указывать препятствие и стадию.

- T01 · Core `45d108d5`; повторная проверка `f19e15bd` + локальные изменения · in-process Roslyn .NET 11 emit: 78 frontend и 84 CLI с существующими Debug-зависимостями. `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/PackedHelperAliasChecks.cs`, SHA-256 `819A039D8801FB8644C8A8C54CE215957DB3446632DB8B144ADE92E40A093350`, Run — PASS. Проверены static void helper с двумя формальными class параметрами одного state и скалярным параметром с именованными аргументами через локальный alias, read-after-write в executable SSA, отказ для разных объектов и переназначения, авто layout 64 бита, валидированный clocked HWIR с двумя записями. `CompilationReuseChecks` и `CompileServiceChecks` повторно PASS. RTL и общие межпроцедурные alias не проверены.

- T04/T05/T06 · Core `26c5c4ee` + локальные изменения · Roslyn emit в памяти на .NET 11: 78 frontend и 84 CLI с существующими Debug-зависимостями — PASS. `CompilationReuseChecks.Run` на прежнем SHA — PASS. `tests/CircuitWeave.CWINT05.Cli/CompileServiceChecks.cs`, SHA-256 `185A40ADFF2898439BA5D596811BD0CFB3ED4C84CB82398A22BFE1347A9A6590`, Run — PASS. Проверены отмена до чтения и malformed async input; публикация фикстуры с v1 `producerReceipt`; `atomicReceipt` v5 / `publicationEvidence` v3 pointer pins; index substitutions; отмена после подготовки и до commit manifest (старые байты не изменились); стадии 1/3/64 и отказ 65. Первичные результаты — указанные emit и checks; полный build и реальные backend сценарии остаются открыты.
- HB · `93ffb208` + локальные изменения · Roslyn .NET 11 emit production: 9 файлов и global usings; 4 теста и usings. `CoreHlsRequestTestHost --snapshot-store` — PASS. `Tests/CoreCSharpHlsRequestV2Tests.cs` SHA-256 `1A226D1AF53AB8E11633F94F526C140020088F476A71B8D44AF88DD29BAA67CC`; `Tests/CoreHlsRequestTestHost.cs` SHA-256 `8B8A77C38F639937A3CCF54B682CEA58A83377DE9BC89DF1DF075E44448BA35B`. Два одновременных Release читателя удерживали квоту до выхода обоих; повторный импорт старого lease отвергнут.

Незакрыто: `dotnet build`, реальный Csc, CIRCT/RTL, ADC, Studio, live cancellation isolation и гонка Dispose. На будущее отдельные проверки ADC/Studio: scalar v1 → Studio identity и артефакты; сохранённый handoff с legacy receipt и v1 `producerReceipt`; мутации pin; сохранение последней публикации при отказе.

- AD-01 / T06 · Core 50f791b5 + локальные изменения. Roslyn emit и CompileServiceChecks.Run (SHA-256 540368cbe6f208dd013906f3f208bd7940b32c8e7101c87de6d3fe17645aa732) прошли. Проверены корректная кандидатная публикация, отказы при подмене companion SHA и HWIR SHA дополнительного root и сохранение байтов manifest. Live cancellation, SDK и UIv2 остаются открыты.

## Actual8080 ADC

- Воспроизвести на неизменённом `emu8080.Core/Ops.cs` путь ADC от свежего capture до canonical HWIR, RTL и принятой публикации в Studio UIv2. Закрепить точные pins проекта, запроса и артефактов. Включить ветви с carry и без carry, обновление флагов и счётчика команд, возвращаемый байт и чтение таблицы parity.
- Проверить автоматический layout для типа с неиспользуемым нескалярным полем и отказ при обращении метода к такому полю.
- После подключения общего сервиса к Host проверить одинаковую admission→compile→publish цепочку, версию `CompilationResult`, передачу отмены до scheduler/publisher и сохранение последней принятой публикации при отмене или отказе.
- Проверить параллельные вызовы `Compile` с разными roots, что ни один вызов не меняет display root/состояние другого, и повторное использование одной компиляции HardwareBridge для нескольких roots.
- CWHLS1017: поручить отдельному агенту штатное подписанное наблюдение генераторов на Linux с зафиксированными входными pins; проверить admission, подпись, наблюдаемые выходы и отказ при недействительном/отсутствующем подписанном входе. Запуск заблокирован отсутствием Linux host и подписанного входа в текущем окружении.
- Studio UIv2: отдельный текущеревизионный сквозной replay при наличии результата ADC; проверить загрузку и принятие именно опубликованных HWIR/RTL и точные artifact pins. Результат пока NotRun.


