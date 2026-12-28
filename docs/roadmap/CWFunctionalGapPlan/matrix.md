# Матрица покрытия внешнего аудита

FG-04 имеет частичный in-process Core slice для точного pinned `Registers.ReadImmediate(Memory)` в [Ф02](02-control-memory.md). Он строит BIR с двумя упорядоченными byte reads и `UInt16` result при 64 KiB initial image. Build/runtime/RTL status фиксируются только после фактической проверки. Срез не является полным CPU или сохранённым RAM materializer.

Для O05, O12 и GAP-01/02 отметка Partial · BuildConfirmed относится только к сборке Core Roslyn Release с поддержкой скалярного результата вызова в [Ф01](01-identity-calls.md). Исполнение вызова, трасса STA и qualification остаются NotRun.

Каждая строка имеет одну ведущую задачу. Для совместных работ это точка приёмки, а дополнительные зависимости приведены в фазовом документе. Номер после §7 или §8 обозначает позицию в исходной таблице сверху вниз. Колонка «Срез аудита» сохраняет исходную оценку CW (для таблиц с двумя оценками приведена оценка Core). Проверенная граница текущей реализации, входы, evidence и условия отказа указаны в фазе. Proposed относится к плану действий. Runtime и qualification для всех новых сценариев имеют статус NotRun. [Исходный аудит](../CW_FunctionalGAP.md) · [Ревизии и критический путь](README.md)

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

FG-06 · banked RAM design codec v0.2 + validated reader · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · SourceReviewed / BuildConfirmed for combined codec+reader syntax build and existing canonical syntax/refusal and structural vectors only. Current source SHA: codec `16C2DBD74BE5AAD04142BCF789558C07B695A39D9468935DADC0BB8330450E47`; reader `63D3A0CBD56ABC20CFD8CCF05A753F04AF56198B58207B9613F695040D6F65A4`. `AdmittedStepHwirMaterializer.cs` SHA `4709E08735201DCB404208AACEA1122A36842FB3AA8194696F80DAEE91295AB5` is BuildConfirmed for compilation only in the safe Core Frontend Release `--no-restore` build (9 production refs/assets, SDK 11.0.101, no WinUI/tests, exit 0, 2451 warnings/0 errors). Exact run: safe HWIR graph 3 projects/3 `net11.0` assets, SDK 11.0.101, RID unset, no WinUI, no restore; Release build 355 warnings/0 errors, smoke passed, output DLL SHA `C1CAF451F0A49060AF17555EA21D1C82A0AB777473AD8461B2DBD8CCD070F5F2` (TEST_TODO latest FG-AUD-33 entry). Current vectors include byte-stable canonical round-trip, module-order canonicalization and refusal plus structural/bounded checks; they do not exercise accepted reader output. Mid-sort cancellation and exception unwrapping remain NotRun (no deterministic injection seam). Validated-v0.2 admission is Blocked/NotRun pending validator-owned approved banked RAM transition profile/digest contract and strict v0.2/banked-node support; current validator remains v0.1-only. BIR admission/runtime, RTL, synthesis/equivalence and qualification remain NotRun. Next: single validator owner establishes profile/digest and v0.2/banked-node support, reader before writer; then focused source-linked reader vectors and current BIR→HWIR mapping.

FG-01 identity guard · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `CoreIdentityWalker` now refuses virtual dispatch with an unknown pinned receiver using CWID031 (including virtual non-abstract dispatch). This closes a refusal gap only; it does not supply a callable multi-instance root or prove distinct instance identity in BIR effects. Multi-instance admission remains open.

FG-02 ProcessOp call edge · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `ProcessOpCallEdgeEvidence` is sealed with a private constructor; its producer checks the exact 0x32 arm, selected STA symbol, by-value Memory mapping, `RequireProcessEdge`, and source path/span/digest. `PinnedProcessOp` checks the same selected invocation tree/span. RawSourceVerified remains false because the producer has no owner-bound source capture token; semantic reader does not consume closed evidence.

FG-04 semantic reader · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` · BuildConfirmed for exact current compiled sources: `SemanticBirAdmission.cs` SHA-256 `E8D40C3188C125EC9F2DB79628F1D8BFBBA139C6E0EC4D85ABDB116E6B698A1B`; `PinnedProcessOp.cs` SHA-256 `7F058D6534427CA768025B1861E3A8A9B6EF2B0EB98DB81BDB862994DD9453BA`. Exact Core Frontend.Roslyn Release `--no-restore` build: SDK 11.0.101, 9 referenced production projects/assets, host RID `win-x64` with no explicit build RID, no tests/WinUI in graph; 2451 warnings/0 errors. The consumer maps known producer refusal codes to stable sanitized codes and preserves cancellation. A local prepared-stage sample previously passed with four effects and canonical SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`; it does not establish a current external production invocation. `BackingMismatch` focused behavior, coherent live CPU/image snapshot, same-attempt external caller, Host custody, runtime STA result, RTL and qualification remain NotRun.

FG-03 Step retirement contract · Core HEAD `bfdeb4c110102c3093e50235df947bd74b9d0ea8` · SourceReviewed / Partial / NotRun. `PinnedStep.TryEvaluateStep` now refuses before publishing retirement unless the result has wrapped PC+3, 13 T-states, three input-matched ordered reads, a little-endian store address and accumulator value, an output image changed only at the store target, and four ordered memory effects with mem_v0→mem_v1 versions. This is a source contract only; no runtime or semantic BIR admission is confirmed.

FG-03/04 status note · Core HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4`: a public `TryEvaluateAdmittedStep` source-level path now connects one prepared canonical memory-boundary artifact to semantic admission and returns the admitted stage retirement. SourceReviewed / Partial / NotRun; no invocation/build/runtime or external integration evidence. GAP-03 remains Proposed; no Integrated claim.

FG-03/04 TryEvaluateAdmittedStep: Core Frontend.Roslyn Release --no-restore build confirmed at HEAD `e2b5fd515e62844445aebc4d8a49bd9daffa71b4` (0 errors, 2749 warnings; SDK 11.0.101/net11.0; 9 production nodes, no WinUI/test edge). Compilation evidence only; admission invocation, runtime, RTL and qualification NotRun. Codec safety Partial; not Integrated.
