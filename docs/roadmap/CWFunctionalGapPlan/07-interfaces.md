# Фаза 07 · Внешние интерфейсы, протоколы и DMA

## FG-12 · внешняя память, интерфейсные адаптеры и DMA

C620. `prepare-cpu-rtl` подготавливает канонические векторы для обеих схем по закреплённому checkpoint. Профили охватывают запуск, первую запись, все границы и пропущенный старший байт. Host утверждает отдельные plan/clock/tool pins и custody до исполнения. EDA/runtime NotRun. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation)

C619. Опция `OverlapNextPc` меняет календарь dedicated схемы при подтверждённом перекрытии двух линий ADD16. Запись STA принимается на фронте захвата временного PC, retirement следует на следующем фронте. Shared сохраняет последовательный календарь и прежний порядок RAM. CandidateOnly, исполнение NotRun. [Очередь C619](../../TEST_TODO.md#c619--whole-cpu--overlapped-pc)

Профиль Whole CPU использует внешний байтовый порт с зарегистрированной командой, явной задержкой ответа и общим enable для принятия эффекта. При остановке выставленная команда удерживается до разрешённого фронта. Аппаратные ограничения входят в сертификат и независимо сверяются по трассе. [Фаза 03](03-cpu-schedule.md)

Core отвечает за контракт шины, адаптер и проверки. В C593 CpuWindowBusReplay проверяет удержание всех выходов при снятом enable на каждой записи, при ответе памяти и на retirement. ClockedCpuWindowReplay отклоняет повторный или переставленный такт шины с HWV1040 до применения соответствующего эффекта. C594 добавляет третий EXT03 профиль на обе стороны пары через точные TestPlanDigest и BuildWithBoundaryHolds. При каждом ответе памяти, записи и retirement проверяются disabled edge, удержание response_valid/read_data и данных на выходах. Ранее поддержанные профили сохранены. Всё остаётся CandidateOnly, выполнение с утверждёнными входами `NotRun`. C606 проверяет отказы на отдельных копиях текущего состояния HWIR. Отсутствующий, неверный или незапрошенный ответ блокирует запись и retirement. Отказ сохраняется при повторном start. На отключённом фронте ошибочный ответ не меняет состояние. После принятой записи STA запоздалый ответ не влияет на её завершение. C607 добавляет профиль EXT03 с пропуском ответа на чтение старшего байта первого STA в каждой схеме. Профиль выбирается по независимо закреплённому `TestPlanDigest`. Сценарий проверяет удержание при остановке, отсутствие записи и retirement и сохранение отказа при повторном start. CLI выдаёт отдельный отчёт `cw.cpu-window-rtl-fault-inspection/v1` с нулём завершений. Release BuildConfirmed, исполнение `NotRun`. [Очередь C607](../../TEST_TODO.md#c607--whole-cpu--rtl-missing-response) [Очередь C606](../../TEST_TODO.md#c606--whole-cpu--bus-response-refusal) Владелец цели задаёт порты, latency, reset/enable и допустимые последовательности. Следующий результат — закреплённый адаптер с независимым наблюдением запросов и ответов при задержке, ошибке и остановке. AXI bursts, несколько незавершённых запросов, DMA и NoC остаются открытыми и требуют отдельного протокольного профиля. Studio Integration потребляет только согласованный интерфейс и его диагностику. [Фаза 00](00-capture-studio.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance)

## FG-12/T29 · Late high-byte response

`pipeline preview-cpu-step --step-bus-plan late-high-response` добавляет fault probe к ограниченному STA/NOP профилю. Он использует сертифицированный слот чтения старшего байта и latency memory port. На фронте `highSlot + readLatency` ответ пропускается. На следующем разрешённом фронте вместе с повторным start предъявляется точный байт из образа памяти. Replay проверяет удержание и отсутствие write/retirement, sticky fault при повторном start и восстановление reset. Профиль bus plan и Host reader используют существующие схемы T29, новые форматы не вводятся.

SourceReviewed, Release CLI BuildConfirmed. Независимое исполнение EXT03 NotRun. Для сквозного результата нужны закреплённые CPU request и image, target latency/port profile, Host pins инструментов и независимый oracle ошибки. Это остаётся STA/NOP fault profile, не добавляет новый интерфейс памяти. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Host reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--late-high-response).

## FG-12/T29 · Повторный запуск

Профиль `busy-start` проверяет одинаковые запросы и retirement при удержанном start во время активной инструкции. После завершения отключённые фронты сохраняют оставшееся время резервирования ресурсов. При исчерпании gap контроллер ждёт нового разрешённого запуска. Обычный Host reader реконструирует этот план по тем же полям v1. SourceReviewed, независимое исполнение NotRun. [Фаза 03](03-cpu-schedule.md#t29rw48--busy-start) · [Очередь](../../TEST_TODO.md#t29rw48--busy-start).

## FG-12/T29 · Ответ после записи

`pipeline preview-cpu-step --step-bus-plan post-store-response` расширяет STA/NOP fault profiles. После принятой первой записи STA replay до retirement ждёт следующий enabled edge и подаёт старое значение старшего байта с `response_valid=1`, когда активного запроса памяти уже нет. Все поля HWIR сравниваются с чистым переходом на том же фронте. Затем проверяются плановый retirement и архитектурный образ. Запоздалый ответ не должен менять принятую запись, образ или retirement.

Профиль использует прежние схемы T29 bus plan и Host reader. SourceReviewed, Release CLI BuildConfirmed. Внешнее исполнение остаётся NotRun до появления закреплённых CPU входов, target timing и Host tool/custody. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--post-store-response).

## T29/RW48 · Store stall

Для `store-stall` холодный `inspect-cpu-step-circt` также требует независимые `--expected` и `--expected-sha256`. Replay удерживает запрос записи при изменении start и ответа на двух отключённых фронтах, затем проверяет состояние после принятой записи. `reopen-cpu-step-parity` связывает обе трассы с закреплёнными ожиданиями и Host profile. SourceReviewed, внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-store-stall).

