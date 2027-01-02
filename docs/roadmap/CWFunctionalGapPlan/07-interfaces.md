# Фаза 07 · Внешние интерфейсы, протоколы и DMA

<a id="t29rw48--late-low-byte-response"></a>

### T29/RW48 · Late low-byte response

`late-low-response` пропускает ответ на сертифицированном due slot второго чтения STA. Повторный start с low byte оставляет fault sticky; disabled reset и новый fetch проверяются без high/store/retirement. Native/CIRCT reader сверяет принятые события и неизменный образ. SourceReviewed, Release CLI BuildConfirmed, acceptance NotRun. Нужны pinned CPU/SEM, календарь цели и независимые RAM/Host captures. [Фаза 03](03-cpu-schedule.md#t29rw48--late-low-byte-response) · [Очередь](../../TEST_TODO.md#t29rw48--late-low-byte-response).

## FG-12 · внешняя память, интерфейсные адаптеры и DMA

C620. `prepare-cpu-rtl` подготавливает канонические векторы для обеих схем по закреплённому checkpoint. Профили охватывают запуск, первую запись, все границы и пропущенный старший байт. Host утверждает отдельные plan/clock/tool pins и custody до исполнения. EDA/runtime NotRun. [Очередь C620](../../TEST_TODO.md#c620--whole-cpu--rtl-plan-preparation)

C619. Опция `OverlapNextPc` меняет календарь dedicated схемы при подтверждённом перекрытии двух линий ADD16. Запись STA принимается на фронте захвата временного PC, retirement следует на следующем фронте. Shared сохраняет последовательный календарь и прежний порядок RAM. CandidateOnly, исполнение NotRun. [Очередь C619](../../TEST_TODO.md#c619--whole-cpu--overlapped-pc)

Профиль Whole CPU использует внешний байтовый порт с зарегистрированной командой, явной задержкой ответа и общим enable для принятия эффекта. При остановке выставленная команда удерживается до разрешённого фронта. Аппаратные ограничения входят в сертификат и независимо сверяются по трассе. [Фаза 03](03-cpu-schedule.md)

Core отвечает за контракт шины, адаптер и проверки. В C593 replay требует hold на disabled edge вокруг memory response, write и retirement и отклоняет повтор или перестановку такта с `HWV1040`. EXT03 использует закреплённый `TestPlanDigest` для профиля с остановками на границах (C594) и пропуском ответа на старший байт (C607). Отсутствующий, неверный или незапрошенный ответ до store блокирует запись и retirement. Fault сохраняется при повторном start. После принятой записи поздний ответ не меняет retirement (C606). Fault inspection C607 выдаёт `cw.cpu-window-rtl-fault-inspection/v1` с нулём завершений. CandidateOnly, исполнение с утверждёнными входами NotRun. [C606](../../TEST_TODO.md#c606--whole-cpu--bus-response-refusal) · [C607](../../TEST_TODO.md#c607--whole-cpu--rtl-missing-response)

Владелец цели задаёт порты, latency, reset/enable и допустимые последовательности. Следующий результат — закреплённый адаптер с независимым наблюдением запросов и ответов при задержке, ошибке и остановке. AXI bursts, несколько незавершённых запросов, DMA и NoC требуют отдельных протокольных профилей. Интерфейс и диагностика передаются Studio по согласованному контракту. [Фаза 00](00-capture-studio.md) · [Очередь](../../TEST_TODO.md#cw-functional-gap-acceptance)

## Профили шины T29

Штатный вход — `pipeline preview-cpu-step --step-bus-plan <profile>`. Точные слоты, переходы и RTL readers описаны в [фазе 03](03-cpu-schedule.md#t29rw48--live-step-preview). Независимое исполнение NotRun.

<a id="fg-12t29--late-high-byte-response"></a>
<a id="fg-12t29--повторный-запуск"></a>
<a id="fg-12--ответ-после-записи-на-всех-разрешённых-фронтах"></a>
<a id="fg-12t29--ответ-после-записи"></a>
<a id="t29rw48--store-stall"></a>
<a id="t29rw48--reset-with-stale-fetch"></a>
<a id="fg-12t29--unsupported-opcode-domain"></a>
<a id="fg-12t29--early-high-byte-response"></a>

| Профиль | Наблюдаемый эффект |
|---|---|
| `late-high-response` | Пропуск due slot и точный байт с повторным start оставляют sticky fault до reset. Запись и retirement отсутствуют. [Очередь](../../TEST_TODO.md#fg-12t29--late-high-response) |
| `busy-start` | Удержание start сохраняет запросы и retirement активной инструкции. Disabled edges сохраняют остаток времени резервирования. [Фаза 03](03-cpu-schedule.md#t29rw48--busy-start) |
| `post-store-response` | После единственной записи STA лишний ответ на каждом enabled edge даёт тот же переход, что и чистый вход, вплоть до retirement. [Очередь](../../TEST_TODO.md#fg-12t29--post-store-response) |
| `store-stall` | Запрос записи держится на двух disabled edges при изменении start и ответа. Cold CIRCT reader требует независимо закреплённые expectations. [Очередь](../../TEST_TODO.md#t29rw48--live-step-store-stall) |
| `reset-stale-fetch` | При положительной latency reset отменяет ожидающий fetch в слоте ответа. Поздний байт игнорируется, следующий штатный запуск сверяется отдельно. [Очередь](../../TEST_TODO.md#t29rw48--live-step-paired-replay-v1) |
| `unsupported-opcode` | Модель проверяет отказ для всех 254 байтов вне STA и NOP. Во внешнем сценарии используется probe `0xFF`. [Очередь](../../TEST_TODO.md#fg-12t29--unsupported-opcode-domain) |
| `early-high-response` | Ранний ответ при положительной latency проверяет disabled hold, sticky fault на штатном слоте и перезапуск после reset. [Очередь](../../TEST_TODO.md#fg-12t29--early-high-byte-response) |

## FG-12/T29 · Native edge expectations

`pipeline inspect-cpu-step-rtl` принимает пару `--expected <absolute-json> --expected-sha256 <pin>`. Схема `circuitweave.live-cpu-step-native-expectations/v1` связывает сценарий с попыткой, request, CPU input, snapshot, архитектурным expectation, профилем, HWIR, native RTL, plan, clock и top. Reader сравнивает полный сценарий с повторно построенным планом и проверяет raw EXT03 capture и audits. Файл ограничен 8 MiB и `8191*64+4096` JSON tokens, что покрывает до 8191 samples и 23 порта. Host profile и capture сохраняют предел 160 000 tokens. С парой выдаётся inspection/v2 с SHA файла и `independentObservation=Matched`; вызов без пары сохраняет inspection/v1 и сверку по HWIR-derived плану. SourceReviewed, Release CLI BuildConfirmed, приёмка NotRun. CPU/Host предоставляет независимые входы и Q всех фронтов, владелец цели — serial calendar, Host/Linux — raw capture и tool pins. [Reader](../../../src/CircuitWeave.Cli/CpuLiveStepInspectCommand.cs) · [Очередь](../../TEST_TODO.md#fg-12t29--native-edge-expectations).

## FG-12/T29 · Reset store profiles

`reset-before-store` и `reset-after-store` выбирают первую фактически исполненную STA. Первый профиль предъявляет reset на фронте до принятия записи, второй после единственной записи и до retirement. Сверка RAM требует пофронтовую таблицу `--expected`. Native `inspect-cpu-step-rtl` принимает `--memory-observation` со схемой `circuitweave.live-cpu-step-memory-observation/v1`. CIRCT поддерживает тот же RAM observation только в `reopen-cpu-step-parity`, где envelope `circuitweave.live-step-circt-memory/v1` закрепляет receipt SHA, CIRCT RTL и invocation. Reader проверяет ordered accepted read/write events, reset policy, initial image и final image, затем пересчитывает образ. Reset не откатывает принятую запись. Уровень CandidateOnly относится к модели RAM. Физический захват требует отдельного подтверждения.  CPU/Host предоставляет pinned input и независимые Q, владелец цели — serial calendar, RAM/Host — event/image observation, Host/Linux — capture и custody. Следующий результат — независимые native и CIRCT захваты, cold reopen и проверки подмен edge/data/image/attempt/pins. [Memory reader](../../../src/CircuitWeave.Cli/LiveCpuStepMemoryObservation.cs) · [CIRCT pair](../../../src/CircuitWeave.Cli/CpuStepCirctCommand.cs) · [Очередь](../../TEST_TODO.md#t29--independent-ram-observation).

## T29/RW48 · RAM retirement v1

Проверка ведёт image versions по независимым `input.Frames`: каждый принятый read должен совпасть с адресом и значением следующего чтения кадра, store — с единственной записью кадра, а retirement — с `NextPc`, ordinal и `ResultImageSha256`. Память принимает событие только при enable без reset; задержка ответа считается по enabled slots, disabled edges требуют полного hold. Базовые профили включают `sta-nop`, `busy-start`, `post-store-response`, `parity-reset`, `store-stall` и два reset/store сценария. Native принимает observation напрямую в `inspect-cpu-step-rtl`; CIRCT pair reopen требует независимо закреплённых expected pins и envelope, связанный с receipt, CIRCT RTL и invocation. Это не доказывает физический sampler RAM. [Очередь](../../TEST_TODO.md#t29rw48--ram-retirement-v1).

Общий C554 reader дополнительно сверяет initial reset Q и захват `next_pc` на enabled phase Retire, затем retirement на Retire+1. `write_data` вне reset равен pre-edge A. Ошибка даёт `T29-LIVE-STEP-MEMORY`. SourceReviewed, Release CLI BuildConfirmed (960 warnings, 0 errors), CandidateOnly, acceptance и cold exchange NotRun. CPU/Host предоставляет STA-first SEM и 64 КиБ образ, target owner — serial calendar, RAM/Host — события и image pins, Host/Linux — независимые native/CIRCT captures. Исходники Actual8080 доступны как source candidate, но handoff отмечает отсутствие matching independent CPU-window inputs и paired retained capture. [Фаза 03](03-cpu-schedule.md#t29rw48--architectural-state-outside-retirement) · [Очередь](../../TEST_TODO.md#t29rw48--c554-next-pc-latch).

## T29/RW48 · RAM response probes v1

Общий C554 reader сверяет address latch на каждом фронте. Launch fetch использует prior PC, Low/High — адреса соответствующих чтений, store address захватывается при завершении `sta.form-address` на `start + latency` (1…2). Остальные слоты удерживают адрес, reset проверяется отдельно. Отказ `T29-LIVE-STEP-MEMORY`, acceptance и cold exchange NotRun. [Address latch](../../TEST_TODO.md#t29rw48--c554-address-latch) · [Фаза 03](03-cpu-schedule.md#t29rw48--architectural-state-outside-retirement).

В `reset-stale-fetch` при положительной задержке внешний потребитель принимает первый fetch. Reset в слоте ответа подавляет доставку в CPU. После удержания на disabled фронте тот же байт предъявляется ещё раз и игнорируется. Следующий fetch отменяется до принятия, затем начинается штатная последовательность кадров. В журнале RAM учитывается первое чтение и все последующие принятые операции штатных кадров.

При fault журнал RAM содержит только принятые запросы. Подставленные байты проверяются в таблице входов контроллера, включая отключённый фронт перед ошибкой. Для native и paired CIRCT RAM reader связывает таблицу и журнал с их самостоятельными pins. RAM/Host предоставляет отдельное наблюдение принятых операций и итогового образа. Слоты, retry и reset описаны в [фазе 03](03-cpu-schedule.md#t29rw48--ram-reader-response-fault-state). [Early low](../../TEST_TODO.md#t29rw48--early-low-byte-response) · [Disabled offer](../../TEST_TODO.md#t29rw48--disabled-fault-offer)
