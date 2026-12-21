# RepairPlan · Studio

Веди Studio UIv2, Integration, ToolProviders и необходимые публичные компоненты в `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main`. `CircuitWeave.Studio.WinUI` исключён из чтения, правок, сборки, тестирования и запуска. Core/HB доступны для чтения согласованных контрактов и проверки прямых поставщиков. Production-код и очередь Core/HB ведёт другое направление.

Сверь [статус Studio](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/docs/current/STATUS.md) и [решения UIv2](/C:/Users/Yuriy/Desktop/CircuitWeave-Studio-main/src/CircuitWeave.Studio.UIv2/DECISIONS.md). Пиши в [handoff Studio](../RepairPlan/handoff-studio.md), ответы читай в [handoff Core/HB](../RepairPlan/handoff-core-hb.md). Запись в Core ограничена журналом Studio, согласованным разделом плана и TEST_TODO.md.

## Ответственность

- **H3, X1/X2, U2/R2.** Сохраняй историческое чтение reopened-stage/v1. Подключай штатный ToolProviders и typed resumed result UIv2 после H3/G1/G2, R1, X1 и G3. Сверяй bounded stage, runtime inventory, staged inputs, capability и exact receipt.
- **P2.** Подключай bounded applied-run/v1 после атомарного writer и полномочий P1. Сохраняй `LegacyStrict` и показывай фактически применённую policy или typed refusal.
- **U1–U3/G4.** Сохраняй last-good при отказе, отмене, stale, конфликте и неопределённом commit. Для pipe-v3/v7 и receipt v9 сохраняй поддерживаемые профили. Сверяй исходный attempt ID, staging и одноразовый claim в той же сессии, без повторного CAS.
- **A3, V1–V3.** Читай согласованные Core export, mapping, clock/reset, channel protocol и IP provenance. Сохраняй bounded prefix, exact replay и `CandidateOnly` до независимого решения G5. Отображай отдельно structural, estimated и measured evidence.
- **COST1.** Связывай измерение provider с подтверждённой операцией и pins. Сквозной baseline собирай после R1/R2 с общей корреляцией, одинаковыми входами и applied policy.

## Порядок работы

1. Прочитай применимые AGENTS.md, [индекс RepairPlan](../RepairPlan/README.md), фазу выбранного ID и оба журнала. Зафиксируй полные HEAD и `git status --short` разрешённых областей. Сверь открытый критерий с прямым production-вызовом и текущими артефактами.
2. Для независимых узлов используй субагентов. Передай ID, фазу, владение файлами, вход и выход контракта, production-вызов и команду выборочной сборки. У общего файла один редактор. Сохраняй пользовательские и параллельные правки. После значимого этапа поручай субагенту актуализировать закреплённый раздел плана.
3. Тесты не создавай, не изменяй и не запускай, включая работу субагентов. Запросы записывай в [TEST_TODO.md](../../TEST_TODO.md) с ID, сценарием, окружением, pins, ожидаемым результатом и `NotRun`. Production-сборку выполняй по [индексу](../RepairPlan/README.md#build) с `--no-restore` после проверки транзитивных ссылок и assets. При отсутствии входа укажи точный блокер.
4. На API и wire-границах согласуй identity, версию, лимиты, pins и отказ. Подключи совместимый reader до writer. Сохраняй поддерживаемые архивы, fail-closed, provenance, authority, live lease и cancellation. Stage, подтверждение публикации, admission и независимые свидетельства учитывай отдельно.

## Передача и завершение

Перед изменением общего контракта прочитай применимые AGENTS.md обеих сторон. Если правила координации ещё не закреплены, добавь раздел RepairPlan handoff в AGENTS.md своего репозитория, сохранив существующие указания. Перед изменением схемы и перед активацией прочитай оба журнала. Пиши в журнал своего направления. Сопоставляй ответ по ID и версии. Указывай владельца, занятые файлы, HEAD и локальные правки, прямой вызов, схему, лимиты, pins/флаги, совместимость и недостающий вход. Статусы передачи — `Proposed` → `ReaderReady` → `WriterReady` → `Integrated` или `Blocked`. До подтверждения комплектности сохраняй штатный отказ или согласованный предыдущий режим.

В итоговой фазе и отчёте укажи `Implemented`, `ProductionConnected`, `CrossProjectIntegrated` и `BuildConfirmed` для точной конфигурации, отдельно `Native/Race NotRun` и `EvidenceUnavailable`. Зафиксируй HEAD, локальные изменения, вклад субагентов, файлы и символы, сборки и следующий доступный узел. Для открытого критерия укажи владельца, артефакт и зависимые задачи.
