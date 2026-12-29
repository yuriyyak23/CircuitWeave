# Матрица текущего покрытия CWFunctionalGapPlan

## Актуальный статус реализации (2026-12-30)

Матрица ниже сохраняется как справочник будущих capability. Текущий production evidence сведен в [README](README.md): Core reader/export, HB raw-byte reader, Studio CandidateOnly boundary и scheduler guards существуют; runtime, Host custody, qualification и Integrated остаются NotRun. Исторические оценки и Proposed строки нельзя читать как реализованные возможности. Authoritative sources: HEAD/diff, [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md), phase docs и TEST_TODO.

| Позиция аудита | Предмет | Срез аудита | Решение | Задача | Фаза | Владелец | Статус задачи |
|---|---|---|---|---|---|---|---|
| T01 | `bool`, целые 8/16/32 бит | ✅ | Сохранить ширину и signedness в BIR | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| T02 | `long`, `ulong` | ✅ | Проверить границы 64-битного профиля | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| T03 | Произвольная разрядность целых чисел | ⚠️ Структурный API | Явная ширина и правила расширения | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T04 | `float` — IEEE 754 binary32 | ❌ HLS | FP32 и модель округления | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T05 | `double` — IEEE 754 binary64 | ❌ HLS | FP64 отдельной capability | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T06 | Fixed-point арифметика | ⚠️ Целочисленная реализация | Масштаб и переполнение fixed-point | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T07 | Пользовательские числовые типы | ⚠️ | Специализация конечного набора типов | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T08 | Перегруженные операторы | ⚠️ | Связать выбранный Roslyn operator с телом BIR | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T09 | `enum` с оптимизацией разрядности | ⚠️ Не общий механизм | Сужать при доказанном диапазоне | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T10 | `+`, `-`, `*` | ✅ | Сверять переполнение с исходным типом | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| T11 | `/`, `%` | ⚠️ Guarded scalar profiles | Явные signedness, ноль и MinValue/−1 | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T12 | Побитовые операции, сдвиги | ✅ | Сохранить маску сдвига C# | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| T13 | General checked arithmetic | ⚠️ | Расширять по операциям и ширинам | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T14 | Runtime arithmetic fault contract | ⚠️ | Привязать fault к операции и коммиту | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T15 | SIMD-подобные операции | ⚠️ Нет общего lowering | Явные lane width/count и порядок | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| T16 | Специализированные DSP/FPU | ⚠️ Ограниченная модель FU | Связать DSP/FPU с контрактом latency | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| O01 | Пользовательские `struct` | ✅ В ограниченных профилях | Сохранить value-copy при присваивании | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O02 | Вложенные структуры и поля | ⚠️ Поддерживаемые пути полей | Проверить вложенные value/reference пути | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O03 | Экземпляры `class` | ⚠️ Ограниченные receivers | Назначать storage instance | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O04 | Несколько независимых экземпляров одного класса | ⚠️ Не общий механизм | Развести две копии одного типа | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O05 | Передача объектов между методами | ⚠️ Bounded helper calls | Передавать identity через вызов | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Partial · BuildConfirmed |
| O06 | Объекты, содержащие ссылки на другие объекты | ⚠️ Ограниченные nested paths | Разрешать конечные графы ссылок | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O07 | Массивы объектов и структур | ❌ Общий HLS-механизм | Планировать layout структур и индексы объектов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| O08 | Анализ идентичности объектов | ⚠️ Ограниченный storage identity | Стабильный ID места хранения | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O09 | Анализ ссылок и aliasing | ⚠️ Same-receiver / disjoint banks | Доказать alias либо упорядочить/отклонить | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O10 | `new` с определяемым при компиляции количеством объектов | ⚠️ Специальные локальные формы | Развернуть конечные allocation sites | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O11 | Ограниченное динамическое выделение памяти | ❌ | Отложить до модели ограниченной кучи | FG-16 | [Ф09](09-bounded-runtime.md) | Core Memory SSA | Proposed |
| O12 | Вызовы instance-методов | ⚠️ Ограниченные случаи | Привязать фактический receiver | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Partial · BuildConfirmed |
| O13 | Статическая специализация типов и вызовов | ⚠️ Не общий механизм | Специализировать закрытый набор | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| O14 | Динамический выбор вызываемого метода через делегат | ❌ Общий lowering | Конечный набор целей и tag | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| O15 | `Func<>`, `Action<>`, closures | ❌ Общий lowering | Конечная среда захвата и срок жизни | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| O16 | `ref`, `out` | ⚠️ Отдельные допустимые формы | Сохранить link к месту записи | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| O17 | Перегруженные пользовательские операторы | ⚠️ BIR ограничен встроенными операциями | Проверить эффекты пользовательского оператора | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| O18 | Рекурсия с ограниченной глубиной | ❌ Общий механизм | Явная верхняя граница стека | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| O19 | Пользовательские конструкторы | ⚠️ Ограниченная инициализация | Проверить порядок инициализаторов | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Proposed |
| O20 | Интерфейсные вызовы с конечным набором реализаций | ❌ Общий механизм | Закрытый набор реализаций | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| M01 | Одномерные массивы | ⚠️ Bounded RAM | Вывести region и проверяемую глубину | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M02 | Многомерные массивы | ❌ Общий lowering | Плоский layout с проверкой размеров | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M03 | Jagged arrays | ❌ Общий lowering | Ограничить конечным набором подмассивов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M04 | Размер массивов, вычисляемый при компиляции | ⚠️ | Закрепить константы и переполнение размера | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M05 | Автоматический выбор RAM или регистров | ⚠️ Профильный | Зафиксировать выбор реализации по бюджету | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M06 | Автоматическое размещение во внешней DRAM | ❌ Общий механизм | Размещение за явно заданным контроллером | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| M07 | Массивы пользовательских структур | ❌ Общий lowering | Ввести stride и копирование значения | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M08 | `Array.Copy` | Н/Д | Проверить исходный профиль, спланировать копирование перекрывающихся диапазонов | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M09 | Shared memory между исполнителями | ⚠️ RAM banks | Арбитраж разделяемого региона | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M10 | Пересекающиеся представления памяти | ⚠️ Неизвестный alias отклоняется | Учесть общий backing store | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M11 | Автоматическое распределение RAM-портов | ⚠️ Bounded RAM allocation | Назначать порты по календарю | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| M12 | True dual-port RAM | ⚠️ Не общий behavioral lowering | Описать столкновения двух портов | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| M13 | Автоматическое partitioning и banking | ⚠️ Ограниченные банки | Показать mapping и конфликты | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| M14 | Block/cyclic reshaping массивов | ❌ Общий механизм | Проверить block/cyclic адресацию | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| M15 | Автоматическая генерация интерфейса внешней памяти | ❌ Общий механизм | Сперва простой CPU memory port, затем FG-12 | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| M16 | FIFO и очереди с аппаратным состоянием | ⚠️ Примитивы и IP, не общий lowering | Ограниченная очередь, reset и full/empty | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| M17 | Синтез ограниченной динамической кучи | ❌ | Эксперимент с фиксированным бюджетом | FG-16 | [Ф09](09-bounded-runtime.md) | Core Memory SSA | Proposed |
| M18 | Аппаратная реализация стековых структур | ⚠️ Можно описать вручную | Ограниченный стек и отказ переполнения | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| C01 | `if`, `else`, `switch` | ✅ Поддерживаемые формы | Сохранить наблюдаемую ветвь и switch target | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C02 | `for` с константной границей | ✅ | Сохранить принятую границу цикла | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C03 | Runtime `for` | ⚠️ | Счётчик и условие в FSM | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C04 | Runtime `while` | ⚠️ | Проверять условие на входе | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C05 | `do/while` | ⚠️ Не общий профиль | Сохранить первый безусловный проход | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C06 | Вложенные runtime-циклы | ⚠️ | Определить бюджеты вложенности | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C07 | `break`, `continue`, ранний `return` | ⚠️ | Сохранить порядок выходов и эффектов | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C08 | Бесконечный управляющий цикл | ⚠️ Явный clocked transition | Явный clocked service с reset | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C09 | Генерация FSM из программного CFG | ⚠️ Bounded RAM/FSM | Построить состояния из допущенного CFG | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C10 | Loop-carried scalar dependencies | ⚠️ | Phi по фактическим предшественникам | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C11 | Loop-carried memory dependencies | ⚠️ | Memory Phi по региону и ребру | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| C12 | Произвольный межпроцедурный CFG | ⚠️ | Конечный call graph и CFG возврата | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Proposed |
| C13 | Аппаратный watchdog для runtime-loop | ⚠️ Ограниченные timing bounds | Явный счётчик и событие timeout | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| C14 | Runtime-рекурсия с заданной глубиной | ❌ | Ограничить глубину кадров | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| C15 | Произвольные CLR-исключения | ❌ | Отсрочить общий CLR EH, диагностировать границу | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| A01 | Автоматический sequencer из последовательного кода | ⚠️ | Вывести запуск, завершение и удержание | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| A02 | Автоматический scheduling произвольного BIR | ⚠️ Профильный | Расширять класс допустимого BIR по сертификатам | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| A03 | Dedicated functional units | ✅ | Оставить dedicated как исходное сравнение | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A04 | Resource sharing между взаимоисключающими ветвями | ⚠️ | Доказать взаимоисключение активаций | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A05 | Temporal resource sharing | ⚠️ | Проверить непересечение бронирований | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A06 | Разные операции в одном физическом FU | ⚠️ | Назначить opcode и маршрутизацию operands | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A07 | Multi-cycle functional units | ⚠️ | Задать latency, II и valid | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A08 | Планирование с учётом RAM latency | ⚠️ | Учитывать read-to-use и конфликты | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| A09 | Планирование с несколькими RAM-портами | ⚠️ | Назначить независимые reservations портов | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| A10 | Register colouring / переиспользование временных регистров | Н/Д Общий механизм | Сначала установить наличие общего алгоритма, затем проверить live ranges | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| A11 | Обычный fixed pipeline | ✅ В поддерживаемом профиле | Сохранить профиль фиксированной задержки | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling | Proposed |
| A12 | Modulo scheduling циклов | ⚠️ Аналитические сертификаты | Отделить легальность сертификата от materialization | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling | Proposed |
| A13 | Физический loop pipeline с несколькими активными итерациями | ❌ Общая реализация | Версии значений для активных итераций | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling | Proposed |
| A14 | Автоматические elastic pipelines | ⚠️ Fixed pipeline wrapper | Поддержать удержание токенов | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| A15 | Независимый backpressure отдельных стадий | ⚠️ Не общий механизм | Проверить независимый stall стадий | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| A16 | Rate-driven DSP/dataflow scheduling | ❌ Общий механизм | P2, явные скорости и ёмкости | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| A17 | Scheduling с автоматическим размещением данных в памяти | ⚠️ | Совместить размещение и ограничения календаря | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| A18 | Target-dependent resource binding | ⚠️ | Закрепить целевую библиотеку и binding | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| A19 | Прогнозирование достижимой производительности | ⚠️ Структурные оценки | Калибровать прогноз по наблюдениям | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical | Proposed |
| A20 | Автоматический поиск по измеренным PPA | ⚠️ Структурный DSE | Сравнить измерения вариантов, перспектива CW | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical | Proposed |
| P01 | Синтез нескольких программных потоков исполнения | ❌ Общий lowering | Только статически известные workers | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P02 | Ограниченный TPL parallelism | ❌ | Отложить до ограниченного fixed fan-out/join | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P03 | Автоматическая генерация независимых аппаратных исполнителей | ⚠️ | Проверить раздельность состояния исполнителей | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P04 | Межмодульные каналы | ⚠️ HwChannel / специальные формы | Указать producer, consumer, ёмкость | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P05 | Blocking read/write → ready/valid | ❌ Общий lowering | Единичный transfer на ready && valid | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P06 | FIFO между асинхронными доменами | ⚠️ IP-кандидаты | FIFO между доменами с контрактом reset | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P07 | Автоматический арбитраж общего ресурса | ⚠️ Ограниченные планы | Фиксировать fairness и grant | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P08 | Параметрические аппаратные компоненты | ✅ Структурный API | Сохранить structural parameters, ограничить специализации | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P09 | Иерархический синтез нескольких behavioral roots | ⚠️ | Сохранить root → instance → module | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P10 | Несколько clock domains | ⚠️ Модель и контракты | Явно объявлять clock/reset domains | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P11 | Генерация CDC компонентов | ⚠️ Структурные/IP возможности | Выбрать подходящий CDC primitive для вида данных | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| P12 | AXI4 / AXI4-Stream | ⚠️ Нет общего адаптера синтеза | Разделить memory-mapped и stream | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| P13 | Wishbone | Н/Д | Сначала проверить наличие backend и профиль | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| P14 | Автоматические интерфейсные адаптеры | ⚠️ | Проверить ширину, байты и flow control | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| P15 | DMA с burst-транзакциями | ❌ Общий механизм не обнаружен | Ограничить burst, outstanding и ошибки | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| P16 | IP-XACT import/export для аппаратной композиции | ⚠️ IP-контракты; сопоставимый полный поток не установлен | Версионированный subset import/export | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| §7.01 | ALU / Integer datapath | ✅ | Проверить ALU и width при binding | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| §7.02 | Registers | ✅ | Сохранение при stall и reset | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| §7.03 | Register File | ✅ Ограниченные формы | Проверить порты и write visibility | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| §7.04 | ROM | ✅ Ограниченные формы | Ограниченный ROM с pin содержимого | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| §7.05 | SRAM | ⚠️ Bounded RAM | Профильный SRAM с timing | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Proposed |
| §7.06 | BRAM inference | ⚠️ Не подтверждён общий маршрут | Подтвердить конкретной target inference/report | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| §7.07 | External DRAM interface | ❌ Общая генерация | За явно выбранным контроллером | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| §7.08 | Integer multiplier | ✅ | Dedicated и shared реализация одного multiply | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| §7.09 | Multi-cycle arithmetic unit | ⚠️ | Контракт ready/latency/II | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| §7.10 | Floating-point unit | ❌ Общий HLS | Отдельные FP semantic и physical bindings | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| §7.11 | FIFO | ⚠️ | Ёмкость, full и empty | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| §7.12 | Arbiter | ⚠️ | Проверить выбор при конфликте | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| §7.13 | Skid buffer | ⚠️ Elastic wrapper | Удержание payload при stall | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| §7.14 | AXI4 burst master | ❌ Общая генерация | Отложить до принятого burst profile | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| §7.15 | DSP pipeline | ⚠️ | Типизированный datapath и rate contract | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| §7.16 | FIR filter | ⚠️ Нет профильного planner | Профильный planner после rate/числовой семантики | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| §7.17 | FFT | Н/Д | Проверить наличие; кандидат radix-2 после layout/rate | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| §7.18 | Stencil line buffer | ❌ Механизм не обнаружен | Отложить до схемы окон и портового бюджета | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| §7.19 | CPU | ✅ Intel 8080 | Исторический 8080 и общий Cpu.Step разделены | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| §7.20 | SoC | ⚠️ | Композиция после multi-root и интерфейсов | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| §7.21 | Multi-core hardware из нескольких программных workers | ❌ Общий lowering | Только статическая топология workers | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| §8.01 | Verilog / SystemVerilog | ✅ SystemVerilog | Проверять существующий SV по замороженному HWIR | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.02 | VHDL | ❌ Нативный общий emitter не обнаружен | Оценить адаптер и допустимый профиль | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.03 | SystemC behavioral model | ❌ | Отложить до верифицируемой behavioral модели | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.04 | SystemC RTL model | ❌ | Отдельный RTL-level scope и timing | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.05 | RTLIL | ❌ Нативный emitter не установлен | Оценить внешний путь из SV | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.06 | IP-XACT | ⚠️ Отдельные IP-механизмы | Совместить экспорт с контрактом FG-12; витрина FG-14 | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| §8.07 | AIG gate-level IR | ❌ Собственная общая генерация не установлена | Отложить до инструментальной цепочки и проверки эквивалентности | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.08 | C99 cycle-level model | ❌ Не установлен самостоятельный emitter | Отложить до cycle-accurate контракта | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.09 | FPGA bitstream pipeline | ⚠️ Внешние инструменты и ограниченные профили | Закрепить внешние инструменты и part, проверить bitstream | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| §8.10 | ASIC physical flow | ✅ Внешний SKY130 эксперимент; ⚠️ встроенный Studio workflow | Привязать внешний физический flow к exact candidate и PDK | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical | Proposed |
| GAP-01 | General object identity, instances, aliasing | Пакет аудита | Частично: receiver identity внутри выбранного packed-state helper | FG-01 | [Ф01](01-identity-calls.md) | Core Semantic | Partial · BuildConfirmed |
| GAP-02 | Межпроцедурный BIR, instance calls, ordered effects | Пакет аудита | Частично: scalar return в local и ordered helper state writes | FG-02 | [Ф01](01-identity-calls.md) | Core BIR | Partial · BuildConfirmed |
| GAP-03 | General control flow и автоматический sequencer | Пакет аудита | Расширение по критериям фазовой задачи | FG-03 | [Ф02](02-control-memory.md) | Core CFG/FSM | Proposed |
| GAP-04 | General arrays, memory regions, RAM, external memory | Пакет аудита | Partial: source snapshot is shared by hash and reader after size check. Core Release `--no-restore`, SDK 11.0.101, net11.0, host RID win-x64, 0 errors/1085 warnings. Mutation, BOM, normal STA, Host and external caller remain NotRun | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Partial · BuildConfirmed |
| GAP-05 | Multi-opcode FU и универсальный resource sharing | Пакет аудита | Расширение по критериям фазовой задачи | FG-05 | [Ф03](03-cpu-schedule.md) | Core Allocation | Proposed |
| GAP-06 | Автоматический memory/FU scheduling | Пакет аудита | Расширение по критериям фазовой задачи | FG-06 | [Ф03](03-cpu-schedule.md) | Core Scheduling | Proposed |
| GAP-07 | Циклический scheduling, modulo FPGA/ASIC pipelines | Пакет аудита | Расширение по критериям фазовой задачи | FG-07 | [Ф04](04-loop-banking.md) | Core Scheduling | Proposed |
| GAP-08 | Generic multi-root composition, hierarchy | Пакет аудита | Расширение по критериям фазовой задачи | FG-08 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| GAP-09 | Concurrent execution, FIFO, channels | Пакет аудита | Расширение по критериям фазовой задачи | FG-09 | [Ф05](05-hierarchy-channels.md) | Core Architecture | Proposed |
| GAP-10 | Fixed-point, floating-point, custom arithmetic | Пакет аудита | Расширение по критериям фазовой задачи | FG-10 | [Ф06](06-numerics.md) | Core Numeric/FU | Proposed |
| GAP-11 | RAM partitioning, banking, reshaping | Пакет аудита | Расширение по критериям фазовой задачи | FG-11 | [Ф04](04-loop-banking.md) | Core Memory Allocation | Proposed |
| GAP-12 | External interfaces, AXI, DMA, protocol adapters | Пакет аудита | Расширение по критериям фазовой задачи | FG-12 | [Ф07](07-interfaces.md) | Core Interfaces | Proposed |
| GAP-13 | Target-aware PPA optimization | Пакет аудита | Расширение по критериям фазовой задачи | FG-13 | [Ф08](08-ppa-backends.md) | Core DSE + Physical | Proposed |
| GAP-14 | Расширение выходных форматов | Пакет аудита | Расширение по критериям фазовой задачи | FG-14 | [Ф08](08-ppa-backends.md) | Core Export | Proposed |
| GAP-15 | Bounded recursion, delegates, dynamic dispatch | Пакет аудита | Расширение по критериям фазовой задачи | FG-15 | [Ф09](09-bounded-runtime.md) | Core Semantic | Proposed |
| GAP-16 | Экспериментальная динамическая память | Пакет аудита | Расширение по критериям фазовой задачи | FG-16 | [Ф09](09-bounded-runtime.md) | Core Memory SSA | Proposed |
| S01 | C\# Sources | Требование Studio | Граф объектов, call graph, storage identity, диагностика неподдерживаемых C\# конструкций | FG-S01 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S02 | Bindings &amp; IP | Требование Studio | Выбор моделей памяти, FU, портов, каналов, числовых форматов и интерфейсов | FG-S02 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S03 | HWIR | Требование Studio | Представление объектов, банков RAM, арбитров, циклических FSM, FU и межмодульных связей | FG-S03 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S04 | Optimization | Требование Studio | Универсальный resource allocation editor, scheduling, loop pipelining, общие DSE-варианты | FG-S04 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S05 | SystemVerilog | Требование Studio | Дополнительные backend-форматы, экспорт отдельных компонентов и интерфейсов | FG-S05 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S06 | Simulation | Требование Studio | Наблюдение нескольких транзакций, memory traffic, stalls, backpressure, независимые исполнители | FG-S06 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S07 | Verification | Требование Studio | Проверка семантики объектов, aliasing, memory ordering, scheduler и resource sharing | FG-S07 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |
| S08 | Physical Design | Требование Studio | Измеренный PPA сравнительных вариантов, автоматизированный выбор архитектуры | FG-S08 | [Ф00](00-capture-studio.md) | Studio Integration/UIv2 | Proposed |


