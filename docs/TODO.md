# Действующий TODO Core / HardwareBridge / Studio
Обновлено 16.12.2026 по production-коду. Статусы отражают отдельно наличие механизма, подключение и подтверждённое исполнение.

## Действующая очередь стратегии 4.0

[Roadmap и решения AD-01–07](roadmap/unified-refactoring/STRATEGY_V4.md) · [Результаты и ограничения](current/STATUS.md) · [Очередь проверок](TEST_TODO.md)

1. DEV-04/05 и DEV-24. Общая публикация Core проверяет design index и хеши артефактов. Подключить UIv2 к CompilationResult/v1 с сохранением существующих правил допуска и выделить общие стадии из CLI.
2. DEV-01–03/09/19. Объединить исполняемые операции value, state и memory. Ввести общую Architecture Model для storage, memory и ресурсов.
3. DEV-10–12/21/23. Материализовать распределение ресурсов и циклические графы. Устранить расхождения ARCH-01/02 на маршруте Host.
4. DEV-06/07/20. Развить snapshot leases HardwareBridge до постоянного content-addressed workspace. Добавить ключи стадий и инвалидацию.
5. CWHLS1017. Выполнить штатное подписанное наблюдение генераторов и провести неизменённый Actual8080 ADC до canonical HWIR, RTL и принятой публикации UIv2.

## Проверки и связанные задачи

| Область | Открытый результат |
|---|---|
| Публикация и политика | DEV-04/05, CW-AUD-40/41/42, F06/F11 и RF6-F03. Проверить Host, тесты pin mutations, CAS и отмену при публикации. |
| Stateful Core | CW-AUD-37/50/53/55, F02c, DEV-09/19. Расширить alias и эффекты helpers, сохраняя различие CLR storage paths и порядок read/write/return. |
| Compiler capture | CW-AUD-38/39, DEV-06/07/20. Проверить capture и reusable lease для разных roots, целостность compiler inputs и отмену. |
| Studio UIv2 | CW-AUD-49/51/52, ARCH-01/02, F12. Согласовать scheduled контракт и admission, покрыть v1/v2/v3 и завершить путь ADC. |
| Воспроизводимость | RF6-F04, CW-INT-01, CW-INT-06, P15. Повторить актуальные SDK и hosted проверки с точными входами и ревизиями. |

Остальные идентификаторы аудитов, прежние приоритеты, детали миграции и ссылки на исторические receipts сохранены в [предыдущей очереди](TODO-HISTORY-2026-12-16.md). Фактическое состояние и ограничения текущих проверок ведутся в [STATUS](current/STATUS.md) и [TEST_TODO](TEST_TODO.md).
