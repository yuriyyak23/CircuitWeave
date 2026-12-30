# Фаза 08 · Измеряемый PPA и backend

## Условия входа и зависимости

Базовая измеримая пара кандидатов и экспорт начинаются после Ф03, на принятом HWIR с проверенным BIR/CFG/Memory SSA и конкретных target constraints. Расширенные выходы зависят только от соответствующей возможности и её предшествующих фаз. Структурные оценки не являются измерениями PPA; внешний backend/tool — отдельная возможность, а наличие RTL emitter не подтверждает FPGA bitstream или ASIC flow.
## Задачи

### FG-13 · target-aware PPA и измеряемый DSE

- **Владелец:** Core — variant generation, constraints, intent, metrics contract; Studio Integration/UIv2 — сравнение/навигация и входные настройки; физический/EDA owner — закреплённые инструменты/PDK/constraints и исходные отчёты; HWBridge — фактический capture/идентичность в существующем контракте.
- **Текущая поддержка:** есть структурные оценки, варианты/поиск, binding и внешние evidence для physical/IP. Общий автоматический поиск по измеренному PPA и общий FPGA/ASIC flow аудитом не подтверждены. Свежий handoff сообщает, что routed evidence и независимый verdict для AUD-N15–18 отсутствуют.
- **Цель:** связать детерминированные архитектурные кандидаты с constraint set, toolchain/PDK pins, фактическими area/timing/power reports и повторяемым ranking. Автопоиск ограничен заданной область выполнимых решений, budget и явно настроенной метрикой.
- **Точные входы:** неизменяемые BIR/HWIR и исходную попытку, цель/архитектуру, clocks/IO/SDC, PDK/library/voltage/corner, исполняемые файлы инструментов и версии, scripts/options, constraints, baseline/candidate IDs, сырые отчёты с длиной и SHA, среду/бюджет, правило оценки, независимого observer и verdict владельца physical scope при квалификации.
- **Результаты:** манифест варианта, список исходных отчётов, разбор метрик и оценок, выполнимость/отказ и ранжирование, представление сравнения в Studio и воспроизводимый путь от варианта до результата. Связь отчёта с точными pins варианта сохраняется.
- **Инварианты:** pins варианта не меняются между генерацией и измерением; невыполнимый вариант нельзя ранжировать как допустимый; правила разрешения равных оценок детерминированы; отсутствующий или неполный отчёт не считается нулевым PPA; разные corners/constraints не смешиваются; повторные отчёты различаются по попыткам.
- **Ограничения/диагностика:** отсутствующий PDK, licensed EDA binary, constraints, routed evidence или independent scope оставляют physical/PPA NotRun/Blocked. Не подменять physical measures структурными оценками или внешним CLI наличием. Local tool failure сохраняет CandidateOnly/BackendFailed по реально сформированным артефактам.
- **Приёмка:** воспроизводимый pinned cohort из исходного baseline/candidate до raw reports; независимый пересчёт оценки и выполнимости; изменение существенного pin/constraint или неполный отчёт приводит к отказу либо новой попытке. Qualification и локальный запуск NotRun до выполнения сценариев. Сценарии добавить в `../../TEST_TODO.md` со статусом `NotRun`.
- **Evidence:** [Hardware compilation coordinator](../../../src/CircuitWeave.Orchestration/HardwareCompilationCoordinator.cs), [variant compiler](../../../src/CircuitWeave.Orchestration/HardwareVariantCompiler.cs), [backend contracts](../../../src/CircuitWeave.Backend.Abstractions/BackendContracts.cs), [RepairPlan CURRENT](../RepairPlan/CURRENT.md), [QualificationTrustPlan PQ-13–16](../QualificationTrustPlan/PQ-13-16-evidence-template.md). Свежие handoff говорят о зависимости AUD-N15–18 от Physical, Host, Studio, DRC/G5 и Release; отсутствующие supplier/routed artifacts и receipts являются внешним блокером. **Статус:** Proposed, физический результат Blocked до получения закреплённой среды/evidence, измерения NotRun.

### FG-14 · расширяемые output backends

