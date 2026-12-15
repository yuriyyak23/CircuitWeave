# Состояние Core и интеграции
Обновлено 16.12.2026. Сверка production-исходников на локальном HEAD `820f5cba7324725b97ed233616324e2275d9dec0`. Рабочая копия может содержать дальнейшие изменения.

| Область | Подтверждено в коде | Граница |
|---|---|---|
| Typed Behavioral IR | Value/state SSA, условные слияния, def-use, state versions, snapshot committer, interpreter | Logical storage identity ещё использует IFieldSymbol в таблицах SSA. Разные receiver paths с одинаковым leaf отклоняются |
| Stateful frontend | Вложенные struct/class пути, source auto-properties, ограниченные computed getters, setters и exact nonvirtual instance helpers | Требуются выбранные storage paths и pinned source bodies. Arbitrary dispatch и alias не поддержаны |
| Mixed return/state | v3 returnPort, scalar result вместе с несколькими next-state results, output register в clocked materializer | Один поддержанный typed return. NonNullSelectedPaths задаёт область входов, результат регистрируется с общим enable и нулевым reset |
| Контракты | packed v1 с общим reset, v2 с индивидуальными controls, v3 с class root и receiverDomain | Формат profile ID остаётся hwp-packed-transition-v1. Внешний provenance остаётся packed-transition-candidate/v1 |
| Дополнительные параметры | Неиспользуемые class formals допускаются при проверке отсутствия обращений. Scalar ordinals сохраняются | Используемые дополнительные object parameters требуют общего анализа |
| Scheduling | Проверяемый schedule, multi-stage materialization, forwarding и retained schedule | Автоматическое scheduling общего effect/memory graph остаётся открытым |
| Memory | Immutable ROM nodes, ограниченная проверка private static arrays, bounded RAM profile и emission | Общие mutable Memory SSA, alias и scheduling требуют развития |
| Legality | Общий IsExecutableInstruction в materializer, interpreter и event projector, ROM payload и bounded reads | Faulting/exception profiles и диагностические модели имеют отдельную область допуска |
| Publication | Direct packed/RAM design index, root identity, HWIR/RTL pins, scheduleSha256 в stdout/provenance | Общий versioned receipt и полное принятие профилей Studio открыты |
| HardwareBridge | Snapshot/request binding, actual launch PID и creation time, response и diagnostic observation binding | Semantic consumption NotEstablished, observation DiagnosticOnly/NotAdmitted |

Последние зафиксированные сборки CircuitWeave.Cli, HardwareBridge.Companion, CscLaunchProbe и Studio.Integration завершились без ошибок. Это сведения предыдущего этапа. В ходе обновления документации сборки, тесты и E2E не запускались. Инкрементальная сборка с нулём warnings не характеризует весь накопленный набор предупреждений.

Actual8080 ADC через свежий полный capture → BIR → HWIR → RTL → publication → UIv2 остаётся NotRun. Прежние GetLow/GetHigh/GetValue и synthetic ALU8080 evidence сохраняют исходную область.

[Открытые задачи](../TODO.md) · [План](../roadmap/unified-refactoring/README.md) · [Исторический срез](../archive/2026-12-16/current/STATUS.md)