FG-05 · fg05-source-effect-id-guard-20261229-33 · SourceReviewed / NotRun. Local FU adapter rejects blank/NUL SourceEffectId in addition to existing reader checks. See [phase](03-cpu-schedule.md). No runtime or integration claim.

FG-AUD-30 g-aud-30-20261229-01 is SourceReviewed / NotRun on Core 198c85197cdff866c204d2b894fb54ea04edba0e. CoreObjectIdentity requires one Memory, Registers, accumulator storage, ProgramCounter storage, and one CPU tied to the actual parameter with matching Registers provenance. Ambiguity returns CWID026 before CWID022 and projection. Build, tests, restore and runtime remain NotRun. Next open pool is FG-AUD-30 build and bounded single-root verification.

FG-03/29 scheduler guard review, Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. `PinnedStepSchedule.cs` now refuses a reader envelope unless it has boundary identity, four effects in fetch/read-low/read-high/write-accumulator order, mem_v0 inputs, mem_v1 output, and frozen image SHA matching the scheduled image. The admitted stage gate also requires `NextPc=0x0103`, 13 cycles, three reads, four projection effects and a 65536-byte next image. The final schedule gate checks the expected retirement cycle after calendar validation. Runtime qualification remains NotRun.

FG-10-base · fg10-base-scalar-contract-20261229-34 · SourceReviewed / NotRun. Existing typed scalar contract and fail-closed validation were confirmed. Local defaults `(0,1)`, `Wrap`, `None` remain unapproved target inputs. Owner: Core/Target contract. Required input: versioned timing, overflow and fault profile.

FG-11 · fg11-banking-identity-order-20261229-35 · SourceReviewed / NotRun. Transaction banking review confirms canonical target/backing identity, unique target/version keys and global effect order before bank layout. Owner input remains versioned bank topology, ports and timing.

FG-15 g15-empty-memory-snapshot-20261229-01 is SourceReviewed / NotRun on Core 198c85197cdff866c204d2b894fb54ea04edba0e. Supplied empty or incomplete memory snapshots refuse when memory targets are declared. Null snapshot may use the boundary initial image. Acceptance for null, empty, incomplete and complete snapshots remains NotRun.

FG-03 scheduling evidence update at Core `b77f39022fff2de5028d680a4f963b7bf73b9af2`. Scheduler source retains architectural retirement cycles=13, digest and BIR mapping joins, and memory calendar feasibility. Removed unsupported fixed-PC and schedule-cycle equality assertions. Target profile provenance and runtime remain NotRun. Proposed/Blocked.
FG-AUD semantic oracle · Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2` · SourceReviewed / NotRun. `PinnedAddWordOracle` is pinned to one Golden `AddWord` source and scalar binding, so it cannot prove the one-BIR STA fetch/read/read/store effect chain or retirement. Owner: Core Semantic/FG-04 supplies the admitted producer result, with CPU/sample approving expected effects and Host binding custody. Missing evidence is one same-`AttemptId` tuple containing canonical BIR bytes/SHA, boundary bytes/SHA, raw effect-map bytes/SHA, full input/output image bytes/SHA, source pins, four ordered effects, memory versions, final PC and cycles. Runtime STA and independent oracle acceptance remain NotRun. Next pool is FG-AUD-30 bounded identity acceptance followed by one pinned STA semantic-reader result.

FG-AUD-STA-ORACLE · SourceReviewed / NotRun at Core `b77f39022fff2de5028d680a4f963b7bf73b9af2`. `PinnedStaOracle` independently derives opcode, ordered reads, effective store address, next PC, 13 T-states and output image SHA from the pinned input image, PC and A. It binds its result to AttemptId and canonical BIR/image digests. It does not parse BIR or establish BIR-to-oracle equivalence. CPU/sample owner review and comparison against one admitted BIR/HWIR result remain NotRun. Acceptance request `fg-aud-sta-oracle-b77f3902-20261229-01` is in [TEST_TODO](../../TEST_TODO.md).
| GAP-04 | General arrays, memory regions, RAM, external memory | Пакет аудита | Partial: reader reprojects from the passed boundary and compares complete effects; spans are range-checked but not uniquely resolved to Roslyn operations. SourceReviewed only; runtime/compilation NotRun | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Partial · NotRun |

GAP-04 · FG-AUD-33 banked reader draft · SourceReviewed / Proposed · Core HEAD `b77f39022fff2de5028d680a4f963b7bf73b9af2`. Internal image/profile readers exist, but no HWIR node, canonical symmetry, validator, emitter or integration. Cross-repository contract status is not ReaderReady.
FG-AUD-STA-ORACLE · SourceReviewed / Build NotRun / Production invocation NotRun / Runtime NotRun at Core `e2b5fd515e62844445aebc4d8a49bd9daffa71b4`. `AdmittedStepOracleBridge` compares `BoundaryCheckpointSha256` with the bundle checkpoint pin, hashes the exact `MemoryBoundaryCheckpointBytes`, source, effect-map and input-image bytes, and calls `RequirePinnedMatch` with the same AttemptId, original input PC/A and retirement observation. Public Core facade `EvaluateAdmittedStepAndCompare` invokes this bridge for one prepared memory-boundary checkpoint; this is not a generic BIR path. No application/production-host caller was found. Build evidence for the latest bridge/facade edits is absent. Next open pool: safe Release `--no-restore` build, then an eligible real external caller and invocation.

GAP-04 · FG-AUD-33 reserved-name review · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · Proposed / NotRun. Profile reader rejects the backend reserved identifier set, copied locally. HWIR node, integrated canonical codec, validator and RTL emitter remain absent.
| GAP-04 | General arrays, memory regions, RAM, external memory | Пакет аудита | Partial: `FG04-SOURCE-PROVENANCE` fail-closed because one source bytes/text pin has no path and all effects share one source digest. No positive per-path reader path; runtime/compilation NotRun | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Partial · NotRun |
| GAP-04 | General arrays, memory regions, RAM, external memory | Пакет аудита | Partial: one SourceFilePins snapshot feeds tree checks and read binders; CandidateOnly binds two ordered operand reads. Fetch/store evidence, real caller/admission and runtime remain open. SourceReviewed; acceptance/runtime/qualification NotRun | FG-04 | [Ф02](02-control-memory.md) | Core Memory SSA | Partial · NotRun |

FG-01/02 + FG-04 source update · Core HEAD `d790b42a5d4803080375a51dd1702d295284d3da` · Partial / SourceReviewed; acceptance NotRun. The pinned STA path derives memory/backing/version identity from admitted `MemoryId` plus verified `_bytes` field symbol. Prepared ProcessOp success carries four ordered source-effect records; the direct legacy producer leaves them default. The current reader and `SemanticBirAdmission` consume the prepared records and compare each role/id/order/path/span/SHA to the projected boundary effects. Remaining FG-04 gap: no one-to-one binding of source pins to syntax trees in the exact same Compilation and no per-origin SemanticModel proof joining receiver/backing symbols to MemoryId. Producer-side end-of-file span bounds against pinned bytes are not independently established. No BIR/HWIR observation, build, runtime or qualification result is claimed.


FG-01/02 · STA one-pass evidence · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · Partial / SourceReviewed; admission NotRun. `BuildStaWithEvidence` preserves boundary and semantic evidence from one bind/build pass; legacy `BuildSta` delegates to it. FG-04 has not yet joined raw source bytes and all four SourceEffects through SemanticModel into `SemanticBirAdmission`. No BuildConfirmed, Integrated, test or runtime claim.

FG-06 · banked RAM design codec v0.2 + validated reader · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildConfirmed for combined codec+reader syntax build and existing canonical syntax/refusal and structural vectors only. Historical source SHA: codec `16C2DBD74BE5AAD04142BCF789558C07B695A39D9468935DADC0BB8330450E47`; historical reader `63D3A0CBD56ABC20CFD8CCF05A753F04AF56198B58207B9613F695040D6F65A4`. `AdmittedStepHwirMaterializer.cs` SHA `4709E08735201DCB404208AACEA1122A36842FB3AA8194696F80DAEE91295AB5` was BuildConfirmed for compilation only in the safe Core Frontend Release `--no-restore` build (9 production refs/assets, SDK 11.0.101, no WinUI/tests, exit 0, 2451 warnings/0 errors). Current materializer SHA `0E803764484AAAB3B2454CF5E77CBEFBA4DAF3D48A64B838E27C08D8C832F5B9` is SourceReviewed / BuildNotRun. Null and whitespace target IDs refuse before materialization. Validated HWIR and semantic acceptance remain Blocked/NotRun. Current reader `B72CA3F3A60175BA84ABFD65EBCF9C3C3D3B5FAF5C1A98F50E6AD619F087F493` is SourceReviewed / BuildConfirmed for compilation with codec `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`, canonical `53DB49C233E71964E07EE2128BDDA0CA7FDD2C63F846C638CD14D9DBC6DE273A`, preflight `4A067AF30B69992FFD10C709C27EBFEF9D18C731966568DCA405D182477E02A7`, Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`. Production Release --no-restore build passed with 319 warnings and 0 errors on the 2-project/2-asset net11.0 graph, SDK 11.0.101, RID unset, no tests or WinUI. Independent pin check precedes strict validation; missing or mismatched pins return HWI0406, matching canonical input reaches HWI0110. Reader acceptance NotRun. Historical HWIR run: safe HWIR graph 3 projects/3 `net11.0` assets, SDK 11.0.101, RID unset, no WinUI, no restore; Release build 355 warnings/0 errors, smoke passed, output DLL SHA `C1CAF451F0A49060AF17555EA21D1C82A0AB777473AD8461B2DBD8CCD070F5F2` (TEST_TODO latest FG-AUD-33 entry). Current vectors include byte-stable canonical round-trip, module-order canonicalization and refusal plus structural/bounded checks; they do not exercise accepted reader output. Mid-sort cancellation and exception unwrapping remain NotRun (no deterministic injection seam). Validated-v0.2 admission is Blocked/NotRun pending validator-owned approved banked RAM transition profile/digest contract and strict v0.2/banked-node support; current validator remains v0.1-only. BIR admission/runtime, RTL, synthesis/equivalence and qualification remain NotRun. Next: single validator owner establishes profile/digest and v0.2/banked-node support, reader before writer; then focused source-linked reader vectors and current BIR→HWIR mapping.

FG-01 identity guard · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `CoreIdentityWalker` now refuses virtual dispatch with an unknown pinned receiver using CWID031 (including virtual non-abstract dispatch). This closes a refusal gap only; it does not supply a callable multi-instance root or prove distinct instance identity in BIR effects. Multi-instance admission remains open.

FG-02 ProcessOp call edge · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `ProcessOpCallEdgeEvidence` is sealed with a private constructor; its producer checks the exact 0x32 arm, selected STA symbol, by-value Memory mapping, `RequireProcessEdge`, and source path/span/digest. `PinnedProcessOp` checks the same selected invocation tree/span. RawSourceVerified remains false because the producer has no owner-bound source capture token; semantic reader does not consume closed evidence.

FG-04 semantic reader · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · BuildConfirmed for exact current compiled sources: `SemanticBirAdmission.cs` SHA-256 `E8D40C3188C125EC9F2DB79628F1D8BFBBA139C6E0EC4D85ABDB116E6B698A1B`; `PinnedProcessOp.cs` SHA-256 `7F058D6534427CA768025B1861E3A8A9B6EF2B0EB98DB81BDB862994DD9453BA`. Exact Core Frontend.Roslyn Release `--no-restore` build: SDK 11.0.101, 9 referenced production projects/assets, host RID `win-x64` with no explicit build RID, no tests/WinUI in graph; 2451 warnings/0 errors. The consumer maps known producer refusal codes to stable sanitized codes and preserves cancellation. A local prepared-stage sample previously passed with four effects and canonical SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`; it does not establish a current external production invocation. `BackingMismatch` focused behavior, coherent live CPU/image snapshot, same-attempt external caller, Host custody, runtime STA result, RTL and qualification remain NotRun.

FG-03 Step retirement contract · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `PinnedStep.TryEvaluateStep` now refuses before publishing retirement unless the result has wrapped PC+3, 13 T-states, three input-matched ordered reads, a little-endian store address and accumulator value, an output image changed only at the store target, and four ordered memory effects with mem_v0→mem_v1 versions. This is a source contract only; no runtime or semantic BIR admission is confirmed.

FG-02/03 fetch-only NOP semantic admission · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · SourceReviewed / BuildConfirmed for compilation. `PinnedStep.cs` SHA-256 `1714FF38F05CF4C9F33400EEB7AC8ABC6AB9FFC1F289221597732FA10916849D`. `TryAdmitNopFetchOnly` consumes only populated `NopFetchOnlyBirV1` results and preserves AttemptId, payload, operation identity and capability signature. Unavailable input returns `FG03-NOP-ADMISSION`. STA and HWIR use return `FG03-NOP-EFFECTFUL-CAPABILITY`. Build evidence is SDK 11.0.101 with 0 errors and 1135 warnings. Retirement and runtime remain NotRun. Next pool is a production consumer for this semantic admission.

FG-03/04 status note · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4`: a public `TryEvaluateAdmittedStep` source-level path now connects one prepared canonical memory-boundary artifact to semantic admission and returns the admitted stage retirement. SourceReviewed / Partial / NotRun; no invocation/build/runtime or external integration evidence. GAP-03 remains Proposed; no Integrated claim.

