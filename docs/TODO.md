# Действующий TODO Core / HardwareBridge / Studio
Обновлено 16.12.2026 по production-коду. Статусы отражают отдельно наличие механизма, подключение и подтверждённое исполнение.

## Текущая интеграция Core Compile Service (Core `ce68f08` и локальные изменения)

`CSharpHlsCompileService.Compile` реализован локально в CLI assembly как внутренний сервис всех produce-маршрутов. Экземпляр создаётся на вызов вместо static display root. CLI Ctrl+C передаётся до scalar/transition publisher и CIRCT scheduler. Roslyn в памяти скомпилировал 78 файлов фронтенда и 84 файла CLI с обновлённым фронтендом и локальными Debug-зависимостями. Результаты выборочных проверок записаны в TEST_TODO. Это не SDK build и не подтверждение внешнего Host. HardwareBridge `11c1088d` уже содержит `CreateRequest`, многокорневое исполнение не подтверждено. Следующий шаг M1 — вынести сервис из CLI в Core и подключить Host, с версионированным `CompilationResult` и проверенной публикацией.

`CWHLS1017` подписанное наблюдение генераторов требует Linux host, закреплённых pins и подписанного входа. Выполнить запуск в текущем окружении нельзя. ADC→RTL→UIv2 продолжает отдельную сквозную задачу; фактическое исполнение и принятая публикация не подтверждены.

Общий издатель Core сверяет design-index с companion, selected root, HWIR и RTL pins внутри подготовки публикации для обоих stdout режимов. Проверка нового fail-closed поведения Pending. Git/dotnet/rg version-команды завершаются ошибкой старта процесса Windows до обхода файлов. Core TempEnv содержит 1,365 файлов объёмом около 247 MB. Причинная связь с отказом запуска не установлена.\n\n## Сверка внешней стратегии от 16.12.2026

[Пакеты и критерии завершения](roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) · [Тестовые и регрессионные долги](TEST_TODO.md)

По [Стратегии 3.0](roadmap/unified-refactoring/STRATEGY_V3.md) параллельно идут M1–M4. К P0 добавлены DEV-11, 12, 23 и 24. Первыми объединяются CompilationResult и Core Compile Service. Общая Architecture IR связывает logical state, память и функциональные блоки с расписанием. Для DEV-21 нужен маршрут от ограничений Host до проверенного и материализованного расписания CIRCT. Ниже сохраняется история прежних приоритетов.

