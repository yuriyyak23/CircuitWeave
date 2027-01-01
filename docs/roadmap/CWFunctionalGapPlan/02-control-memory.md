# Фаза 02 · Управление и память

## FG-03 · GAP-03 — CFG, runtime control и sequencer

Core Roslyn строит типизированные CFG/SSA для поддержанных ветвлений и ограниченных переходов. Слияние учитывает достижимых предшественников и сохраняет порядок вычислений и короткое замыкание. Для Whole CPU подготовлены source-bound STA и fetch-only NOP, связанные с одной Compilation и независимыми ожиданиями. Общий исполняемый Step с произвольным opcode, IRQ, HALT и полным состоянием остаётся открытым. [Фаза 03](03-cpu-schedule.md) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md)

C599. В `Step` можно сохранить UInt16 PC после проверок прерывания и остановки, затем передать это значение в единственный вызов `ProcessOp`. Допустима одна копия результата Int32 до либо после проверки задержки прерываний. Проверяются точные параметры, встроенное короткое замыкание и возврат неизменного результата. BuildConfirmed, исполнение `NotRun`. C600 разрешает в `ProcessOp` один локальный byte opcode, полученный ровно одним чтением memory indexer; switch возвращает int напрямую. BIR закрепляет origin фактического чтения индексатора и использует SSA byte локала без повторного эффекта чтения. Release BuildConfirmed, execution `NotRun`.

C617. Проверка guards в Step закрепляет стабильный receiver Bus, прямое Boolean storage, поле задержки без volatile и точный BCL ConcurrentQueue<byte>. Свойства должны иметь подтверждённое автоматическое хранилище, чтения и изменение задержки относятся к одному CPU. Подмена хранилища или receiver отклоняется. Полная семантика IRQ, HALT и задержки остаётся открытой. Runtime NotRun. [Очередь C617](../../TEST_TODO.md#c617--whole-cpu--control-storage-and-retention-report)

C621. Отдельная команда `pipeline preview-cpu-cma` принимает закреплённый capture и независимое начальное состояние с ожиданием одного Step. Проверяется точный CMA с прямой побитовой инверсией A с unchecked сужением и увеличением PC по модулю UInt16. Типизированный BIR содержит выборку opcode и атомарные результаты A и PC, без записи памяти. Результат PreviewOnly, подтверждены исходники и сборка. Исполнение NotRun. Whole CPU остаётся CandidateOnly для STA/NOP. Аппаратный CMA и одобрение SEM остаются открытыми. [Очередь C621](../../TEST_TODO.md#c621--cpu--typed-cma-preview)

C622. `pipeline preview-cpu-mixed` выводит PreviewOnly для 2…64 завершений STA/NOP/CMA из одной закреплённой Compilation. PC, A и образ памяти переходят к следующему кадру по порядку. CMA инвертирует A с переносом в следующий Step, STA пишет текущий A, NOP сохраняет его. Reader сверяет независимые чтения, запись, циклы, состояния и SHA образов, а при наличии pins также SHA каждого BIR. Подмена исходника, иной opcode или несовпавший переход дают отказ. Это семантический preview, аппаратный CMA и квалификация не подтверждены. Исполнение NotRun. [Очередь C622](../../TEST_TODO.md#c622--cpu--mixed-window-preview)

## FG-04 · Память от C# до BIR/HWIR

На границе snapshot-bound Memory SSA закрепляются backing region, исходный образ, зависимость по версии и порядок чтений/записей. BoundedRam1R1W допускает ограниченные адресные helpers со смещением и маской. Checked-арифметика проверяется до применения маски. При недоказанном порядке, конфликте идентичности или неподдержанном порте построение отказывает либо использует предусмотренный консервативный календарь.

Для STA сначала выполняются выборка opcode и два чтения адреса, затем одна запись создаёт новую версию. C590 восстанавливает канонические байты и карту эффектов из закреплённого C# при наличии внешних ожидаемых SHA. C597. `StaSourceBinding` проверяет порядок операций и точные символы. Допускаются одна копия адреса и одна копия байта A. Расширение UInt16 до Int32 для индекса разрешено при копировании либо при записи. BIR сохраняет единственную запись, обновление PC и возврат 13 циклов. Исполнение остаётся `NotRun`. Следующая проверка Core Verification — сверка C#, BIR, HWIR и RTL для зависимостей RAW/WAR/WAW, wrap, self-overwrite и выставленной записи при остановке. Параметры портов и задержек предоставляет владелец цели. [Фазы 03](03-cpu-schedule.md) · [04](04-loop-banking.md)

[Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

## T29/RW48 · Live Cpu.Step · profile STA/NOP

`pipeline preview-cpu-step` принимает закреплённый C# request и `CpuWindowCapturedInput`. Roslyn сверяет Step, ProcessOp, STA и NOP в одной Compilation. Для сверки нужны 2–64 кадра с первым STA и хотя бы одним NOP, образ 64 KiB и независимый SHA ожиданий. Принимается один опциональный HWIR SHA. Результат имеет статус PreviewOnly.

Контроллер декодирует 00h и 32h из ответа памяти. Для STA он читает PC+1 и PC+2, формирует little-endian адрес и записывает A из регистра. NOP продвигает PC на один без записи. PC оборачивается на 16 битах. Повтор считывает память по адресам контроллера и сверяет эффекты после retirement. [Фаза 03](03-cpu-schedule.md#t29rw48--live-step-preview) · [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop)

## T29/RW48 · Live Step bus plan v1

`preview-cpu-step --step-bus-plan` выдаёт план EXT03 из фактической трассы HWIR для STA/NOP и трёх ошибок ответа. Проверяются удержание при disabled edge, sticky fault и восстановление reset. SourceReviewed, независимый RTL запуск NotRun. [Полный протокол и границы](03-cpu-schedule.md#t29rw48--live-step-bus-plan-v1) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1).

T29/RW48 · FG-03/05/06/14. `inspect-cpu-step-rtl` повторно открывает одну native RTL ветвь из закреплённых request, CPU input, Host profile и receipt EXT03. Host вызывает `CaptureLiveCpuStepRtlAsync` на approved Linux bridge. CandidateOnly, Release CLI BuildConfirmed, внешнее исполнение NotRun. [Протокол](03-cpu-schedule.md#t29rw48--live-step-ext03-capture-v1) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1).