FG-03/04 TryEvaluateAdmittedStep: Core Frontend.Roslyn Release --no-restore build confirmed at HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` (0 errors, 2749 warnings; SDK 11.0.101/net11.0; 9 production nodes, no WinUI/test edge). Compilation evidence only; admission invocation, runtime, RTL and qualification NotRun. Codec safety Partial; not Integrated.

FG-06 · validator refusal review · Core 7fc648c02ea5a2734fab697ee6d76716825d6609 · SourceReviewed / Blocked. Preflight SHA 388CADA8A810D7FCD8846AE333106C8AB0F0B5DB0499CBE41CE35BDEEBC4D510 returns HWI0110 for v0.2; v0.1 retains HWI0107 for banked nodes. No acceptance or new build evidence. See [Ф03](03-cpu-schedule.md) for hashes and required semantic/digest contract. Next strict validation, reader vectors, then BIR→HWIR mapping.

FG-06 codec review at Core `7fc648c02ea5a2734fab697ee6d76716825d6609` · SourceReviewed / BuildNotRun. Codec SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`. `ReadCanonicalDigest` requires hwir/v0.2 and successful canonical decode before SHA-256 over the UTF-8 v2 domain prefix and payload. No semantic admission. Prior build/smoke hashes are historical. Versioned digest contract and consumer readiness remain open.

FG-06 · cancellation review · SourceReviewed / Blocked. Preflight SHA 4A067AF30B69992FFD10C709C27EBFEF9D18C731966568DCA405D182477E02A7 checks cancellation before HWI0110. See [Ф03](03-cpu-schedule.md) for v0.1 emitter evidence and v0.2 contract gap. Next HWIR owner contract and strict validator.

FG-06 candidate digest · SourceReviewed / BuildNotRun / Blocked. CanonicalHwirCodec SHA 53DB49C233E71964E07EE2128BDDA0CA7FDD2C63F846C638CD14D9DBC6DE273A; codec SHA F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159. Internal digest comparison has no production caller. See [Ф03](03-cpu-schedule.md). Next reader with independent expected digest, then semantic profile.

FG-04 null pin review · Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609 · SourceReviewed / BuildConfirmed for compilation. SemanticBirAdmission.cs SHA-256 A54724074F62EE13FFD1736FBCE691C371818C2A5CBC0A4CE76C72AB6805A490 rejects null digests and SourceText with FG04-ADMISSION-PIN. Core Frontend.Roslyn Release --no-restore: SDK 11.0.101, 9 production projects/assets, net11.0, RID unset, no WinUI/tests, 2451 warnings/0 errors. Runtime, acceptance, live snapshot, Host custody and qualification NotRun.

FG-03 · Partial / BuildConfirmed (compilation only). Core `7fc648c02ea5a2734fab697ee6d76716825d6609` Frontend.Roslyn Release --no-restore: exit 0, 0 errors, 1120 warnings, SDK 11.0.101, 9 production assets, no test/WinUI graph edge. Stable PinnedStep SHA 94F994904CFCBE04D5F7C6C2F467FAE1BDBEA5892863582028A51F4439FA13EE and OracleBridge SHA D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5 before/after. Other source files not individually hashed. Runtime and qualification NotRun; not Integrated. Next: independently held expected snapshot caller.

FG-03/04 explicit artifact entry · SourceReviewed / BuildNotRun. Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609`, PinnedStep SHA-256 `D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64`. Public EvaluateAdmittedStepAttempt forwards caller bytes and public StepMemorySemanticReaderPins with the same AttemptId to the proof-bearing overload, using a private image copy. Guards and stage identity/PC/A checks precede publication, with cancellation checked before return. Caller provenance and coherent Host snapshot remain unverified. Runtime and qualification NotRun. Next: actual Host caller with independently held artifact pins and coherent snapshot.

FG-03/04 explicit artifact overload · BuildConfirmed for compilation only. Core HEAD 7fc648c02ea5a2734fab697ee6d76716825d6609. Frontend.Roslyn Release --no-restore exit 0, 0 errors, 1120 warnings. SDK 11.0.101, net11.0, RID unset, 9 production assets with no WinUI/test project in the assets graph. Before/after SHA-256 matched: PinnedStep D3A66ABC559E1DC0BBDAEDD610C127EE16BBBDD1401A3D6C516C9396675FFF64, SemanticBirAdmission A54724074F62EE13FFD1736FBCE691C371818C2A5CBC0A4CE76C72AB6805A490, StepMemoryBirProjection E427806FA59CC6B3F966209FA981D476BE2F4E7FBDF066C6576AFEA8D869FEA5, AdmittedStepOracleBridge D8F6CBE13D00A5563AAC38C0745D8A737D64F04E04A56C6A78AE0FC034B617C5. Other sources were not individually hashed. Runtime and qualification NotRun. Next: Host caller with independent artifact tuple and coherent snapshot.

FG-06 admitted materializer · SourceReviewed / BuildNotRun. The unused AdmittedStepMemoryPlan was removed. AdmittedStepHwirMaterializer has no production caller and refuses effectful lowering. Strict HWIR remains Blocked/NotRun.
F00 reader adapter · Core 7fc648c02ea5a2734fab697ee6d76716825d6609 · SourceReviewed / BuildNotRun. The local adapter forwards inputs but has no production caller. Host custody and runtime remain NotRun.
F00 follow-up · Core 7fc648c02ea5a2734fab697ee6d76716825d6609 · SourceReviewed / BuildNotRun. Unused adapter removed; public Core overload remains without CLI/Host caller. Transport and Host same-attempt pins remain open.

FG-06 preflight follow-up · SourceReviewed / BuildNotRun. SHA DD5C823775BE30D9AEA9E6670CAFE5D7C7DBD4F9DB1B42F95AA1FD1545F7F2F5 guards null Contract, checks module memory/timing/clock/ports and keeps HWI0110. Null clock-domain list entries can still throw. See [Ф03](03-cpu-schedule.md). Next null-safe malformed collections and independent digest consumer review.

FG-02/03 NOP source-binding review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · `ProcessOpSourceBinding.cs` SHA-256 `6c2e1dfb03ffd15537bba50b22ae54d53917a627d33b146075e01c42f437530e` · SourceReviewed / BuildNotRun / Runtime NotRun. `BindNopCandidate` uses the common ProcessOp switch validator, requires exactly one unguarded `0x00` arm, the exact in-compilation `Ops.NOP(Memory,Cpu)` documentation symbol, by-value Memory and containing-type receiver mapping, unique normalized source trees and 64-hex pins. The target body is limited to two syntax statements, an expression statement followed by a return statement. The STA `0x32` branch remains separately guarded by the exact `Ops.STA(Memory,Cpu)` edge and unchanged ProcessOp fetch validation. This proves symbol/shape/pin constraints only. Raw source bytes, semantic body meaning, BIR lowering, execution, retirement and runtime behavior remain unproven. NOP refusal is bounded by `InvalidDataException` in this candidate path, while the typed refusal enum applies to the STA evidence path.

FG-02 ProcessOp refusal preservation review · Core HEAD `7fc648c02ea5a2734fab697ee6d76716825d6609` · source SHA-256 `06AED3DC1EF6EE78283F11792F601406CB4FF5415EA55853399E7064A0278BC6` · SourceReviewed / BuildNotRun / Runtime NotRun. The ProcessOp call-edge catch now preserves `SemanticValidationFailed` when `ProcessOpCallEdgeEvidence.Create` rejects after earlier shape and pin checks. STA `0x32` target, receiver, Memory mapping, fetch and source-pin guards remain unchanged. The change improves refusal specificity only. It does not prove raw bytes, BIR lowering, execution or retirement.

FG-02 source snapshot seam review · Core HEAD `a1f17d62c2f26227b9a79a20341f02dbf953eef2` · `ProcessOpSourceBinding.cs` SHA-256 `B081C5F0C876ABF8E2C8A75DEC623A84B45A3DAFBDFB66EA9F133D8309DAB418` · SourceReviewed / BuildNotRun / Runtime NotRun. `ProcessOpCallEdgeEvidence.Create` now rejects duplicate normalized syntax-tree paths before accepting the source pin, matching `TryBindEvidence`. Exact `Cpu.ProcessOp` to `Ops.STA` target, receiver and Memory mapping, source pin checks and `SemanticValidationFailed` propagation remain intact. Raw source bytes, BIR, execution and retirement remain open.

FG-03 Step pipeline review · Core HEAD `a38c60859274edb8cab643281dfc66c01ece01dc` · SourceReviewed / BuildConfirmed for compilation only. `PinnedStep.cs` SHA-256 `EE7B969B7312FC0B9A57F5B0F56076417EE800DB2741E89FC6D0080B26620E7B`. `TryReadAndAdmitNopFetchOnly` calls `ReadNopStepV1` then `TryAdmitNopFetchOnly`, preserving AttemptId, source pins, canonical payload and capability signature. Release `--no-restore` build under SDK 11.0.101 completed with 0 errors and 1135 warnings. STA scheduling, HWIR materialization, timing and retirement remain explicitly unavailable. Runtime and qualification remain NotRun. Next: approved Core caller or explicit host input for one execution attempt.

FG-03/04 NOP production caller review · SourceReviewed / BuildConfirmed for the frontend compilation only. `TryReadAndAdmitNopFetchOnly` has no Core, Frontend or CLI production caller. Existing `HardwareSourceRequest` routes lack NOP source pins, canonical bytes and a shared AttemptId. STA, HWIR, retirement and runtime remain NotRun. Owner is Core/CLI for an approved caller with the required immutable inputs.

FG-02 reader contract verification · Core HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070` · SourceReviewed / BuildNotRun / Runtime NotRun. The reviewed ProcessOp seam preserves typed refusal and one Compilation identity. The reader rejects mismatched call and immediate compilations with `FG04-PROOF-CALL`. No production change was needed in this review. A real semantic admission invocation and runtime result remain open.

FG-06 profile exception hardening · SourceReviewed / BuildNotRun. Preflight SHA 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56 maps profile InvalidDataException and ArgumentException to HWI0111 while preserving cancellation and HWI0110. See [Ф03](03-cpu-schedule.md). Next semantic profile and accepted digest owner review.

## CWFG-C1 · срез первого цикла

