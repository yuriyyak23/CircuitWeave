# Состояние CircuitWeave · стратегия 4.0

Актуальный план и условия завершения приведены в [roadmap](../roadmap/unified-refactoring/STRATEGY_V4.md). Историю проверок и хеши ревизий см. в [очереди проверок](../TEST_TODO.md).

| Направление | Подтверждено | Осталось |
|---|---|---|
| AD-01/02 · Core и публикация | Общий издатель проверяет snapshot, companion, root, тип и SHA-256 HWIR/RTL до замены manifest. CompilationResult/v1 включает scheduledArchitecture. Scalar producer Host статически подключён и просит `--result-format compilation-v1`; retained handoff validator Core читает legacy receipt и v1 producerReceipt, проверяет manifest и evidence. Replay не запускался. | Подключить UIv2 к CompilationResult/v1 и evidence, завершить admission и общий путь из CLI. Полный сквозной pipeline не подтверждён. |
| AD-03/04 · Semantic и Architecture IR | RoslynPackedStateProjection учитывает несколько class параметров статического void helper при доказанно общем receiver path, включая локальный alias, SSA и материализацию. PackedHelperAliasChecks прошёл in-process .NET 11: чтение после записи, отказ для разных или переназначенных объектов, auto layout 64 бита и валидированный clocked HWIR с двумя записями. | Общее доказательство независимости объектов, исполняемые memory effects, storage/resource model и циклический CFG. |
| AD-05 · Scheduling | Проверен fixed II=1 pipeline с общим фронтом фиксации выходов на 1, 3 и 64 стадиях; 65 стадий отклоняются. | Физический resource sharing, scheduling из Host, ARCH-01/02, CIRCT и проверка RTL. |
| AD-06/07 · Capture и инкрементальность | Capture ограничивает копируемые блоки и учитывает отмену. Snapshot store проверен на параллельное чтение при Release, квоту до выхода последнего чтения, повторный импорт и отзыв старого lease. | Постоянное content-addressed хранилище, межпроцессные leases, ключи стадий и инвалидация. |
| Actual8080 ADC · Studio | Producer evidence формат доступен. | Необходимы штатный запуск CWHLS1017 с квалифицированным Linux-хостом и закреплёнными входами, далее RTL и принятая публикация UIv2. Наличие producer evidence не проверяет Studio/ADC. |

## Проверки текущего дерева

Core: выборочная компиляция Roslyn .NET 11 в памяти — 78 файлов frontend и 84 файла CLI с обновлённым frontend и локальными Debug-зависимостями — прошла. Проверки CompilationReuseChecks и CompileServiceChecks прошли; отмена до commit сохранила байты manifest, проверены scalar v1 pointers на фикстуре. HardwareBridge Capture: Roslyn .NET 11 скомпилировал в памяти 9 production и 4 test файла с global usings. CoreHlsRequestTestHost `--snapshot-store` подтвердил сценарии snapshot lease, описанные выше. Эти выборочные проверки не подтверждают полную SDK-сборку или сквозной pipeline.