## T29/RW48 · Reset with stale fetch

`pipeline preview-cpu-step --step-bus-plan reset-stale-fetch` требует положительную latency памяти. Fetch остаётся в ожидании при stall. Enabled reset отменяет его на слоте ответа, затем replay проверяет запоздалый ответ и дальнейший запуск. Для cold inspect нужны независимые `--expected` и `--expected-sha256`. SourceReviewed, внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

## FG-12 · Ответ после записи на всех разрешённых фронтах

Для `post-store-response` replay повторяет старый старший байт с `response_valid=1` на каждом разрешённом фронте после принятой записи и до retirement. Состояние сравнивается с чистым переходом на том же фронте. При следующей инструкции повторный probe не запускается. Прежние схемы bus plan сохраняются.

SourceReviewed, независимое исполнение NotRun. Владелец CPU предоставляет закреплённые request/image и oracle, владелец цели — timing/port profile, Host/Linux — захват с tool pins. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Очередь](../../TEST_TODO.md#fg-12--live-step-post-store-response).

## FG-12/T29 · Unsupported opcode domain

`pipeline preview-cpu-step --step-bus-plan unsupported-opcode` проверяет на копиях состояния все 254 байта кроме STA `0x32` и NOP `0x00`. Для каждого проверяются удержание при disabled edge, отказ без записи и retirement и сохранение отказа при повторном start. Внешняя трасса сохраняет прежний единственный probe `0xFF`. SourceReviewed, внешнее исполнение NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели закрепляет серийный календарь. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--unsupported-opcode-domain).

## FG-12/T29 · Early high-byte response

`pipeline preview-cpu-step --step-bus-plan early-high-response` требует положительную latency. На фронте перед ожидаемым ответом старшего байта replay проверяет отсутствие другого ответа и записи, затем предъявляет фактический байт памяти. Проверяются удержание при disabled edge, sticky fault при повторном start и ответе на штатном слоте, reset и повторный fetch. Чистый переход отдельно сохраняет архитектурную сверку. SourceReviewed, приёмка NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели закрепляет серийный календарь с положительной latency, Host/Linux предоставляет tool pins и захват. [Очередь](../../TEST_TODO.md#fg-12t29--early-high-byte-response).

## FG-12/T29 · Native edge expectations

`pipeline inspect-cpu-step-rtl` принимает пару `--expected <absolute-json> --expected-sha256 <pin>`. Схема `circuitweave.live-cpu-step-native-expectations/v1` связывает полный независимый сценарий с попыткой, request, CPU input, snapshot, expectation, профилем, HWIR, native RTL, plan, clock и top. Reader сверяет сценарий с повторно построенным планом и проверяет raw EXT03 capture и audits. Лимит файла 8 MiB, декодирования 160 000 JSON tokens. При наличии пары выдаётся inspection/v2 с SHA ожиданий и `independentObservation=Matched`. Прежний вызов без пары сохраняет inspection/v1 и сверку с планом.

SourceReviewed, Release CLI BuildConfirmed. Приёмка NotRun. CPU/Host предоставляет независимо рассчитанные входы и Q всех фронтов, владелец цели закрепляет серийный календарь, Host/Linux предоставляет raw capture и pins инструментов. [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--native-edge-expectations).

Для native edge expectations предел составляет 8 MiB и `8191*64+4096` JSON tokens, включая до 8191 samples и 23 порта. Host/capture сохраняют предел 160 000 tokens. SourceReviewed, приёмка NotRun. [Очередь](../../TEST_TODO.md#fg-12t29--native-edge-expectations).

## FG-12/T29 · Reset store profiles

`pipeline preview-cpu-step --step-bus-plan reset-before-store` и `reset-after-store` выбирают первый фактический STA. Первый профиль предъявляет reset перед принятием активной записи, второй после принятия и до retirement. Replay сверяет сброс контроллера при disabled/enabled, повторный fetch по reset PC и отсутствие повторной записи или retirement на reset. Чистая ветвь сохраняет сверку архитектурного образа. Внешняя RAM обязана подавлять запись на reset или disabled edge; уже принятая запись сохраняется. Независимая проверка этого контракта принадлежит владельцу RAM. SourceReviewed, Release CLI BuildConfirmed (6352 предупреждения, 0 ошибок), внешнее исполнение NotRun. CPU/Host предоставляет pinned request, capture и независимые edge expectations, владелец цели — серийный календарь, Host/Linux — захват и tool pins. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--reset-store-profiles).
