
# Функциональный Gap Analysis: CircuitWeave vs C\# HLS

Ниже — сравнительная матрица возможностей **генерации аппаратуры**, которыми обладают KiwiC, Hastlayer, Quokka и SharpHDL, но которые в CircuitWeave Core отсутствуют либо реализованы с существенными ограничениями.

За основу взят актуальный срез Core `64eca38a`, документация проекта, выборочные исходники Roslyn frontend и Architecture Synthesis, а также документация конкурентов.

### Обозначения

- (Есть) — реализованный функционал в указанной области применения.
- (Частично) — ограниченный профиль, неполная реализация или специальные требования к входному коду.
- (Нет) — общий механизм генерации не обнаружен.
- (Н/Д) — недостаточно данных для оценки.

Отдельно учитываю, что наличие примитива в HWIR или структурном `HwComponent` ещё не означает, что компилятор автоматически генерирует этот примитив из обычного C\# кода.

# 1. Типы данных и арифметические операции

| ID | Тип или операция | KiwiC | Hastlayer | SharpHDL¹ | CW Core |
|--------|--------|--------|--------|--------|--------|
| T01 | `bool`, целые 8/16/32 бит | ✅ | ✅ | ✅ | ✅ |
| T02 | `long`, `ulong` | ✅ | ✅ | Частично | ✅ |
| T03 | Произвольная разрядность целых чисел | ✅ | — | ✅ DSL | ⚠️ Структурный API |
| T04 | `float` — IEEE 754 binary32 | ✅ | ❌ | ✅ Специальный FU | ❌ HLS |
| T05 | `double` — IEEE 754 binary64 | ✅ | ❌ | Н/Д | ❌ HLS |
| T06 | Fixed-point арифметика | ✅ | ✅ Fix64 | ✅ DSL | ⚠️ Целочисленная реализация |
| T07 | Пользовательские числовые типы | ✅ | ✅ | ✅ DSL | ⚠️ |
| T08 | Перегруженные операторы | ✅ | ✅ | ✅ DSL / UBits | ⚠️ |
| T09 | `enum` с оптимизацией разрядности | ✅ | Н/Д | Частично | ⚠️ Не общий механизм |
| T10 | `+`, `-`, `*` | ✅ | ✅ | ✅ | ✅ |
| T11 | `/`, `%` | ✅ | Н/Д | ✅ | ⚠️ Guarded scalar profiles |
| T12 | Побитовые операции, сдвиги | ✅ | ✅ | ✅ | ✅ |
| T13 | General checked arithmetic | Н/Д | Н/Д | ✅ Fault для поддерживаемых форм | ⚠️ |
| T14 | Runtime arithmetic fault contract | Н/Д | Ограниченно | ✅ | ⚠️ |
| T15 | SIMD-подобные операции | Через параллелизм | ✅ | ✅ Специализированные операции | ⚠️ Нет общего lowering |
| T16 | Специализированные DSP/FPU | ✅ | Частично | ✅ | ⚠️ Ограниченная модель FU |

