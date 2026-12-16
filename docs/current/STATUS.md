# Состояние CircuitWeave · стратегия 4.0

Актуальный план и условия завершения приведены в [roadmap](../roadmap/unified-refactoring/STRATEGY_V4.md). Предыдущие аудиты, ревизии и первичные данные сохранены в [истории STATUS](STATUS-HISTORY-2026-12-16.md).

| Направление | Реализация и проверка | Открытый результат |
|---|---|---|
| AD-01/02 · Core и публикация | Production CLI вызывает Compile Service. Общий издатель проверяет snapshot, companion, основной root, тип и SHA-256 HWIR/RTL до замены manifest для обоих форматов ответа. CompilationResult/v1 включает scheduledArchitecture с входами и выходами каждого root, timing, resources, problemDigest и certificate assignments. После admission стадии повторно используют проверенный SHA-256 запроса. | Core service пока находится в CLI. UIv2 consumer CompilationResult/v1 и сквозной admission остаются открыты. |
| AD-03/04 · Semantic и Architecture IR | Действуют профильные маршруты packed state, scalar и guarded RAM. | Общие исполняемые memory effects, interprocedural alias analysis, storage/resource model и циклический CFG. |
| AD-05 · Scheduling | Проверяемый fixed II=1 pipeline с выделенными ресурсами и общим фронтом фиксации выходов. Проверены 1, 3 и 64 стадии, отказ на 65 стадиях, reset/enable двух выходов. | Физический resource sharing, scheduling из Host, ARCH-01/02, CIRCT и проверка RTL. |
| AD-06/07 · Capture и инкрементальность | HardwareBridge повторно формирует request из snapshot lease. Capture копирует ограниченные блоки, вычисляет SHA-256 по скопированным байтам и учитывает отмену. В Core кеш Roslyn разделяется вызовами одного набора входов. | Постоянное content-addressed хранилище, межпроцессные leases и инвалидация стадий. |
| Actual8080 ADC · Studio | Проверены в исходниках границы подписанного наблюдения генераторов и чтения результатов. | Нужен свежий production-запуск CWHLS1017 с квалифицированным Linux-хостом и закреплёнными входами, далее RTL и принятая публикация UIv2. |

## Проверки текущего дерева

Core `50f791b5` и локальные изменения, HardwareBridge `11c1088d` и локальные изменения. В Roslyn внутри PowerShell компилировались 78 файлов Core frontend, 84 файла CLI с обновлённым frontend и локальными Debug-зависимостями, а также 9 production-файлов HardwareBridge Capture и global usings. Прошли проверки повторного использования Roslyn, корректной кандидатной публикации и отказа при неверном companion SHA или HWIR SHA дополнительного root. После отказов сравнили байты предыдущего manifest. [Очередь и границы проверок](../TEST_TODO.md).

Git, .NET и rg возвратили Win32 error 8 при запуске version-only команд. Git и .NET воспроизводят отказ из системного временного каталога. В разобранных индексах Core 1 836 записей без проверенных временных путей, HybridCPU 1 555 записей, включая 13 коротких исторических файлов и sentinels. Полная SDK-сборка и независимая верификация RTL остаются открыты.
На следующем срезе Core 887167e8 + локальные изменения повторно прошли Roslyn emit фронтенда и CLI, CompilationReuseChecks и CompileServiceChecks. Проверка отклонила ссылку RTL на HWIR даже при совпадающем SHA. Сквозное чтение scheduledArchitecture в Studio ожидает интеграции.

HardwareBridge Capture после изменения lease успешно скомпилирован Roslyn в памяти. Release и Dispose отзывают lease сразу и сохраняют учёт памяти до выхода уже выполняющегося CreateRequest. Concurrent replay остаётся в очереди. В общие .gitignore добавлены TempEnv/ для Core и /TempEnv/ для HybridCPU. Исторические tracked receipts сохранены.
