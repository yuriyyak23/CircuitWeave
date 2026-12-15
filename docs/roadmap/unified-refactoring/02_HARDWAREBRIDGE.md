# План HardwareBridge
Основной код находится в HardwareBridge/SourceSnapshot и HardwareBridge/CSharpCapture репозитория HybridCPU Compilers.

## Реализовано
Immutable snapshot/store, request binding, capture receipt, actual Csc launch identity, response-byte checks и snapshot reuse. Observation route сверяет PID и время создания процессов, run/node/response и inventory из закреплённого snapshot. Запрос v3 понимает receiverDomain и returnPort.

## Осталось
CW-AUD-38 требует одного execution context для inventory, child compiler, staged bytes, независимого consumption observation, generated outputs, request binding, cancellation и cleanup. Текущий observation сохраняет DiagnosticOnly/NotAdmitted. Metadata references и analyzer dependency coverage остаются неполными. ETW не удостоверяет возвращённые байты и semantic consumption.

CW-AUD-39 требует декомпозиции adapter с единым validation/serialization и сохранением независимости CSharpCapture от Companion. Snapshot identity должна сохраняться при новом run.

CW-AUD-45 остаётся неподтверждённой Windows checkout regression. Нужны конкретные revision, path и stderr.

[TODO](../../TODO.md) · [Карта кода](05_TRACEABILITY.md)
