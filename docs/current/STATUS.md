# CW-INT-06 hosted semantic recheck · 2026-12-16

Release multi-result build and full hosted suite passed after the storage and const-field changes. Non-8080 oracle checks passed. RTL remains NotRun and SourceToRTL Unmapped. The separate BoundedRoslyn golden package remains EvidenceUnavailable. See [receipt](CWINT06-hosted-recheck-2026-12-16.md).

# Состояние Core и интеграции
Обновлено 16.12.2026. Сверка production-исходников на локальном HEAD `820f5cba7324725b97ed233616324e2275d9dec0`. Рабочая копия может содержать дальнейшие изменения.

| Область | Подтверждено в коде | Граница |
|---|---|---|
| Typed Behavioral IR | Value/state SSA, условные слияния, def-use, state versions, snapshot committer, interpreter | SSA различает независимые пути к одному полю в разных struct. Потенциальный alias ссылочных объектов отклоняется |
| Stateful frontend | Вложенные struct/class пути, source auto-properties, ограниченные computed getters, setters и exact nonvirtual instance helpers | Требуются выбранные storage paths и pinned source bodies. Arbitrary dispatch и alias не поддержаны |
| Mixed return/state | v3 returnPort, scalar result вместе с несколькими next-state results, output register в clocked materializer | Один поддержанный typed return. NonNullSelectedPaths задаёт область входов, результат регистрируется с общим enable и нулевым reset |
| Контракты | packed v1 с общим reset, v2 с индивидуальными controls, v3 с class root и receiverDomain | Формат profile ID остаётся hwp-packed-transition-v1. Внешний provenance остаётся packed-transition-candidate/v1 |
| Дополнительные параметры | Неиспользуемые class formals допускаются при проверке отсутствия обращений. Scalar ordinals сохраняются | Используемые дополнительные object parameters требуют общего анализа |
| Scheduling | Проверяемый schedule, multi-stage materialization, forwarding и retained schedule | Автоматическое scheduling общего effect/memory graph остаётся открытым |
| Memory | Immutable ROM nodes, ограниченная проверка private static arrays, bounded RAM profile и emission | Общие mutable Memory SSA, alias и scheduling требуют развития |
| Legality | Общий IsExecutableInstruction в materializer, interpreter и event projector, ROM payload и bounded reads | Faulting/exception profiles и диагностические модели имеют отдельную область допуска |
| Publication | Direct packed/RAM design index, root identity, HWIR/RTL pins, scheduleSha256 в stdout/provenance | Общий versioned receipt и полное принятие профилей Studio открыты |
| HardwareBridge | Snapshot/request binding, actual launch PID и creation time, response и diagnostic observation binding | Semantic consumption NotEstablished, observation DiagnosticOnly/NotAdmitted |

### Проверки 16.12.2026 после смены HEAD на f67478d

Учёт 70/20/10 по основному результату, без повторного зачёта. Проценты обозначают распределение работ, а не процент готовности.

- 70% — CW-AUD-48/50. Два пути к Cell.Word, две точки слияния SSA, вызов метода и возврат. [PairStep](PACKED-INTEROP-2026-12-16.md) прошёл 50 сравнений HWIR с формулой. Применимость ограничена явным layout. Дальнейший порядок — memory/alias, scheduling, composition/channels.
- 20% — CW-AUD-55/49/51, общий reset v1/v2/v3 и CLI → Studio readers. CandidateOnly, publicationStatus Blocked. Запуск с Prototype остановлен CWHLS2010. [CW-INT-06](CWINT06-hosted-recheck-2026-12-16.md), [R0](STATUS-recheck-2026-12-16-r0.md), [P15](STATUS-recheck-2026-12-16-p15.md) и [восстановление NET11](REGRESSION_RECOVERY_2026-12-14.md). P15 snapshot прошёл, live ownership отклонил смешанный коммит. Для RF6-F04 нужны исходные байты от хранителя пакета.
- 10% — [EXT03/10, режимы, custody и U8](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md). Native EDA NotRun, Source→RTL Unmapped. M0-Q Blocked, M6-Q/M8-Q NotRun. Физические результаты FPGA/ASIC и квалификация не установлены.

Actual8080 ADC через свежий полный capture → BIR → HWIR → RTL → publication → UIv2 остаётся NotRun. Прежние GetLow/GetHigh/GetValue и synthetic ALU8080 evidence сохраняют исходную область.

[Открытые задачи](../TODO.md) · [План](../roadmap/unified-refactoring/README.md) · [Исторический срез](../archive/2026-12-16/current/STATUS.md)

### Последняя проверка P15

Snapshot и live audit прошли 36 строк, exit 0. Все 15 unit tests прошли. Исторический отказ ownership сохранён в [receipt](STATUS-recheck-2026-12-16-p15.md). Межпроектный replay дополнен отказами для null полей packed.
