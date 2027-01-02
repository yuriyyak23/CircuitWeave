# CWFunctionalGapPlan

План ведёт пакеты от исходного C# до проверенного потребителя. Whole CPU имеет приоритет при наличии закреплённого входа и независимых ожиданий. Для остальных пакетов [матрица](matrix.md) связывает возможности языка, управления, памяти и аппаратных ресурсов с фазами и владельцами.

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

| Граница | Текущий штатный путь | Следующее свидетельство |
|---|---|---|
| T29/RW48 · FG-01…06/12/14/15 | `pipeline preview-cpu-step` для STA-first STA/NOP. Выбор ветви идёт по байту фактической памяти, STA использует текущее A. Native и CIRCT имеют отдельные пути экспорта и импорта наблюдений. | CPU/Host передают закреплённые request, capture, образ 64 КиБ и независимые ожидания. Владелец цели закрепляет серийный календарь. Для reset/store нужны отдельные наблюдения внешней RAM. Для NOP-first требуется отдельный SEM-допуск. [T29](../../TEST_TODO.md#t29rw48--live-cpustep-stanop) |
| C622/C623/C624 · T35/RW53 | Mixed preview, пара HWIR, retention и EXT03 имеют отдельные штатные пути. Два mixed окна описаны как предложения. | CPU/sample owner утверждает SEM1/SEM2 и независимые ожидания STA → CMA → STA → NOP; compiler owner закрепляет конфигурацию, Host/HB — pins одной попытки. Preview, HWIR, cold-open, EXT03, физические отчёты и Studio проверяются отдельно. [Фаза 03](03-cpu-schedule.md#c624-смешанный-checkpoint-и-rtl) · [SEM1/SEM2](SEM1-SEM2-independent-vectors.md) |
| C593 · RW47/T28 | `compare-cpu-window` открывает закреплённые пары и проверяет изоляцию осей и календари обеих схем. | Измерить ранние ключи после отдельных изменений source/reference/options и после изменения только физического профиля. CPU/Host и владелец цели передают запросы, профили и пары checkpoint. [C593](../../TEST_TODO.md#c593--rw47t28-comparison-axes-v1) |

## Ближайшие открытые пакеты

| Пакет | Ближайший проверяемый результат |
|---|---|
| G0 · clean checkout/P15 | CPU/HB owner предоставляет утверждённые binding manifest/lock, origin и pins. Core CI сверяет tracked inputs и отдельно запускает адресный P15 для исправленного дерева. Локальная сверка ссылок прошла. Штатный P15 для исправленного дерева NotRun. [Входы и P15](../../TEST_TODO.md#g0--tracked-p15-and-local-binding-inputs) |
| FG-05/06 · A06/C552 | `scalar-mapping-v4` проверяет назначение conditional unit и производных operand Select. Studio ReaderReady, Core WriterReady. Kernel/target предоставляют pinned C# и schedule с реальным маршрутом, затем Studio проверяет точные v4 bytes в live и cold чтении. Обмен NotRun. [Фаза 03](03-cpu-schedule.md#fg-0506c552--narrow-comparator-routes) · [Очередь](../../TEST_TODO.md#fg-0506c552--v4-conditional-unit-reservation) |
| FG-04 · C550/M01 | Сверить signed RAM address form и `AND→ADD→AND` для чтения и записи в лимите 14 узлов HWIR, затем подтвердить существующий SV путь. Retained BIR должен сохранить write guard, OldData/NewData и hold прежнего выхода. Нужны независимые CLR адреса и Host/Linux captures. Приёмка NotRun. [HWIR/SV](02-control-memory.md#fg-04c550--inner-mask-hwir-consumer) · [Retained guard/hold](02-control-memory.md#fg-04c550--retained-control-and-hold) · [Очередь](../../TEST_TODO.md#fg-04c550--retained-control-and-hold) |
| T36/RW54 · FG-04/07/11/14 | Сверить именованные reset и retirement images двух аллокаций одного BIR, затем pre-edge intent, событие записи и Q выбранного банка на четырёх native/CIRCT захватах. Kernel owner передаёт независимые векторы, Core RAM — закреплённые BIR и аллокации, Host/Linux — захваты, VCD map и tool pins. [HWIR](../../TEST_TODO.md#t36rw54--named-bank-history-v3) · [RTL](../../TEST_TODO.md#t36rw54--guarded-ram-circt-write-probe-parity-v1) |
| T31/RW50 · FG-13/14 | Host/EDA предоставляет exact mapped netlists и report bundles для обеих схем одной попытки, с одинаковыми clock/SDC/Liberty/PDK/corner/tool pins. Cold reader связывает mapped input с RTL и выдаёт только `ReportOnly`; mapped provenance и PPA остаются разными границами. Дельты проверяются точно; если разность потребовала бы округления — `FG-CPU-WINDOW-PHYSICAL-PAIR`. Измерения и qualification NotRun. [Фаза 08](08-ppa-backends.md#t31rw50--cpu-mapped-input-capture-v1) · [Дельты](../../TEST_TODO.md#t31rw50--exact-physical-deltas) |
| FG-06/08/09/14 | Elastic FixedPipeline имеет native/CIRCT wrapper pair и компактный план EXT03 v2. Dual elastic закрепляет пути двух экземпляров и теги арбитража. Для приёмки нужны независимые ready/valid сценарии и Host captures. [Фаза 05](05-hierarchy-channels.md) · [Архитектура CIRCT](architecture-4-circt.md) |
| F00 · FG-HB/S01…08 | Core выдаёт `cw.nop-reader-ready/v1`, HB и Studio Contracts имеют читатели. Сквозной обмен требует Host custody и независимого контекста одной попытки. Потребление и отображение в Studio Integration/UIv2 проверяются отдельно. [Фаза 00](00-capture-studio.md) |
| T34/RW52 · FG-00/S07 | Runtime reader проверяет закреплённые state/trace и receipt. Для публикации нужны same-attempt custody и authority от HB/Host и согласованный consumer Studio. [Очередь](../../TEST_TODO.md#t34rw52--cpu-runtime-receipt-v1) |
| FG-01…04/07…12/15/16 | Пока внешние пакеты ждут входов, выбирать независимые расширения из матрицы по готовности исходника, цели и проверяемого потребителя. |

Для пакетов A01–A07 используй [решения по аудиту](audit-5-review.md#решения-по-a01a07). Детали CI job и проверки tracked, локальных и приобретаемых workflow входов ведутся в [очереди G0](../../TEST_TODO.md#g0--clean-checkout-inputs-и-p15).

Механизм в исходниках, сборка, исполнение, внешний обмен, runtime и квалификация учитываются отдельно. SourceReviewed означает сверку исходников. BuildConfirmed относится к конфигурации и ревизии сборки в очереди. NotRun обозначает невыполненную проверку. Synthetic описывает происхождение входа. CandidateOnly не подтверждает публикацию или квалификацию. Команды, ревизии и наблюдения ведутся в очереди. Межпроектный статус определяется handoff по ID и версии. [Матрица](matrix.md) · [Очередь проверок](../../TEST_TODO.md#cw-functional-gap-acceptance) · [RepairPlan CURRENT](../RepairPlan/CURRENT.md) · [Core/HB](../RepairPlan/handoff-core-hb.md) · [Studio](../RepairPlan/handoff-studio.md) · [ADR-0031](../../adr/ADR-0031-optional-qualification.md)
