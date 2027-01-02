# QualificationTrustPlan · рабочий порядок

Начни с [очереди](README.md), нужной фазы и свежих handoffs [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md). Сверяй ID, версии, владельцев, HEAD, локальные изменения и границы свидетельств. Пока PQ ждёт внешний вход, веди доступную [функциональную работу](../RepairPlan/CURRENT.md) или проверку текущего reader. Общие схемы, DTO и trust contracts согласовывай последовательно. Сохраняй чужие изменения.

Требуй independent authority, expected pins, корреляцию исходной попытки, signed receipts и scope-bound verdict. Различай G1–G5, Standard/ExtendedLocal, protected, remote, physical и COST. Привязывай результаты к точным файлам, входам и ревизиям. Оформляй missing inputs, условия отказа и ближайший проверяемый результат с владельцем.

Основные чаты передают заявки выделенному test owner через [очередь проверок](../../TEST_TODO.md) и [PQ intake](PQ-six-chat-test-intake.md). Создание и запуск тестов относятся к отдельно порученной работе test owner. CircuitWeave.Studio.WinUI и его транзитивный граф исключены. UIv2 относится к Studio Integration/UIv2. Для разрешённой выборочной Release сборки без restore проверь references, assets, SDK, RID и flags. Restore требует отдельного разрешения.

В результате укажи ID, owner, revisions, exact inputs, limits, command/build outcome, evidence links, status и blocker. В финале укажи следующий открытый пул модернизации и тестирования с владельцем, зависимостью и проверяемым результатом.
