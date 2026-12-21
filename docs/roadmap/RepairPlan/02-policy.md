# 02 · Политика фактического запуска

<a id="p1"></a>
## P1 · Applied policy в Core

`CSharpHlsCompileService.CompileCoreAsync` возвращает `AppliedRunAuthorityUnavailable` для `applied-run/v1` до компиляции и публикации. Явные режимы сохраняют атомарный typed refusal с `effectiveMode=null`. Следующий шаг Core — получить receipt фактической изоляции и подключить `CSharpHlsAppliedRunV1.Encode` к полномочной атомарной публикации. Хранить связь с exact request, invocation и результатом. Предполагаемая policy из запроса не является applied policy.

<a id="p2"></a>
## P2 · Чтение и выбор режима

В Studio доступен bounded reader applied-run. Штатный маршрут читает пару session/result и сохраняет действующий режим совместимости `LegacyStrict`. Подключение applied-run reader выполняется после фиксации формата P1. Engineering требует live session lock и receipt изоляции, Qualification — независимое решение по точной публикации. Неизвестная версия, несовпадение pins и отсутствие authority дают отказ до запуска или допуска результата. P2 требуется U3 и V3 для применимых явных режимов.
