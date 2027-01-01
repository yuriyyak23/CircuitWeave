# CWFunctionalGapPlan

Приоритет — сквозной маршрут Whole CPU от захваченного C# до проверяемого результата. Матрица связывает возможности языка, управления, памяти и аппаратных ресурсов с фазами и владельцами.

## Навигация

| Фаза | Задачи | Что расширять |
|---|---|---|
| [00](00-capture-studio.md) | FG-00, FG-HB, FG-S01…08 | Захват входов, обмен, импорт Studio |
| [01](01-identity-calls.md) | FG-01/02 | Объекты, хранилища, вызовы, копирование |
| [02](02-control-memory.md) | FG-03/04 | CFG, SSA, память, порядок эффектов |
| [03](03-cpu-schedule.md) | FG-05/06 | FU, ресурсы, расписание, retirement |
| [04](04-loop-banking.md) | FG-07/11 | Циклы, конвейер, банки памяти |
| [05](05-hierarchy-channels.md) | FG-08/09 | Иерархия, каналы, backpressure, CDC |
| [06](06-numerics.md) | FG-10 | Числовые профили, округление, переполнение |
| [07](07-interfaces.md) | FG-12 | Протоколы, порты, DMA |
| [08](08-ppa-backends.md) | FG-13/14 | Backend, измеряемые PPA |
| [09](09-bounded-runtime.md) | FG-15/16 | Ограниченные вызовы и динамическая память |

## Whole CPU

C622/C623 добавляют код mixed semantic preview и пары HWIR с общими BIR pins, отдельным FU CMA и переносом A. Реальное mixed исполнение этими статусами не подтверждено: текущий SEM1 guard закрепляет только STA/NOP vectors. C624 добавляет codec v2 для CMA, холодный reader и writer, а также общий профиль EXT03 для mixed RTL. Исходники `SourceReviewed`, финальная Release CLI сборка `BuildConfirmed`; локальный C624 WriterReady относится к коду. Mixed preview, retain/cold-open, RTL исполнение и импорт трассы остаются `NotRun` до независимых смешанных SEM1/SEM2 vectors и Core admission. Полная модель CPU, runtime и квалификация открыты. [Фаза 03](03-cpu-schedule.md) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md)

