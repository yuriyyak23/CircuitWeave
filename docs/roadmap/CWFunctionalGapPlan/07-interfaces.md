# Фаза 07 · Внешние интерфейсы, протоколы и DMA

<a id="t29rw48--late-low-byte-response"></a>

### T29/RW48 · Late low-byte response

`late-low-response` пропускает ответ на сертифицированном due slot второго чтения STA. Повторный start с low byte оставляет fault sticky; disabled reset и новый fetch проверяются без high/store/retirement. Native/CIRCT reader сверяет принятые события и неизменный образ. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Нужны pinned CPU/SEM, календарь цели и независимые RAM/Host captures. [Фаза 03](03-cpu-schedule.md#t29rw48--late-low-byte-response) · [Очередь](../../TEST_TODO.md#t29rw48--late-low-byte-response).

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

<a id="fg-12--ответ-после-записи-на-всех-разрешённых-фронтах"></a>

## FG-12/T29 · Ответ после записи

`pipeline preview-cpu-step --step-bus-plan post-store-response` выбирает первую фактически исполненную STA. После принятой записи replay подаёт старший байт с `response_valid=1` на каждом оставшемся разрешённом фронте до retirement и сравнивает каждый переход с чистым переходом из того же состояния. Архитектурный образ и единственный retirement сверяются обычным replay. Схемы T29 bus plan и Host reader сохраняются. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. Нужны независимые входы CPU, target timing и Host custody/tools. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--post-store-response).

## T29/RW48 · Store stall

Для `store-stall` холодный `inspect-cpu-step-circt` также требует независимые `--expected` и `--expected-sha256`. Replay удерживает запрос записи при изменении start и ответа на двух отключённых фронтах, затем проверяет состояние после принятой записи. `reopen-cpu-step-parity` связывает обе трассы с закреплёнными ожиданиями и Host profile. SourceReviewed, внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-store-stall).

## T29/RW48 · Reset with stale fetch

`pipeline preview-cpu-step --step-bus-plan reset-stale-fetch` требует положительную latency памяти. Fetch остаётся в ожидании при stall. Enabled reset отменяет его на слоте ответа, затем replay проверяет запоздалый ответ и дальнейший запуск. Для cold inspect нужны независимые `--expected` и `--expected-sha256`. SourceReviewed, внешнее исполнение NotRun. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1).

## FG-12/T29 · Unsupported opcode domain

`pipeline preview-cpu-step --step-bus-plan unsupported-opcode` проверяет на копиях состояния все 254 байта кроме STA `0x32` и NOP `0x00`. Для каждого проверяются удержание при disabled edge, отказ без записи и retirement и сохранение отказа при повторном start. Внешняя трасса сохраняет прежний единственный probe `0xFF`. SourceReviewed, внешнее исполнение NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели закрепляет серийный календарь. [Replay](../../../src/CircuitWeave.Verification/IndependentLadder/LiveCpuStepReplay.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--unsupported-opcode-domain).

## FG-12/T29 · Early high-byte response