Редактор Codex Turn 2. Ревизии, полные SHA-256, команды и входы записаны в [Core/HB, CWFG-C1](../RepairPlan/handoff-core-hb.md#cwfg-c1--fg-010304-и-ф00--turn-2). Статус изменений SourceReviewed. Сборка и выполнение не проверялись.

| Область | Изменение в рабочем дереве | Граница |
|---|---|---|
| FG-01 | Storage привязан к владельцу, объявляющему типу и имени поля | Один CPU, Pair отдельно |
| FG-03/04 | Один reader проверяет raw Step pin в контексте. Общая проверка retirement до выдачи результата | STA, 64 КиБ, три чтения, одна запись, PC+3, 13 T-states |
| Ф00 | HB фиксирует байты транспорта и проверяет входы reader. Studio отклоняет пустые артефакты | CandidateOnly. Совместимость wire и Host custody открыты |
| FG-05/06, Oracle, HWIR | Только обзор входов | Нужны effectful stage, строки ресурсов, независимые pins и утверждённый профиль |

## C2 · NOP и обмен между проектами

Редактор Codex. Срез CWFG-C1-F00-WIRE на ревизиях [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md). Новые строки детализируют существующие FG. Они не повышают статус остальных строк и не означают покрытия всего CPU.

| Позиция | Владелец и фаза | Реализованное поведение | Проверяемая граница | Статус |
|---|---|---|---|---|
| C2-01 | Core Semantic · FG-03 [Ф02](02-control-memory.md) | Общий Step → ProcessOp, ветка 00h, инкремент того же поля PC на переданном CPU, возврат 4 | Другая цель, декремент или ненулевой opcode отклоняются. Только fetch-only | SourceReviewed |
| C2-02 | Core Semantic · FG-01/03 | Фасад использует Compilation владельца. Готовый admission повторно сверяется с reader | Подменённые Compilation, операция, подпись, попытка и байты не дают фасад | SourceReviewed |
| C2-03 | Core Export · [Ф00](00-capture-studio.md#c2) | TryExportNopReaderReadyV1 формирует канонический JSON, один pin на путь | Cpu.cs для двух ролей передаётся один раз. Конфликт байтов запрещён | SourceReviewed |
| C2-04 | HardwareBridge · [Ф00](00-capture-studio.md#c2) | Проверяются независимые path→SHA и SHA canonical, исходные bytes и отказ | Одинаковое содержимое двух файлов сохраняет оба пути. Неполный capture отклоняется | SourceReviewed |
| C2-05 | Studio Contracts · [Ф00](00-capture-studio.md#c2) | Дополнительная сверка canonical SHA и ожидаемых путей. Прежний контекст разрешает только просмотр кандидата | Частичные ожидания отклоняются. Нет планирования или материализации | CandidateOnly / SourceReviewed |
| C2-06 | Host/Deployment + HB · [Ф00](00-capture-studio.md#c2) | Требуется независимая связь экспорта, custody и lease с одной попыткой | [C3](#c3) передаёт проверенную копию в retain. Нет доверенного поставщика ожиданий и реального комплекта | Blocked |

## C3

Редактор Codex · Core 30a0e658 · HB 3e2572de · Studio 55ca667c. SourceReviewed, сборка и исполнение NotRun. Строки уточняют границы общего профиля независимо от Actual8080.

| Срез | Связь | Владелец и путь | Что реализовано | Граница |
|---|---|---|---|---|
| C3-01 | T01/T02 · FG-02 | Core [Ф01](01-identity-calls.md) | Скалярный `default` → константа ноль исходной ширины, включая false | Только типы существующего scalar BIR |
| C3-02 | T01/T02 · FG-02/03 | Core [Ф02](02-control-memory.md#c3) | Отдельные `++` и `--` обновляют локальную SSA-версию через Add/Subtract | Без ref, checked, перегрузок и потребителя результата |
| C3-03 | C01 · FG-03 | Core [Ф02](02-control-memory.md#c3) | `is`, точные константы, отношения, `and/or/not` с одним вычислением входа | Глубина ≤16, без привязок и смены типа |
| C3-04 | T12 · FG-02 | Core [Ф01](01-identity-calls.md) | `<<=`, `>>=` в локальных SSA и packed state, счётчик int | Для 8/16 бит расширение до int и усечение, для 32/64 сохранение типа. Без `>>>=` |
| C3-05 | C2-06 · RW-24 | HB [Ф00](00-capture-studio.md#c3) | Контекст аренды, внешние pins, C2 reader и передача проверенной копии | ReaderReady по коду. Host/Deployment должен предоставить независимые ожидания и bundle |

C3-01…04 относятся к behavioral lowering. Отдельная проверка исходников и direct lowering не расширены. Следующий срез Core — сопоставить допуск новых форм в RoslynIndependentBindingSourceVerifier с реально выбранным маршрутом RoslynAdmission, сохранив отказ при переключении на неподдерживаемый direct path.

## C4

Редактор Codex · Core 9e18755 · SourceReviewed, Build/Runtime NotRun. Расширение C3 для общего C#.

| Срез | Связь | Владелец и вход | Покрытие | Условие отказа или предел |
|---|---|---|---|---|
| C4-01 | FG-02 | Core [Ф01](01-identity-calls.md#c4), Capture | Повторная проекция корневого метода после отказа узкого preflight | Нужен Admitted с типизированным BIR в той же Compilation. Helpers остаются в прежнем профиле |
| C4-02 | T10/T12 · FG-02 | Core scalar и packed | `+= -= *= &= |= ^=` для 8/16 бит через int и усечение | Только встроенные unchecked операции с парой числовых преобразований |
| C4-03 | T12 · FG-02 | Core scalar и packed | `>>>=` с int-счётчиком, логический сдвиг на ширине после promotion | Без checked, lifted, перегрузок и потребителя результата |
| C4-04 | C01 · FG-03 | Core [Ф02](02-control-memory.md#c4) | Шаблоны в `?:`, `&&`, `||` | В short circuit вход шаблона ограничен простым операндом. Direct не расширен |
| C4-05 | FG-02/03 | Core AnalyzePackedState | Составное присваивание локальной переменной внутри packed CFG | Только отдельное обновление определённой локальной переменной метода. Запись поля учитывается отдельно |

Следующий вход Core — чистый helper с одним возвращаемым выражением в общей Compilation. Требуется согласовать допуск тела helper с фактической подстановкой в BIR и повторной проверкой всего графа при выборе direct.

## C5

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun. Этот срез расширяет C4-01 для статических вызовов по значению.

| Срез | Связь | Владелец и вход | Покрытие | Граница |
|---|---|---|---|---|
| C5-01 | FG-02 | Core [Ф01](01-identity-calls.md#c5), AnalyzeOwnedBody | Чистый helper с одним типизированным return из той же Compilation, включая скалярный default и шаблон | Без новых прав для внешних вызовов, ref, рекурсии или многооператорного тела |
| C5-02 | FG-02/03 | Core Capture | Если корню или helper нужен behavioral, проверяется весь корень с подстановкой | Нет boundary или поздний несовместимый direct → отказ. Обычная проверка исходников сама по себе не подтверждает BIR |
| C5-03 | FG-03 | Core [Ф02](02-control-memory.md#c5), LowerOwnedCall | Чистые предикаты && и || внутри статического выражения через Select | Без условного чтения состояния, вызовов или потенциально аварийных операций в операндах |

Следующий срез Core Frontend — локальные значения внутри чистого статического helper. Нужен ограниченный линейный блок с доказанным порядком инициализаций, изолированной таблицей локальных значений и одним типизированным return. Проверяемый результат — подстановка без утечки локальных символов между двумя вызовами и сохранение отказа при смене маршрута.

## C6

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C6-01 | FG-02 | [Ф01](01-identity-calls.md#c6), статический метод одной Compilation | От 1 до 16 последовательных объявлений с инициализацией, затем один return. По одной переменной на объявление, без const и ref |
| C6-02 | FG-02/03 | LowerOwnedCall | Отдельная таблица символов на вызов. Инициализаторы вычисляются в исходном порядке, включая неиспользуемые. Повторный символ отклоняется |
| C6-03 | FG-02 | Capture и AnalyzeOwnedBody | Общий отбор тела для расширенной проверки. Сохраняются прежние условия выбора direct и проверки полного корня |

Следующий вход Core Frontend — повторное присваивание ранее определённой локальной переменной в линейном helper. Ближайший результат — чтение предыдущей версии справа и видимость обновления только внутри текущего вызова.

## C7

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C7-01 | FG-02/03 | [Ф01](01-identity-calls.md#c7), линейный helper | Объявления и обновления чередуются. Всего до 16 операторов перед return. Цель определяется по символу уже объявленной локальной переменной |
| C7-02 | T10/T12 · FG-02 | LowerHelperUpdate | Отдельные присваивания, ++/--, арифметические, побитовые и сдвиговые обновления. RHS видит предыдущую версию. Без записи в поля, ref и параметры |
| C7-03 | FG-02 | OwnedScalarExpressions.Collect | Общий отбор линейных статических методов для packed state и bounded RAM, предварительная проверка эффектов и обход всего блока. Ограничения вызывающих путей сохранены |

Следующий вход Core Frontend — несколько последовательных declarators в одном объявлении. Требуется связать каждый initializer с уже определёнными символами и сохранить общий бюджет при группировке.

## C8

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C8-01 | FG-02 | [Ф01](01-identity-calls.md#c8), статический helper | В `int a = x, b = a + 1;` второй initializer читает уже определённый a. На каждый символ требуется отдельная инициализация |
| C8-02 | FG-02/03 | SubstitutionBody | Общий предел 16 переменных и обновлений до return. Группировка не меняет стоимость |
| C8-03 | T10/T12 · FG-02 | RoslynBehavioralScalarBuilder | Общий LowerLocalUpdate с helper. Добавлены операции точного типа +=, -=, *=, &=, ^= и побитовое OR с присваиванием. Проверяются владелец, тип и отсутствие ref |

Следующий вход Core Frontend — локальная переменная с отложенной инициализацией. Требуется различать объявление и наличие SSA-значения, отклонять чтение до записи и принимать первое отдельное присваивание в линейном блоке.

## C9

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C9-01 | FG-02 | [Ф01](01-identity-calls.md#c9), DeclareLocal | Объявление без initializer не создаёт значения. Отдельное простое присваивание устанавливает первую версию после вычисления RHS |
| C9-02 | FG-02/03 | LowerLocalUpdate | До первой записи чтение, инкремент и составное обновление получают отказ. Неиспользуемое объявление не требует нулевой константы |
| C9-03 | C01 · FG-03 | [Ф02](02-control-memory.md#c9), LowerLocalChoice | По одному чистому присваиванию одной переменной в обеих ветвях if/else. Одно новое значение Select. В helper расходуются три позиции бюджета |

Следующий вход Core Frontend — односторонний if для уже инициализированной переменной. Требуется сохранить входную версию на пути без записи и отказать при отсутствии такой версии.

## C10

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C10-01 | C01 · FG-03 | [Ф02](02-control-memory.md#c10), if без else | При отсутствии записи берётся входное значение. Отказ, если на пути нет версии |
| C10-02 | FG-02/03 | LowerLocalChoice | Несколько локальных переменных, повторные записи и зависимости внутри ветвей. Один Select на изменённый символ в порядке первого появления |
| C10-03 | T10/T12 · FG-02 | [Ф01](01-identity-calls.md#c10), LowerLocalUpdate | В ветвях доступны отдельные ++/--, составные арифметические, побитовые и сдвиговые обновления. Суммарно 1–15 обновлений, общий бюджет helper остаётся 16 |

Следующий вход Core Frontend — вложенный условный выбор. Нужна проверка глубины, общего бюджета и доступности значения на каждом пути до слияния с внешней ветвью.

## C11

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C11-01 | C01 · FG-03 | [Ф02](02-control-memory.md#c11), PlanChoice | Вложенные if и цепочки else if до глубины 5, общий бюджет 16 шагов. Вложенное условие обязано быть безопасным для безусловного вычисления |
| C11-02 | FG-02/03 | [Ф01](01-identity-calls.md#c11), LowerLocalChoice | Внутреннее слияние предшествует следующей записи внешней ветви. Все изменённые символы участвуют во внешнем слиянии |

Следующий вход Core Frontend — временная переменная, объявленная внутри ветви. Нужна отдельная область символов с исключением временных значений из внешнего Select.

## C12

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C12-01 | FG-02 | [Ф01](01-identity-calls.md#c12), DeclareGroup | Скалярные переменные внутри ветвей, включая группы и отложенную инициализацию. Проверка по символу и владельцу. Без ref и const |
| C12-02 | C01 · FG-03 | [Ф02](02-control-memory.md#c12), PlanChoice | Вложенный выбор видит временную переменную родительской ветви. На выходе из её области временный символ исключается из Select |
| C12-03 | FG-02/03 | LowerLocalChoice | Каждая ветвь получает независимые таблицы объявлений и значений. Инициализаторы проходят проверку безопасности для Select. Каждая переменная расходует шаг |

Сохраняется требование хотя бы одной изменяемой внешней переменной на выбор. Следующий вход Core Frontend — чистые ветви с непосредственным return. Ближайший результат — один типизированный результат выбора без искусственной локальной переменной.

## C13

Редактор Codex Core · 9e18755 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C13-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c13), PlanReturn | Завершающий if/else с непосредственным return на каждом пути, включая else if. Глубина до 5, учитываются условия и листья |
| C13-02 | FG-02 | [Ф01](01-identity-calls.md#c13), SubstitutionBody | Проверка каждого возвращаемого значения по типу метода в одной Compilation. Единый отбор для admission, расширенной проверки Capture и Collect |
| C13-03 | FG-03 | LowerReturnChoice | Один Select на узел выбора, общий результат без дополнительной переменной. В условии и листьях исключены вызовы, чтения состояния и потенциально аварийные операции |

Следующий вход Core Frontend — последовательность ранних выходов вида `if (p) return a; return b;`. Требуется сохранить приоритет первого истинного условия и обязательный завершающий результат.

## C14

Редактор Codex Core · d760d1f · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C14-01 | C07 · FG-03 | [Ф02](02-control-memory.md#c14), PlanGuardSequence | 1–4 последовательных if с непосредственным return и без else. Обязателен конечный результат, при совпадении условий выбирается первый |
| C14-02 | C01/C07 · FG-02/03 | [Ф01](01-identity-calls.md#c14), подстановка helper | Перед проверками доступны локальные значения. В конце допустим полный if/else из C13. Глубина считается вместе с ранними выходами. Промежуточные записи пока исключены |

Следующий вход Core Frontend — чистое изменение локального значения на пути продолжения между ранними выходами. Требуется сохранить версию до записи для уже выбранного результата и обновлённую версию для оставшихся проверок.

## C15

Редактор Codex Core · d760d1f · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C15-01 | C07 · FG-03 | [Ф02](02-control-memory.md#c15), PlanGuardSequence | Между ранними возвратами разрешены чистые локальные обновления. Последующее условие видит обновлённое значение |
| C15-02 | FG-02 | [Ф01](01-identity-calls.md#c15), ForkAndApply | Группы объявлений и отложенная инициализация на пути продолжения. Ранее выбранный результат сохраняет прежнюю SSA-версию |
| C15-03 | C01/C07 · FG-03 | PlanChoice внутри продолжения | Вложенные условные обновления делят бюджет с ранними выходами. Вызовы, чтения состояния, деление и запись во внешнее хранилище не допускаются |

Следующий вход Core Frontend — несколько чистых операторов непосредственно внутри возвращающей ветви. Требуется изолировать локальную подготовку возвращаемого значения от продолжения.

## C16

Редактор Codex Core · d760d1f · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C16-01 | C07 · FG-03 | [Ф02](02-control-memory.md#c16), ранний return | В блоке перед return допустимы локальные объявления, обновления и ограниченный условный выбор. Продолжение видит исходные значения |
| C16-02 | C01 · FG-02/03 | [Ф01](01-identity-calls.md#c16), завершающий if/else | Каждая возвращающая ветвь изолирует свои символы и изменения. После подготовительных шагов допустим return либо полный выбор результатов |
| C16-03 | FG-03 | PlanSteps | Для подготовки и продолжения применяются одинаковые проверки чистоты, типизации и общего бюджета |

Следующий вход Core Frontend — вложенная последовательность ранних выходов внутри возвращающего блока. Ближайший результат — сохранение приоритета условий при общем ограничении глубины и числа выходов.

## C17

Редактор Codex Core · a028191 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C17-01 | C07 · FG-03 | [Ф02](02-control-memory.md#c17), PlanSuffix | Возвращающий блок допускает собственные ранние выходы, промежуточные чистые шаги и обязательный конечный результат |
| C17-02 | C01/C07 · FG-03 | IsReturnGuard и PlanReturn | Истинная ветвь раннего if может завершаться полным if/else с результатом на каждом пути. Условное обновление без возврата остаётся в PlanChoice |
| C17-03 | FG-02/03 | [Ф01](01-identity-calls.md#c17), область и бюджет | До четырёх ранних проверок и 16 шагов суммарно по дереву. Глубина условий до пяти на путь. Локальные версии вложенного выхода изолированы |

Следующий вход Core Frontend — ветвь с частичным возвратом и общим продолжением после if. Требуется различать выход из метода и путь, на котором сохраняются обновления для последующих операторов.

## C18

Редактор Codex Core · a028191 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C18-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c18), PlanSuffix | Ранний возврат из одной ветви if/else и продолжение из другой. Поддержаны оба порядка и прежний if без else |
| C18-02 | FG-02 | [Ф01](01-identity-calls.md#c18), ForkAndApply | После выхода из ветви остаются версии внешних переменных, включая первое присваивание. Временные символы удаляются до общего продолжения |
| C18-03 | FG-03 | PlanStep и LowerReturnChoice | Локальные шаги ветви предшествуют операторам после if и вычислению следующего условия. Сохраняются пределы чистоты и бюджета C17 |

Следующий вход Core Frontend — вложенный частичный выход, при котором внутренняя ветвь возвращает результат, а внешний блок может завершиться без return. Требуется различать пути выхода и продолжения без потери значений на внешнем слиянии.

## C19

Редактор Codex Core · a028191 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C19-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c19), PlanPartialArm | Два продолжающихся пути после if. В каждой ветви до одного внутреннего if без else с полным возвратом при true |
| C19-02 | FG-02/03 | [Ф01](01-identity-calls.md#c19), PartialJoin | Слияние внешних символов по значениям продолжающихся путей. Общее продолжение понижается один раз |
| C19-03 | C07 · FG-03 | LowerReturnChoice | Вложенный выход имеет приоритет над продолжением только в выбранной внешней ветви. Для внутренних Select сохраняется привязка к соответствующему if |

Следующий вход Core Frontend — несколько последовательных внутренних проверок на одной стороне частичного выбора. Требуется сохранить приоритет первого выхода и единое продолжение без копирования его BIR.

## C20

Редактор Codex Core · c913997 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C20-01 | C07 · FG-03 | [Ф02](02-control-memory.md#c20), PlanPartialArm | Последовательные внутренние if без else с ранним возвратом в одной либо обеих ветвях. Внешний выбор и внутренние проверки делят лимит 4 |
| C20-02 | FG-02/03 | [Ф01](01-identity-calls.md#c20), PartialExit | Для каждого выхода сохраняется свой набор предшествующих шагов. Условия и результаты читают актуальные версии |
| C20-03 | C01/C07 · FG-03 | Resume | Одна проекция продолжения, приоритет первого истинного условия в выбранной ветви. Глубина продолжения определяется более длинным путём |

Следующий вход Core Frontend — внутренний if/else, в котором одна сторона возвращает значение, а другая меняет локальные переменные до следующей проверки. Нужна проверка обеих полярностей выхода.

## C21

Редактор Codex Core · c913997 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C21-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c21), HasReturnTail | Вложенный if/else с полным выходом одной стороны различается с возвратом обеих сторон |
| C21-02 | FG-02 | [Ф01](01-identity-calls.md#c21), PlanContinuingArm | Локальные обновления продолжающейся стороны доступны следующему условию. Объявления этой стороны не выходят за её границу |
| C21-03 | C07 · FG-03 | PartialExit и Resume | Возврат при true или false в последовательных проверках. Сохранены порядок условий и единственное общее продолжение |

Следующий вход Core Frontend — полный возврат одной внешней ветви и частичный выход внутри второй. Нужно разрешить внутренний выход на пути продолжения без изменения результата полностью возвращающей ветви.

## C22

Редактор Codex Core · c913997 · SourceReviewed / BuildNotRun.

| Срез | Связь | Вход | Реализация и предел |
|---|---|---|---|
| C22-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c22), PlanSuffix | Полный выход одной внешней ветви и последовательные частичные выходы в другой. Сохраняются обе полярности условий |
| C22-02 | FG-02 | [Ф01](01-identity-calls.md#c22), Visit | В продолжение попадают версии только внешних символов из единственной продолжающейся ветви, включая первое присваивание |
| C22-03 | C07 · FG-03 | Arm и Resume | Ранние результаты связываются до операторов общего продолжения. Глубина включает все последовательно пройденные внутренние проверки |

Следующий вход Core Frontend — цепочка else if с несколькими частичными выходами и конечной продолжающейся ветвью. Требуется разобрать цепочку без пропуска промежуточного условия.

## C23

Редактор Codex Core · 1933fc38 · SourceReviewed. Общий behavioral scalar lowering, без расширения direct, CFG или схемы BIR.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C23-01 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c23), PlanPartialArm | else if и вложенные блоки, приоритет первого выхода с любой полярностью |
| C23-02 | FG-02 | [Ф01](01-identity-calls.md#c23), Project | Первое присваивание внешнего символа переживает выход из вложенной области. Частные объявления остаются внутри |
| C23-03 | C07 · FG-03 | GuardCount, Arm | Вложенные проверки входят в глубину продолжения, общий хвост строится один раз |

Следующий вход Core Frontend — внутренний if с двумя продолжающимися путями и ранним выходом внутри одного из них. Требуется слияние внешних SSA-версий до следующих операторов блока с сохранением приоритета выходов.

## C24

Редактор Codex Core · 1933fc38 + C23 · SourceReviewed. Behavioral scalar, без изменений схемы, direct и CFG.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C24-01 | FG-02 | [Ф01](01-identity-calls.md#c24), Merge | Первое присваивание на обеих сторонах, разделение одноимённых переменных и сохранение неизменённых версий |
| C24-02 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c24), NestedJoin | Слияние внутри продолжающейся ветви, включая отсутствующий else при наличии входной версии |
| C24-03 | C07 · FG-03 | Arm и Resume | Результат чужой ветви не перекрывает выбранный выход, продолжение строится один раз |

Следующий пул Core Frontend — switch-выражение в скалярном вычислении с локальными переменными. Входом служат типизированные константные образцы и завершающий discard. Ближайший результат — однократное понижение селектора и упорядоченный Select с сохранением существующего direct-пути.

## C25

Редактор Codex Core · 142de2ed · SourceReviewed. Общий scalar BIR без изменения схемы.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C25-01 | FG-02 | [Ф01](01-identity-calls.md#c25), RequiresDirectLowering | Подстановка helper той же Compilation, тип локального результата switch может отличаться от типа возврата |
| C25-02 | C01/C07 · FG-03 | [Ф02](02-control-memory.md#c25), LowerSwitch | Один селектор, от одного до четырёх образцов и финальный discard, приоритет первого совпадения с when |
| C25-03 | FG-03 | SupportsScalarSwitch, RoslynScalarEffectPreflight | Без pattern bindings и эффектов в eager-ветвях, точные типы значений, сохранён direct для корневого switch |

Следующий вход Core Frontend — корневой метод с локальным switch-выражением и последующим вычислением. Требуется связать исходный selector с канонической behavioral boundary и проверкой checkpoint, сохранив прежние direct-профили.

## C26

Редактор Codex Core · 142de2ed + C25 · SourceReviewed. Общий scalar BIR. Расширяет корневую маршрутизацию C25.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C26-01 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c26), BuildLocalSwitchBoundary | Корневой локальный switch и последующее вычисление, одно-блочная граница после проверки чистоты |
| C26-02 | FG-02 | [Ф01](01-identity-calls.md#c26), Origin | Подстановка с путём и span из дерева helper, отдельный бюджет раскрытия |
| C26-03 | FG-02/03 | ScalarExportSymbol, AnalyzeOwnedBody | Общий формат символа для scalar replay, полное сравнение с повторной проекцией, отказ при различии |
| C26-04 | FG-02 | RoslynIndependentBindingSourceVerifier | Корень с локальным switch требует проверенной behavioral boundary |

Следующий вход Core Frontend — switch в возвращаемом составном выражении без локальной переменной. Требуется выбрать behavioral для новых форм, сохранив прежний direct для поддержанных одиночных switch.

## C27

Редактор Codex Core · 8e4c673 · SourceReviewed. Составные switch-выражения в общем scalar BIR.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C27-01 | FG-02 | [Ф01](01-identity-calls.md#c27), RequiresSourceSwitch | Единый выбор маршрута для явного и неявного return с сохранением преобразований и прежнего direct-профиля |
| C27-02 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c27), BuildSourceSwitchBoundary | Арифметика вокруг switch, вложенный switch, возвращаемые диапазоны и when в пределах профиля C25 |
| C27-03 | FG-03 | IsPureShortCircuitBoolean, IsConditionalSelector | Чистый switch в условии, сравнении и булевой композиции, отказ при неподдерживаемом эффекте |

Следующий вход Core Frontend — switch statement с присваиваниями локальных переменных и break. Нужен ограниченный план ветвей, сохраняющий входные версии, область объявлений и общую точку продолжения.

## C28

Редактор Codex Core · 8fa4030 · SourceReviewed. Общий scalar BIR для switch statement в корне и подставляемых методах.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C28-01 | FG-02 | [Ф01](01-identity-calls.md#c28), LowerLocalSwitch | Несколько внешних символов, порядок локальных обновлений и изоляция объявлений секции |
| C28-02 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c28), SwitchSections | Сгруппированные точные метки, проверка ExitLabel и отказ при постороннем переходе |
| C28-03 | FG-03 | PlanSwitch, ForkAndApply | Общий бюджет вложенных секций, сохранение входного пути без default и выбор версий до продолжения |
| C28-04 | FG-02/03 | RequiresSourceSwitch, SubstitutionBody | Маршрут исходного дерева для новых секций, прежний профиль одиночного присваивания корня сохранён |

Следующий вход Core Frontend — switch с сочетанием секций return и break. Требуется связать ранние результаты только с выбранными метками, сливая версии исключительно продолжающихся путей.

## C29

Редактор Codex Core · e020bf8 · SourceReviewed. Общий scalar BIR в корне и подставляемых методах.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C29-01 | FG-02 | [Ф01](01-identity-calls.md#c29), LowerLocalSwitch | SSA-слияние исключает секции return, при возвращающем default начальная версия берётся из пути break |
| C29-02 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c29), SwitchJoin | Метки выбирают между локальным результатом и единственным общим продолжением |
| C29-03 | FG-03 | PlanSuffix, PlanReturn | Терминальный switch с default и полным возвратом не требует фиктивного хвоста |
| C29-04 | FG-03 | RequiresSourceSwitch, RoslynScalarEffectPreflight | Сохранены прежние точные профили и проверка адресата break |

Следующий вход Core Frontend — условный return внутри секции перед break. Требуется применить ранний выход только при совпадении метки и условия, а обновления продолжающегося пути включить в общее слияние.

## C30

Редактор Codex Core · e020bf8 + C29 · SourceReviewed. Общий scalar BIR для условных возвратов внутри секций.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C30-01 | FG-02 | [Ф01](01-identity-calls.md#c30), LoweredArm | Обновления до и после проверки, частные объявления и первое присваивание на пути break |
| C30-02 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c30), Resolve | Условный выход перед break или return, независимость совпавшей секции от default |
| C30-03 | FG-03 | PlanPartialStatements, ContinuingDepth | Общие лимиты секций и глубина продолжения по самому длинному пути break |

Следующий вход Core Frontend — несколько case с реляционными образцами и чистым when. Требуется выбрать первое совпадение и согласовать приоритет при слиянии SSA и ранних возвратах.

## C31

Редактор Codex Core · e020bf8 + C30 → a3aebbe и рабочие правки · SourceReviewed. Общий scalar BIR для switch statement с пересекающимися образцами.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C31-01 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c31), SupportsGuardedPattern | Общая проверка case и switch expression, чистый when и до четырёх явных меток |
| C31-02 | FG-02 | [Ф01](01-identity-calls.md#c31), LowerLocalSwitch | Входные версии для условий, одинаковый приоритет SSA и ранних результатов |
| C31-03 | FG-03 | HasDefault, Resolve | Произвольная позиция default, общая секция с case, один результат секции и корректное распознавание полного возврата |

Следующий вход Core Frontend — условный break внутри секции с последующими локальными обновлениями. Требуется собрать версии на всех путях выхода из switch до вычисления общего продолжения.

## C32

Редактор Codex Core · diff от `73de4af` · SourceReviewed / Synthetic/NotRun. Ограниченный условный `break` внутри секции switch statement.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C32-01 | FG-02 | [Ф01](01-identity-calls.md#c32), LowerLocalSwitch | Сохранение SSA-версий до guard, на выходящей ветви и после guard на продолжающейся ветви; присваивания перед break учитываются |
| C32-02 | FG-03 · C01/C07 | [Ф02](02-control-memory.md#c32), PlanSwitch / CaseBreak | Только прямой section break к ExitLabel в одном плече top-level `if`; обе полярности поддерживаются, break в обоих плечах и вложенный conditional break не поддерживаются |
| C32-03 | FG-02/03 | LoweredBreak / SectionResult | Несколько последовательных условных выходов сводятся в обратном порядке так, чтобы первый достигнутый guard сохранял приоритет; ранние return остаются перед общим продолжением |
| C32-04 | FG-03 | RoslynScalarEffectPreflight | Preflight признаёт только найденные conditional break branches; посторонние переходы продолжают получать `HWR0401` |

Source diff проверен без запуска проверок. Build, runtime и qualification не подтверждены.

## C33

Редактор Core · bounded nested break · SourceReviewed / Synthetic/NotRun. Вложенные if/block допускают break текущего switch в одном пути и локальные продолжения в остальных. Source planner, preflight и lowerer согласованы статической сверкой.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C33-01 | FG-03 | [Ф02](02-control-memory.md#c33), PlanSectionSequence / PlanSectionBranch | Ограниченный обход nested if/block, break привязан к текущему `ExitLabel`, соседние ветви сохраняют свои continuation paths |
| C33-02 | FG-02 | [Ф01](01-identity-calls.md#c33), LowerLocalSwitch | SSA join nested branches перед единственным общим хвостом; проверки: expected values `1`, `11`, `21`, `0` |
| C33-03 | FG-02/03 | [Ф01](01-identity-calls.md#c33), Branch-local break snapshots | Вложенный выход одной ветви не прерывает sibling; второй вектор различает `1`, `11`, `2`, `21` |

Планировщик и lowerer не запускались. Не присваивать BuildConfirmed или Integrated.

## C34

Редактор Core · SourceReviewed / Synthetic/NotRun. SwitchSections принимает завершающий `if`, если все его ветви заканчиваются break текущего switch. Смешанный терминальный return/break не входит в этот профиль.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C34-01 | FG-03 | [Ф02](02-control-memory.md#c34), EndsInSectionBreak / CanContinue | Рекурсивное завершение обеих ветвей с точным ExitLabel, без явного последнего break |
| C34-02 | FG-02 | [Ф01](01-identity-calls.md#c34), LowerBody | Первые присваивания внешней переменной объединяются из реальных выходов, без фиктивного снимка хвоста |
| C34-03 | FG-02/03 | LoweredSection / Resolve | Выходы сохраняют свои версии и условия достижения, частные объявления остаются в своих ветвях |
| C34-04 | FG-03 | PlanSectionSequence | Код после полностью завершающего nested if отклоняется; mixed return/break без завершающего break пока вне профиля |

Векторы и повторная проекция checkpoint ожидают проверки. Build, runtime и qualification не подтверждены.

## C35

Редактор Core · SourceReviewed / Synthetic/NotRun. Последний if в секции может завершать все пути возвратом значения или break текущего switch. Профиль C34 с двумя break сохраняется.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C35-01 | FG-03 | [Ф02](02-control-memory.md#c35), EndsInSectionExit / TryPlanSectionReturn | Рекурсивный terminal if с return/break и return/return, точный тип и чистое значение |
| C35-02 | FG-02 | [Ф01](01-identity-calls.md#c35), LowerBody | Возврат использует свою версию, к общему продолжению поступают только реальные break-пути |
| C35-03 | FG-02/03 | LocalSwitch.IsTerminal / HasReturnTail | Полностью возвращающий switch с default не требует общего хвоста |
| C35-04 | FG-03 | SectionBody.CanContinue / HasBreak | Ранний return сохраняет приоритет; default без break не участвует в SSA-слиянии продолжения |

Векторы и checkpoint ожидают проверки. Build, runtime и qualification не подтверждены.

## C36

Редактор Core · SourceReviewed / Synthetic/NotRun. Лексический блок внутри switch сохраняет область объявлений и может содержать условные выходы. Базовые C32–C35 остаются в области проверки.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C36-01 | FG-03 | [Ф02](02-control-memory.md#c36), ScopedSectionPoint / PlanSectionSequence | Рекурсивное планирование блока с отдельной областью, общими бюджетами и точным ExitLabel |
| C36-02 | FG-02 | [Ф01](01-identity-calls.md#c36), LowerBody | Версии внешних переменных проецируются из продолжающегося блока, локальные объявления остаются внутри |
| C36-03 | FG-02/03 | ScopedSectionPoint.Resolve | Снимки break и возвращаемые значения сохраняются при выходе из блока, общий хвост применяется к продолжающимся путям |
| C36-04 | FG-03 | PlanSectionSequence | Вход в блок расходует шаг и ограничивает глубину спуска, следующий соседний блок не наследует глубину спуска |

Векторы и повторная проекция checkpoint ожидают проверки. Build, runtime и qualification не подтверждены.

## C37

Редактор Core · SourceReviewed / Synthetic/NotRun. Вложенный switch с return может передавать продолжающийся путь внешней секции. Каждый break относится к своему switch.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C37-01 | FG-03 | [Ф02](02-control-memory.md#c37), NestedSwitchPoint | Отдельный план внутреннего switch и бюджет глубины, отсутствие подмены внешнего ExitLabel |
| C37-02 | FG-02 | [Ф01](01-identity-calls.md#c37), LowerBody | Внутренние break передают версии внешнему хвосту, return завершает метод |
| C37-03 | FG-02/03 | SelectCondition / Resolve | Порядок совпадения меток определяет достижимость продолжения, включая default и отсутствие совпадения |
| C37-04 | FG-03 | SwitchAlwaysReturns | Полностью возвращающий внутренний switch с default завершает путь без внешнего хвоста |

Векторы и каноническая проекция ожидают проверки. Build, runtime и qualification не подтверждены.

## C38

Редактор Core · SourceReviewed / Synthetic/NotRun. Частично возвращающий switch допускается внутри обычного if. Возвращающие пути завершают метод, остальные передают версии общему продолжению.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C38-01 | FG-03 | [Ф02](02-control-memory.md#c38), PartialSwitch | План switch с возвратами в PartialArm, общие бюджеты и глубина продолжающегося пути |
| C38-02 | FG-02 | [Ф01](01-identity-calls.md#c38), PrepareNestedSwitch | Версии внутреннего break и unmatched передаются только выбранной ветви if |
| C38-03 | FG-02/03 | LoweredArm / Resolve | Возвраты разрешаются с одним общим хвостом, соседняя ветвь сохраняет свои значения |
| C38-04 | FG-03 | PlanReturn / IsTerminal | Полностью возвращающий switch использует терминальный план; первый присвоенный local нужен только продолжающимся путям |

Проверочные векторы и checkpoint остаются Synthetic/NotRun. Build, runtime и qualification не подтверждены.

## C39

Редактор Core · SourceReviewed / Synthetic/NotRun. Анализ достигающих значений индекса расширен для встроенных unchecked Int32 +, - и локальных +=, -= с identity conversions.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C39-01 | FG-03 | [Ф02](02-control-memory.md#c39), ArithmeticMask | Перенос и заём учитываются по 32 битам, финальный перенос отбрасывается |
| C39-02 | FG-03 | PureIndexValue / LocalIndexMasks | Чистые выражения сохраняют маску, неизвестные эффекты дают консервативный результат |
| C39-03 | FG-03 | LocalIndexMasks | Слияния и обратные рёбра объединяют возможные биты, ref/out локалы инвалидируются |

Векторы в TEST_TODO остаются Synthetic/NotRun. Build, runtime и qualification не подтверждены.

## C40

Редактор Core · SourceReviewed / Synthetic/NotRun. ShiftMask расширяет анализ индексов для встроенных Int32 <<, >>, >>> и локальных compound updates с identity conversions.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C40-01 | FG-03 | [Ф02](02-control-memory.md#c40), ShiftMask | Количество сдвигов ограничено младшими пятью битами |
| C40-02 | FG-03 | LocalIndexMasks | >> сохраняет возможный знак, >>> заполняет нулями |
| C40-03 | FG-03 | PureIndexValue | Неизвестные эффекты и неподдержанные операции сохраняют консервативную границу |

Проверочные векторы остаются Synthetic/NotRun. Нижележащий профиль памяти не расширен.

## C41

Редактор Core · SourceReviewed / Synthetic/NotRun. PartialScope сохраняет лексическую область в частичных ветвях обычного if.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C41-01 | FG-02 | [Ф01](01-identity-calls.md#c41), PlanPartialStatements | Дочерний блок получает копию области и общий бюджет |
| C41-02 | FG-02 | LoweredArm / PartialScope | Ранние выходы сохраняются, наружу проецируются только внешние символы |
| C41-03 | FG-02 | PlanPartialArm | Глубина спуска ограничена, соседние блоки учитывают только guards дочернего пути |

Проверки корня, helper и checkpoint остаются Synthetic/NotRun. Дополнительный маршрут исполнения не подтверждён.

## C43

Редактор Core · SourceReviewed / Synthetic/NotRun. LocalStep.Scope и ReturnTree.ScopedReturn поддерживают лексические блоки в scalar builder.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C43-01 | FG-02 | [Ф01](01-identity-calls.md#c43), LocalStep.Scope | Локальные блоки соседних ветвей изолируют символы и сливают внешние версии |
| C43-02 | FG-02 | ReturnTree.ScopedReturn | Финальный вложенный блок сохраняет return и видимые ему prefix locals |
| C43-03 | FG-02 | PlanStep / Lower | Глубина scope и бюджет шагов ограничены |

Покрытие относится к source scalar builder и substituted helper. Новый root route не подтверждён. Векторы остаются Synthetic/NotRun.

## C42

Редактор Core · SourceReviewed / Synthetic/NotRun. RoslynMemoryIndexDataflow tracks possible-one-bit masks for supported integral values through unchecked conversions and typed storage up to 32 bits.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C42-01 | FG-04 | [Ф02](02-control-memory.md#c42), NormalizeIntegralMask | Narrow store truncates to destination width and extends possible sign bit for signed types |
| C42-02 | FG-04 | Mask / TryConstantMask | Integral constants and unchecked numeric conversions preserve typed width |
| C42-03 | FG-04 | Compound updates / ArithmeticMask | Updates require matching target, expression, and RHS type with identity conversions |

Vectors remain Synthetic/NotRun. Memory lowering coverage remains bounded by its existing profile.

## C44

Редактор Core · SourceReviewed / Synthetic/NotRun. Narrow compound updates добавлены в анализ memory index masks при выполнении существующих проверок оператора.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C44-01 | FG-04 | [Ф02](02-control-memory.md#c44), SupportsNarrowCompoundAssignment | Pure +=, -=, &=, |=, ^= с расчётом Int32 и нормализацией к типу хранения |
| C44-02 | FG-04 | SupportsCompoundShift | Pure <<=, >>=, >>>= используют count mask и знаковую семантику |
| C44-03 | FG-04 | LocalIndexMasks | Эффекты и умножение остаются неизвестными, narrow storage обрезает результат |

Векторы Synthetic/NotRun. Профиль memory lowering остаётся прежним.

## C45

Редактор Core · SourceReviewed / Synthetic/NotRun. ScopedContinuation поддерживает самостоятельный блок с partial return перед suffix в source scalar builder.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C45-01 | FG-02 | [Ф01](01-identity-calls.md#c45), PlanSuffix | Return внутри standalone block и продолжение к общему suffix |
| C45-02 | FG-02 | LowerReturnChoice / ScopedContinuation | Внешние значения проецируются из переживших ветвей блока, exits возобновляются вокруг suffix |
| C45-03 | FG-02 | PlanGuardSequence | Порядок Prefix, AfterBranch и AfterBlock, один step на scope и глубина по guard тела |

Покрытие относится к source scalar builder и substituted helper. Проверки остаются Synthetic/NotRun.

## C47

Редактор Core · SourceReviewed / Synthetic/NotRun. Аудит подтверждает обычный root candidate route BuildPureAssignmentCfgCore для непустых операций блока и CFG в заданных пределах.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C47-01 | FG-02 | [Ф01](01-identity-calls.md#c47), BuildPureAssignmentCfgCore | Root путь принимает непустые block operations, pure scalar assignments и сохраняет joins/returns |
| C47-02 | FG-02 | CFG bounds | DAG, не более 64 source blocks и 128 edges |
| C47-03 | FG-02 | Candidate checkpoint | Сравнить прежний pinned input с тем же результатом без заявления runtime |

Это source route audit, нового перенаправления production нет. Проверки остаются Synthetic/NotRun.

## C46

Редактор Core · SourceReviewed / Synthetic/NotRun. ProductMask анализирует unchecked pure Int32/UInt32 multiplication и supported compound multiplication в typed index dataflow.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C46-01 | FG-04 | [Ф02](02-control-memory.md#c46), ProductMask | Possible/must rows на базе частичных произведений и сложения масок |
| C46-02 | FG-04 | Product bound | Dense envelope применяется только для nonnegative operands без unsigned wrap |
| C46-03 | FG-04 | LocalIndexMasks | Per-product budget до 32×32, unsupported effects остаются вне точного переноса |

Векторы Synthetic/NotRun. Использование маски ограничено существующей проверкой границ памяти.

## C48

Редактор Core · SourceReviewed / Synthetic/NotRun. Ограниченный flow-capture seam для индекса памяти.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C48-01 | FG-04 | [Ф02](02-control-memory.md#c48), LocalIndexMasks | Единственное Int32 CaptureId, определённое в том же CFG block, раскрывается в expression mask |
| C48-02 | FG-04 | CaptureId ambiguity | Два определения или отсутствие definition сохраняют unknown и не расширяют consumer route |
| C48-03 | FG-04 | RoslynMemoryAccessAnalysis | Existing bounds/alias/span checks остаются единственным admission gate |

Срез не изменяет schema или consumer API. Runtime и qualification не подтверждены.

## C49

Редактор Core · SourceReviewed / Synthetic/NotRun. Path-safe FlowCapture facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C49-01 | FG-04 | [Ф02](02-control-memory.md#c49), dominators | Unique Int32 CaptureId is collected in a pre-pass and used only when its definition block dominates the read block |
| C49-02 | FG-04 | LocalIndexMasks | Missing/ambiguous capture remains unknown, C48 same-block behavior retained |
| C49-03 | FG-04 | CFG joins | Capture defined in one branch is not substituted at a join unless dominance proves it |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C50

Редактор Core · SourceReviewed / Synthetic/NotRun. Capture pre-pass and dominance order.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C50-01 | FG-04 | [Ф02](02-control-memory.md#c49), capture pre-pass | Definition collection is independent of CFG block numbering |
| C50-02 | FG-04 | Dominators | Only a unique definition dominating the read can refine the index |
| C50-03 | FG-04 | Fail closed | Ambiguous definitions, missing captures and unsupported aliases remain unknown |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C51

Редактор Core · SourceReviewed / Synthetic/NotRun. Fail-closed dominator behavior for unreachable CFG blocks.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C51-01 | FG-04 | [Ф02](02-control-memory.md#c49), dominator initialization | No-predecessor block dominates only itself |
| C51-02 | FG-04 | LocalIndexMasks | Capture from another block is not substituted into unreachable read |
| C51-03 | FG-04 | Existing consumer | Bounds, span and alias gates remain unchanged |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C52

Редактор Core · SourceReviewed / Synthetic/NotRun. Capture alias invalidation.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C52-01 | FG-04 | [Ф02](02-control-memory.md#c52), captureAliasWrite | Ref/out call disables capture substitution for the analyzed CFG |
| C52-02 | FG-04 | LocalIndexMasks | Existing local masks remain available when no alias write is present |
| C52-03 | FG-04 | Fail closed | Capture facts are not reused after unsupported alias mutation |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C53

Редактор Core · SourceReviewed / Synthetic/NotRun. Path-local capture alias invalidation.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C53-01 | FG-04 | [Ф02](02-control-memory.md#c53), alias write dominators | Ref/out writes invalidate only reads dominated by the alias-write block |
| C53-02 | FG-04 | LocalIndexMasks | Independent captures remain usable when an unrelated alias write is on another path |
| C53-03 | FG-04 | Fail closed | Same-block alias ordering is conservatively rejected by block-level invalidation |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C54

Редактор Core · SourceReviewed / Synthetic/NotRun. Source-order-aware capture invalidation.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C54-01 | FG-04 | [Ф02](02-control-memory.md#c54), alias write spans | A same-block ref/out write invalidates only reads at or after its source span |
| C54-02 | FG-04 | Dominators | A dominating alias-write block invalidates downstream capture reads |
| C54-03 | FG-04 | LocalIndexMasks | A read before an alias write can retain its proven capture fact |

No schema or consumer API change. Runtime and qualification are not confirmed.

## C55

Редактор Core · SourceReviewed / Synthetic/NotRun. Capture facts теперь ограничены вложением `ControlFlowRegion`.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C55-01 | FG-04 | [Ф02](02-control-memory.md#c55), `EnclosingRegion` | Capture definition из родительской области доступен во вложенной области только при сохранённых dominance и uniqueness |
| C55-02 | FG-04 | `LocalIndexMasks` | Capture из внутренней области не раскрывается после выхода в родительскую область |
| C55-03 | FG-04 | Fail closed | Отсутствующие, ambiguous, недоминирующие или region-incompatible captures сохраняют unknown |

Schema и consumer API не менялись. Runtime и qualification не подтверждены.

## C56

Редактор Core · SourceReviewed / Synthetic/NotRun. Path-sensitive reaching-definition выбор для повторно используемого `CaptureId`.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C56-01 | FG-04 | [Ф02](02-control-memory.md#c56), `ResolveCapture` | Последняя definition в том же блоке выбирается только до read и при source-order доказательстве |
| C56-02 | FG-04 | Capture dominance | Последовательная redefinition выбирается, если её block доминирует read и предыдущие candidate blocks |
| C56-03 | FG-04 | Fail closed | Sibling-branch definitions без единой latest-dominating definition сохраняют unknown |

Schema и consumer API не менялись. Runtime и qualification не подтверждены.

## C57

Редактор Core · SourceReviewed / Synthetic/NotRun. Общий scalar lowerer материализует pure short-circuit Boolean expressions через Select.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C57-01 | FG-02/03 | [Ф01](01-identity-calls.md#c57), `BehavioralScalarExpressionLowerer` | Pure built-in `&&` и `||` понижаются в typed Select во всех caller contexts |
| C57-02 | FG-02/03 | `IsPureShortCircuitBoolean` gate | Eager RHS допустим только после pure scalar proof, effects и overloaded operators остаются refusal |
| C57-03 | FG-02/03 | Common lowering | CFG, helper expansion и transaction callers используют одну semantic rule без отдельного synthetic route |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C58

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe constant division/remainder lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C58-01 | FG-02/03 | [Ф01](01-identity-calls.md#c58), `IsSafeConstantDivisionOrRemainder` | `x / 1` и `x % 1` допускаются только при точном built-in integer type |
| C58-02 | FG-02/03 | Common lowerer | `x / 1` понижается как identity, `x % 1` и `x % -1` как typed zero |
| C58-03 | FG-02/03 | Fault gate | Unknown divisor, divide-by-zero, `x / -1`, checked и lifted forms остаются refusal |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C59

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe constant compound division/remainder lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C59-01 | FG-02/03 | [Ф01](01-identity-calls.md#c59), local update | `x /= 1` сохраняет SSA value, `x %= 1` и `x %= -1` записывают typed zero |
| C59-02 | FG-02/03 | CFG compound route | Control-flow builder и shared local update используют один exact-type gate |
| C59-03 | FG-02/03 | Refusal | Property/state targets, zero/variable divisor, checked/lifted and unsupported conversions remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C60

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked arithmetic identities.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C60-01 | FG-02/03 | [Ф01](01-identity-calls.md#c60), common lowerer | Checked `x + 0`, `x - 0`, `x * 1`, `x * 0`, `x & 0`, `x | 0`, `x ^ 0` получают identity или typed zero |
| C60-02 | FG-02/03 | `TryGetSafeCheckedArithmeticIdentity` | Exact same built-in integer type, constant RHS, non-lifted and no user operator are required |
| C60-03 | FG-02/03 | Fault gate | Non-identity checked arithmetic, unknown RHS, width changes and unsupported types remain refusal |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C61

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked compound arithmetic identities.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C61-01 | FG-02/03 | [Ф01](01-identity-calls.md#c61), local planner | Checked `x += 0`, `x -= 0`, `x *= 1`, `x *= 0`, `x &= 0`, `x |= 0`, `x ^= 0` допускаются для by-value local |
| C61-02 | FG-02/03 | Planner/CFG/lowerer | Один helper сохраняет SSA value либо записывает typed zero в planned local update |
| C61-03 | FG-02/03 | Refusal | Non-local targets, unknown RHS, checked overflow-capable constants, lifted and user-defined operators remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C62

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked division/remainder identities.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C62-01 | FG-02/03 | [Ф01](01-identity-calls.md#c62), common lowerer | Checked `x / 1` сохраняет dividend, `x % 1` и `x % -1` эмитят typed zero |
| C62-02 | FG-02/03 | Compound planner | Checked local `x /= 1`, `x %= 1` и `x %= -1` используют общий route |
| C62-03 | FG-02/03 | Fault gate | `x / -1`, zero/variable divisor, overflow-capable and non-exact forms remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C63

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked unary lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C63-01 | FG-02/03 | [Ф01](01-identity-calls.md#c63), common lowerer | Checked unary `+x` сохраняет operand, checked `~x` эмитит OnesComplement |
| C63-02 | FG-02/03 | `IsSafeCheckedUnaryIdentity` | Exact same built-in non-Boolean scalar, no overload and width-changing conversion are required |
| C63-03 | FG-02/03 | Fault gate | Checked unary minus, lifted, user-defined and unsupported types remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C64

Редактор Core · SourceReviewed / Synthetic/NotRun. Ordinary scalar shift expression lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C64-01 | FG-02/03 | [Ф01](01-identity-calls.md#c64), `SupportsShiftExpression` | `<<`, `>>` и `>>>` ordinary expressions reach typed shift BIR |
| C64-02 | FG-02/03 | Common lowerer | Signed `>>>` reinterprets operand as unsigned, shifts, then reinterprets result back |
| C64-03 | FG-02/03 | Refusal | Checked, lifted, overloaded, non-Int32 count, non-32/64 left width and Boolean forms remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C65

Редактор Core · SourceReviewed / Synthetic/NotRun. Shift admission seam in memory analysis.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C65-01 | FG-02/03/04 | [Ф01](01-identity-calls.md#c65), `RoslynMemoryAccessAnalysis` | Ordinary `>>>` expressions admitted by the same `SupportsShiftExpression` gate as common lowerer |
| C65-02 | FG-04 | Memory consumer traversal | Shift forms are not rejected by stale `TryGetBinaryOpcode`-only visitor before index analysis |
| C65-03 | FG-02/03 | Refusal parity | Checked, lifted, overloaded, wrong count and unsupported widths remain rejected by shared gates |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C66

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked unary admission seam in memory analysis.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C66-01 | FG-02/03/04 | [Ф01](01-identity-calls.md#c66), `RoslynMemoryAccessAnalysis` | Checked unary `+x` and `~x` use the C63 safe gate during memory traversal |
| C66-02 | FG-04 | Memory consumer traversal | Safe checked unary forms are not rejected by stale unchecked-only unary visitor |
| C66-03 | FG-02/03 | Refusal parity | Checked unary minus, lifted, overloaded, Boolean and unsupported forms remain refused |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C67

Редактор Core · SourceReviewed / Synthetic/NotRun. Unary mask propagation in memory index dataflow.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C67-01 | FG-04 | [Ф02](02-control-memory.md#c67), `PureIndexValue` | Pure unary `+` and `~` are recognized as stable integer index expressions |
| C67-02 | FG-04 | `LocalIndexMasks` | Unary plus preserves mask, bitwise complement inverts possible bits and normalizes to storage type |
| C67-03 | FG-04 | Refusal parity | Overloaded, lifted, unsupported and unsafe checked unary forms remain unknown |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C68

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked identity masks in memory SSA.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C68-01 | FG-04 | [Ф02](02-control-memory.md#c68), `PureIndexValue` | Safe checked arithmetic and division identities are recognized as pure index expressions |
| C68-02 | FG-04 | `LocalIndexMasks` | Identity operations preserve operand mask, zero-result operations produce zero mask |
| C68-03 | FG-04 | Refusal parity | Overflow-capable checked arithmetic, unknown divisors, lifted and overloaded forms remain unknown |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C69

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked compound identity masks in memory SSA.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C69-01 | FG-04 | [Ф02](02-control-memory.md#c69), compound transfer | Safe checked compound identities use the pre-update target mask |
| C69-02 | FG-04 | `LocalIndexMasks` | Identity compound updates preserve mask, zero-result updates clear it, `/=1` preserves and `%=±1` clears |
| C69-03 | FG-04 | Refusal parity | Unknown, overflow-capable, lifted, overloaded and non-local compound updates remain unknown |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C70

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked conversion masks in memory SSA.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C70-01 | FG-04 | [Ф02](02-control-memory.md#c70), `PureIndexValue` | Checked numeric conversions are pure only when `TryGetBuiltInConversion` proves no overflow |
| C70-02 | FG-04 | `LocalIndexMasks` | Safe checked conversion normalizes the source mask to destination width and signedness |
| C70-03 | FG-04 | Refusal parity | Overflow-capable, user-defined, lifted and unsupported conversions remain unknown |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C71

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted conversion refusal in memory consumer traversal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C71-01 | FG-04 | [Ф02](02-control-memory.md#c71), `RoslynMemoryAccessAnalysis` | Conversion visitor requires `IsLifted:false` before memory traversal admission |
| C71-02 | FG-04 | Consumer parity | C70 safe checked conversions reach the existing built-in conversion gate without admitting lifted forms |
| C71-03 | FG-04 | Refusal | Lifted, user-defined and unsupported conversions remain refused before bounds analysis |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C72

Редактор Core · SourceReviewed / Synthetic/NotRun. Central lifted-conversion refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C72-01 | FG-02/03/04 | [Ф02](02-control-memory.md#c72), `TryGetBuiltInConversion` | All built-in conversion callers reject lifted conversions centrally |
| C72-02 | FG-02/04 | Conversion parity | Memory, scalar lowerer and preflight share one non-lifted numeric conversion contract |
| C72-03 | FG-02/04 | Refusal | User-defined, lifted, Boolean and unsupported conversions remain typed refusal/unknown |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C73

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted identity-conversion refusal parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C73-01 | FG-02/03 | [Ф01](01-identity-calls.md#c73), scalar lowerer | Identity conversion branch requires `IsLifted:false` |
| C73-02 | FG-02/03/04 | Preflight parity | Preflight rejects lifted conversions before scalar admission |
| C73-03 | FG-02/04 | Refusal parity | Central conversion helper, lowerer and preflight share lifted refusal |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C74

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted identity refusal in memory bounds helpers.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C74-01 | FG-04 | [Ф02](02-control-memory.md#c74), `TryMaskedAddress` | Identity conversion wrappers require `IsLifted:false` before mask-bound admission |
| C74-02 | FG-04 | `IsPureIntExpression` | Pure index expression traversal rejects lifted identity wrappers |
| C74-03 | FG-04 | Refusal parity | C73 central conversion refusal reaches mask, range and alias/span helpers |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C75

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted wrapped-address refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C75-01 | FG-04 | [Ф02](02-control-memory.md#c75), `TryWrappedUshortAddress` | Implicit widening and checked ushort address wrappers require `IsLifted:false` |
| C75-02 | FG-04 | Bounds extraction | Lifted numeric wrappers cannot bypass wrapped-address range admission |
| C75-03 | FG-04 | Refusal parity | C72–C74 lifted conversion refusal reaches ushort address path |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C76

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted identity refusal in return-value unwrappers.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C76-01 | FG-02/03 | [Ф01](01-identity-calls.md#c76), CFG return builder | Identity conversion unwrapping requires `IsLifted:false` |
| C76-02 | FG-02/03 | Multi-result builder | Tuple return unwrapping shares C73 refusal parity |
| C76-03 | FG-02/03 | Refusal | Lifted identity wrappers remain visible and are rejected by downstream type/shape gates |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C77

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted identity refusal in Boolean and constant lookup facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C77-01 | FG-02/03 | [Ф01](01-identity-calls.md#c77), `IsPureShortCircuitBoolean` | Boolean identity conversions require `IsLifted:false` |
| C77-02 | FG-04 | `OwnedConstantLookup.TryUpperBound` | Constant-table upper-bound conversion wrappers require `IsLifted:false` |
| C77-03 | FG-02/04 | Refusal parity | Lifted wrappers remain refused across Boolean and lookup facts |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C78

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted conversion refusal in transaction facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C78-01 | FG-02/03 | [Ф01](01-identity-calls.md#c78), `TransactionFsmBir` | Induction and range conversion wrappers require `IsLifted:false` |
| C78-02 | FG-02/03/04 | Transaction identity and span facts | `StripIdentity`, span views and implicit endpoints reject lifted wrappers |
| C78-03 | FG-02/04 | Refusal parity | Transaction conversion facts follow C72–C77 central lifted refusal |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C79

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted source-edge conversion refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C79-01 | FG-02/03 | [Ф01](01-identity-calls.md#c79), `StepSourceBinding` | Pinned STA source edge requires non-lifted address conversion |
| C79-02 | FG-02/03 | `ProcessOpSourceBinding` | Pinned memory dispatch requires non-lifted implicit address conversion |
| C79-03 | FG-02/03/04 | Refusal parity | Source-edge binding follows C72–C78 lifted conversion policy |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C80

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted conversion refusal in tuple and constant-table facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C80-01 | FG-02/03 | [Ф01](01-identity-calls.md#c80), tuple facts | Implicit tuple conversion substitution requires `IsLifted:false` |
| C80-02 | FG-04 | `OwnedConstantLookup` | Numeric conversion shape filters require `IsLifted:false` |
| C80-03 | FG-02/04 | Refusal parity | Tuple and lookup facts follow C72–C79 conversion refusal policy |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C81

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted conversion refusal in ScalarWord dispatch evidence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C81-01 | FG-02/03 | [Ф01](01-identity-calls.md#c81), `ScalarWordDispatchEvidence` | Selected ALU operation trees reject any lifted conversion before shape matching |
| C81-02 | FG-02/03 | Evidence parity | Opcode shape evidence follows central conversion refusal policy |
| C81-03 | FG-02/03 | Refusal | Lifted wrappers produce typed evidence refusal instead of matching an opcode arm |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C82

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted unary Boolean refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C82-01 | FG-02/03 | [Ф01](01-identity-calls.md#c82), `RoslynAdmission` | Short-circuit and CFG Boolean `!` shape recognizers require `IsLifted:false` |
| C82-02 | FG-04 | `OwnedConstantLookup` | Unary lookup shape filters require `IsLifted:false` |
| C82-03 | FG-02/04 | Refusal parity | Lifted unary wrappers remain refused across Boolean and lookup facts |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C83

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted unary CFG admission refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C83-01 | FG-02/03 | [Ф01](01-identity-calls.md#c83), `RoslynAdmission.FindStart` | CFG Boolean `!` start matching requires built-in unchecked non-lifted unary |
| C83-02 | FG-02/03 | Admission parity | CFG start shape follows C82 Boolean refusal policy |
| C83-03 | FG-02/03 | Refusal | Lifted/overloaded/checked unary wrappers do not match branch start shapes |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C84

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted short-circuit binary refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C84-01 | FG-02/03 | [Ф01](01-identity-calls.md#c84), `RoslynAdmission` | Conditional `&&` and `||` CFG shape recognizers require `IsLifted:false` |
| C84-02 | FG-02/03 | Boolean admission parity | Short-circuit binary paths align with C82/C83 gates |
| C84-03 | FG-02/03 | Refusal | Lifted short-circuit wrappers do not match CFG or bounded Boolean shapes |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C85

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted unary refusal in memory consumer traversal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C85-01 | FG-04 | [Ф02](02-control-memory.md#c85), `RoslynMemoryAccessAnalysis` | Unary visitor requires `IsLifted:false` before generic opcode admission |
| C85-02 | FG-04 | Consumer parity | Memory traversal follows C82/C83 unary refusal policy |
| C85-03 | FG-04 | Refusal | Lifted unary `!` cannot enter bounds/alias/span analysis through opcode map |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C86

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted short-circuit CFG start refusal.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C86-01 | FG-02/03 | [Ф01](01-identity-calls.md#c86), `RoslynAdmission.FindStart` | Short-circuit binary recursion requires built-in unchecked non-lifted `&&`/`||` |
| C86-02 | FG-02/03 | CFG parity | Direct start selection aligns with C84 MatchCondition and bounded shape gates |
| C86-03 | FG-02/03 | Refusal | Lifted/overloaded/checked short-circuit wrappers cannot select a branch start |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C87

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted binary shape refusal in admission and lookup facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C87-01 | FG-02/03 | [Ф01](01-identity-calls.md#c87), Boolean leaves | Comparison leaves require built-in unchecked non-lifted binary operations |
| C87-02 | FG-04 | `OwnedConstantLookup` | Binary parent shapes require `IsLifted:false` |
| C87-03 | FG-02/04 | Refusal parity | Lifted binary wrappers remain refused across admission and lookup paths |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C88

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted conversion refusal in guarded division facts.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C88-01 | FG-02/03 | [Ф01](01-identity-calls.md#c88), guarded division/remainder | Low-word parameter and sign-extension conversion helpers require `IsLifted:false` |
| C88-02 | FG-02/03 | Guarded arithmetic facts | Lifted wrappers cannot match division/remainder source shapes |
| C88-03 | FG-02/03 | Refusal parity | Guarded division facts follow C72–C87 conversion policy |

Schema и consumer API не менялись. Runtime, HWIR и qualification не подтверждены.

## C89

Редактор Core · SourceReviewed / Synthetic/NotRun. Strict BIR argument and HWIR meaning admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C89-01 | FG-02/03/06 | [Ф03](03-cpu-schedule.md#c89), `BehavioralScalarIrValidator` | Duplicate argument ordinals are refused before BIR use validation |
| C89-02 | FG-03/06 | `BehavioralFunctionHwirMaterializer` | Every declared parameter requires one BIR Argument instruction before HWIR materialization |
| C89-03 | FG-06 | `OperationMeanings` | Nontrivial operations require explicit Wrap/None meaning and no stale meaning IDs |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C90

Редактор Core · SourceReviewed / Synthetic/NotRun. Общий metadata admission для scalar operations.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C90-01 | FG-02/03/06 | `BehavioralScalarOperationRules.IsExecutableInstruction` | Missing/negative Argument ordinals are refused before materialization |
| C90-02 | FG-02/03/06 | Common instruction metadata | Argument-only, Constant-only and Convert-only metadata are enforced consistently |
| C90-03 | FG-06 | Constant admission | Constant bits must fit declared width before executable HWIR use |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C91

Редактор Core · SourceReviewed / Synthetic/NotRun. Canonical scalar-type admission в общем executable helper.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C91-01 | FG-02/03/06 | `BehavioralScalarOperationRules.IsExecutableInstruction` | Result and every operand must use a canonical scalar type |
| C91-02 | FG-06 | Common executable paths | Noncanonical types refuse before HWIR/state/transaction materialization |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C92

Редактор Core · SourceReviewed / Synthetic/NotRun. Сверка scalar opcode catalog с HWIR emitter.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C92-01 | FG-02/03/06 | `BehavioralScalarOperationRules` ↔ `BehavioralFunctionHwirMaterializer.EmitOperation` | Every executable catalog opcode has an emitter route |
| C92-02 | FG-02/03/06 | Fault/profile admission | `Divide` remains refused because its fault profile is non-executable |
| C92-03 | FG-06 | Materializer dispatch | Argument, Constant, Copy and UnaryPlus routes remain explicit and consistent with catalog metadata |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C93

Редактор Core · SourceReviewed / Synthetic/NotRun. Path-sensitive memory index SSA audit.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C93-01 | FG-04 | `RoslynMemoryIndexDataflow.LocalIndexMasks` | Unknown index facts remain conservative `uint.MaxValue` |
| C93-02 | FG-04 | Transfer/join loop | Predecessor joins union possible-one bits and never invent a definite value |
| C93-03 | FG-04 | Compound and checked updates | Target mask is read before update and checked identities require dedicated safe guards |

Source review found no production defect. Runtime memory-index evidence remains unavailable. Runtime, RTL, Integrated и qualification не подтверждены.

## C94

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked built-in shift lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C94-01 | FG-02/03 | `SupportsShiftExpression` | Built-in checked shifts use the same masked bit semantics as unchecked shifts |
| C94-02 | FG-02/03/06 | `SupportsCompoundShift` | Checked compound shifts retain exact width, conversion and non-lifted gates |
| C94-03 | FG-04 | Memory traversal boundary | Checked shifts remain conservatively refused by memory traversal and do not widen index admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C95

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked shift propagation through memory index analysis.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C95-01 | FG-04 | `RoslynMemoryAccessAnalysis.Visit` | Checked built-in shifts are traversed without admitting checked arithmetic |
| C95-02 | FG-04 | `RoslynMemoryIndexDataflow.PureIndexValue` and `Mask` | Checked shifts use existing masked semantics and retain conservative bounds |
| C95-03 | FG-02/03/06 | Compound shift transfer | Checked compound shifts use `SupportsCompoundShift`; non-shift checked updates remain refused |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C96

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct Bounded HWIR checked-shift parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C96-01 | FG-02/03/06 | `BoundedScalarOperationLowerer` | Checked non-lifted built-in shifts use the existing masked HWIR emitter |
| C96-02 | FG-02/03/06 | Direct HWIR admission | Lifted shifts remain refused before emission |
| C96-03 | FG-06 | Cross-route parity | OperatorMethod and IsLifted gates match common scalar lowering policy |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C97

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct Bounded HWIR lifted-operation parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C97-01 | FG-02/03/06 | `BoundedScalarOperationLowerer.Value` conversion | Lifted conversions refuse before direct HWIR emission |
| C97-02 | FG-02/03/06 | Direct unary lowering | Lifted unary plus, bitwise negation, minus and logical not refuse |
| C97-03 | FG-02/03/06 | Cross-route parity | Direct conversion/unary/shift gates match common lowering and preflight |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C98

Редактор Core · SourceReviewed / Synthetic/NotRun. Lifted binary operation parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C98-01 | FG-02/03/06 | Common scalar binary dispatch | Lifted binary operations refuse before BIR lowering |
| C98-02 | FG-02/03/06 | Direct Bounded HWIR comparisons | Lifted comparisons refuse before emitter |
| C98-03 | FG-02/03/06 | Direct Bounded HWIR arithmetic/bitwise | Lifted arithmetic, bitwise and conditional binary forms refuse |

Checked non-lifted shifts remain admitted only through the dedicated masked shift route. Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C99

Редактор Core · SourceReviewed / Synthetic/NotRun. Common scalar lifted conversion and unary parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C99-01 | FG-02/03 | Default-value conversion | Lifted default conversions refuse before BIR emission |
| C99-02 | FG-02/03 | General unary dispatch | Lifted unary operations refuse before scalar lowering |
| C99-03 | FG-02/03/06 | Shift exception | Checked non-lifted shifts remain on the dedicated masked route; checked unary identities remain separately guarded |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C100

Редактор Core · SourceReviewed / Synthetic/NotRun. Packed-state checked compound shift target parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C100-01 | FG-03/06 | `PackedStateExecutableGraph.LocalUpdateTarget` | Checked non-lifted compound shifts are discovered as standalone local updates |
| C100-02 | FG-03/06 | Packed-state refusal boundary | Checked Add/Sub/Mul/bitwise updates remain excluded |
| C100-03 | FG-03/06 | Update identity | Parent statement and exact local target constraints remain enforced |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C101

Редактор Core · SourceReviewed / Synthetic/NotRun. Packed-state increment admission parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C101-01 | FG-03/06 | `PackedStateExecutableGraph.LocalUpdateTarget` | Increment/decrement discovery requires built-in unchecked non-lifted operations |
| C101-02 | FG-03/06 | Packed-state refusal boundary | Checked, lifted and overloaded increments refuse before target discovery |
| C101-03 | FG-03/06 | Cross-route parity | Target discovery matches `LowerLocalIncrement` and packed SSA gates |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C102

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct conversion existence admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C102-01 | FG-02/03/06 | `BoundedScalarOperationLowerer` conversion | Direct HWIR lowering requires `Conversion.Exists` |
| C102-02 | FG-02/03/06 | Conversion parity | Checked, lifted, user-defined and operator-backed conversions remain refused |
| C102-03 | FG-06 | Malformed input boundary | Nonexistent conversion cannot reach emitter or produce a node |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C103

Редактор Core · SourceReviewed / Synthetic/NotRun. Central built-in conversion existence admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C103-01 | FG-02/03/04 | `TryGetBuiltInConversion` | Built-in conversion requires `Conversion.Exists` and `IsNumeric` |
| C103-02 | FG-02/03/04 | Common callers | Lowerer, constant lookup and memory analysis share malformed-conversion refusal |
| C103-03 | FG-06 | Conversion typing | Non-lifted scalar source/destination gates remain intact |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C104

Редактор Core · SourceReviewed / Synthetic/NotRun. Implicit integer literal lifted parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C104-01 | FG-02/03/04 | `IsImplicitIntegerLiteral` | Implicit literal narrowing requires non-lifted conversion |
| C104-02 | FG-02/04 | Common callers | Scalar lowerer and memory access analysis share the same lifted refusal |
| C104-03 | FG-02/03/04 | Literal conversion | Existing, unchecked, built-in nonnumeric narrowing policy remains intact |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C105

Редактор Core · SourceReviewed / Synthetic/NotRun. Guarded signed-word conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C105-01 | FG-02/03 | `IsSignExtendedInt32Return` | Outer and inner conversions require non-lifted built-in wrappers |
| C105-02 | FG-02/03 | Guarded division/remainder shapes | Lifted sign-extension wrappers refuse before guarded admission |
| C105-03 | FG-02/03/06 | Conversion policy | Guarded helper matches C72–C104 non-lifted conversion policy |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C106

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar dispatch evidence lifted-cast parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C106-01 | FG-02/03 | `ScalarWordDispatchReader` opcode cast | Captured opcode conversion requires non-checked, non-lifted primitive conversion |
| C106-02 | FG-02/03 | Inline scalar dispatch | Initial and inline lifted-conversion refusals are consistent |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C107

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar dispatch opcode conversion existence parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C107-01 | FG-02/03 | Opcode enum cast | Initial opcode cast requires `Conversion.Exists` without assuming numeric enum conversion |
| C107-02 | FG-02/03 | Evidence boundary | Checked, lifted and malformed opcode conversions refuse before dispatch evidence |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C108

Редактор Core · SourceReviewed / Synthetic/NotRun. Tuple conversion admission parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C108-01 | FG-02/03 | `TryGetTupleValue` | Implicit tuple conversion requires `Conversion.Exists` and no operator method |
| C108-02 | FG-02/03 | Tuple lowering | Lifted, checked and user-defined tuple conversions refuse before tuple binding |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C109

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar effect preflight conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C109-01 | FG-02/03/04 | `RoslynScalarEffectPreflight` conversion case | General conversion preflight requires `Conversion.Exists` |
| C109-02 | FG-02/03/04 | Preflight operator boundary | Operator-backed conversions refuse before lowering |
| C109-03 | FG-02/03/04 | Cross-route parity | Preflight matches central and direct conversion admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C110

Редактор Core · SourceReviewed / Synthetic/NotRun. Default conversion preflight parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C110-01 | FG-02/03/04 | Default-value preflight early return | Lifted default conversions cannot bypass general refusal |
| C110-02 | FG-02/03/04 | Conversion policy | Special default branch matches common lowerer non-lifted gate |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C111

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar effect preflight unary lifted parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C111-01 | FG-02/03 | General unary preflight | Lifted unary operations refuse before scalar lowering |
| C111-02 | FG-02/03 | Unary exception boundary | Checked unary identities retain their dedicated safe route |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C112

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar effect preflight lifted binary parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C112-01 | FG-02/03 | Equality/relational preflight | Lifted comparisons refuse before lowering |
| C112-02 | FG-02/03 | Arithmetic/bitwise preflight | Lifted arithmetic and bitwise forms refuse |
| C112-03 | FG-02/03 | Shift exception | Checked non-lifted shifts retain their dedicated masked preflight route |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C113

Редактор Core · SourceReviewed / Synthetic/NotRun. STA ProgramCounter update admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C113-01 | FG-03/05 | `StaSourceBinding` PC update | Compound UInt16 `+= 3` requires built-in non-lifted unchecked operator |
| C113-02 | FG-03/05 | STA source contract | Lifted or operator-backed PC updates refuse before STA identity admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C114

Редактор Core · SourceReviewed / Synthetic/NotRun. Transaction bank update conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C114-01 | FG-04 | `TransactionBoundaryProjector.BankUpdate` | Byte bank updates require existing numeric in/out conversions |
| C114-02 | FG-04/06 | Memory effect admission | Malformed bank conversion refuses before memory SSA projection |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C115

Редактор Core · SourceReviewed / Synthetic/NotRun. Wrapped memory address conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C115-01 | FG-04 | `TryWrappedUshortAddress` | Implicit widening and checked ushort address conversion require existing numeric conversions |
| C115-02 | FG-04 | Memory bounds admission | Malformed address conversions cannot influence range proof |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C116

Редактор Core · SourceReviewed / Synthetic/NotRun. Memory index conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C116-01 | FG-04 | `RoslynMemoryIndexDataflow.PureIndexValue` | Index conversions require existing numeric/identity conversions |
| C116-02 | FG-04 | Mask propagation | Malformed conversions cannot widen local index facts |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C117

Редактор Core · SourceReviewed / Synthetic/NotRun. ProcessOp address conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C117-01 | FG-02/04 | `ProcessOpSourceBinding` memory index | Implicit numeric address conversion requires `Conversion.Exists` |
| C117-02 | FG-02/04 | ProcessOp source seam | Malformed address conversion refuses before pinned memory binding |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C118

Редактор Core · SourceReviewed / Synthetic/NotRun. StepSourceBinding address conversion admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C118-01 | FG-02/04 | `StepSourceBinding` memory index | Step index conversion requires existing built-in conversion with no operator method |
| C118-02 | FG-02/04 | Step source seam | Lifted or malformed address conversion refuses before pinned Step binding |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C119

Редактор Core · SourceReviewed / Synthetic/NotRun. Transaction loop-bound conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C119-01 | FG-03/04 | `TransactionFsmBir.TryMaskedBound` | Implicit byte/sbyte→Int32 bound conversion requires `Conversion.Exists` |
| C119-02 | FG-03/04 | `TransactionFsmBir.FormalRange` | Formal range conversion requires existing built-in conversion |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C120

Редактор Core · SourceReviewed / Synthetic/NotRun. Memory traversal conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C120-01 | FG-04 | `RoslynMemoryAccessAnalysis.Visit` conversion case | Generic scalar traversal requires `Conversion.Exists` |
| C120-02 | FG-04 | Memory effect seam | Malformed conversion cannot enter memory access traversal |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C121

Редактор Core · SourceReviewed / Synthetic/NotRun. Wrapped address built-in conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C121-01 | FG-04 | Wrapped address widening | Implicit UInt16→Int32 widening requires non-user-defined conversion |
| C121-02 | FG-04 | Bounds proof | Operator-backed widening cannot influence wrapped address range |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C122

Редактор Core · SourceReviewed / Synthetic/NotRun. Constant lookup conversion admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C122-01 | FG-02/04 | `OwnedConstantLookup` parent filter | Numeric conversion requires existing non-user-defined metadata |
| C122-02 | FG-02/04 | Constant table admission | Operator-backed or malformed conversion cannot qualify immutable lookup |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C123

Редактор Core · SourceReviewed / Synthetic/NotRun. ProcessOp built-in address conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C123-01 | FG-02/04 | ProcessOp memory index | Address conversion requires no operator method and non-user-defined metadata |
| C123-02 | FG-02/04 | ProcessOp source seam | Operator-backed address conversion refuses before binding |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C124

Редактор Core · SourceReviewed / Synthetic/NotRun. Span framework conversion existence.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C124-01 | FG-04 | `TransactionLocalReceivers.FrameworkView` | Framework span conversion requires `Conversion.Exists` |
| C124-02 | FG-04 | Span view admission | Exact intrinsic or `Span<T>.op_Implicit` exception remains preserved |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C125

Редактор Core · SourceReviewed / Synthetic/NotRun. Pure Boolean identity conversion admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C125-01 | FG-02/03 | `IsPureBooleanValue` | Identity conversion requires existing non-user-defined metadata |
| C125-02 | FG-02/03 | Boolean admission | Malformed or operator-backed conversion cannot qualify pure short-circuit Boolean shape |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C126

Редактор Core · SourceReviewed / Synthetic/NotRun. Pure Boolean operation lifted parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C126-01 | FG-02/03 | `IsPureBooleanValue` unary | Lifted logical-not refuses before pure Boolean admission |
| C126-02 | FG-02/03 | `IsPureBooleanValue` binary | Lifted conditional/bitwise/comparison binaries refuse |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C127

Редактор Core · SourceReviewed / Synthetic/NotRun. Boolean selector lifted parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C127-01 | FG-02/03 | `TryGetPrunedConstantShortCircuit` | Lifted short-circuit candidates refuse before pruning |
| C127-02 | FG-02/03 | `IsConditionalSelector` | Lifted binary and unary selectors refuse before CFG shape admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C128

Редактор Core · SourceReviewed / Synthetic/NotRun. Scalar preflight conversion shape parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C128-01 | FG-02/03/04 | General conversion preflight | Only identity, numeric or approved implicit literal conversions reach lowering |
| C128-02 | FG-02/03/04 | Conversion refusal | Other scalar-looking conversion kinds refuse before semantic lowering |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C129

Редактор Core · SourceReviewed / Synthetic/NotRun. Safe checked numeric conversion admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C129-01 | FG-02/03/04 | Scalar preflight | Checked numeric conversions are admitted only when `TryGetBuiltInConversion` proves no overflow |
| C129-02 | FG-02/03/04 | Conversion refusal | Checked narrowing or signed-domain overflow conversions remain typed refusal |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C130

Редактор Core · SourceReviewed / Synthetic/NotRun. Identity conversion admission parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C130-01 | FG-02/03/04 | Behavioral scalar lowerer | Identity conversion reaches Copy only with existing built-in, non-user-defined, non-lifted and unchecked metadata |
| C130-02 | FG-02/03/04 | Identity conversion refusal | Checked, lifted, operator-backed or nonexistent identity metadata refuses before lowering |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C131

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked Boolean bitwise lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C131-01 | FG-02/03 | Boolean bitwise lowering | Checked built-in `bool &`, `bool |` and `bool ^` lower through the existing bitwise opcode signatures |
| C131-02 | FG-02/03 | Numeric checked refusal | Checked numeric arithmetic remains outside this no-overflow Boolean exception |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C132

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked comparison lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C132-01 | FG-02/03 | Comparison lowering | Built-in checked equality and relational comparisons with equal scalar operands lower through existing comparison opcodes |
| C132-02 | FG-02/03 | Comparison refusal | Lifted, overloaded, mismatched-width or non-scalar checked comparisons refuse before lowering |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C133

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked Boolean logical-not lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C133-01 | FG-02/03 | Logical-not lowering | Built-in checked Boolean `!` lowers through the existing LogicalNot opcode |
| C133-02 | FG-02/03 | Unary refusal | Lifted, overloaded, non-Boolean or checked numeric unary forms remain refused |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C134

Редактор Core · SourceReviewed / Synthetic/NotRun. Same-address RAM collision admission.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C134-01 | FG-04/06 | PersistentStraightRamMaterializer | Read and write may share the same validated address signal when the existing `HwReadDuringWrite` policy defines the collision result |
| C134-02 | FG-04/06 | RAM refusal boundary | Invalid masks, guards, SSA versions, target identity and unsupported collision policy still refuse |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C135

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct scalar checked-conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C135-01 | FG-02/03/04 | `BoundedRoslynHardwareFrontend` direct lowerer | Checked numeric conversions use the shared built-in no-overflow conversion contract |
| C135-02 | FG-02/03/04 | Route parity | Lifted, user-defined, operator-backed and overflow-capable conversions remain refused on the direct route |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C136

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct checked Boolean and unary parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C136-01 | FG-02/03/04 | Direct comparison/bitwise route | Checked built-in Boolean comparisons and bitwise operations use existing HWIR emitters through shared operation facts |
| C136-02 | FG-02/03/04 | Direct unary route | Checked Boolean logical-not and safe checked unary identities share the behavioral admission boundary |
| C136-03 | FG-02/03/04 | Refusal parity | Checked numeric arithmetic and unsupported overload/lifted forms remain refused |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C137

Редактор Core · SourceReviewed / Synthetic/NotRun. Memory visitor admission parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C137-01 | FG-04 | Memory access visitor | Checked numeric conversions use the shared no-overflow conversion contract before memory BIR traversal |
| C137-02 | FG-02/04 | Memory expression visitor | Checked Boolean bitwise/comparison/not and safe unary identities follow the same facts as scalar lowering |
| C137-03 | FG-04 | Pure address helper | Identity conversion requires existing non-user-defined unchecked metadata |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C138

Редактор Core · SourceReviewed / Synthetic/NotRun. Memory index shift shape parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C138-01 | FG-04 | Pure memory index expressions | Built-in checked or unchecked 32/64-bit shifts accepted through the common `SupportsShiftExpression` gate |
| C138-02 | FG-04 | Index refusal | Overloaded, lifted, wrong-width or non-Int32-count shifts remain refused |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C139

Редактор Core · SourceReviewed / Synthetic/NotRun. Memory SSA scan identity-conversion parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C139-01 | FG-04 | Memory index scan | Checked identity conversion is refused unless the shared built-in conversion contract proves a supported numeric transform |
| C139-02 | FG-04 | Scan/lowering parity | Unchecked identity and safe numeric conversions retain existing Memory SSA discovery behavior |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C140

Редактор Core · SourceReviewed / Synthetic/NotRun. Relational Boolean comparison refusal parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C140-01 | FG-02/03 | Comparison facts | Equality over Boolean remains supported, while relational Boolean comparison is refused by the shared semantic predicate |
| C140-02 | FG-02/03/04 | Direct route parity | Direct HWIR lowering follows the same catalog boundary and cannot emit relational operators for Boolean operands |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C141

Редактор Core · SourceReviewed / Synthetic/NotRun. Direct short-circuit purity gate.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C141-01 | FG-02/03 | Direct `&&`/`||` lowering | Eager HWIR `and`/`or` emission is allowed only after the existing pure Boolean short-circuit proof |
| C141-02 | FG-02/03 | Evaluation-order refusal | Potentially effectful or unsupported right operands do not cross the direct route as eager logic |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C142

Редактор Core · SourceReviewed / Synthetic/NotRun. Checked Boolean compound assignment lowering.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C142-01 | FG-02/03 | Local compound lowering | Built-in checked Boolean `&=`, `|=` and `^=` lower through existing bitwise opcodes with identity in/out conversions |
| C142-02 | FG-02/03 | Compound refusal | Checked numeric compound arithmetic and lifted/user-defined compound operators remain refused |
| C142-03 | FG-02/03 | Planner parity | Owned scalar expression planning recognizes the same bounded checked Boolean compound subset |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C143

Редактор Core · SourceReviewed / Synthetic/NotRun. Core-owned explicit ReaderReady wire codec.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C143-01 | F00 / FG-03/04 | `NopReaderReadyExportCodecV1.Serialize` | Canonical camelCase JSON, base64 byte arrays, strict schema, bounded envelope and false capability flags |
| C143-02 | F00 / FG-03/04 | `NopReaderReadyExportCodecV1.Deserialize` | Unknown/duplicate fields, malformed JSON, invalid pins, noncanonical source order and digest mismatch refuse before acceptance |
| C143-03 | F00 | Core producer boundary | Codec is Core-owned and not yet wired to HB/Studio caller activation; downstream integration remains blocked |

Schema и consumer API не переводились в ReaderReady/WriterReady. Runtime, RTL, Integrated и qualification не подтверждены.

## C144

Редактор Core · SourceReviewed / Synthetic/NotRun. ReaderReady facade export wiring.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C144-01 | F00 / FG-03/04 | Core facade → codec | Validated `NopReaderReadyFacadeV1` exports through the canonical Core codec with the same AttemptId, custody and source pins |
| C144-02 | F00 | Capability boundary | Facade/admission capability flags must remain false before bytes are produced |
| C144-03 | F00 | Downstream boundary | HB/Studio consumers remain unchanged and no ReaderReady/WriterReady activation is claimed |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C145

Редактор Core · SourceReviewed / Synthetic/NotRun. ReaderReady canonical byte round-trip.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C145-01 | F00 / FG-03/04 | Core codec reader | Parsed ReaderReady bytes must equal the Core codec canonical reserialization |
| C145-02 | F00 | Wire drift refusal | Reordered, alternate-encoding or otherwise noncanonical JSON refuses before result acceptance |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C146

Редактор Core · SourceReviewed / Synthetic/NotRun. ReaderReady malformed-input refusal hardening.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C146-01 | F00 / FG-03/04 | Core codec parse | Null source-pin objects or byte collections refuse as bounded invalid input rather than escaping as runtime null failures |
| C146-02 | F00 | Typed refusal boundary | Malformed envelope paths remain `InvalidDataException`/`JsonException`-wrapped refusals before semantic result creation |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C147

Редактор Core · SourceReviewed / Synthetic/NotRun. ReaderReady streaming preflight bounds.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C147-01 | F00 / FG-03/04 | Codec preflight | Source-pin object count and encoded artifact string size are bounded before object deserialization |
| C147-02 | F00 | Malformed envelope refusal | Excess source pins, deep/invalid JSON and oversized encoded values refuse before semantic conversion |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C148

Редактор Core · SourceReviewed / Synthetic/NotRun. Typed facade-to-wire export entry.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C148-01 | F00 / FG-03/04 | Core codec API | `TryExport` returns canonical bytes or a typed `FG03-NOP-EXPORT` refusal without leaking malformed facade exceptions |
| C148-02 | F00 | Capability boundary | Typed export path preserves CandidateOnly flags and existing refusal semantics |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C149

Редактор Core · SourceReviewed / Synthetic/NotRun. Typed raw-byte ReaderReady import entry.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C149-01 | F00 / FG-03/04 | Core codec reader API | `TryDeserialize` returns a validated canonical export or typed `FG03-NOP-IMPORT` refusal |
| C149-02 | F00 | Reader boundary | JSON, bounds, digest, source ordering and capability checks remain inside the codec before result exposure |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C150

Редактор Core · SourceReviewed / Synthetic/NotRun. Independent expected-context ReaderReady import.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C150-01 | F00 / FG-03/04 | Expected-context overload | Import binds candidate AttemptId, owner/custody, canonical digest and exact source path→SHA expectations supplied separately by caller |
| C150-02 | F00 | Candidate substitution refusal | Self-consistent bytes with wrong expected context return typed `FG03-NOP-EXPECTED` refusal |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C151

Редактор Core · SourceReviewed / Synthetic/NotRun. Independent source-byte expected context.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C151-01 | F00 / FG-03/04 | Expected source bytes | Optional caller-held path→bytes context is hash-checked independently and compared byte-for-byte with candidate pins |
| C151-02 | F00 | Tampered source refusal | Candidate with unchanged advertised SHA but substituted source bytes refuses with `FG03-NOP-EXPECTED` |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C152

Редактор Core · SourceReviewed / Synthetic/NotRun. Independent canonical-byte expected context.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C152-01 | F00 / FG-03/04 | Expected canonical bytes | Optional caller-held canonical bytes are hash-checked independently and compared byte-for-byte with candidate canonical bytes |
| C152-02 | F00 | Tampered canonical refusal | Candidate with matching advertised canonical digest but different bytes refuses with `FG03-NOP-EXPECTED` |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C153

Редактор Core · SourceReviewed / Synthetic/NotRun. Expected source-map completeness.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C153-01 | F00 / FG-03/04 | Expected source context | Optional path→bytes map must have the exact same key set and cardinality as path→SHA expectations |
| C153-02 | F00 | Partial-context refusal | Incomplete or extra expected source-byte map refuses before candidate admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C154

Редактор Core · SourceReviewed / Synthetic/NotRun. Core/HB text and path policy parity.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C154-01 | F00 / FG-03/04 | Wire text bounds | Owner, custody and refusal metadata use bounded non-null text compatible with HB validation |
| C154-02 | F00 / FG-03/04 | Source path policy | Core accepts only normalized slash paths without colon, traversal segments or embedded nulls |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C155

Редактор Core · SourceReviewed / Synthetic/NotRun. Mandatory independent expected payload.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C155-01 | F00 / FG-03/04 | ExpectedContext API | Expected import requires canonical bytes and complete source path→bytes plus path→SHA context as non-optional inputs |
| C155-02 | F00 | Partial expected refusal | Callers cannot accidentally use SHA-only expected context through the typed overload |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C156

Редактор Core · SourceReviewed / Synthetic/NotRun. Expected-context policy validation.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C156-01 | F00 / FG-03/04 | Expected metadata | Caller-held owner/custody, canonical SHA and source path keys obey the same bounded policy as candidate metadata |
| C156-02 | F00 | Invalid expected refusal | Invalid expected metadata refuses before candidate/context comparison |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.

## C157

Редактор Core · SourceReviewed / Synthetic/NotRun. Expected-context snapshot custody.

| ID | Покрытие | Участок | Проверяемая граница |
|---|---|---|---|
| C157-01 | F00 / FG-03/04 | Expected context snapshot | Caller-held SHA maps and byte arrays are copied before candidate comparison |
| C157-02 | F00 | Mutation refusal/stability | Post-call mutation of caller dictionaries or buffers cannot change the comparison set mid-admission |

Schema и consumer API не менялись. Runtime, RTL, Integrated и qualification не подтверждены.