- **Владелец:** Core владеет абстракцией backend, входным HWIR и экспортными контрактами; внешний владелец инструмента — свой компилятор/формат; Studio Integration/UIv2 предоставляет экспорт и диагностику инструмента. HB захватывает входы/выходы компилятора в уже действующей границе.
- **Текущее:** SystemVerilog формируется в пределах имеющегося кандидатного маршрута. CIRCT/MLIR и интеграция внешних средств доступны как отдельные маршруты, но это не означает поддержку всех форматов. VHDL, SystemC, RTLIL, AIG и C99 нельзя заявлять поддержанными без проверенной возможность конкретного producer и reader. Метаданные IP-XACT не подтверждают полный обмен IP. FPGA bitstream и ASIC flow зависят от внешних средств и evidence целевой платформы.
- **Цель:** регистрировать capabilities по `(format, schema/version, target, stage, toolchain)`; использовать существующий backend API и external tools там, где они подходят. Для каждого emitter хранить идентичность исходника и HWIR, байты/длину/SHA результата, команду/параметры и pins инструмента; roundtrip/readers вводить только при наличии собственного evidence.
- **Зависимости:** завершенный соответствующий HWIR, FG-13 target/constraints для физического результата; FG-12 protocol/IP export для компонентов. Один формат экспорта не является prerequisite для иных независимых formats.
- **Входы:** неизменяемый HWIR, выбранную цель, ID/версию backend и ответ о возможность, версию формата, digest инструментов, flags, точные входы, бюджет этапа, проверяющий результата и pin внешнего reader.
- **Результаты:** типизированную возможность backend, артефакт экспорта с происхождением, результат проверки и привязанный к возможность пункт экспорта Studio. Неподдерживаемый запрос даёт точную диагностику, сохраняет допустимый предыдущий артефакт и не заменяет emitter молча.
- **Инварианты:** declared возможность соответствует реально исполняемому producer; emitted bytes сохраняют pin; external validation не выдается за native semantic proof; нет смешивания candidate RTL, синтезированный netlist, bitstream и физический signoff.
- **Приёмка:** для каждого заявленного формата зарегистрированы производитель и потребитель, версия и подтверждающие материалы; отсутствие возможность приводит к отказу; отчёт внешнего инструмента связан с той же попыткой. Будущие сценарии заносятся в `../../TEST_TODO.md` как `NotRun`.
- **Evidence:** [backend contracts](../../../src/CircuitWeave.Backend.Abstractions/BackendContracts.cs), [CIRCT backend](../../../src/CircuitWeave.Backend.Circt/CirctBackend.cs), [scalar MLIR lowerer](../../../src/CircuitWeave.Backend.Circt/ScalarCirctMlirLowerer.cs), [external backend README](../../../src/CircuitWeave.Backend.Circt/External/README.md), [проекцию публикации внешнего инструмента](../../../src/CircuitWeave.Visualization.Publishing/External/ArtifactProjection/ExternalToolPublicationProjection.cs). Свежая запись RepairPlan F24 отмечает отсутствие отдельного Studio consumer для журнал проходов. Это блокирует интеграцию этого артефакта, но не доказывает отсутствие всех путей экспорта. **Статус:** Proposed; возможность каждого формата требует отдельной фиксации и приёмки.

## Стадии Studio и межрепозиторный переход

S04 настраивает поддерживаемые расписания и варианты. S05 показывает доступные backend-возможности и pins экспорта. S06 связывает симуляцию с трафиком. S07 раздельно представляет семантический, backend- и protocol-verdict. S08 показывает измеренный физический результат только в его scope. Core — producer, Integration/UIv2 — consumer, Core владеет контрактом результата. Сначала подключается reader и согласуется версия, затем writer. Без возможность Studio показывает её недоступность, Core возвращает типизированный отказ.

## RepairPlan и QualificationTrustPlan

Core публикует версионный DTO результата и возможность. По порядку Ф00 сначала Studio Integration принимает reader, затем Core exporter и HB producer работают по согласованной версии с контекстом исходной попытки, после чего UIv2 включает соответствующие controls и визуализацию. HB передаёт фактические входы в пределах capture-контракта. Без возможность Core отказывает, Studio сообщает причину. Новая schema и версия требуют последовательного согласования в Ф00.

**Выход:** базовая пара после Ф03 оценивается по воспроизводимым физическим измерениям закреплённых вариантов; каждый дополнительный формат заявлен лишь для проверенной пары производителя и потребителя. До внешних pinned inputs физический итог и неподдержанные backends остаются Blocked/NotRun.

### C422 · FG-14 · §8.01 · чтение ROM в SystemVerilog

`ClockedRegisterSystemVerilogEmitter` объявляет сигналы всех ROM до блоков `always_comb`, объединяет адреса одинаковых ненулевых слов в точные метки `case` и возвращает ноль по умолчанию. Для полностью нулевого образа используется постоянное присваивание. Число регистров, расписание и протокол остановки не меняются. Проверены исходники, генерация и симуляция RTL не запускались. См. [границы C418–C423](02-control-memory.md).