`pipeline preview-cpu-step --step-bus-plan early-high-response` требует положительную latency. На фронте перед ожидаемым ответом старшего байта replay проверяет отсутствие другого ответа и записи, затем предъявляет фактический байт памяти. Проверяются удержание при disabled edge, sticky fault при повторном start и ответе на штатном слоте, reset и повторный fetch. Чистый переход отдельно сохраняет архитектурную сверку. SourceReviewed, приёмка NotRun. CPU/Host предоставляет закреплённые request, capture и независимые ожидания, владелец цели закрепляет серийный календарь с положительной latency, Host/Linux предоставляет tool pins и захват. [Очередь](../../TEST_TODO.md#fg-12t29--early-high-byte-response).

## FG-12/T29 · Native edge expectations

`pipeline inspect-cpu-step-rtl` принимает пару `--expected <absolute-json> --expected-sha256 <pin>`. Схема `circuitweave.live-cpu-step-native-expectations/v1` связывает сценарий с попыткой, request, CPU input, snapshot, архитектурным expectation, профилем, HWIR, native RTL, plan, clock и top. Reader сравнивает полный сценарий с повторно построенным планом и проверяет raw EXT03 capture и audits. Файл ограничен 8 MiB и `8191*64+4096` JSON tokens, что покрывает до 8191 samples и 23 порта. Host profile и capture сохраняют предел 160 000 tokens. С парой выдаётся inspection/v2 с SHA файла и `independentObservation=Matched`; вызов без пары сохраняет inspection/v1 и сверку по HWIR-derived плану. SourceReviewed, Release CLI BuildConfirmed, приёмка NotRun. CPU/Host предоставляет независимые входы и Q всех фронтов, владелец цели — serial calendar, Host/Linux — raw capture и tool pins. [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--native-edge-expectations).

## FG-12/T29 · Reset store profiles

`reset-before-store` и `reset-after-store` выбирают первую фактически исполненную STA. Первый профиль предъявляет reset на фронте до принятия записи, второй после единственной записи и до retirement. Сверка RAM требует пофронтовую таблицу `--expected`. Native `inspect-cpu-step-rtl` принимает `--memory-observation` со схемой `circuitweave.live-cpu-step-memory-observation/v1`. CIRCT поддерживает тот же RAM observation только в `reopen-cpu-step-parity`, где envelope `circuitweave.live-step-circt-memory/v1` закрепляет receipt SHA, CIRCT RTL и invocation. Reader проверяет ordered accepted read/write events, reset policy, initial image и final image, затем пересчитывает образ. Reset не откатывает принятую запись. Уровень CandidateOnly относится к модели RAM. Физический захват требует отдельного подтверждения.  CPU/Host предоставляет pinned input и независимые Q, владелец цели — serial calendar, RAM/Host — event/image observation, Host/Linux — capture и custody. Следующий результат — независимые native и CIRCT захваты, cold reopen и проверки подмен edge/data/image/attempt/pins. [Memory reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [CIRCT pair](../../../src/CircuitWeave.Cli/CpuStepCirctCommand.cs) · [Очередь](../../TEST_TODO.md#t29--independent-ram-observation).

## T29/RW48 · RAM retirement v1

Проверка ведёт image versions по независимым `input.Frames`: каждый принятый read должен совпасть с адресом и значением следующего чтения кадра, store — с единственной записью кадра, а retirement — с `NextPc`, ordinal и `ResultImageSha256`. Память принимает событие только при enable без reset; задержка ответа считается по enabled slots, disabled edges требуют полного hold. Базовые профили включают `sta-nop`, `busy-start`, `post-store-response`, `parity-reset`, `store-stall` и два reset/store сценария. Native принимает observation напрямую в `inspect-cpu-step-rtl`; CIRCT проверяется только внутри `reopen-cpu-step-parity`, с envelope, закреплённым за receipt, CIRCT RTL и invocation. Это не доказывает физический sampler RAM.  [Очередь](../../TEST_TODO.md#t29rw48--ram-retirement-v1).

## T29/RW48 · RAM response probes v1

В `reset-stale-fetch` при положительной задержке внешний потребитель принимает первый fetch. Reset в слоте ответа подавляет доставку в CPU. После удержания на disabled фронте тот же байт предъявляется ещё раз и игнорируется. Следующий fetch отменяется до принятия, затем начинается штатная последовательность кадров. В журнале RAM учитывается первое чтение и все последующие принятые операции штатных кадров.

Профили `missing-fetch-response`, `unsupported-opcode`, `unsolicited-response`, `early-high-response` и `late-high-response` проверяют ошибочный фронт, устойчивость fault при повторном start, disabled reset и новый запрос по исходному PC. Подставленные байты принадлежат входам контроллера. Журнал RAM содержит только принятые запросы с данными исходного или уже изменённого образа. Сверка отдельного физического источника ответов остаётся за RAM/Host. Источник входов и пределы проверки приведены в [фазе 03](03-cpu-schedule.md#t29rw48--ram-response-probes-v1). [Очередь](../../TEST_TODO.md#t29rw48--ram-response-probes-v1)
