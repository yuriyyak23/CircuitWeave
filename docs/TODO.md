# Действующий TODO Core / HardwareBridge / Studio
Обновлено 16.12.2026 по текущим проверкам. Статусы различают наличие механизма, подключение и подтверждённое исполнение.

## Действующая очередь стратегии 4.0

[Roadmap и решения AD-01–07](roadmap/unified-refactoring/STRATEGY_V4.md) · [Результаты и ограничения](current/STATUS.md) · [Очередь проверок и история ревизий](TEST_TODO.md)

**Параллельные потоки P0.** Согласовать общие контракты между владельцами. Вести первые четыре потока одновременно.

1. DEV-04/05/24. Выделить типизированные стадии Compile Service и подключить существующий Orchestration. Расширить потребление `CompilationResult/v1` на остальные профили и довести scalar до подтверждённого admission.
2. DEV-01/02/08/19. Объединить исполняемые операции value/state/memory и упорядоченные межпроцедурные эффекты. Расширить object identity за пределы уже поддержанного общего receiver path. DEV-03 (P1) развивает общую exit semantics.
3. DEV-09/10/12/23. Провести address/data/guard через Memory SSA, interpreter и materializer. Добавить loop-carried зависимости, циклический CFG, FSM и временную семантику транзакций.
4. DEV-10/11/19B/21. Расширить граф зависимостей, ввести Functional Unit Model и физический resource sharing. Связать constraints Host и результат scheduler с HWIR. Для ARCH-01/02 использовать интерфейсы каждого root и время готовности результата из проверенного назначения. DEV-13 (P1) развивает многотактовые блоки и переменный II.
5. DEV-06/07/15/20. Довести замыкание compiler inputs (DEV-06, P0), определить ключи стадий и инвалидацию (DEV-15A, P0). Затем подключить постоянное хранилище и нормализованный DAG (DEV-07/15B/20, P1) к одному production-маршруту для нескольких roots.
6. DEV-14/18/22. Развивать hardware composition и mappings после базовых semantic и architecture models.
7. CWHLS1017 / Actual8080 ADC. Завершить квалифицированный штатный путь до canonical HWIR, RTL и принятой публикации UIv2.
**Следующие зависимости после выделения ClockedCandidate.** Перенести в общий API привязку packed и explicit clocked к исходным методам и контекст публикации. Провести один reader через оставшиеся Host/Studio consumers с сохранением всех проверок pins. Для DEV-09/10 обобщить установленную связь CFG и Memory SSA с двух выходов read/hold на несколько эффектов, merge версий и циклическое управление. Физический лимит 1R/1W проверять при выборе реализации.

**Оставшийся scope общего compiler domain.** Мигрировать остальные профильные Host consumers на полную типизированную CompilationResult без обратного преобразования в legacy-структуры. Обобщить semantic graph и архитектурные variants за текущий scheduled маршрут. Подключить повторное использование snapshot и stage cache к реальным стадиям и ключам. Для HardwareBridge определить доверенную authority и rollback-защиту workspace ledger, затем подтвердить межпроцессный lifecycle.

## Проверки и связанные задачи

| Область | Открытый результат |
|---|---|
| Публикация и политика | DEV-04/05, CW-AUD-40/41/42, F06/F11 и RF6-F03. Проверить Host, тесты pin mutations, CAS и отмену при публикации. |
| Stateful Core | CW-AUD-37/50/53/55, F02c, DEV-09/19. Расширить alias и эффекты helpers, сохраняя различие CLR storage paths и порядок read/write/return. |
| Compiler capture | CW-AUD-38/39, DEV-06/07/20. Проверить capture и reusable lease для разных roots, целостность compiler inputs и отмену. |
| Studio UIv2 | CW-AUD-49/51/52, ARCH-01/02, F12. Согласовать scheduled контракт и admission, покрыть v1/v2/v3 и завершить путь ADC. |
| Воспроизводимость | RF6-F04, CW-INT-01, CW-INT-06, P15. Повторить актуальные SDK и hosted проверки с точными входами и ревизиями. |
