# Рабочий порядок RepairPlan

1. Прочитай [CURRENT](CURRENT.md), [индекс](README.md), [реестр блокеров](../RepairPlanErrorsTask/README.md) и нужные записи [Core/HB](handoff-core-hb.md), [Studio](handoff-studio.md). Сверь ID, версию, HEAD и локальные изменения, применимые AGENTS и ownership.
2. Выбери доступный сквозной пакет и ближайший наблюдаемый результат. Функциональное расширение веди по [FG](../CWFunctionalGapPlan/README.md) и [его рабочему промпту](../Prompts/CWFunctionalGapPlan-iterative-engineering.md). Квалификацию веди по [PQ](../QualificationTrustPlan/README.md).
3. До изменения межпроектного контракта зафиксируй owner, файлы, ревизию, вызов, схему, bounds, pins/flags и недостающий вход. Reader подключается до writer; сравнивай raw bytes/length/SHA, order и identity той же попытки.
4. Production изменения проверяй выборочной Release --no-restore после preflight references/assets/SDK/RID/flags. WinUI исключён полностью. Тестовые запросы передавай владельцу отдельного test-пула в [TEST_TODO](../../TEST_TODO.md); restore требует разрешения. CPU/ROM/sample CPU entry согласовывай с владельцем CPU.
5. Зафиксируй фактический результат, evidence, status, owner и условие возобновления. В финале дай следующий пул модернизации и тестирования. При внешнем блокере продолжай независимую доступную работу.
