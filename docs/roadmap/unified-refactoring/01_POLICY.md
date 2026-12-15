# Общие правила разработки
- Переиспользовать typed BIR, SSA, snapshot committer, interpreter, scheduler, materializers и Design Catalog.
- Связывать каждый механизм с ordinary production entry point.
- При отказе и отмене сохранять последний корректный результат.
- Сохранять integrity, isolation, admission и qualification gates.
- Различать semantic snapshot identity, fresh run identity и hardware design identity.
- Разрабатывать общую семантику C#, используя Actual8080 и HybridCPU как реальные входные проекты.
- Сверять revision и рабочие изменения перед продолжением.
- В текущем поручении разработка и тестирование ведутся разными агентами. Запуски тестов требуют отдельного задания.
- CircuitWeave.Studio.WinUI исключён из чтения, изменений, сборок и запуска по инструкции пользователя.
- Golden C# сохраняется без изменений.

Статусы и открытые результаты определены в [TODO](../../TODO.md). Существующие ADR сохраняют записанный статус. Обновление документации само по себе не принимает Proposed ADR.
