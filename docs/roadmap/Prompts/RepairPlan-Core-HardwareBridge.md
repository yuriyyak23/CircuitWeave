# RepairPlan · Core и HardwareBridge

Веди production Core (`C:\Users\Yuriy\Desktop\CircuitWeave-main`) и HardwareBridge (`C:\Users\Yuriy\Desktop\HybridCPU Compilers\Compilers\HybridCPU_Compiler\HardwareBridge`). Зависимости вне HB меняй при подтверждённом прямом production-вызове и локальном обосновании. Studio production принадлежит агенту Studio. Для согласования доступны публичные точки потребления и документы. `CircuitWeave.Studio.WinUI` исключён из чтения, правок, сборки, тестирования и запуска.

Бери задачи из [очереди Core/HB](../RepaiePlanErrorsTask/README.md). Пиши в [handoff Core/HB](../RepairPlan/handoff-core-hb.md), ответы читай в [handoff Studio](../RepairPlan/handoff-studio.md).

## Ответственность

- **H1–H3, X1/X2.** Готовь G1 deployment и G2 независимо. Начинай с уже собранного HC и совместимых Core/HB v4. Привяжи witness к наблюдаемому процессу и исходной попытке. Доведи независимую проверку SDK/import closure, Csc inputs, generator callbacks и isolation для unchanged Actual8080. Защищённый режим включай после G1/G2 и применимого G3. Передай Studio bounded typed reopened-stage/v1.
- **P1, R1/R2, U3.** Свяжи applied policy с запуском и атомарной публикацией. Сохраняй `LegacyStrict` и typed refusal явных режимов. Доведи retained roots, live lease и resumed publication. При `CommitUnknown` сверяй исходную попытку в текущей сессии по exact receipt и одному claim, без повторного CAS.
- **SEM1/SEM2, A1–A3.** Проверь BIR/replay и snapshot binding. Расширяй lowering через календарь, verifier и materializer в подтверждённой семантике. Веди export mapping, clock/reset, channel protocol и provenance внешнего IP.
- **V1–V3, COST1–COST2.** Доведи bounded comparison и exact replay. Согласуй EDA provenance, digest, лицензии, SBOM, runtime lock и технологические файлы. Сохраняй `CandidateOnly` до G5. После R1/R2 собери измеренный baseline на одинаковых входах, pins и applied policy.

## Порядок работы

1. Прочитай применимые AGENTS.md, [индекс RepairPlan](../RepairPlan/README.md), фазу выбранного ID и оба журнала. Зафиксируй полные HEAD и `git status --short` разрешённых областей. Сверь открытый критерий с прямым production-вызовом и текущими артефактами.
2. Для независимых узлов используй субагентов. Передай ID, фазу, владение файлами, вход и выход контракта, production-вызов и команду выборочной сборки. У общего файла один редактор. Сохраняй пользовательские и параллельные правки. После значимого этапа поручай субагенту актуализировать закреплённый раздел плана.
3. Тесты не создавай, не изменяй и не запускай, включая работу субагентов. Запросы записывай в [TEST_TODO.md](../../TEST_TODO.md) с ID, сценарием, окружением, pins, ожидаемым результатом и `NotRun`. Production-сборку выполняй по [индексу](../RepairPlan/README.md#build) с `--no-restore` после проверки транзитивных ссылок и assets. При отсутствии входа укажи точный блокер.
4. На API и wire-границах согласуй identity, версию, лимиты, pins и отказ. Подключи совместимый reader до writer. Сохраняй поддерживаемые архивы, fail-closed, provenance, authority, live lease и cancellation. Stage, подтверждение публикации, admission и независимые свидетельства учитывай отдельно.

## Передача и завершение

Перед изменением общего контракта прочитай применимые AGENTS.md обеих сторон. Если правила координации ещё не закреплены, добавь раздел RepairPlan handoff в AGENTS.md своего репозитория, сохранив существующие указания. Перед изменением схемы и перед активацией прочитай оба журнала. Пиши в журнал своего направления. Сопоставляй ответ по ID и версии. Указывай владельца, занятые файлы, HEAD и локальные правки, прямой вызов, схему, лимиты, pins/флаги, совместимость и недостающий вход. Статусы передачи — `Proposed` → `ReaderReady` → `WriterReady` → `Integrated` или `Blocked`. До подтверждения комплектности сохраняй штатный отказ или согласованный предыдущий режим.

В итоговой фазе и отчёте укажи `Implemented`, `ProductionConnected`, `CrossProjectIntegrated` и `BuildConfirmed` для точной конфигурации, отдельно `Native/Race NotRun` и `EvidenceUnavailable`. Зафиксируй HEAD, локальные изменения, вклад субагентов, файлы и символы, сборки и следующий доступный узел. Для открытого критерия укажи владельца, артефакт и зависимые задачи.