## P0
| ID | Владелец | Реализованная часть | Следующий результат |
|---|---|---|---|
| CW-AUD-37/50 | Core | Полный PackedStateFieldBindingV1 key с receiver path вместо IFieldSymbol; PairStep читает и пишет отдельные Left/Right Cell.Word, включает helper, CFG joins, versions и typed return. Исторический межпроектный replay на Core `f67478d` сравнил исходный C# с 50 HWIR vectors; current-ref replay NotRun | Расширять модель за пределы явно закреплённых packed locations; доказуемый alias analysis для ссылочных объектов и dynamic receiver paths остаётся ограничением. См. [receipt](current/PACKED-INTEROP-2026-12-16.md) |
| CW-AUD-53 | Core | Integrated в packed CFG для нескольких выходов ациклического метода. Общие предикаты выбирают один scalar return и версии полей для BIR, v3 returnPort и clocked output register. Исполнение новых форм NotRun. [Исторические 50 векторов Pair.Step](current/PACKED-INTEROP-2026-12-16.md) относятся к Core `f67478d` | Подтвердить неизменённый метод через capture и Host. Циклы и выходы через обработчики исключений остаются за границей этого lowering |
| F02c | Core | Доказанно неиспользуемые object formals | Используемые object parameters с явной областью эффектов и alias |
| CW-AUD-55 | HB / Core | Текущие условия `objectState == schema v3` допускают non-void v3 только с валидным `returnPort`; v1/v2 остаются void-only. Core producer проверяет exact CLR return type, HB проверяет версии и generic arity. Source finding «unconditional v3 void» не подтверждён. R45 contract runner (SDK 11.0.101, exit 0) и cross-project v3 route прошли на более раннем tuple; current HardwareBridge ref `ba4a27acfd85e2ea6bd45532746185562bd0ce22`, dirty/current-run verification unavailable | Не менять код без воспроизведения. После восстановления ресурсов прогнать актуальный contract runner и v3 writer/reader positive + наиболее рискованные return-port/type/version/arity refusals |
| CW-AUD-49 | Studio | Исправлен v1 positive fixture: общий `resetBits` равен 16 битам, как ширина каждого поля Low/High (общий `packedWidth` равен 32). Core validators подтверждают, что shared reset должен совпадать с шириной каждого поля. `resetBits` required even if nullable: missing rejects; null rejected for v1, accepted for v2/v3 only with complete controls. `registerControls` missing/null is valid for v1 and emitted absent by Core serializer; v2/v3 missing/null controls refuse. Positive v2/v3 use explicit shared `resetBits:null` and per-register controls. | Current Studio runtime `NotRun` из-за отказа запуска Git/.NET по системным ресурсам. Прогнать canonical v1/v2/v3 production serializer fixtures through Studio reader plus missing/null/length/reset mutation refusals на текущем HEAD |
| RF6-F04 / NET11 missing schema fixtures | Core | Подтверждена MSB3030 причина: три fixtures есть в рабочем дереве, но отсутствуют в current HEAD tree и в raw Git index v2 (1,826 entries, checksum valid; все записи разобраны) из-за `/schemas/fixtures/*`. Их Git blob IDs совпадают с историческими committed trees `e4ea600d93e6b2e7c08c74a939bb9691c5f2896a` и `33e58b47aff98f8cc557d095b85ecf9328a9de5d`; добавлены точечные `.gitignore` exceptions. Стадирование не выполнено: Windows Git не запускается из-за нехватки системной памяти | Восстановить tracked state для ровно этих файлов, затем повторить полный NET11 на Linux и Windows; закрывать только после обоих успешных jobs |
| CW-INT-01 / R0 CLI | Core | Внешний аудит фиксирует `R0=Failed`: hosted job `r0-managed` (run 49697152029, job 153085482068) завершился кодом 1; audit reports managed checks passed, CLI failed, native blocked. Содержимое raw artifact и точная CLI-команда для нас `EvidenceUnavailable`; причина отказа `NotEstablished`. Локальное воспроизведение `Blocked`: Git и dotnet не запускаются из-за нехватки системной памяти. | Получить и проверить точный R0 receipt/raw output; повторить отказавшую CLI-команду на SDK 11.0.101, исправить доказанную причину и повторить ту же R0-команду успешно. [Workflow job](https://github.com/yuriyyak23/CircuitWeave/actions/runs/49697152029/job/153085482068) · [R0 artifact](https://github.com/yuriyyak23/CircuitWeave/actions/runs/49697152029/artifacts/16954056830) |
| CW-AUD-60 | Core | Историческая debug-запись из аудита `6e97c054` отсутствует в текущем tracked source на local ref `cd4fddb`; `CSharpHlsProduceCommand.cs` совпадает с текущим index blob и не содержит `debug-supplements.txt`/`CW_DIAGNOSTIC_SUPPLEMENT_IDS`. Не считать активной source-регрессией; runtime producer refusal на этом ref не проверен | Не добавлять код-fix без нового воспроизведения; после восстановления ресурсов проверить success/refusal workspace inventory на текущем ref |
| CW-AUD-51 | HB / Core / Studio | v1/v2/v3 decoder, request/result projection, receiverDomain и returnPort. Исправлен подтверждённый разрыв: direct packed production exit выдавал design-index v3 без обязательного `csharp-hls-rtl-location-map`; producer теперь публикует canonical identity-bound `Unmapped` map. Предыдущий production packed v3 output прошёл UIv2 loader; omission mutation строго отклонена. Полный HEAD tuple не записан в receipt, поэтому current-ref replay NotRun. | Завершить совместимость Host orchestration и publication admission; current request остаётся CandidateOnly/Blocked и Source→RTL Unmapped. См. [v3 route receipt](current/PACKED-V3-PUBLICATION-RECHECK-2026-12-16.md) |
| CW-AUD-38 | HB / Core | Csc launch identity, immutable snapshot, request binding, OS observation с проверкой PID/creation и input pins | Один execution context для всех compiler inputs, metadata references, analyzer dependencies, generated outputs. Доказательство consumption остаётся NotEstablished |
| DEV-06/07/20 · CW-AUD-38/39 | HB / Host | Snapshot store поддерживает CreateRequest. В UIv2 доступно повторное использование захваченных байтов в одном диалоге | Общая lease через границу HB и Host, процессы и выходы всех ProjectReference, независимая идентификация прочитанных байтов |
| CW-AUD-40/41/42 | Core / Studio | Scheduled Host и Catalog связаны через CSharpHlsScheduledPublication.Bind. Диагностический reader сохраняет CanAdmitPublication=false | Унифицировать версионированный receipt и admission для scalar, clocked, packed, RAM и scheduled. Проверить на свежем запуске |
| DEV-19 · CW-AUD-37/50 | Core | Разрешение локальных receiver aliases и одного объектного аргумента статического helper | Автоматический вывод layout и проверка overrides с доказательством отсутствия конфликтов |
| DEV-09 · CW-AUD-28/44 | Core | Guarded 1R/1W использует Memory SSA при выборе поведения коллизий | Общие typed read/write, адреса, данные, alias и динамические bounds между helpers и блоками CFG |
| DEV-10/21 · CW-AUD-25 | Core | CLI вызывает CIRCT SSP по закреплённым constraints для одного scalar результата и материализует проверенный сертификат | Расширить typed dependencies на несколько результатов, state и memory. Передать constraints через Host |
| F06 | Core / Studio | Кандидатная публикация и отдельные receipts/pins | Общий versioned receipt с manifest/request/toolchain/policy/artifact pins |
| RF6-F03 | Core / Host | Проверка связанного isolation receipt и отказ CWHLS2010 при отсутствии | Штатное получение receipt и активация explicit Prototype через Host |
| CW-AUD-32/33 | Все | Отдельные исторические capture/semantic/loader результаты | Свежая единая цепочка unchanged stateful C# project до принятой UIv2 публикации |
| CW-AUD-45 | HB | 17 indexed cache entries удалены ранее; из project TempEnv в HWEnv перенесено всего 10,180 files / 942,115,406 B: 8,583 files / 787,462,271 B в `legacy/20261216` и ещё 1,597 files / 154,653,135 B в `legacy/20261216/project-TempEnv`. SHA-256/length проверены по обоим переносам; manifest второго переноса сохранён. Project TempEnv больше нет; root `.gitignore` игнорирует старый путь, `.dotnet` и `.nuget`. | Текущий HB raw Git index v2 (1,555 entries) checksum-validated; ни одной записи под project HardwareBridge/TempEnv и ни одного `.nuget` пути. Четыре пустых `.dotnet` sentinels под Diagnostics и корневые TempEnv receipts/probes сохранены как отдельные fixtures/исторические evidence. Git status/check-ignore не запускаются из-за process-start отказа, поэтому staged/dirty state и применение ignore rules Git-ом не подтверждены. См. HardwareBridge STATUS recheck 2026-12-16 |

## P1
| ID | Владелец | Осталось |
|---|---|---|
| CW-AUD-47 | Core | Расширять общую legality с явной семантикой faults и effects. Interpreter/event projector/materializer уже используют общий допуск |
| DEV-22/23/24 | Core / Host | Семантические связи до строк RTL, временная модель commit и выделение повторяемых стадий из CLI. См. [пакеты](roadmap/unified-refactoring/07_EXECUTION_PACKAGES.md) |
| F11 | Core / Studio | Подтвердить Catalog admission direct packed/RAM. Design index и стабильный root ID уже публикуются |
| CW-AUD-39 | HB | Разделить capture adaptation, immutable snapshot, store, codec и request factory без дублирования |
| F12 | Studio | Декомпозиция StudioRoot, единое ownership, cancellation и cleanup для оставшихся маршрутов |
| CW-AUD-52 | Studio | Локализовать заявленный 20-секундный Yosys timeout по actual operation, revision и runtime config |
| S08 | Studio | Восстановить pinned OpenROAD runtime closure и подтвердить physical flow synthetic ALU8080 |
| S06–S07 | Studio | Simulation/waveform и независимая functional/temporal verification с точной design identity |

| P15 traceability / local pin check | Core | External audit reports the P15 job passed on its audited revision; that is not proof for local Core `cd4fddb`. Historical `P15E_STALE_IMPLEMENTATION` entries are in archived status; the current traceability matrix has Git blob pins and a checker, but current local checker/tests are `NotRun`. Do not update pins until implementation and negative tests at every traced path are confirmed against current bytes. | After process resources recover, run `tests/CircuitWeave.P15.DocAudit` and the P15 checker on current HEAD; fix only a reproduced stale row and update its pin with verified blob evidence. [P15 workflow](https://github.com/yuriyyak23/CircuitWeave/actions/runs/49697151959) |

## P2
| ID | Владелец | Осталось |
|---|---|---|
| CW-INT-06 / EXT-CW03/10 current-ref | Core | На локальном `cd4fddb` hosted CW-INT-06 и актуальные managed/hosted EXT-CW03/10 не подтверждены. Предыдущий semantic runner и локальные EXT03/10 checks привязаны к Core `e19a92c`; внешний аудит отмечает отсутствие новых EXT03/10 hosted runs. После восстановления SDK/CI повторить полный typed BIR/SSA suite, ordered effects, versions, predicates, helper/fault boundaries, policy positives/refusals и exact workflow gates; native EDA отдельно только с approved pins. См. [current status](current/STATUS.md) |

## P3
| ID | Владелец | Осталось |
|---|---|---|
| U8 / M0-Q / M6-Q / M8-Q / custody | Qualification | Независимые pins, trust/custody и exact-byte availability не установлены на текущем tuple. Собирать лишь по текущим утверждённым pins; physical FPGA/ASIC требуют собственных target, constraints и физического evidence. Статусы сохранять раздельно: `CandidateOnly`, `Unmapped`, `NotRun`, `NotEstablished`, `Blocked`, `EvidenceUnavailable` |

## Правила статусов
Implemented означает наличие кода. Integrated означает вызов из production entry point. Passed требует результата конкретного запуска с входами и ревизией. NotRun обозначает отсутствие такого запуска. Blocked требует указанного препятствия. IndependentlyVerified требует независимого evidence.

Исторические счётчики проверок и прежние ошибки сборки находятся в архиве. Их результаты не переносятся на новый метод или revision.

[Единый план](roadmap/unified-refactoring/README.md) · [Core STATUS](current/STATUS.md) · [Studio STATUS](../../CircuitWeave-Studio-main/docs/current/STATUS.md)