Architecture 4.0 расширена планом углублённого применения CIRCT по FG-05…14. Первая проверка — один синхронный регистр с active-high reset приоритетнее enable, таблицей фронтов и независимыми traces через native и CIRCT SV. Clocked lowering прямого регистра и ограниченных комбинационных выражений подключён к CLI. Parity имеет статус `NotRun`. [Решение и область](architecture-4-circt.md) · [Фаза 08](08-ppa-backends.md#fg-14--расширяемые-output-backends) · [Очередь parity](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity)

RW-47 / T28 прошёл SourceReviewed и Release BuildConfirmed. В checkpoint graph v2 ключи Compilation/BIR отделены от календарей и физических артефактов; `compare-cpu-window` проверяет закреплённые пары, но не выполняет повторную компиляцию или retain. Повторный retain, cold-open с новыми pins, инвариант A/B и обмен остаются `NotRun`; граф v1 требует повторного retain. Сквозной прогон зависит от capture и независимых ожиданий владельца CPU, профилей и HWIR pins владельца цели, а также custody и утверждённого инструмента Host/Linux. [Текущая очередь RepairPlan](../RepairPlan/CURRENT.md)

## Ближайшие открытые пакеты

| Пакет | Владелец и следующий проверяемый результат |
|---|---|
| C624 / T35/RW53 · FG-00/03/05/06/12/13/14 | Core Orchestration и Verification. Код mixed checkpoint v2 и EXT03 достиг локального WriterReady, финальная Release CLI сборка подтверждена. Исполнение заблокировано: текущая SEM1 admission закрепляет 64 KiB образа тремя STA-векторами без CMA. Нужны независимые смешанные SEM1/SEM2 входы и явный Core admission. Retain/cold-open, mixed RTL и импорт трассы — `NotRun`. [Критерии фазы 03](03-cpu-schedule.md#c624-смешанный-checkpoint-и-rtl) · [очередь C624](../../TEST_TODO.md#c624--whole-cpu--mixed-checkpoint-and-ext03) |
| T29/RW48 · FG-01…06/15 | Core Semantic и Scheduling. Доступен bounded preview `Cpu.Step` для последовательных STA/NOP, где opcode и операнды поступают с шины памяти, а store использует текущее A. Один штатный вызов `pipeline preview-cpu-step`, одна физическая схема и независимое сравнение после retirement. [Фаза 02](02-control-memory.md#t29rw48--live-cpustep--profile-stanop) · [Фаза 03](03-cpu-schedule.md#t29rw48--live-step-preview) · [Очередь](../../TEST_TODO.md#t29rw48--live-cpustep-stanop) |
| T36/RW54 · FG-04/07/11/14 | Core RAM и Verification. C618 выделяет общий lane при доказанной несовместимости guards. Открыта независимая проверка mux, версий памяти и равенства наблюдений при stall/reset и холодном повторе. [Фаза 04](04-loop-banking.md#rw54-общие-линии-записи) |
| T34/RW52 · FG-00/S07 | Core/SDK и Host. Код receipt/context v1 и локального RuntimeEvidence подключён к inspect-cpu-runtime v4. Независимый same-attempt обмен и право публикации ожидают HB/Host custody и согласования Studio reader. SourceReviewed, Release CLI BuildConfirmed, внешний обмен NotRun. [Фаза 00](00-capture-studio.md#t34rw52--runtime-receipt-v1) · [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1) |
| Сквозной прогон · FG-00/13/14/S01…08 | Владелец CPU передаёт независимые ожидания, владелец цели закрепляет параметры и pins, Host/Linux предоставляет custody и утверждённые инструменты. Core проверяет пару RTL и сопоставимость PPA. Studio Integration/UIv2 читает результат по согласованному handoff. [Фаза 00](00-capture-studio.md) · [Фаза 08](08-ppa-backends.md) |
| Независимые FG-07…12/15/16 | Брать строки матрицы с доступными входами, пока сквозной прогон ждёт владельцев. Для каждой строки определить штатного потребителя, наблюдаемый эффект и диагностический отказ. [Матрица](matrix.md) |

[Матрица](matrix.md) · [Architecture 4.0 + CIRCT](architecture-4-circt.md) · [Команды и результаты проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)

Сопоставление T/RW из внешнего аудита от 01.01.2027 используется как навигация. Статусы плана основаны на текущих штатных вызовах и записанных проверках. Метод сверки и адресные сценарии приведены в [инженерном промпте](../Prompts/CWFunctionalGapPlan-iterative-engineering.md#как-применять-внешний-аудит).

FG-06/14 · clocked CIRCT. `clocked-mlir-v1` подключён к ordinary и packed transition-stage. Профиль допускает 1–17 регистров, включая отдельный ReturnPort для packed object state, 4–64 порта и 2–512 узлов. Каждый выход связан напрямую с соответствующим Q. Регистры имеют общие clock/reset, собственные enable и reset value. `clocked-circt-sv-v1` на Linux связывает экспорт с ранее предъявленными HWIR/MLIR SHA и закреплённым firtool. Результат CandidateOnly. SourceReviewed; внешний экспорт и parity остаются NotRun. Для холодной сверки подключён `csharp-hls inspect-clocked-parity` с внешними pins результата экспорта, независимых ожиданий и двух трасс. [Протокол](architecture-4-circt.md#холодная-сверка-парных-sv) · [Очередь parity](../../TEST_TODO.md#fg-14--clocked-nativecirct-sv-parity). [Очередь](../../TEST_TODO.md#fg-0614--packed-clocked-circt-export).

Masked shifts в clocked lowering поддерживают shl/lshr/ashr для 32 и 64 бит. Младшие 5/6 бит счётчика извлекаются и дополняются нулями до ширины операнда перед comb.shl/shru/shrs. Это сохраняет маскирование C# для переменного счётчика и арифметический сдвиг по знаковому биту. Типы и отсутствие fault проверяются на validated HWIR. Неподдержанные формы получают HWC0710. Packed materializer использует shl32_mask5 при сборке адреса из байтов. Парный план и вызов описаны в [протоколе](architecture-4-circt.md#парный-запуск-ext03). Запуск NotRun.

FG-14 · парный receipt. Host вызывает EncodeClockedParityReceipt после CompareClockedParityAsync и закрепляет полученные байты вместе с независимым Host profile. Команда reopen-clocked-parity повторно связывает план, обе трассы и tool audits с исходным экспортом. SourceReviewed, запуск NotRun. [Протокол receipt](architecture-4-circt.md#холодное-открытие-парного-receipt).

FG-06/14 · EXT03 именованный clock. Парный профиль принимает имена clock/reset из HWIR и закрепляет их в плане. Прежние CPU и обычный EXT03 сохраняют свои digest-контракты. Cocotb driver остаётся инертным. SourceReviewed, внешняя parity NotRun. [Протокол](architecture-4-circt.md#именованный-clock-в-парном-ext03--fg-0614) · [Очередь](../../TEST_TODO.md#fg-0614--ext03-именованный-clock).

T36/RW54 · FG-07/11/14. `ram-guarded-pair-replay-v1` повторно открывает `v1-r1w1` и `v1-r1w2` по общему запросу и BIR, проверяя независимые pins обеих физических стадий и HWIR/RTL. Сверка планов требует реального sharing несовместимых guards. CandidateOnly, SourceReviewed. Независимые RTL-наблюдения при reset и stall остаются NotRun. [Протокол](04-loop-banking.md#t36rw54--fg-071114--парный-повтор-guarded-ram) · [Очередь](../../TEST_TODO.md#t36rw54--guarded-ram-pair-replay).

T29/RW48 · FG-03/05/06/14. `preview-cpu-step --step-bus-plan` выдаёт ограниченный STA/NOP план EXT03 с native SV и pins. Доступны нормальная трасса и три fault probes с reset recovery. SourceReviewed, независимый RTL запуск NotRun. [Протокол](03-cpu-schedule.md#t29rw48--live-step-bus-plan-v1) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-bus-plan-v1).

T29/RW48 · FG-03/05/06/14. `inspect-cpu-step-rtl` повторно открывает одну native RTL ветвь из закреплённых request, CPU input, Host profile и receipt EXT03. Host вызывает `CaptureLiveCpuStepRtlAsync` на approved Linux bridge. CandidateOnly, Release CLI BuildConfirmed, внешнее исполнение NotRun. [Протокол](03-cpu-schedule.md#t29rw48--live-step-ext03-capture-v1) · [Очередь](../../TEST_TODO.md#t29rw48--live-step-ext03-capture-v1).

C593 · RW-47/T28. `compare-cpu-window --change source|reference|options|target-clock|target-fu-budget` классифицирует одну изменённую ось в двух закреплённых checkpoints. Отчёт v3 содержит stage keys, артефактные SHA и evidence оси. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. [Протокол](03-cpu-schedule.md#c593--rw-47t28--оси-сравнения-v3) · [Очередь](../../TEST_TODO.md#c593--rw47t28-comparison-axes-v1).

FG-06/14 · `clocked-circt-sv-v2` добавляет к прежнему экспорту пути firtool, stdout версии и холодный пересчёт двух audits. Reader принимает v1/v2. SourceReviewed, Release CLI BuildConfirmed, внешняя parity NotRun. [Профиль](architecture-4-circt.md#clocked-circt-sv-v2--fg-0614) · [Очередь](../../TEST_TODO.md#fg-0614--clocked-circt-sv-v2).

T31/RW50 · `inspect-cpu-physical --mapping-capture` сверяет pins исходных физических JSON, mapped netlist, общий liberty и Yosys/ABC audit. ReportOnly, SourceReviewed, Release CLI BuildConfirmed. Реальный парный запуск NotRun до утверждения Host/EDA профиля. [Протокол](08-ppa-backends.md#t31rw50--cpu-mapped-input-capture-v1) · [Очередь](../../TEST_TODO.md#t31rw50--cpu-mapped-input-capture-v1).

FG-08/09 · `elastic-dual-v1` выдаёт два независимых экземпляра одного fixed-scheduled elastic worker с round-robin и зарегистрированным общим выходом. SourceReviewed, Release CLI BuildConfirmed, независимый RTL replay NotRun. Общий банк и CDC остаются открытыми. [Протокол](05-hierarchy-channels.md#fg-0809--dual-elastic-workers-v1) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-workers-v1).

FG-08/09 · Opt-in replay `elastic-dual-v1` сверяет два потока и общий round-robin slot по закреплённым export, expectations и trace. CandidateOnly, независимые Host/RTL наблюдения NotRun. [Протокол](05-hierarchy-channels.md#fg-0809--dual-elastic-replay-v1) · [Очередь](../../TEST_TODO.md#fg-0809--dual-elastic-replay-v1).

FG-08/09/14 · `elastic-dual-v1` выдаёт compact EXT03 plan по закреплённым векторам и холодно проверяет Host capture. CandidateOnly, внешнее исполнение NotRun. [Протокол](05-hierarchy-channels.md#fg-080914--dual-elastic-ext03-v1) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-v1).

FG-08/09/14 · `CaptureDualElasticRtlAsync` подключает approved Linux bridge к закреплённому dual EXT03 plan. Host capture проверяется существующим reader. SourceReviewed, Release CLI BuildConfirmed, внешнее исполнение NotRun. [Протокол](05-hierarchy-channels.md#fg-080914--dual-elastic-ext03-host-writer) · [Очередь](../../TEST_TODO.md#fg-080914--dual-elastic-ext03-host-writer).

FG-10/T06 · `fixed-point-mul-v1` подключает signed16/unsigned16 floor-wrap умножение к fixed schedule с проверкой typed BIR, FU и HWIR. SourceReviewed, Release CLI BuildConfirmed, независимые наблюдения NotRun. [Протокол](06-numerics.md#fg-10t06--fixed-point-multiply-v1) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-mul-v1).

FG-10/T06 · `fixed-point-hwir-replay-v1` cold-opens pinned HWIR и сверяет post-edge строки с независимой floor-wrap моделью при полном drain. SourceReviewed, Release CLI BuildConfirmed, фактическое исполнение NotRun. [Протокол](06-numerics.md#fg-10t06--fixed-point-hwir-replay-v1) · [Очередь](../../TEST_TODO.md#fg-10t06--fixed-point-hwir-replay-v1).

FG-12/T29 · `late-high-response` uses the certified high-byte slot and memory latency to check sticky fault, no effects and reset recovery. CandidateOnly, Release CLI BuildConfirmed, external execution NotRun. [Protocol](07-interfaces.md#fg-12t29--late-high-byte-response) · [Очередь](../../TEST_TODO.md#fg-12t29--late-high-response).