¹ Далее под SharpHDL подразумевается проект [jeffadickson/SharpHDL](https://github.com/jeffadickson/SharpHDL), если не указано иное.

KiwiC документирует поддержку `float`, `double`, целых произвольной разрядности и пользовательской арифметики. Hastlayer поддерживает пользовательские структуры и перегруженные операторы, но не нативный floating-point.  [cl.cam.ac.uk](https://www.cl.cam.ac.uk/research/srg/han/hprls/orangepath/manual/kiwic/node6.html?utm_source=chatgpt.com) [cl.cam.ac.uk](https://www.cl.cam.ac.uk/research/srg/han/hprls/orangepath/kiwic-demos/kiwi-posit-unum-and-custom-arithmetics/?utm_source=chatgpt.com) [GitHub](https://github.com/Lombiq/Hastlayer-SDK/blob/dev/Docs/WorkingWithHastlayer.md?utm_source=chatgpt.com)

**Основные пробелы CW\:**

- полноценный синтез floating-point;
- fixed-point как типизированная семантика, а не только ручной целочисленный расчёт;
- аппаратная специализация числовых типов;
- универсальная поддержка деления, остатка и арифметических ошибок во всех применимых профилях;
- генерация специализированных многотактовых арифметических устройств.

Для Intel 8080 floating-point практически не нужен, но для DSP, матричных вычислений и современных CPU это важное направление.

# 2. Объектная модель C\# и межпроцедурный анализ

Для автоматического синтеза уже существующих программных эмуляторов это наиболее важная группа.

| ID | Объект или операция C\# | У кого присутствует | CW Core сейчас | Приоритет |
|--------|--------|--------|--------|--------|
| O01 | Пользовательские `struct` | KiwiC, Hastlayer, SharpHDL | ✅ В ограниченных профилях | — |
| O02 | Вложенные структуры и поля | KiwiC, Hastlayer | ⚠️ Поддерживаемые пути полей | P1 |
| O03 | Экземпляры `class` | KiwiC, Hastlayer | ⚠️ Ограниченные receivers | P0 |
| O04 | Несколько независимых экземпляров одного класса | KiwiC, Hastlayer | ⚠️ Не общий механизм | P0 |
| O05 | Передача объектов между методами | KiwiC, Hastlayer | ⚠️ Bounded helper calls | P0 |
| O06 | Объекты, содержащие ссылки на другие объекты | KiwiC | ⚠️ Ограниченные nested paths | P0 |
| O07 | Массивы объектов и структур | KiwiC, Hastlayer | ❌ Общий HLS-механизм | P1 |
| O08 | Анализ идентичности объектов | KiwiC | ⚠️ Ограниченный storage identity | P0 |
| O09 | Анализ ссылок и aliasing | KiwiC | ⚠️ Same-receiver / disjoint banks | P0 |
| O10 | `new` с определяемым при компиляции количеством объектов | KiwiC, Hastlayer | ⚠️ Специальные локальные формы | P0 |
| O11 | Ограниченное динамическое выделение памяти | KiwiC, экспериментально Kiwi 2 | ❌ | P3 |
| O12 | Вызовы instance-методов | KiwiC, Hastlayer | ⚠️ Ограниченные случаи | P0 |
| O13 | Статическая специализация типов и вызовов | KiwiC | ⚠️ Не общий механизм | P1 |
| O14 | Динамический выбор вызываемого метода через делегат | KiwiC | ❌ Общий lowering | P1 |
| O15 | `Func<>`, `Action<>`, closures | KiwiC | ❌ Общий lowering | P1 |
| O16 | `ref`, `out` | Hastlayer | ⚠️ Отдельные допустимые формы | P0 |
| O17 | Перегруженные пользовательские операторы | KiwiC, Hastlayer | ⚠️ BIR ограничен встроенными операциями | P1 |
| O18 | Рекурсия с ограниченной глубиной | KiwiC, Hastlayer | ❌ Общий механизм | P2 |
| O19 | Пользовательские конструкторы | KiwiC, Hastlayer | ⚠️ Ограниченная инициализация | P1 |
| O20 | Интерфейсные вызовы с конечным набором реализаций | KiwiC — аналогичный механизм dynamic dispatch | ❌ Общий механизм | P1 |

KiwiC содержит особенно интересный механизм преобразования делегатов в конечный набор аппаратно выбираемых функций. Динамический вызов может быть представлен идентификатором функции и соответствующей управляющей логикой.  [cl.cam.ac.uk](https://www.cl.cam.ac.uk/research/srg/han/hprls/orangepath/timestable-demo/kiwi-hof-delegates/?utm_source=chatgpt.com)

Hastlayer документирует передачу объектов между функциями и хранение объектов в массивах, хотя не поддерживает произвольное наследование и самореферентные структуры.  [GitHub](https://github.com/Lombiq/Hastlayer-SDK/blob/dev/Docs/WorkingWithHastlayer.md?utm_source=chatgpt.com)

**Для CircuitWeave эти пробелы должны закрываться в рамках существующего Semantic Core и BIR (AD-03), а не введением параллельного компилятора объектов.**

Источники CW: [Semantic Slices](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/roadmap/unified-refactoring/08_SEMANTIC_SLICES.md), [Compiler Domain](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/current/COMPILER_DOMAIN.md)\.

# 3. Массивы, память и хранение состояния

| ID | Функционал | У кого присутствует | CW Core | CW Studio | Приоритет |
|--------|--------|--------|--------|--------|--------|
| M01 | Одномерные массивы | KiwiC, Hastlayer, SharpHDL | ⚠️ Bounded RAM | ⚠️ | P0 |
| M02 | Многомерные массивы | KiwiC | ❌ Общий lowering | ❌ | P1 |
| M03 | Jagged arrays | KiwiC — через wrappers | ❌ Общий lowering | ❌ | P2 |
| M04 | Размер массивов, вычисляемый при компиляции | KiwiC, Hastlayer | ⚠️ | ⚠️ | P1 |
| M05 | Автоматический выбор RAM или регистров | KiwiC | ⚠️ Профильный | ⚠️ | P0 |
| M06 | Автоматическое размещение во внешней DRAM | KiwiC | ❌ Общий механизм | ❌ | P1 |
| M07 | Массивы пользовательских структур | KiwiC, Hastlayer | ❌ Общий lowering | ❌ | P1 |
| M08 | `Array.Copy` | Hastlayer — ограниченно | Н/Д | Н/Д | P2 |
| M09 | Shared memory между исполнителями | KiwiC | ⚠️ RAM banks | ⚠️ | P1 |
| M10 | Пересекающиеся представления памяти | KiwiC — анализ ссылок с ограничениями | ⚠️ Неизвестный alias отклоняется | ❌ | P0 |
| M11 | Автоматическое распределение RAM-портов | KiwiC | ⚠️ Bounded RAM allocation | ⚠️ | P0 |
| M12 | True dual-port RAM | SharpHDL | ⚠️ Не общий behavioral lowering | ⚠️ | P1 |
| M13 | Автоматическое partitioning и banking | KiwiC, SharpHDL | ⚠️ Ограниченные банки | ⚠️ | P1 |
| M14 | Block/cyclic reshaping массивов | SharpHDL | ❌ Общий механизм | ❌ | P1 |
| M15 | Автоматическая генерация интерфейса внешней памяти | KiwiC | ❌ Общий механизм | ❌ | P0 |
| M16 | FIFO и очереди с аппаратным состоянием | SharpHDL, Quokka | ⚠️ Примитивы и IP, не общий lowering | ⚠️ | P0 |
| M17 | Синтез ограниченной динамической кучи | KiwiC — экспериментальная поддержка | ❌ | ❌ | P3 |
| M18 | Аппаратная реализация стековых структур | KiwiC — ограниченная рекурсия | ⚠️ Можно описать вручную | ❌ Автогенерация | P2 |

### Принципиальное отличие KiwiC

KiwiC способен выбирать между различными способами физической реализации массива в зависимости от его размера и настроек компиляции: от набора триггеров до внутренней RAM и внешней памяти.

CircuitWeave уже располагает основой для аналогичного механизма — Memory SSA, logical storage identity, RAM allocation plans и архитектурными вариантами, — но область их применения необходимо существенно расширить.

Особенно показательно текущее ограничение CW: глубина до 64 в поддерживаемых SDK RAM-профилях, до 16 в циклическом CLI/publication workflow. Это не предел всех возможных аппаратных компонентов CW, но существенное ограничение автоматического behavioral RAM lowering.

Для сравнения: полное адресное пространство Intel 8080 составляет 65 536 байт.

Источники: [KiwiC Memory Mapping](https://www.cl.cam.ac.uk/research/srg/han/hprls/orangepath/timestable-demo/offchip.html), [CW Core Architecture Search Handoff](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/current/CORE_ARCHITECTURE_SEARCH_HANDOFF.md)\.

# 4. Управляющие конструкции и генерация автоматов

| ID | Конструкция | KiwiC | Hastlayer | SharpHDL | CW Core |
|--------|--------|--------|--------|--------|--------|
| C01 | `if`, `else`, `switch` | ✅ | ✅ | ✅ | ✅ Поддерживаемые формы |
| C02 | `for` с константной границей | ✅ | ✅ | ✅ | ✅ |
| C03 | Runtime `for` | ✅ | ✅ | ✅ | ⚠️ |
| C04 | Runtime `while` | ✅ | ✅ | ✅ | ⚠️ |
| C05 | `do/while` | ✅ | Н/Д | ✅ | ⚠️ Не общий профиль |
| C06 | Вложенные runtime-циклы | ⚠️ | ⚠️ | ✅ В sequential subset | ⚠️ |
| C07 | `break`, `continue`, ранний `return` | ✅ | Н/Д | ✅ | ⚠️ |
| C08 | Бесконечный управляющий цикл | ✅ | Н/Д | ⚠️ | ⚠️ Явный clocked transition |
| C09 | Генерация FSM из программного CFG | ✅ | ✅ | ✅ | ⚠️ Bounded RAM/FSM |
| C10 | Loop-carried scalar dependencies | ✅ | Частично | ✅ | ⚠️ |
| C11 | Loop-carried memory dependencies | ✅ | Частично | ⚠️ | ⚠️ |
| C12 | Произвольный межпроцедурный CFG | ⚠️ | ⚠️ | ⚠️ | ⚠️ |
| C13 | Аппаратный watchdog для runtime-loop | Н/Д | Н/Д | ✅ | ⚠️ Ограниченные timing bounds |
| C14 | Runtime-рекурсия с заданной глубиной | ⚠️ | ✅ | ❌ | ❌ |
| C15 | Произвольные CLR-исключения | ❌ | ❌ | ❌ | ❌ |

SharpHDL имеет показательный механизм `CilCompiler.BuildSequential`, преобразующий поддерживаемые runtime-циклы, ветвления и переходы в последовательную аппаратную машину с watchdog и явным контрактом запуска/завершения. См. [Sequential CIL](https://github.com/jeffadickson/SharpHDL/blob/main/SEQUENTIAL_CIL.md)\.

Здесь CircuitWeave уже имеет большую часть необходимых фундаментальных сущностей\:

- CFG;
- Scalar SSA;
- Memory SSA;
- BIR interpreter;
- Transaction FSM;
- state materialization;
- механизмы scheduling.

Основной недостаток — **ограниченные комбинации допустимых форм исходного C\#**, а не отсутствие самих архитектурных механизмов.

# 5. Scheduling, allocation и автоматический синтез микроархитектуры

| ID | Функционал генерации | У кого присутствует | CW Core | CW Studio | Приоритет |
|--------|--------|--------|--------|--------|--------|
| A01 | Автоматический sequencer из последовательного кода | KiwiC, SharpHDL | ⚠️ | ⚠️ | P0 |
| A02 | Автоматический scheduling произвольного BIR | KiwiC — для своего subset | ⚠️ Профильный | ⚠️ | P0 |
| A03 | Dedicated functional units | KiwiC, SharpHDL | ✅ | ✅ | — |
| A04 | Resource sharing между взаимоисключающими ветвями | HLS-аналоги | ⚠️ | ⚠️ | P0 |
| A05 | Temporal resource sharing | KiwiC, SharpHDL | ⚠️ | ⚠️ | P0 |
| A06 | Разные операции в одном физическом FU | SharpHDL — специализированные блоки | ⚠️ | ⚠️ | P0 |
| A07 | Multi-cycle functional units | KiwiC, SharpHDL | ⚠️ | ⚠️ | P1 |
| A08 | Планирование с учётом RAM latency | KiwiC | ⚠️ | ⚠️ | P0 |
| A09 | Планирование с несколькими RAM-портами | KiwiC | ⚠️ | ⚠️ | P1 |
| A10 | Register colouring / переиспользование временных регистров | KiwiC | Н/Д Общий механизм | Н/Д | P1 |
| A11 | Обычный fixed pipeline | SharpHDL | ✅ В поддерживаемом профиле | ✅ | — |
| A12 | Modulo scheduling циклов | SharpHDL | ⚠️ Аналитические сертификаты | ⚠️ | P1 |
| A13 | Физический loop pipeline с несколькими активными итерациями | Развитые HLS-компиляторы | ❌ Общая реализация | ❌ | P1 |
| A14 | Автоматические elastic pipelines | SharpHDL — stream blocks | ⚠️ Fixed pipeline wrapper | ⚠️ | P1 |
| A15 | Независимый backpressure отдельных стадий | SharpHDL | ⚠️ Не общий механизм | ❌ Общий режим | P1 |
| A16 | Rate-driven DSP/dataflow scheduling | SharpHDL | ❌ Общий механизм | ❌ | P2 |
| A17 | Scheduling с автоматическим размещением данных в памяти | KiwiC | ⚠️ | ⚠️ | P1 |
| A18 | Target-dependent resource binding | KiwiC, SharpHDL | ⚠️ | ⚠️ | P1 |
| A19 | Прогнозирование достижимой производительности | KiwiC | ⚠️ Структурные оценки | ⚠️ | P2 |
| A20 | Автоматический поиск по измеренным PPA | Не установлен у рассматриваемых аналогов в полном объёме | ⚠️ Структурный DSE | ⚠️ | P1 |

Важно: A20 является собственным перспективным направлением CircuitWeave, а не доказанным отставанием от конкретного конкурента.

## Сравнение зрелости архитектурных механизмов

Качественная экспертная оценка ширины функционала. Не измерение производительности.

| Архитектурный механизм | KiwiC | SharpHDL | CW Core |
|--------|--------|--------|--------|

1 — узкий профиль; 2 — несколько поддерживаемых механизмов; 3 — относительно развитое направление. Оценки не отражают степень независимой верификации.

Источники: [KiwiC](https://www.cl.cam.ac.uk/~djg11/kiwi/), [SharpHDL Feature Matrix](https://github.com/jeffadickson/SharpHDL/blob/main/docs/FEATURE_PARITY.md), [CircuitWeave Core](https://github.com/yuriyyak23/CircuitWeave)\.

# 6. Параллелизм, каналы, иерархия и интерфейсы

| ID | Функционал | У кого присутствует | CW Core | CW Studio | Приоритет |
|--------|--------|--------|--------|--------|--------|
| P01 | Синтез нескольких программных потоков исполнения | KiwiC | ❌ Общий lowering | ❌ | P1 |
| P02 | Ограниченный TPL parallelism | Hastlayer | ❌ | ❌ | P2 |
| P03 | Автоматическая генерация независимых аппаратных исполнителей | KiwiC, SharpHDL | ⚠️ | ⚠️ | P1 |
| P04 | Межмодульные каналы | KiwiC, SharpHDL | ⚠️ HwChannel / специальные формы | ⚠️ | P1 |
| P05 | Blocking read/write → ready/valid | KiwiC, SharpHDL | ❌ Общий lowering | ❌ | P1 |
| P06 | FIFO между асинхронными доменами | SharpHDL | ⚠️ IP-кандидаты | ⚠️ | P2 |
| P07 | Автоматический арбитраж общего ресурса | KiwiC, SharpHDL | ⚠️ Ограниченные планы | ⚠️ | P1 |
| P08 | Параметрические аппаратные компоненты | Quokka, SharpHDL | ✅ Структурный API | ⚠️ | P1 |
| P09 | Иерархический синтез нескольких behavioral roots | KiwiC, SharpHDL | ⚠️ | ⚠️ | P1 |
| P10 | Несколько clock domains | SharpHDL | ⚠️ Модель и контракты | ⚠️ | P2 |
| P11 | Генерация CDC компонентов | SharpHDL | ⚠️ Структурные/IP возможности | ⚠️ | P2 |
| P12 | AXI4 / AXI4-Stream | SharpHDL | ⚠️ Нет общего адаптера синтеза | ⚠️ | P1 |
| P13 | Wishbone | SharpHDL | Н/Д | Н/Д | P2 |
| P14 | Автоматические интерфейсные адаптеры | KiwiC, SharpHDL | ⚠️ | ⚠️ | P1 |
| P15 | DMA с burst-транзакциями | SharpHDL | ❌ Общий механизм не обнаружен | ❌ | P2 |
| P16 | IP-XACT import/export для аппаратной композиции | KiwiC | ⚠️ IP-контракты; сопоставимый полный поток не установлен | ⚠️ | P2 |

Эта группа особенно важна для перехода от генерации одиночного процессора к генерации полноценных SoC и многокомпонентных вычислительных архитектур.

Источники: [SharpHDL](https://github.com/jeffadickson/SharpHDL), [KiwiC](https://www.cl.cam.ac.uk/~djg11/kiwi/), [CW Reusable IP](https://github.com/yuriyyak23/CircuitWeave/blob/master/docs/implementation/EXT10_ReusableIp.md)\.

# 7. Специализированные аппаратные объекты

Здесь учитывается наличие генератора или строительного блока у конкурента. Это не обязательно означает автоматическое распознавание алгоритма из произвольного C\#.

| Аппаратный объект | KiwiC | Quokka | SharpHDL | CW Core |
|--------|--------|--------|--------|--------|
| ALU / Integer datapath | ✅ | ✅ | ✅ | ✅ |
| Registers | ✅ | ✅ | ✅ | ✅ |
| Register File | ✅ | ✅ | ✅ | ✅ Ограниченные формы |
| ROM | ✅ | ✅ | ✅ | ✅ Ограниченные формы |
| SRAM | ✅ | ✅ | ✅ | ⚠️ Bounded RAM |
| BRAM inference | ✅ | FPGA-примеры | ✅ | ⚠️ Не подтверждён общий маршрут |
| External DRAM interface | ✅ | Н/Д | Через модули | ❌ Общая генерация |
| Integer multiplier | ✅ | ✅ | ✅ | ✅ |
| Multi-cycle arithmetic unit | ✅ | Н/Д | ✅ | ⚠️ |
| Floating-point unit | ✅ | Н/Д | ✅ FP32 | ❌ Общий HLS |
| FIFO | ✅ Через каналы | Н/Д | ✅ | ⚠️ |
| Arbiter | ✅ Через общие ресурсы | Н/Д | ✅ | ⚠️ |
| Skid buffer | Н/Д | Н/Д | ✅ | ⚠️ Elastic wrapper |
| AXI4 burst master | Н/Д | Н/Д | ✅ | ❌ Общая генерация |
| DSP pipeline | ✅ | Н/Д | ✅ | ⚠️ |
| FIR filter | Возможен HLS | Возможен RTL | ✅ Rate-driven | ⚠️ Нет профильного planner |
| FFT | Возможен HLS | Н/Д | ✅ In-place radix-2 | Н/Д |
| Stencil line buffer | Н/Д | Н/Д | ✅ | ❌ Механизм не обнаружен |
| CPU | Не найден пример | ✅ RISC-V | ✅ Z80, RISC-V | ✅ Intel 8080 |
| SoC | Поддержка композиции | ✅ | ✅ | ⚠️ |
| Multi-core hardware из нескольких программных workers | ✅ С ограничениями | Н/Д | ⚠️ | ❌ Общий lowering |

# 8. Backend и выходные форматы

| Функционал | У кого присутствует | CW Core / Studio |
|--------|--------|--------|
| Verilog / SystemVerilog | Все рассмотренные HLS/HDL-проекты | ✅ SystemVerilog |
| VHDL | Quokka, Hastlayer | ❌ Нативный общий emitter не обнаружен |
| SystemC behavioral model | KiwiC | ❌ |
| SystemC RTL model | KiwiC | ❌ |
| RTLIL | SharpHDL | ❌ Нативный emitter не установлен |
| IP-XACT | KiwiC | ⚠️ Отдельные IP-механизмы |
| AIG gate-level IR | SharpHDL | ❌ Собственная общая генерация не установлена |
| C99 cycle-level model | SharpHDL | ❌ Не установлен самостоятельный emitter |
| FPGA bitstream pipeline | Quokka, KiwiC, Hastlayer, SharpHDL | ⚠️ Внешние инструменты и ограниченные профили |
| ASIC physical flow | CircuitWeave имеет Whole 8080 демонстрацию | ✅ Внешний SKY130 эксперимент; ⚠️ встроенный Studio workflow |

Поддержка дополнительных выходных форматов полезна, но её приоритет ниже развития BIR, памяти и Architecture Synthesis Engine. Нет необходимости дублировать Yosys, CIRCT или другие внешние backend-компоненты там, где их можно корректно интегрировать.

---

# 9. Предлагаемый целевой функционал в рамках Architecture 4.0

Вместо создания десятков новых независимых подсистем я бы распределил выявленные возможности по существующим архитектурным доменам.

| Пакет | Направление развития | Архитектурный домен | Приоритет |
|--------|--------|--------|--------|
| GAP-01 | General object identity, instances, aliasing | AD-03 | P0 |
| GAP-02 | Межпроцедурный BIR, instance calls, ordered effects | AD-03 | P0 |
| GAP-03 | General control flow и автоматический sequencer | AD-03/04 | P0 |
| GAP-04 | General arrays, memory regions, RAM, external memory | AD-03/04 | P0 |
| GAP-05 | Multi-opcode FU и универсальный resource sharing | AD-04/05 | P0 |
| GAP-06 | Автоматический memory/FU scheduling | AD-04/05 | P0 |
| GAP-07 | Циклический scheduling, modulo FPGA/ASIC pipelines | AD-04/05 | P1 |
| GAP-08 | Generic multi-root composition, hierarchy | AD-04/05 | P1 |
| GAP-09 | Concurrent execution, FIFO, channels | AD-03/04/05 | P1 |
| GAP-10 | Fixed-point, floating-point, custom arithmetic | AD-03/04 | P1 |
| GAP-11 | RAM partitioning, banking, reshaping | AD-04/05 | P1 |
| GAP-12 | External interfaces, AXI, DMA, protocol adapters | AD-04/05 | P1–P2 |
| GAP-13 | Target-aware PPA optimization | AD-05 | P1–P2 |
| GAP-14 | Расширение выходных форматов | Backend | P2 |
| GAP-15 | Bounded recursion, delegates, dynamic dispatch | AD-03 | P1–P3 |
| GAP-16 | Экспериментальная динамическая память | AD-03/04 | P3 |

Эти GAP-пакеты являются моей предлагаемой группировкой. Это не уже существующие ID roadmap CircuitWeave и не предложение перехода к Architecture 5.0.

## 10. Что необходимо добавить в CW Studio

Studio не должен самостоятельно реализовывать HLS. Его задача — предоставлять доступ к новым возможностям Core и визуализировать результаты.

| Стадия Studio | Недостающий функционал |
|--------|--------|
| S01 — C\# Sources | Граф объектов, call graph, storage identity, диагностика неподдерживаемых C\# конструкций |
| S02 — Bindings &amp; IP | Выбор моделей памяти, FU, портов, каналов, числовых форматов и интерфейсов |
| S03 — HWIR | Представление объектов, банков RAM, арбитров, циклических FSM, FU и межмодульных связей |
| S04 — Optimization | Универсальный resource allocation editor, scheduling, loop pipelining, общие DSE-варианты |
| S05 — SystemVerilog | Дополнительные backend-форматы, экспорт отдельных компонентов и интерфейсов |
| S06 — Simulation | Наблюдение нескольких транзакций, memory traffic, stalls, backpressure, независимые исполнители |
| S07 — Verification | Проверка семантики объектов, aliasing, memory ordering, scheduler и resource sharing |
| S08 — Physical Design | Измеренный PPA сравнительных вариантов, автоматизированный выбор архитектуры |

# 11. Приоритет именно для синтеза CPU из программного эмулятора

## Рекомендуемая последовательность развития

Для непосредственного синтеза `Cpu.Step` Intel 8080 и впоследствии программной модели HybridCPU-v2 наиболее критичны первые четыре направления.

Не следует начинать с floating-point, динамической кучи, реализации полного CLR или десятков аппаратных протоколов.

# 12. Общая оценка

| Направление | Наиболее полезный аналог для изучения |
|--------|--------|
| Объектная модель программного кода | KiwiC, Hastlayer |
| Ссылки, делегаты и dynamic dispatch | KiwiC |
| Автоматическое размещение памяти | KiwiC |
| Пользовательские числовые типы | KiwiC, Hastlayer |
| Floating-point | KiwiC, SharpHDL |
| Runtime loops и автоматические FSM | KiwiC, SharpHDL |
| Modulo scheduling | SharpHDL |
| DSP, FIR, FFT, FPU | SharpHDL |
| Каналы и concurrent HLS | KiwiC, SharpHDL |
| CDC, FIFO, AXI, DMA | SharpHDL |
| Структурная CPU/SoC-композиция | Quokka, SharpHDL |
| Единый BIR и варианты микроархитектуры | Собственная Architecture 4.0 CircuitWeave |
| Инкрементальная инженерная среда | Собственные механизмы CircuitWeave и Studio |

**Главное отставание CircuitWeave сегодня — не количество типов узлов HWIR и не отсутствие основных арифметических операций. Это ширина программной семантики, которую компилятор способен автоматически преобразовать в архитектурно независимый исполняемый BIR, а затем — в физическую микроархитектуру.**

Значительная часть возможностей конкурентов может быть реализована путём обобщения уже существующих механизмов CircuitWeave, без создания новых конкурирующих архитектурных движков.
