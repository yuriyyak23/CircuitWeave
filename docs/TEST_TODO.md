# Очередь проверок CircuitWeave, HardwareBridge и Studio

5ff2004 · AD-01/03/04/05/06/07 · NotRun. Вложенные заголовки с повторной инициализацией, нулём внутренних проходов, сменой шага, обходом условия, переполнением общего бюджета. Проверить обе банки на каждом входе phi, единый BIR между dedicated, temporal ADD/MUL и registered memory, продолжение после циклического вызова через локальную переменную, отказы для checked и побочных эффектов, точные байты SPKI. [Передача Core](current/CORE_C1_C6_HANDOFF.md).

AD-03/04/05/07 · 5ff2004 · NotRun. Условный возврат обеих полярностей, доступ на пути выхода после шага, вложенные границы по внешнему счётчику, identity tail call с разными именами формальных параметров и двумя pinned файлами. Сравнить входы phi и source IDs по банкам между физическими вариантами одного BIR. [Передача Core](current/CORE_C1_C6_HANDOFF.md).

AD-03/04/05/07 · 5ff2004 · NotRun. Для нескольких возвратов к заголовку проверить несовпадающий шаг и перестановку банков на второй дуге, ноль итераций и отрицательный sbyte в helper while, выход счётчика из диапазона, точность предикатов и зависимостей чтения в EncodeMemoryPlan. Открыто сравнение dedicated, temporal ADD/MUL и registered memory для одного двухбанкового BIR. [Передача Core](current/CORE_C1_C6_HANDOFF.md).

## Продолжение Core C1–C6 · 5ff2004 и рабочая копия

NotRun. [Границы реализации](current/CORE_C1_C6_HANDOFF.md). Сопоставить for и while с общей и раздельной фазой latch, доступ до и после шага, обход истинной ветви, alias и вложенную запись в тот же байт при вычислении RHS. Проверить перестановку эффектов банков и подмену номера mem_write. На одном двухбанковом BIR сверить onCandidate с точным reopen каждой реализации и отменой после префикса. Для ResumeApprovedAsync проверить истечение InputLease, отказ governance и неопределённый commit без повторной записи.

## Core C1–C6 · рабочая копия от 03fe3dba

[Изменения и границы сборок](current/CORE_C1_C6_HANDOFF.md). Все перечисленные проверки имеют статус NotRun.

- AD-01/02/06. Проверить несовпадение регистра путей, дубли MVID, подмену TFM и configuration, истечение lease, отмену при продлении, отдельный transition pin и отказ без fresh Csc. Сопоставить закреплённый scalar input с полным результатом и BackendFailed, убедиться в сохранении CWHLS2010 и прежнего policy digest.
- AD-03/04. Сопоставить C#, BIR, HWIR и RTL для ненулевого начала, положительного и отрицательного шага, последней доступной ячейки, нулевой маски, byte/sbyte promotion и переполнения helper latch. Проверить неактивную память, hold, версии, reset и общий commit обеих банков.
- AD-04/05. Проверить TimingBound, RecurrenceBound и SearchExhausted, переносы между итерациями, равнозначные свободные экземпляры и пограничный портовый план. Сопоставить fixed-bindings/v2 с исходными операциями и физическими драйверами нескольких roots при steering и CSE.
- AD-07. Проверить параллельную подготовку одинаковых планов, A/B/A, отзыв владения при попадании в кеш, конфликт двух издателей и восстановление last-good после прерывания commit. Отдельно проверить совместимость новых полей цикла и Host с потребителем Studio.

## Ранее открытые проверки
Очередь отражает незакрытые production-проверки. Статусы относятся только к перечисленным локальным срезам; компиляция исходников в памяти не считается запуском тестов или доказательством runtime-поведения. Ни одна из проверок ниже не означает независимую верификацию RTL.
- R4-F27, отдельный поток Host. Через штатные `RunAsync` и stage-only API подать одинаковый stage-only preview с `ResumeCheckpoint`. Ожидать отказ публикации и сохранение прежнего manifest в `RunAsync`, допустимую stage-only операцию с валидными pins в предназначенном API и отдельную проверку полной resume-публикации. Host в текущий прогон Core не входил.

## Core 4.0 · SDK и контракты от 19.12.2026

База по refs 1d4f5d51. [Контракты и передача HB](current/CORE_AD_HANDOFF_20261219.md). Проверки ниже имеют статус NotRun.

- Проверить bound reader с диагностикой CandidateOnly и отказами стадий, подмену reason и попытку засчитать process-isolation вместо isolation. Проверить отдельный отказ CWHLS2010 во всех explicit modes.
- Сопоставить новый запуск HB v2 с launch log, generated receipt, ordered compiler outputs, перестановкой ролей, заменой PID, run и длины response. Для retention проверить дубликаты roots, связанные пути и отзыв live ownership.
- Сопоставить C# и BIR для i <= bound при 0, 255, 256, byte и masked int. Проверить максимальный адрес и отказы mutable limits. Проверить batch A/B/A с отменой и неверным последним сертификатом, повторное открытие и канонические байты.
- Проверить совпадение elastic sidecar при replay, смену глубины и сброс под backpressure. Сопоставить RAM v2 при разных tool, constraints и отсутствующих измерениях.

## upd6 §34 · Semantic Core и проверка индексов в cyclic BIR

17.12.2026, сеанс 3037. Roslyn 5.9 Emit в памяти успешно скомпилировал 19 production-сборок portable CLI по снимку 387 исходников C# и 19 csproj, включая Frontend.Abstractions (6 исходников), Frontend.Roslyn (93), Orchestration (45) и CLI (83). Digest по методике сеанса 25029 — `db71d6a9d5a13fdc29507809ec82dd0a19cf09292b0c506e9e6f354fe7197b0f`. При повторном чтении 406 входов расхождений нет. Использованы .NET 11.0.1 reference pack, CodeAnalysis из SDK 11.0.101, Preview и синтетические implicit usings. Без MSBuild, генераторов, анализаторов, Bridge compat, HardwareBridge, Studio, Templates, тестовых проектов, тестовых исходников и запуска программ. В общем дереве HEAD менялся, срез идентифицируется digest.

- Через `HardwareMemoryStages.AnalyzeBoundedRamAsync` и `CompileMemoryBirAsync` передать закреплённый метод из §34 с `byte result = 0`, двумя раздельными изображениями по 8 байт, `int address = i & 7`, чтением обоих банков и условной записью в state. Сравнить C#, reference state, dedicated и допустимый temporal ADD, fresh и resume v2. Ожидать точный SSA-индекс, неизменный input, верные значения state при повторном обращении к адресу, `out_valid` и hold/reset. Варианты с одним MUL не должны выдавать вымышленное разделение ресурса.
- Проверить копирование локального индекса и слияние двух разных масок, разреженные и составные маски, имена из разных scope, перезапись после чтения и loop-carried значения. Ожидать консервативное объединение по всем входам. Для неизвестного входа phi, инкремента без повторного ограничения, отрицательного индекса, одной ветви за пределами банка или второго банка меньшего размера ожидать отказ. Не выводить допустимость адреса только из количества итераций.
- На восстановлении BIR проверить замену адресного SSA на неограниченный аргумент, подмену logical target и store data type, чтение до определения, пропуск/дублирование disjoint proof, подмену predecessor, лишний Memory Phi на простом join, отсутствие header Phi у банка без записи и несовместимый selector. Ожидать отказ до HWIR и сохранение прежней публикации. Семантический read-only здесь означает отсутствие эффекта записи в BIR. Специализированный ROM и shared backing не заявлены.

## upd6 · Core / CompilePipeline · очередь R4-F28/29/31/33 и §17

**Компиляция production, сеанс 39673.** Roslyn Emit в памяти успешно выпустил 19 сборок зависимостей portable CLI и самого CLI, в том числе Frontend.Abstractions (9), Frontend.Roslyn (96), Orchestration (48), CLI (86). Всего 387 production-исходников и 57 SDK-файлов obj/Debug/net11.0. .NET reference pack 11.0.1, внешние DLL из CLI Debug. SHA-256 конкатенации исходных байтов по порядку проектов и FullName внутри проекта — `e28fb7b23328b258d90050d3bacd6b81f3191198fae0c0e3ff7625e5c51ea47a`. Повторное чтение после Emit совпало, HEAD Core на момент сверки `24b630143081316fc28fc87a57f449ea1d530b7f`. Не выполнялись MSBuild, анализаторы, тесты, исполнение, HardwareBridge, Bridge compat, Studio или Templates.

Проверки исполнения переданы отдельному потоку. Использовать один закреплённый C# root с bounded loop, двумя disjoint byte-банками, условной записью, чтением после записи и несколькими независимыми add/sub в разных фазах. Сохранять request, snapshot, BIR и producer pins.

- **R4-F28.** Через штатный `csharp-hls produce` с `--stage-store` и `--architecture temporal --architecture-unit add` либо `--architecture fsm` поочерёдно запросить `--stop-after bir|architecture|hwir` без result-format. Ожидать stage response, адрес нужного checkpoint и publication/verification NotRun. Смешение с compilation-v1, отсутствие store, неподдерживаемый opcode, scalar или straight 1R/1W вместо cyclic, schedule/rtl stop, несовместимый resume должны дать отказ. Полная публикация с явной альтернативной архитектурой требует compilation-v1.
- **R4-F29.** Из одного v2 Bir получить отдельные cyclic Architecture v3 для dedicated и temporal. На Architecture остановиться до HWIR, проверить все банки, фазы, упорядоченные назначения FU и steering. При повторном открытии v3 не запускать выбор групп и Roslyn extraction. Сравнить fresh/resume canonical HWIR. Попытаться подменить BIR pin, фазу, банк, позицию mux, SSA operand, потребителя, зависимую пару через write→read, opcode и граф предков. Ожидать отказ без публикации. Старые cyclic Architecture v1/v2 и дочерний HWIR требуют восстановления от общего v2 Bir. Прямой 1R/1W сохраняет Architecture v1.
- **R4-F31/33.** Сопоставить `ram-allocation.json` с узлами dedicated HWIR, shared FU, обеими цепочками mux и logical consumers. У member 0 нет собственного mux, выбор идёт по fallback. Проверить перестановку операндов sub, цепочку из трёх фаз и несколько независимых групп. Сверить pins allocation и architecture lineage внутри `ram-loop-bound.json` и все три digest в manifest. Отсутствующий witness, изменённый pin, несовместимые метрики, отмена до swap должны оставить прежний manifest. Структурная проверка не устанавливает эквивалентность RTL.
- **§17.** Через clocked, RAM, fixed scheduled и compare-forwarding передать отказ RTL emitter после успешной HWIR validation. Ожидать BackendFailed, PartialHwir без RTL, Candidate=null, доступ через OpenPartialHwir только для своих request/snapshot и совпадающего digest. В CLI ожидать hwirSha256 и publication=NotRun, в scheduled сохранить checkpoint при включённом store. OpenClockedPublication обязан отказать. Проверить отсутствие нового manifest и подмену partial/artifact pins. Isolated non-clocked backend проверять отдельно.

## 17.12.2026 · Компиляция production Core, сеанс 13958

Roslyn 5.9 Emit в памяти успешно выпустил 19 сборок. Входы включали 382 исходника из src и 57 файлов SDK из obj/Debug/net11.0, в том числе Frontend.Abstractions (8 файлов с SDK), Frontend.Roslyn (92), Orchestration (48) и portable Cli (86). SHA-256 конкатенации байтов в порядке компиляции проектов и по FullName внутри проекта — `a3e95eb3c96b9ce823f07926011f482fd25ea9af8e464e2df4e6e9503bbea312`. При повторном чтении после Emit digest совпал. HEAD после проверки — `3cc23827625651b7463728812db2a77b4c8d6445`, с локальными изменениями. Во время работы HEAD менялся.

Использованы reference pack .NET 11.0.1, внешние DLL CLI Debug и результаты Emit зависимостей из текущих исходников. Не выполнялись MSBuild, анализаторы, запуск программ или тестирование. В охват не входят Bridge compat, HardwareBridge, Studio, Templates и тестовые проекты или исходники. Проверки исполнения ниже остаются открытыми.

## 17.12.2026 · Снимок Core для cyclic BIR и typed publication, сеанс 25029

Roslyn 5.9 Emit в памяти успешно скомпилировал 19 production-сборок из 382 файлов C# по зависимостям portable CLI, включая Frontend.Abstractions (5), Frontend.Roslyn (89), Orchestration (45), CLI (83). Для 382 исходников и 19 csproj SHA-256 списка входов равен `33acee407a8f6b1b26be2110d2f1cccf9464d3cc623921dbdfe95ceee22a92d9`. Список отсортирован по полному пути, строка содержит относительный путь Windows, пробел и SHA-256 текста UTF-8 без BOM, разделитель LF. При повторном чтении изменений не было. В общем дереве HEAD Core за время работы изменился с 416f227 на 3cc2382, HybridCPU остался 5098433.

Использованы .NET 11.0.1 reference pack, ссылки на Microsoft.CodeAnalysis и CSharp из SDK 11.0.101, LanguageVersion.Preview и синтетические implicit usings. MSBuild не стартовал из-за отказа Windows при создании процесса. Вне проверки остались генераторы и анализаторы сборки, HardwareBridge, Bridge compat, Studio, Templates, тестовые проекты и исходники. Запуска кода не было.

## 17.12.2026 · Очередь Core после подключения cyclic BIR и typed publication

- **R4-F20, DEV-09/12.** Подать закреплённый C# root c одним циклом `for`, byte-пределом и 1–4 явно disjoint банками по 2–16 байт через `HardwareMemoryStages.AnalyzeBoundedRamAsync`. Сопоставить `Fsm.ReferenceState.RisingEdge` и `MemoryBirCheckpointResult.ReferenceState` из v2 с исходным C# и обоими HWIR. Покрыть 0, 1 и 255 проходов, константу 256, обмен значениями через phi, captures, условные записи, запись и чтение по одному адресу в одном блоке, повторный запуск с сохранёнными банками. Проверить входные и выходные SSA-версии каждого банка и счётчик фактических записей. В idle входы сэмплируются на разрешённом фронте. При stall держатся PC, банки, результат, счётчик и зарегистрированный out_valid. Reset при enable=0 прерывает транзакцию и восстанавливает исходные образы. Недопустимая ширина входа, адрес, исчерпание бюджета и отмена не меняют предыдущий snapshot. Legacy checkpoint и прямой 1R/1W не дают этот reference state.
- **R4-F21/22.** Из одного v2 BIR выпустить dedicated и temporal для одного opcode с двумя и более независимыми группами, неравным числом операций по фазам и зависимыми цепочками. Сопоставить `RamArchitectureMetrics`, реальное число FU и обе цепочки operand mux, закреплённые BIR/HWIR, Architecture checkpoint и provenance. Внутри одного FU не должно быть двух операций одной фазы. Перекрёстные зависимости групп не должны образовывать комбинационный цикл. Проверить отказ при пропущенном номере FU, подмене фазы или opcode, несовместимом temporal checkpoint и повторном открытии dedicated с temporal selection. Для групп 3/2/1 и более 10 FU проверить плотную нумерацию, точный порядок операндов sub и совпадение фаз обоих mux. При смене стратегии открыть общий Bir. Dedicated Architecture v1 должна оставаться пригодной, старую temporal Architecture v1 следует отклонить и заново выбрать temporal v2 из Bir. Multi-cycle и overlap не заявлены.
- **R4-F23.** Для тех же fresh и resume вызовов сравнить `ClockedCompilationOutcome.LoopBound` и опубликованный `ram-loop-bound.json` с фактическими request/snapshot, BIR, architecture lineage, HWIR и опциональным RTL. Ожидать `1 + (MaximumIterations + 1) * blockCount` разрешённых фронтов как консервативный максимум с запуском. Проверить искажения preheader, guard polarity, инкремента через shared add, обратного ребра, входов scalar/Memory Phi, порядка эффектов, регистрации completion и digest артефакта. Отказ не меняет предыдущую публикацию. Независимо проверить завершение, эквивалентность и timing. Структурное свидетельство не заменяет эти проверки.
- **DEV-04/05/24.** Через CLI `--result-format compilation-v1` подать packed, explicit-clocked, RAM, scalar-clocked и scheduled запросы с RTL и без него. Проверить `OpenClockedPublication` для пустого invocation, несовпадающих request/snapshot/HWIR/RTL, уже опубликованного результата, отсутствующего кандидата, дубликатов артефактов, BackendFailed, Refused, NeedsContract и отмены до swap. Ожидать сохранение typed outcome, отказ до commit при подмене и сохранение прежнего manifest. После завершённого swap отмена не должна отзывать публикацию. Через разрешённую Studio Integration отдельно сверить чтение нового supplement и старых публикаций.

## R4-F21 · Dedicated FSM и temporal sharing одного RAM BIR

- Production Core, Roslyn Emit в памяти. Сеанс `6811`, digest входов `f824810f8c1d737eddd7956d4fc3422cc174794c5e36473f510a72c83c8c6989`. Прошли 19 production-сборок и 375 исходников без GlobalUsings, включая Frontend.Roslyn (86), Orchestration (43) и portable CLI (83). Reference pack .NET 11.0.1 и внешние DLL из CLI Debug. Без MSBuild, анализа, HardwareBridge, Bridge compat, Studio, тестовых исходников и исполнения.

- Подать закреплённый bounded C# метод с двумя независимыми byte-банками, циклом, условными записями и однотипными бинарными операциями в разных ветках. Сохранить BIR через `--stage-store --stop-after bir`, затем из одного checkpoint выпустить `--architecture fsm` и `--architecture temporal --architecture-unit <opcode>` через `--result-format compilation-v1 --clocked-rtl CandidateOnly`. Ожидать общий BIR identity, неизменённые Memory Phi и timing interface, разные Architecture/HWIR pins. В temporal ожидается один `cw_ram_shared_fu` с фазовыми mux для выбранной группы. Сверить отсутствие повторной Roslyn extraction и совместимость прежних checkpoint dedicated.
- Сверить результаты и содержимое банков с C# при нулевом проходе, смене веток, bypass, чтении после записи и нескольких обратных рёбрах. Проверить порядок операндов вычитания, точные версии latch/join, enable/hold, reset, out_valid, provenance и статус CandidateOnly.
- Ожидать отказ для операций одной фазы, несовместимых типов/opcode, алиаса, ошибочного BIR pin или попытки возобновить dedicated Architecture/HWIR с temporal selection. Предыдущая публикация должна сохраниться. Multi-cycle FU, перекрытие итераций, частота и независимое RTL-равенство требуют отдельных evidence.

## R4-F22 · Ранний checkpoint циклического RAM BIR

- 17.12.2026. Roslyn Emit в памяти прошёл для 19 production-сборок Core и 374 исходников без GlobalUsings (Frontend.Roslyn 85, Orchestration 43, portable CLI 83). Сеанс `61909`, digest входов `99435f2e079c309770149198e935b076c38c34dec11cc5157109f368f5209c34`. Использованы reference pack .NET 11.0.1 и внешние DLL из CLI Debug. Без MSBuild, анализаторов, HardwareBridge, Bridge compat, Studio, тестов и исполнения.

- Через pinned cyclic RAM запрос с `--stage-store` и `--stop-after bir` проверить, что сохранён semantic BIR с origin, ordered ports и bound, без запуска HWIR materializer, emitter или публикации. Прочитать адрес и закреплённые bytes, проверить отказ для других образов, alias policy, snapshot, source pin и повреждённого payload.
- Через полную компиляцию с `--resume-stage` сверить тот же Memory Phi и canonical HWIR с обычной компиляцией, часы FSM, `out_valid`, RTL и публикацию. Исключить повторный Roslyn extraction на resume. Для legacy 1R/1W и прежнего v1 checkpoint подтвердить прежнюю проверку canonical digest. Отдельные Architecture/HWIR checkpoint и BIR-only reopen теперь реализованы в production-коде; их межпроцессное runtime verification остаётся открытым и описано ниже.

## R4-F13 · Три реализации одного скалярного BIR

- Через штатный `csharp-hls produce --result-format compilation-v1` подать один закреплённый C# root с двумя зависимыми вычитаниями одного типа. Выпустить fixed с прежним pinned schedule, temporal с `--architecture temporal --architecture-unit sub` и FSM с `--architecture fsm`. Для temporal и FSM закрепить интерфейсный `schedule-constraints/v1` с периодом 0, пустыми timing/resources и без сертификата. Сверить одинаковые semantic/BIR pins в provenance, разные HWIR, один общий sub в temporal, 3 разрешённых фронта и registered out_valid у FSM, корректность fixed stage/II из сертификата и одинаковый порядок операндов в результатах. Проверить единственный source extraction в одном вызове `AnalyzeAsync` и повторное использование того же графа для трёх запросов `CompileArchitectureAsync`.
- Для FSM и temporal сверить C# по завершённым транзакциям при изменении входов после запуска, stall, reset, back-to-back запуске и выдаче результата. Проверить, что temporal использует входы текущей транзакции и не наследует лишнюю стадию захвата. HWIR и RTL pins, источник интерфейсного контракта и статус CandidateOnly должны сохраниться. Эквивалентность и физический timing требуют отдельных evidence.
- Проверить отказ при fixed certificate, period, timing или resources в альтернативном запросе, несовместимых opcode/типах и имени порта, дополнительном root или неподдерживаемых state/memory effects. Проверить прежние fixed и RAM пути и сохранение публикации при отказе. Циклический RAM BIR пока материализуется только FSM, fixed/temporal для него не квалифицированы.

## R4-F13 · Выбор реализации RAM в HardwareVariantCompiler
- 17.12.2026 Core production, Roslyn Emit в памяти, сеанс `79884`, digest входов `dae8855f080b4db1220c97feb0828a68037d5f5eabc6aaae6a2d11aa6c6f41f1`. Прошли 19 сборок и 373 исходника без GlobalUsings, включая Frontend.Abstractions (3), Frontend.Roslyn (85), Orchestration (42) и portable CLI (83). Использованы reference pack .NET 11.0.1 и DLL из CLI Debug. MSBuild, анализаторы, Bridge compat, HardwareBridge, Studio, тесты, запуск CLI и RTL в охват не входили.
- Подать через штатный `csharp-hls produce --result-format compilation-v1 --clocked-rtl CandidateOnly` закреплённые cyclic RAM и legacy 1R/1W запросы. Отследить один вызов исходного RAM-анализа и одну материализацию FSM из его готового `BehavioralFunctionBoundary`; повторная компиляция плана с теми же архитектурными входами должна использовать тот же boundary без разрешения Roslyn-символов. Для legacy ожидать обычный 1R/1W профиль, для цикла — transaction FSM с точными Memory Phi, `out_valid`, типизированным таймингом и неизменённой схемой публикации.
- Проверить отказ для несогласованного deferred plan или возвращённого им чужого HWIR-профиля, неверных образов и попытки передать несколько регионов frontend без соответствующей возможности. Проверить отмену между анализом, материализацией и публикацией. Предыдущая стабильная публикация должна сохраниться.
- Отдельно прогнать имеющиеся stop/resume RAM BIR через `--stage-store` и сравнить результат с обычным запуском, включая ошибочный checkpoint pin. Убедиться, что resume использует восстановленный результат из BIR и не повторяет исходный анализ. Общая развилка fixed/temporal/FSM для одного входа вне текущего среза.
## DEV-12A · Общий BehavioralFunctionBoundary для RAM FSM
- Production Core, снимок Roslyn Emit `8e8c22394d3ec16fc1bc17638a2ca1ad44d95289149854b2385158d163763f2d`, сеанс `50401`. Успешно скомпилированы в памяти 19 сборок и 367 исходников без GlobalUsings, включая Frontend.Roslyn (81), HWIR (24), Orchestration (41) и portable CLI (83). Использованы reference pack .NET 11.0.1 и внешние DLL из CLI Debug. MSBuild, Bridge compat, HardwareBridge, Studio, тестовые исходники, запуск CLI и RTL исключены.
- Через штатный `csharp-hls produce --result-format compilation-v1 --clocked-rtl CandidateOnly` подать закреплённый bounded RAM companion с одним и двумя независимыми byte-массивами. В C# использовать индукцию, переносимый скалярный аккумулятор, условный оператор с Roslyn flow captures, guard store и чтение после store. Проверить, что scalar/capture block arguments содержат ровно фактических предшественников, включая loop latch, и используют выходное значение правильного предшественника. Сверить нулевой, один и несколько проходов, оба значения guard и состояние банка при bypass с исполнением исходного C#.
- Проверить точное отображение исходного SSA ID в typed version для каждого банка, входы join/loop Memory Phi, чередование scalar/memory effects и чтение версии после записи в том же блоке. Мутации typed boundary с подменённой входной версией, чужим банком, пропущенным predecessor, повторным EffectOrder или неинициализированным capture должны завершаться отказом. Сверить completion, stall, reset, provenance и статус CandidateOnly, включая неизменённый 1R/1W путь и сохранение предыдущей публикации при отказе.
- Срез ограничен одним доказуемо ограниченным циклом и существующим профилем отдельных byte-банков. Совпадение canonical HWIR байт со старым материализатором не требуется. Нужны отдельные результаты проверки эквивалентности и timing.
## R4-F18 · Переменная длительность transaction FSM
- Production Core, снимок входов Roslyn Emit `1c7903aa517c958d9a15a670cd133e400ace97d42c232daa9ee68bab5cfd44a5`, сеанс `23868`. Успешно скомпилированы в памяти 19 сборок и 364 production-исходника без GlobalUsings, включая Contracts (10), HWIR (24), Frontend.Roslyn (78), Orchestration (41), Visualization.Publishing (9) и portable CLI (83). Использованы reference pack .NET 11.0.1 и внешние DLL из CLI Debug. Без MSBuild, Bridge compat, HardwareBridge, Studio, тестовых исходников и запуска.
- Через штатный `csharp-hls produce --result-format compilation-v1` с закреплённым cyclic RAM companion подать один метод с runtime-границей `byte count`, условной записью и единым return. Для count=0, 1 и 255 сравнить число разрешённых восходящих фронтов от запуска до завершения с `transactionTiming.minimumEnabledEdges` и `maximumEnabledEdges`. Обе границы включают запуск и завершение. Проверить, что в typed wire нет фиксированных latency или II и что тип, имена портов и политики совпадают с закреплённым provenance и HWIR.
- На отдельных запусках снять enable до запуска, внутри тела и после выставления `out_valid`. Ожидать остановку счётчика разрешённых фронтов, удержание памяти, результата, фаз и out_valid, продолжение с прежней фазы после enable, сброс с приоритетом над hold. Проверить автоматический запуск только из idle после завершения, один результат на транзакцию и снятие зарегистрированного valid на следующем разрешённом фронте.
- Через разрешённый Core → Host → Integration producer/reader путь передать compilation-v1 CandidateOnly результат. Проверить закрепление request/snapshot, HWIR SHA-256 и transition-provenance, согласование `transactionTiming` с портами и bounded interface HWIR, а также сохранение legacy `transactionCompletion`. Host должен отклонить изменённый контракт, provenance/HWIR mismatch и частично отсутствующий набор полей без публикации кандидата; обычный clocked/fixed/scalar результат не должен получать transaction-FSM metadata. Эта проверка подтверждает transport/admission consumer, но не независимую verification.
- На двух закреплённых source revisions с разными допустимыми control-flow нижними/верхними границами сверить, что min/max пересчитываются из текущего HWIR, а не переиспользуются из предыдущего invocation. Для runtime `count` проверить значения у допустимых границ; не требовать точной длительности. Ни контракт, ни Host не должны выводить фиксированную latency или II.
- В production admission подать мутации замороженного HWIR, убрав путь от idle к return, задав максимум ниже структурного минимума, разнеся enable разных регистров и переименовав completion signal без согласования. Ожидать отказ, сохранение предыдущей публикации и отсутствие typed metadata у отказанного кандидата. Сверить прежнее `transactionCompletion` и отсутствие нового поля у fixed/scalar/обычных clocked результатов. Отдельно проверить отсутствие изменений canonical HWIR для ранее допустимых дизайнов и работу строгих consumers с сохранённым v1 wire.
- Доказательство эквивалентности RTL, максимальной длительности произвольного внешнего CFG и физического timing остаются за пределами этой проверки.
## R4-F12 · Общий typed BIR для RAM и transaction FSM
- Через production bounded-RAM и CandidateOnly transaction-FSM admission подать один и тот же закреплённый метод со сравнимыми ветвями, guarded store/read, слиянием и циклом. Сопоставить нормализованные CFG, typed operations/value definitions, ordered memory effects, guards, predecessor/version связи и source provenance. Ожидать одну версионированную BIR-модель и согласованный результат семантического анализа для общего подмножества.
- Проверить fail-closed отказы при irreducible CFG, неподдерживаемой операции, пропуске/перестановке memory predecessor, конфликтующих alias effects и потере source provenance. Сопоставить projection, materialization, HWIR и байтовое поведение на тех же закреплённых входах. До переноса transaction-FSM projection/materializer с Roslyn `IOperation`/symbols на общий typed contract этот критерий остаётся открытым; текущий FSM-specific BIR сам по себе не является доказательством общей BIR-паритетности.
- Ограничить сравнение поддерживаемым RAM/FSM подмножеством, указанным admission; не выводить из совпадения BIR доказательство общей поддержки произвольных C# методов, эквивалентности RTL или физического timing.
## DEV-12A · Несколько областей памяти и условная запись
- Production Core, HEAD `e39283ff` с рабочими изменениями. Roslyn Emit в памяти прошёл для 19 сборок и 362 исходников без GlobalUsings, включая portable CLI (83), Frontend.Roslyn (78), HWIR (24) и Orchestration (39). Сеанс `5433`, digest входов `5d410261da80e224346fd54c2640a795ea3055a5989a7cbf1cce0ff7b9b8720e`. Использованы .NET 11.0 ref pack 11.0.1 и внешние DLL из CLI Debug. MSBuild, анализаторы, Bridge compat, HardwareBridge, Studio, тестовые исходники и исполнение не входили в охват.
- **R4-F17/R4-F18.** Через штатный RAM companion проверить отказ при нескольких областях без явного disjoint-контракта и отсутствие молчаливого преобразования alias в два банка. Для допустимых независимых областей сверить переменное число enabled edges до out_valid, stall/reset и верхнюю границу completion. Не считать эту границу точной задержкой.
- Через штатный `csharp-hls produce --result-format compilation-v1 --clocked-rtl CandidateOnly` подать один закреплённый static byte-метод с двумя by-value `byte[]` разного размера и ограничением `byte count`. Основной образ относится к первому параметру `byte[]`; для второго указать `memoryAliasing: disjoint` и `additionalImages` с `parameterOrdinal`, `initialBytes` и `initialBytesSha256`. В ограниченном цикле использовать разные маски, условную запись в первый банк из второго, условную запись во второй банк из первого и чтение после слияния ветвей. Включить случай двух упорядоченных эффектов в одном блоке: запись во второй банк должна увидеть значение только что исполненной записи в первый. Ожидать отдельные регистровые банки, неизменность пропущенной записи, точный байтовый результат и `out_valid` при единственном выходе.
- Сверить Memory Phi каждого банка на join и заголовке цикла с выходными версиями каждого фактического предшественника. Прогнать разные исходы условия в последовательных итерациях, нулевой проход, повторную транзакцию, остановку enable в ветке записи и reset. Сопоставить выходы и последующее состояние областей с запуском того же C# на независимых массивах. Проверить вариант, где один банк обновляется, а другой переносит прежнюю версию.
- Отрицательные production-входы: отсутствующая, неизвестная или несовместимая политика memoryAliasing, пропущенный или повторный ordinal, неверный digest, попытка объявить общий storage для разных формалов, неподдерживаемое присваивание ссылки на массив, выход адреса за пределы именно выбранного банка и несовпадающая версия предшественника. Ожидать отказ без изменения действующей публикации. Отдельно подтвердить прежний 1R/1W и однообластный FSM без `additionalImages`. Срез ограничен четырьмя независимыми образами до 16 байт, одним циклом и байтовым результатом. Эквивалентность RTL и физический timing требуют отдельных evidence.
## DEV-12A · Циклический BIR и transaction FSM
- Компиляция production Core прошла в памяти через Roslyn Emit, сеанс `68008`, digest входов `9831851f0e1ab7c96486ab3027736a97720b0a57f3685f5efd7612d576e2aad7`. Охват 19 сборок и 362 исходника без GlobalUsings, включая Frontend.Roslyn (78), HWIR (24), Backend.Circt (14), Orchestration (39) и portable CLI (83). Использованы .NET 11.0 ref pack 11.0.1 и внешние DLL из CLI Debug. Проверка не включала MSBuild, анализаторы, Bridge compat, HardwareBridge, Studio, тесты или запуск скомпилированного кода.
- Через штатный `csharp-hls produce` с неизменённым pinned bounded RAM companion, `--result-format compilation-v1` и `--clocked-rtl CandidateOnly` подать static byte-метод с одной `byte[]`, одним `byte count`, исходным образом 4 байта и циклом `for (int i = 0; i < count; i++)`. В теле читать `mem[i & 3]`, записывать через ту же маску и читать значение после записи. После цикла вернуть накопленное или последнее значение. Проверить count=0, 1 и 255, изменение входов после захвата, повторное использование памяти следующей транзакцией, наблюдение loop-carried обновления при обходе маски, условный store, reset во время цикла и паузу enable в состояниях входа, тела и завершения.
- Сопоставить результаты и память с C# по завершённым транзакциям. Ожидать ровно один фронт завершения на транзакцию, удержание выхода между завершениями, верную петлевую Memory Phi и чтение версии последнего исполненного store. Проверить варьирующуюся длительность в пределах опубликованной верхней границы разрешённых фронтов, RTL и pin статуса CandidateOnly. При остановке enable `out_valid` держит значение до следующего разрешённого фронта.
- Проверить fail-closed отказ для немаскированного динамического адреса, алиаса, вложенного или изменяющего индукцию цикла, лишнего завершения и модифицированного входящего ребра FSM. Проверить, что отказ и отмена оставляют стабильную публикацию прежней. Отдельно подтвердить старый 1R/1W маршрут. Граница среза — одна регистровая память размером 2–16 байт, один цикл и один байтовый результат. Независимое доказательство эквивалентности RTL и timing остаётся отдельной работой.
## Передача на отдельную проверку · Architecture Synthesis Engine · 16.12.2026
Проверки ниже отложены. Закрепить исходники, toolchain, request, snapshot, constraints и артефакты каждого запуска. Генерация RTL, эквивалентность и физический timing требуют раздельных доказательств.
- **DEV-10/11/13/21, stateful temporal.** Через штатный `csharp-hls produce --result-format compilation-v1 --clocked-rtl CandidateOnly` подать один и тот же закреплённый direct packed, затем explicit clocked запрос с двумя зависимыми вычитаниями, входным значением и двумя обновляемыми полями. Сравнить прямой режим с `--temporal-unit sub`. Ожидать один физический `sub`, два issue slot, latency/II=4 разрешённых фронта, совместный commit и `out_valid`, фиксированные входы при их изменении в середине транзакции, hold при enable=0 в каждой фазе и приоритет reset. Сопоставить трассы транзакций с C#, проверить порядок операндов, зависимость через промежуточный mux, разные BuildId при общем ProjectId и pins HWIR/RTL/allocation, отказ при несовместимых типах и enable, а также сохранение прежней публикации при отмене. Добавить отрицательный admission для живого входа в issue cone, ссылки на будущий slot и неправильного маршрута out_valid. Объём проверки ограничен одним opcode, одной активной транзакцией и статической FSM. Timing, эквивалентность и post-synthesis ресурс проверить раздельно.
- **DEV-11/13/21.** Через HardwareVariantCompiler и csharp-hls produce с pinned constraints и автоматическим либо сохранённым расписанием подать pure C# root с выбором «p ? a + b : a + c» и вариант «p ? a - b : c - d». При двух доступных арифметических блоках сохранить параллельные ветви, при одном получить один физический блок с одним или двумя входными mux и полными зависимостями до HWIR и RTL. Сверить неизменность SemanticId/BirId, отличие architecture и problem digest, порядок операндов вычитания, cycle/ready, fan-out и scheduled-lineage. Старое расписание другой топологии, нехватка mux, нарушение периода, дополнительный потребитель ветви и несовместимые профили не должны дать ложного допуска. Отдельно проверить CSE двух roots, разные reset, dedicated/shared forwarding, произвольный порядок узлов, ROM и mux consumers. Ограничение — fixed II=1, без temporal sharing.
- **DEV-09/10/12.** Через AnalyzeMemorySsa подать reducible CFG с заголовком в первом исполняемом блоке, разными latch, прямым выходом и store/read на пересекающихся диапазонах. Для каждой Memory Phi сверить входы с реальными версиями выходов предшественников, loop-carried RAW/WAR/WAW и исключение только полностью перекрытых записей. Несвязный цикл, отсутствие выхода и irreducible CFG должны отказать. Проверка анализа не подтверждает исполнение петли или FSM.
- **DEV-09/23.** Через pinned ExtractBoundedRam проверить byte value = previous, условное чтение в local, guarded write и возврат local для OldData. Для записи с последующим разветвлённым возвратом проверить NewData, обе ветви store/bypass Memory Phi и hold. Сверить выбранный predecessor, BIR, interpreter, HWIR, RTL и сохранение байтов при отключённой записи. Phi не должен сам увеличивать persistent version. Проверить дубликаты и пропуски predecessor, подмену input version, operand после use, несколько disjoint targets с неполными или противоречивыми alias proofs. Срез source и HWIR ограничен 1R/1W.
- **DEV-04/05/24.** Через CSharpHlsProducerHost и CSharpHlsPackedPublication.ValidateArtifacts проверить DirectPacked, RAM и ExplicitClocked с compilation-v1. Сопоставить pinned stdout, manifest, индекс, companion, transition-provenance, HWIR и managed RTL. Отклонить legacy fallback, перестановку профилей, неверный explicit descriptor, RAM initial bytes, неожиданный schedule, смену root, digest и подмену после inventory. Различать project capture и опциональный csc-capture-binding. Проверить отказ и отмену без потери последней публикации. Типизированный отчёт остаётся CandidateOnly.
## Передача на отдельную проверку · ClockedCandidate и выходы CFG · 16.12.2026
- Через CSharpHlsCompileService подать закреплённые RAM, direct packed, explicit clocked и scheduled запросы с отключённым RTL и с managed CandidateOnly. Сопоставить canonical digest, SHA-256 файлов, исходный порядок портов, mappings, stages и CompilationResult/v1. Изменение исходных коллекций после передачи в scheduler, массива CopyHwir/CopyRtl или результата OpenDesign не должно менять кандидат. Повреждённый digest, отказ emitter и отмена до commit сохраняют предыдущий manifest. Отдельно проверить retained и automatic schedule для двух roots с общими и различными формальными входами, конфликтами типов и перестановкой reset. Кандидат не подтверждает эквивалентность.
- Через pinned bounded RAM request и ExtractBoundedRam подать guarded write, затем if (readEnable) return memory[address & mask] и возврат previous, вариант с else и инверсией условия. Сравнить с тернарной формой по эффектам Memory SSA, interpreter, HWIR и RTL при коллизии NewData, write-off, hold и разреженных масках. Для read-before-write через local сохранить OldData. Лишний эффект, третий выход, подмена guard, неограниченный адрес и обход write-join должны отказать. Срез ограничен byte 1R/1W, двумя прямыми выходами и семью блоками CFG с entry/exit. Исполнение отложено.
## Текущий локальный evidence
- 16.12.2026 · Architecture Synthesis Engine. Roslyn Emit в памяти завершился без ошибок в сеансе 6781. Набор входов Core зафиксирован перед компиляцией, SHA-256 последовательности абсолютных путей UTF-8 и бинарных SHA-256 текстов UTF-8 в порядке проектов и сортировки FullName, включая GlobalUsings, равен aa8891006adb5df6a1c6a2a9ba90dde96a9257a7ccf0c1aa57114aaed4ad6a99. После проверки HEAD Core 45b715e. Числа production-исходников без GlobalUsings — Contracts 10, HWIR 22, Bindings 11, Frontend.Abstractions 2, Backend.Abstractions 1, ToolBridge 18, Verification 29, RoslynSandbox 7, RoslynSandbox.Linux 7, Components 5, IP 14, HybridCPU 3, Backend.Circt 14, Frontend.Roslyn 76, Visualization 3, Visualization.Export 5, Orchestration 33, Visualization.Publishing 9, CLI 83. Portable CLI, net11.0 reference pack 11.0.1, внешние DLL из CLI Debug.
- 16.12.2026 · Host, сеанс 40466. Roslyn Emit в памяти без ошибок для Studio.Contracts 5, Model 10, Traces 13, RtlSource 8, WaveformViewers 6, Export 7, Integration 77 и ToolProviders 101. Оба сеанса исключали тестовые исходники и проекты. Эти проверки не включают MSBuild, анализаторы, HardwareBridge, запуск компилятора, replay, admission по результатам запуска и независимую верификацию RTL.
- 16.12.2026 · Core 23850a7 + совместное рабочее дерево, сеанс 78729. Roslyn Emit в память без ошибок для 19 production-сборок. Числа исходников без сгенерированного GlobalUsings каждой сборки — Contracts 10, HWIR 22, Bindings 11, Frontend.Abstractions 2, Backend.Abstractions 1, ToolBridge 18, Verification 29, RoslynSandbox 7, RoslynSandbox.Linux 7, Components 5, IP 14, HybridCPU 3, Backend.Circt 14, Frontend.Roslyn 76, Visualization 3, Visualization.Export 5, Orchestration 29, Visualization.Publishing 9, CLI 83. Использованы net11.0 ref pack 11.0.1, внешние DLL из CLI Debug, portable CLI без Bridge compat. Обычный dotnet build не стартовал из-за ошибки ресурсов Windows. MSBuild, анализаторы, HardwareBridge, Studio, тестовые проекты и исходники, запуск и проверка RTL этим результатом не охвачены.
- Core, локальный срез `efcc7d7` + рабочие изменения: in-memory Roslyn compilation session `83955` завершилась без ошибок для Contracts (10), HWIR (22), Frontend.Abstractions (2), Backend (14), Orchestration (24), Frontend.Roslyn (76), CLI (83) и трёх Core test hosts. Это проверка компиляции этих входов, не запуск hosts, тестов или полного SDK build.
- Core, focused session `42226`: `CheckSourceDerivedMemoryExecution` — PASS в collectible isolated ALC после in-memory compilation. Проверен source-derived путь C# → BIR → projector → HWIR admission → interpreter: OldData/NewData при masked address 5; guard-false hold/content; повторная активация от committed snapshot (version 2); отказ malformed short/oversized geometry, negative version и foreign target без частичного result/scalar/memory commit. Пустой snapshot допустим как начальное состояние. Это адресная проверка, не полный regression suite.
- Связанный срез Core, session `83955`: in-memory компиляция проверила типы и production-модули, включая Orchestration и CLI. Новые scheduling/cancellation fixtures P08 в `tests/CircuitWeave.P08.Orchestration/Program.cs` скомпилированы, но не запускались.
- HardwareBridge Capture: in-memory компиляция 9 production source files и четырёх контрактных test files. Runtime/SDK build не запускались.
- Studio scheduled Host → Integration consumer: in-memory Roslyn type compilation прошла для ToolProviders (102 source files) и Integration (78), 0 ошибок. Это не запуск Studio-тестов или приложения; `CircuitWeave.Studio.WinUI` исключён из работ.
- Нет полного SDK build. Остальные regression tests, ADC replay и Studio runtime не запускались. Никакой backend или compile-only результат не присваивает RTL статус независимой верификации.
- 16.12.2026 · Core `60fde452` с рабочими изменениями, сеанс `58566`, digest снимка входов `df936482b8de7b585c0f1f39a89c8eba9613974934ce45af4e2b0c28ebd07895`. Roslyn Emit в памяти прошёл для 19 production-сборок и 356 исходников без учёта сгенерированных GlobalUsings. Охват — Contracts, HWIR, Bindings, Frontend.Abstractions, Backend.Abstractions, ToolBridge, Verification, RoslynSandbox, RoslynSandbox.Linux, Components, IP, HybridCPU, Backend.Circt, Frontend.Roslyn, Visualization, Visualization.Export, Orchestration, Visualization.Publishing и portable CLI без Bridge compat. Использованы ref pack net11.0 11.0.1 и внешние DLL из CLI Debug. MSBuild, анализаторы, HardwareBridge, Studio, тестовые проекты, запуск CLI и проверка RTL исключены.
## Активная очередь
| ID | Проверка | Условие принятия | Текущий статус |
|---|---|---|---|
| T01 · CW-AUD-37/50, F02c | Logical storage identity, helper aliases, вложенные getter/setter и межпроцедурные эффекты | Разные доказанно независимые receiver paths сохраняют отдельные версии; потенциальный alias или выход ссылки за контракт fail-closed. Проверить упорядоченные эффекты и exit/phi semantics. | Источник и fixtures проверялись; runtime на текущем срезе не запускался. |
| T02 · CW-AUD-53 | Ранний return, вложенные ветви, записи и удержание полей | Один путь выбирает scalar return и все регистры; сопоставить C#, BIR, HWIR и RTL reset/enable/hold; неполный выход и неподдержанный CFG отвергаются. | Не запускалась. |
| T03 · CW-AUD-49/51/55 | HardwareBridge writer → Core → Studio → Host для v1/v2/v3 | Проверить reset/null/отсутствующие поля, receiverDomain, CLR type, returnPort, generic arity, повторные ключи и несовместимые версии через production route. | In-memory compile части срезов есть; полный production route и runtime отказов не проверялись. |
| T04 · CW-AUD-38/39, DEV-06/07 | Snapshot, несколько roots, повторный запуск, конкурирующие lease, release, quota и cancellation | Root меняет request, не snapshot; stale lease отвергается; проверить PID/creation time, response/source/metadata/analyzers/dependencies/configs/additional/embedded files/parameters/generated outputs. Неполное наблюдение остаётся DiagnosticOnly. | Source/fixtures не заменяют текущий runtime gate; не запускалась. |
| T05 · CW-AUD-40/41/42 | Terminal latency и multi-output, включая scheduled/RAM результаты | Сверить retained bytes SHA с external pin/stdout/provenance/request; проверить 1/64 stages, неверный II/latency, отсутствующий provenance, повреждённые assignments, RAM image и ports. | Fixtures не запускались; retained-byte correlation и независимая RTL-проверка открыты. |
| T06 · F06, F11, RF6-F03 | Cancellation, Receipt, policy, Catalog, explicit Prototype и atomic publication | Сверить request/snapshot/toolchain/policy/manifest/artifacts; подмены блокируют admission; cancellation/refusal сохраняют последнюю принятую публикацию. Проверить caller token по Host→scheduler→publisher. | Core in-memory compile session `83955`; P08 cancellation cases скомпилированы, но runtime не запускался. End-to-end publication остаётся открытой. |
| T07 · CW-AUD-32/33 | Свежий неизменённый stateful C# project до UIv2 | Один комплект run/request/snapshot pins, exact symbol, BIR, schedule при наличии, HWIR, RTL и загруженный design; зафиксировать CandidateOnly и границу независимой проверки. | ADC/Studio replay не запускался. |
| T08 · CW-AUD-25/28/44/47 | Legality, ROM/RAM, loop-carried dependencies, forwarding | Сверить interpreter/projector/materializer; bounds, alias, ROM immutability, read-during-write, stage-valid/reset, II и resource conflicts. | Адресный memory runtime check прошёл в session `42226`; полная матрица и аппаратный результат не проверялись. |
| T09 · F12, CW-AUD-52, S06–S08 | Cancellation/cleanup, Yosys timeout, simulation/waveform, OpenROAD | Зафиксировать owner, timeout, design identity/runtime closure и отдельный исход каждой стадии. | Не запускалась. |
| T10 · RF6-F04, CW-INT-01/06, CW-AUD-45/60 | Незакрытые build, checkout и hosted regressions | Для каждого job указать актуальную ревизию, ОС, диагностику, состояние входов и первичный receipt; не переносить старый отказ на новое дерево. | Полный SDK build и текущий полный suite отсутствуют; требуется актуальная адресная проверка. |
| T11 · DEV-14–18 | Иерархия, cache invalidation, stall/flush и выбор варианта | Target/constraints/toolchain/policy changes инвалидируют зависимые артефакты; сохранить transaction order/single commit и корректный выбор варианта. | Не запускалась; нужна mapped positive/mutation matrix. |
| T12 · DEV-08/09 | RAM `BindRead` polarity, guarded read, scheduled datapath roots/forwarding | Active-high/low: admission, initial image, output binding, write-before-read collision и отказ неверной полярности. Scheduled roots drive физические outputs по порядку; отсутствующее dependency edge не допускает operand до readiness. | Fixtures скомпилированы в Core session `83955`; не запускались. |
| T13 · DEV-08/15/09 | Sparse bounded-RAM masks, snapshot graph reuse, scheduled auxiliary availability и non-operation returns | Depth 16 принимает mask 5 со signed-32 formal ingress и AND address nodes; full-range mask 15 может использовать narrow port; mask 16 отклоняется. Graph content переиспользуется между roots, run/request/evidence/lease остаются per-run. Отвергать operand до readiness и mismatched root drives. | Memory runtime check session `42226` покрывает лишь source-derived memory semantics; остальные T13 cases не запускались. |
| T14 · AD-01–07 / DEV-04/05/07/15/19/20/24 | `HardwareCompiler` typed domain, `HardwareVariantCompiler`, schedule persistence/resume | Проверить typed outcomes и profile extensions, cancellation/backend/publication outcomes, сохранение последней публикации и отказ независимого verifier. Проверить `--schedule-store` и `--resume-schedule` по SHA после нового процесса, tampered/missing certificate refusal и соответствие BIR/problem pins. На одном HardwareSemanticGraph сменить только emitter. Ожидать повторное открытие валидированного HWIR и новый RTL без переноса evidence. Проверить вытеснение при 4 записях или 16 МиБ. Через --stage-store и --resume-stage проверить Schedule/HWIR/RTL, отказ при повреждённом manifest/bytes, несовместимые зависимости, пропуск solver/materializer, смену emitter и сохранение HWIR на backend failure. На отмене проверить согласованность записи и сохранение последней публикации. Для новых checkpoint измерить ноль вызовов Roslyn projection при reopen BIR и ноль вызовов Compose при reopen Architecture; сверить порядок design, logical lineage, target/constraints, несовместимые roots, bindings и toolchain. Для прежнего формата ожидать повторный расчёт ранних стадий. R4-F11, compiler domain / CLI: для закреплённого fixed-pipeline запроса вернуть версионированный failure envelope из CSharpHlsCompileService с CompilerOutcome.BackendFailed, PublicationOutcome.NotRun, diagnostics, stage keys и доступом к уже валидированным BIR, Architecture, Schedule и HWIR. Текущий CWHLS2018 сообщает Refused и может содержать checkpoint/HWIR digest, а Host завершает nonzero процесс до типизированного чтения. Для cancelled прогона ожидать отдельный outcome, отсутствие новой публикации и сохранение последней принятой. R4-F07, compiler domain: предоставить полный mapping исходных BIR операций на retained physical scheduling certificate, FU instances и HWIR. Проверить две удалённые logical операции на одном FU, guards, input MUX, полное членство и отказ при подмене certificate или источника. | Новые API присутствуют; runtime и crash/recovery ещё не подтверждены. |
| T15 · DEV-06/07/15/20 | HardwareBridge durable authority, retention, leases, segmented snapshot и collection | Проверить corrupt ledger, abandoned pending file, capacity, expiry при полной локальной квоте, неверный authority key, replay и clock rollback после наблюдения expiry. Проверить segmented `ReadSnapshot`, `PinProject` / `UnpinProject`, lease-vs-retention semantics, ReplaceProjectPin с устаревшим pin или истёкшей заменой, GC при активном reader/crash recovery и anti-rollback authority. R4-F10, Studio Host/HardwareBridge: открыть принятый design A, получить lease для B, проверить атомарную замену при ожидаемой identity A, сохранение pin A и design A при отказе, cancellation или гонке с третьим capture, release после закрытия. | Pin/unpin и segmented read реализованы; lifecycle, quota/expiry, crash recovery и rollback остаются будущими проверками. |
| T16 · DEV-08/10/11/15/19B/21/22 | R4-F02 schedule identity, forwarding variants, resource mapping and S03 lineage navigation | Compare dedicatedForwarding=true/false on one schedule key and reopen the same SHA-addressed verified schedule certificate against BIR/problem pins and assignments. Compare retained HWIR/RTL through --compare-forwarding. Compare shared/replicated registers under fanout, reset/hold and alias logical origins. In UI select a scheduled operation and require navigation to its HWIR node only when accepted Catalog key, manifest/design, active graph and digest match; stale selection must be refused or refreshed. Mutate to wrong manifest/design/node and test forwarded aliases. Do not conflate LogicalValueId with operation/FU identities. | Schedule store/resume, forwarding comparison and S03 source navigation are connected. Production build failed to start due to Windows process resource exhaustion, runtime not run. Navigation guards and certificate reuse remain unverified. Complete LogicalOperationId → PhysicalOperationId → FunctionalUnitId lineage is absent from producer contract. |
| T17 · AD-03–05 / DEV-04/05/18/19/24 | Diagnostic v1, transport pins и target-aware synthesis | Для RAM/packed/explicit проверить producer/consumer diagnostic v1, tampered provenance/constraints/artifact refusal, transport legacy checks и отсутствие автоматического admission у CandidateOnly даже после публикации. Для ExportSnapshotAddressed → --snapshot-input сверить исходный request pin по трём сегментам и отказ при смещении границы snapshot даже при том же общем SHA-256. Target changes должны влиять не только на identity, но и на выбранную физическую реализацию через ресурсный каталог. | Будущая transport/integration verification. Target-aware synthesis не считать реализованным по одному target key. |
| T18 · AD-01–07 / DEV-04/05/06/15/19/24 | Host lifecycle stages, variants, schedule resume и publication | Через Host проверить stage output gates, отсутствие publication при --stop-after и сохранение старой публикации при отказе, stale approval и graph substitution. `CompileVariantsAsync` подтверждает общий graph и разные invocation identities. Через CLI проверить --resume-schedule по digest ключа Schedule в новом процессе, snapshot-addressed transport с полным request pin, portable fallback для wrapped, ограничения размера и UseSnapshotAddressedTransport=false для старого producer. Проверить stage-only checkpoint export и resume через EnableStageCheckpoints, запрет подмены файла по ожидаемому SHA-256 и отказ при повторном использовании approval после смены checkpoint. Проверить переход Schedule → HWIR и HWIR → RTL между изолированными вызовами с constraints без certificate. Проверить Host RunAsync с ResumeCheckpoint и StopAfter=null: новый approval, изолированный producer, pinned constraints и заново опубликованный retained-schedule, отказ при изменении поля либо digest, CandidateOnly, прежняя публикация при отказе. T18, saved scheduled publication: принять pinned scheduled CompilationResult/v1 с lineage через обычный Host, завершить Studio и открыть тот же manifest по Open и Recent. Ожидать те же manifest/request/snapshot, architecture ID, корни, schedule SHA-256 и assignments в Catalog; Reload проверяет их повторно. Проверить подмену manifest, HWIR/RTL, inventory/lineage, producer/toolchain/policy, повреждённую или отсутствующую локальную запись, дубли полей и неверные длины. Ожидать отказ до commit и сохранение ранее принятого дизайна. Проверить старый loose sidecar без локальной записи, отмену и сбой атомарного сохранения. Runtime не подтверждён. | R4-F09: UIv2 открывает .cw-schedule по stage key через --resume-schedule, а .cw-stage через отдельный --resume-stage. Оба пути подключены в исходниках, runtime не подтверждён. Проверить на Host, что approval pins schedule bytes и stage key, повторный процесс принимает точный request/null-cert constraints, а modified request/checkpoint, missing/corrupt/incompatible запись отклоняется fail-closed. Проверить Schedule → HWIR/RTL с сохранением предыдущей публикации при отказе/отмене и отдельные outcomes. Проверить accepted DesignCatalog → ProjectOverviewPage discovery, отображение retained timing/II/capacity/issue interval и certified assignments/start cycles/null unassigned. Проверить selection и resume derives null-certificate constraints из выбранного retained schedule. Проверить Host API separation: RunAsync(stage preview) и RunStageAsync(publication preview) отказывают до исполнения, в том числе с ResumeCheckpoint, stale approval и новым invocation. T18, saved variant workflow: сохранить две scheduled publications одного root с общим Core snapshot, root, profile, SemanticId и BirId и различными request-derived ProjectIds, затем после перезапуска проверить список по локальным locator/Recent; ProjectId не использовать как grouping key. Требовать одинаковый profile, snapshot, root, SemanticId/BirId и distinct ArchitectureId, schedule/HWIR digest. Cross-profile варианты должны оставаться раздельными до общего comparison contract. Сверить latency, II, назначенные экземпляры и назначения против проверенных schedule и HWIR, выбрать B и вернуться к A. Проверить отсутствие чужого root, изменённого snapshot, чужого profile и дублирующего architecture, подменить manifest/schedule/HWIR после Refresh и ожидать отказ с сохранением принятого workspace. Проверить границу в 24 пути. Atomic project pin replacement остаётся открытым. R4-F24: через выбор Publication в обоих UIv2 маршрутах взять .cw-stage, исходный request и schedule constraints. Проверить новый one-use approval, отдельные pins approved constraints и произведённого retained schedule, CandidateOnly в Catalog и повторное открытие сохранённого результата. Подменить checkpoint, constraints digest, поля retained schedule и certificate/lineage; ожидать отказ до commit и сохранение прежнего workspace. R4-F27: оба неверно выбранных API отказывают перед запуском. Build не стартовал из-за нехватки системных ресурсов Windows; runtime не подтверждён. |
## Ограничения и следующая проверка
Следующий адресный прогон должен запускать новые T12/T13 и P08 regression cases на текущем срезе, когда доступен обычный .NET SDK. Затем нужны полный Core build/suite и отдельные текущие HardwareBridge/Studio production-route проверки. Требуются также qualified Linux host и закреплённые подписанные inputs для CWHLS1017 ADC. До этих проверок compilation-only результаты остаются compilation-only; для них нельзя заявлять runtime PASS.
## Незакрытый Actual8080 ADC путь · CWHLS1017
- На неизменённом `emu8080.Core/Ops.cs` провести подписанное наблюдение генераторов на квалифицированном Linux-маршруте с закреплёнными входами и проследить admission → compile → canonical HWIR → RTL → принятая публикация. Проверить carry/no-carry, flags, instruction counter, return byte и parity lookup.
- Проверить layout при неиспользуемом нескалярном поле и отказ при обращении к нему; закрепить request/project/artifact pins и статус evidence.
- После Host integration проверить общий `CompilationResult/v1`, cancellation до scheduler/publisher, сохранение предыдущей публикации и несколько roots на одном snapshot.
- Провести отдельный non-WinUI Studio UIv2 replay опубликованных артефактов и сверить точные pins. Сейчас ADC и Studio runtime не запускались; необходимый Linux host и подписанные pinned inputs недоступны.
## R4-F19 · Persistent typed RAM/FSM BIR resume
- Через разрешённый ProducerHost сохранить RAM/FSM BIR, открыть тот же checkpoint с новым approval и получить CandidateOnly. Сопоставить DAG отчёта с закреплённым манифестом и checkpoint SHA-256 с provenance. Повторить с повреждённым отчётом, несовпадающим DAG и прежним approval. Для R4-F27 оба неверно выбранных API должны отказать до запуска Core, включая scheduled resume с terminal stage и RAM/FSM publication preview в RunStageAsync.
- R4-F22 implementation теперь предоставляет отдельные RAM/FSM BIR, Architecture и HWIR checkpoints; подтвердить перечисленные ниже production сценарии отдельным verification agent.

- Запустить bounded RAM и CandidateOnly transaction-FSM через production `csharp-hls produce` с `--stage-store <absolute-private-directory>` и остановкой на BIR; в отдельном процессе открыть каждую запись через `--resume-stage <checkpointSha256>` с теми же pinned snapshot, roots, bindings, profile и toolchain. Сверить версию и canonical typed BIR, CFG/predecessors, значения, упорядоченные эффекты, guards, region/version links, Memory Phi и source provenance с исходным результатом; для общего поддерживаемого подмножества сравнить нормализованное представление RAM и FSM. Инструментировать production entry boundary и подтвердить ноль вызовов frontend/Roslyn projection при повторном открытии сохранённой typed BIR. Ограничить вывод ровно сохранёнными типами и admission profile.
- Повторить reopen с неверным SHA содержимого, изменённым snapshot/pin, root/binding или профилем, отсутствующей/повреждённой записью и несовместимой версией BIR; каждый случай должен завершиться fail-closed до materialization/публикации. Через Host production API проверить полный путь: PrepareAsync с CSharpHlsMemoryBirInput(StopAfterBir:true), RunStageAsync export checkpoint SHA/bytes; затем тот же одобренный request, новая approval и PrepareAsync с StopAfterBir:false + ResumeCheckpoint CSharpHlsStageCheckpoint(sha,bytes), после чего RunAsync публикует CandidateOnly. Сверить pinned request/snapshot, RAM companion, producer, run и checkpoint SHA в отчёте и provenance; подтвердить, что опубликованные BIR/HWIR происходят из resumed checkpoint и что Host не запускает повторный frontend extraction. При отказе/отмене до commit последняя публикация и workspace state неизменны. Негативно проверить подмену каждого pin, checkpoint bytes/SHA, отсутствие companion, повторное использование approval и повреждение публикационной записи — все отказы до commit.
- На текущем коде Core поддерживает межпроцессное reopening RAM/FSM BIR, Architecture и HWIR checkpoints. Runtime verification отложен. Host остаётся ограничен BIR resume: Host continuation через Architecture/HWIR до CandidateOnly RunAsync не реализована. Не считать кодовую реализацию подтверждением исполнения; проверки выполняет отдельный verification agent.



## R4-F22 · RAM/FSM BIR до materialization и отдельные Architecture/HWIR stages
- Production вход: bounded RAM и CandidateOnly Transaction FSM requests с закреплёнными snapshot, roots, bindings, profile/toolchain; `csharp-hls produce --stage-store <private-dir> --stop-after bir`. Ожидание: stage result содержит SHA typed BIR и DAG dependency keys; перехваченный frontend/materializer вызов показывает, что extraction завершён без HWIR design, а HWIR writer/materializer не вызываются. Сверить, что BIR содержимое и ключ сохраняются при выборе существующей альтернативной RAM/FSM физической реализации, когда семантические inputs совпадают. Ограничение: только поддерживаемые bounded RAM/FSM admission shapes.
- В отдельном процессе открыть BIR checkpoint с теми же закреплёнными inputs, затем остановиться на `architecture`. Ожидание: BIR checkpoint переиспользован без Roslyn/frontend projection; Architecture получает отдельный SHA-addressed entry с dependency на BIR, выбранной существующей bounded-RAM или Transaction-FSM strategy и без HWIR bytes. Повторить прямое открытие Architecture checkpoint и проверить равенство manifest/stage keys.
- Продолжить из BIR и Architecture checkpoints до `hwir`. Ожидание: materializer запускается только при переходе Architecture → HWIR. Для сохранённого HWIR checkpoint повторное открытие запускает текущую fail-closed HWIR validation, но не вызывает materializer; provenance и terminal stage keys совпадают с pinned DAG. Это проверяет повторное открытие, а не эквивалентность дизайна.
- Совместимость: открыть закреплённый legacy memory BIR v1 fixture и убедиться, что decoder сохраняет прежнюю integrity проверку canonical HWIR digest при materialization. Новые BIR записи должны иметь текущую версию envelope. Негативно подменить каждый SHA, dependency key, schema/version, strategy, request/snapshot/input pin; проверить отсутствующий/повреждённый объект и несовпадающий checkpoint stage. Ожидание: fail-closed до следующей стадии и без изменения последней публикации/workspace.
- Host integration debt: через разрешённый Host проверить текущие BIR-only export/resume path и подтвердить границу: Host не заявляет Architecture/HWIR resume. Затем после реализации Host continuation отдельно проверить BIR → Architecture → HWIR → CandidateOnly publication с новым approval, pinning BIR/Architecture/HWIR checkpoint identities, сохранением предыдущей публикации при отказе/отмене и без повторного frontend extraction. До подключения этого Host path ожидаемый статус — deferred, не PASS.
- Все пункты требуют отдельного runtime verification; в этой модернизации тестовые исходники и test hosts не запускаются и не изменяются.
## Studio UIv2 stage-result navigation · 17.12.2026 · NotRun

Inputs: two distinct successful approved Core stage invocations with different roots and architecture identities; for each, capture the Host-returned `StageKeys`, stage digests, dependency edges and available checkpoint/Schedule bytes. Select each observation in the ordinary `HardwareSourceExportDialog`, export its checkpoint/Schedule, and require exported bytes/digest to match exactly the selected observation. Then begin another invocation and exercise both nonzero Host exit and cancellation after a previously completed observation is selected; require the earlier selection and its export action to remain available and unchanged. Add enough successful results and byte payload to exceed the four-entry / 128 MiB dialog-local cap; require deterministic bounded eviction, no stale selection and accurate availability status. For every retained DAG, verify Architecture and Schedule depend on BIR and HWIR depends on both Architecture and Schedule; refuse malformed/missing dependency keys. Distinguish same-invocation stage data from prior successful invocations/roots. A nonzero Host exit currently throws before producer-result parsing, so this case must report no recovered partial result for the failing invocation; only prior dialog history remains selectable. Build was blocked before process start by Windows resource exhaustion; tests and UI host were not run. WinUI and ADC are excluded.

## R4-F07 · Conditional operation to physical FU lineage · NotRun

Inputs: pinned Core request/capture and original BIR with a conditional expression whose true and false branches contain distinct logical operations that can share one compatible FU; include a control with two different roots/operations to ensure membership is complete. Capture `scheduled-lineage/v1` including `variant.Profile.ConditionalUnits`, emitted physical architecture/allocation, schedule certificate and HWIR artifact from the same approved run. Expected contract: preserve original-BIR logical operation IDs and prove their complete membership; bind each logical ID to the rewritten physical operation, mux/selector/result and exact resource class plus FU instance `(ResourceId, resourceInstance)`, schedule assignment and HWIR node. Several logical branch operations may reference the same physical FU. Integration must reject a missing/extra/duplicate logical member, foreign BIR identity, changed allocation, dangling/duplicate physical ID, wrong FU instance, missing schedule assignment or HWIR node, and any digest/provenance mismatch before Catalog admission. UI should expose both original operations/guards and their shared mux/FU while preserving physical scheduling certificate identity separately from logical BIR identities. Current Integration reader ignores `conditionalUnits`; no runtime or independent verification is established. Coordinate any schema/API extension with compiler-domain owners before consumer changes.

## upd6 §34 · Shared ADD и MUL из общего RAM BIR

- Через штатный produce из одного закреплённого cyclic BIR получить dedicated, add, mul и `--architecture temporal --architecture-unit add,mul`. В комбинированном варианте требуются физические FU обоих opcode, отдельные пары operand mux, неизменный BIR digest и совпадающие pins HWIR, lineage и loop witness. Сверить fresh и resume Architecture/HWIR, scalar и straight RAM admission, подмену opcode одного FU и отказ при отсутствии независимой пары одного ресурса.
- Проверить зависимости ADD→MUL и MUL→ADD в одной фазе, включая передачу через запись и чтение банка. Общий набор выбранных операций должен исключать комбинационную обратную связь. Сопоставить исполнение обоих HWIR с reference transaction при reset, stall и completion. Выбор групп консервативен, ADD обрабатывается первым. Multi-cycle и overlap вне этого среза.

## upd6 §34 · Многотактовый MUL в cyclic RAM

- Через produce с `--architecture temporal --architecture-unit mul3` получить plan, HWIR и publication из того же bounded BIR, что dedicated и обычный mul. Проверить сохранение тайминга 3/3/4 в Architecture, resume и lineage, связь hardware result register с исходными SSA uses и физические launch/low/high/commit phases.
- Сверить wrapping 32/64-bit произведения, включая отрицательные операнды, перенос и переполнение. При stall на каждом фронте и reset посередине проверить удержание или сброс partial/result, отсутствие преждевременной записи банка и completion. Проверить phi на входе расширенной фазы и после обратного ребра. Отдельно сверить физический enabled-edge ceiling и отказ при подмене timing, opcode, phase или HWIR pin. Перекрытие транзакций не предусмотрено.

## upd7 · R4-F34 и R4-F36 · signed mul3

Для одного закреплённого cyclic RAM/FSM BIR с независимыми умножениями в двух и более фазах вызвать штатный produce с temporal/mul3 для int, uint, long и ulong. Сопоставить fresh, resume Architecture и resume HWIR. Ожидать допуск mux исходного типа, bitcast в unsigned на обоих входах, unsigned частичные произведения, возврат в тип результата и согласованные pins публикации. Добавить случаи с отрицательными операндами, старшим битом, переполнением, stall между low/high и reset перед commit.

Для структурной проверки сохранить допустимые HWIR-типы, но подменить маску, величину или направление сдвига, вход суммы, обратную связь hold, направление slice mux либо фазу launch/low/high. Ожидать отказ MatchesPlan до публикации и сохранение прежнего manifest. Отдельно подменить signedness входного mux при неизменном выходном регистре. Проверка исполнения и независимая сверка RTL ведутся отдельным заданием.

## upd8 · R4-F35 · Отображение физических фронтов на BIR

- Из одного закреплённого cyclic BIR с условной записью и двумя независимыми умножениями собрать dedicated, temporal и mul3 через fresh и resume. Для ClockedCompilationOutcome.Execution сопоставить номера фаз с PC в HWIR и executionMap в ram-allocation.json, сверить request/snapshot/BIR/HWIR и manifest pins.
- Сопоставить каждый разрешённый фронт с HWIR/RTL. В idle входы сэмплируются один раз. На CaptureOperands, CaptureLowProduct и CaptureResult счётчик физических фронтов растёт, логический snapshot и банки удерживаются. На CommitBlock должен выполниться один переход BIR с выбором phi и упорядоченными эффектами. Проверить выход цикла, результат и зарегистрированный out_valid, повторную транзакцию, stall на каждой фазе, reset при enable=0, отмену и сохранение исходного snapshot. Нужна независимая сверка значений внутренних partial/result registers.

## upd8 · Автоматический выбор BIR предка RAM/FSM

Через produce передать --stage-store и --resume-stage с адресом cyclic Architecture v3 или его HWIR. Из dedicated выбрать явно temporal add,mul либо mul3, затем из temporal выбрать fsm и другой opcode. Проверить остановку на Bir, Architecture, Hwir и полную публикацию. Ожидать тот же BirCheckpointSha256, новый физический граф, отсутствие повторного source extraction и сохранение исходной ветки. При совпадающем выборе действует точный resume. При подмене request/snapshot, начальных образов, адреса родителя, payload, графа зависимостей, allocation или HWIR ожидать отказ и сохранение прежней публикации. Также проверить отмену, отсутствие родителя, несовместимую схему и запрос без явного выбора архитектуры.

## upd8 · Stateful variant set из сохранённого BIR

Через штатный csharp-hls produce передать закреплённый cyclic RAM request, --architecture ram-variants --stage-store DIR --resume-stage BIR_SHA256 --stop-after hwir. Исходный root должен содержать независимые пары ADD и MUL между фазами, MUL шириной 32 или 64. Ожидать один ram-variant-set/v1 с тремя строками dedicated, add,mul, mul3, едиными request/snapshot и BIR pins и отдельными Architecture/HWIR checkpoint addresses. Открыть каждый checkpoint через его одиночный режим и сверить canonical digest, allocation, метрики, logical/physical bounds и publication lineage. Убедиться в отсутствии повторного frontend extraction.

Проверить отказ для чужого request/snapshot, straight RAM, Architecture/HWIR вместо Bir, подмены parent digest, неподдерживаемой пары или ширины, несовместимых CLI опций и отмены между вариантами. Частично записанные immutable checkpoints допустимы, успешный неполный набор и замена предыдущей публикации недопустимы.

## upd8 · RTL и публикации RAM variant set

Запустить штатный produce с закреплённым cyclic request, --architecture ram-variants --stage-store DIR --resume-stage BIR --result-format compilation-v1. Сверить три отдельных manifest, общий BIR и request/snapshot, адреса Architecture/HWIR, digest RTL и связи allocation, architecture lineage и loop witness каждого варианта. Повторить при отказе эмиттера и отмене во время подготовки. До первого commit должны быть готовы все три RTL. При отказе во время публикации проверить, что каждый завершённый manifest остаётся целостным. Публикации атомарны по отдельности. Независимое сравнение RTL остаётся отдельным долгом.

## upd8 · Атомарная публикация набора RAM/FSM

Через produce с ram-variants, BIR resume и compilation-v1 опубликовать набор дважды. Проверить общий ram-variants-<requestSha256>.json, digest ответа, отдельный каталог поколения, три дочерних manifest и их HWIR/RTL, allocation, loop-bound и architecture lineage pins. В параллельных запусках читатель должен видеть целое поколение. Прервать эмиссию, запись каждого дочернего manifest и общий commit до File.Move. Старый общий manifest и все указанные им файлы должны оставаться побайтово прежними. После успешного File.Move отмена не отзывает commit. Проверить подмену дочернего manifest, запрет reparse point и сохранность одиночной публикации. Незавершённые поколения могут остаться на диске, их сборка мусора вне этого среза.

## upd8 · Открытие опубликованного RAM variant set

Подать штатному open-ram-variants общий manifest и внешний SHA-256. Ожидать Opened для dedicated, add,mul и mul3 при отсутствии исходников и stage store. Сверить дочерние manifest, инвентари, байты HWIR/RTL, checkpoint pins и связи allocation, architecture lineage и loop witness. Проверить отказ при подмене каждый раз одного digest, файла или связи, перестановке вариантов, повторном ключе JSON, выходе из snapshot и reparse point. При параллельной публикации старый pin должен соответствовать целому поколению или приводить к отказу, если общий manifest уже заменён.

## R4-F26.a · csharp-hls produce и HardwareBridge

- Собрать production CLI с абсолютным BridgeCaptureProject. Получить request и retention manifest из штатного reopen и закрепить SHA-256 обоих файлов. Запустить produce с --stage-store, --bridge-workspace, --bridge-key-file, --bridge-retention-manifest и --bridge-retention-sha256. Проверить RAM BIR, варианты RAM и scheduled checkpoint, включая первый commit и повтор с уже существующим файлом.
- На успешном commit сравнить SHA-256 локального checkpoint с ключом корня в HardwareBridge. Убрать только локальную копию в изолированном fixture и проверить --resume-stage через удерживаемый граф. Повреждение локальной копии должно приводить к отказу. Сверить результат GC при --bridge-collect true для двух проектов с общими зависимостями.
- Проверить несовпадающий request digest, устаревшие pins, смену pin между admit и commit, отсутствие opt-in сборки, превышение лимита размера HardwareBridge и отказ записи в обеих точках. При отказе публикации корня возможен уже сохранённый локальный checkpoint. Его повторная фиксация должна повторить вызов HardwareBridge. Локальное checkpoint-хранилище имеет отдельную квоту и свой жизненный цикл.

## upd8 · Сравнение опубликованных RAM-вариантов

Через compare-ram-variants передать общий manifest и его внешний SHA-256. Без исходников и stage store сверить три строки, количество HWIR операций, FU, mux и регистров, структурный минимум и верхнюю границу enabled edges, declared II ceiling и FU timing 3/3/4 для mul3. Подменить metrics, timing ceiling, allocation, lineage, HWIR/RTL и pins дочерних манифестов. Ожидать отказ всего сравнения. Отдельно проверить, что структурные значения не выдаются за измеренную задержку или mapped area.

## R4-F26.a · порядок фиксации и локальный GC

Эти сценарии уточняют порядок для opt-in Host. Core сначала записывает временную копию, затем фиксирует корень и граф в HardwareBridge и только потом открывает локальный checkpoint через rename.

- Прервать процесс до записи корня, после commit HardwareBridge и до rename, после rename. В первом случае новый локальный checkpoint не должен быть доступен. Во втором случае должен работать --resume-stage по digest сохранённого checkpoint из HardwareBridge. В третьем случае должны совпадать байты обоих экземпляров. Повторный commit идемпотентен. Проверить отдельно ранее существовавший checkpoint при отказе регистрации.
- Запустить --bridge-collect true с локальным хранилищем, где есть дубликат удерживаемого checkpoint, Core-only checkpoint, checkpoint другого проекта и повреждённая копия. Допустимо удалить только байтово равный дубликат текущего проекта с полной читаемой транзитивной замкнутостью. Повреждение должно дать отказ для затронутого файла. Прочитать удалённый дубликат через обычный --resume-stage.
- Проверить два процесса с одновременными commit, локальным GC, заменой или снятием pin и workspace GC. Порядок блокировок Host → HardwareBridge должен удерживать привязку во время удаления копии. После явного снятия pin удерживаемый checkpoint может стать недоступен. Проверить поведение на Windows и Linux при параллельном чтении и сбоях I/O. Сборка не охватывает отдельный ScheduleStageStore.

### upd8 — резервирование общих FU на циклическом CFG
- Вход — штатный csharp-hls produce --architecture ram-variants --stage-store DIR --resume-stage BIR --result-format compilation-v1, затем compare-ram-variants --manifest PATH --manifest-sha256 PIN. Сравнить новый и восстановленный планы. Ожидать пустой unitReservations у dedicated, capacity=1 и 0/1/1 у комбинационных ADD/MUL, 3/3/4 у mul3. Проверить минимальное расстояние между запусками по разрешённым фронтам на соседних фазах, через обратное ребро к тому же use и через несколько расширенных фаз. Расширение одной фазы с несколькими FU учитывать один раз. При отсутствии пути между запусками ожидать null.
- Проверить отказ при дублировании unit, SSA result, original node или фазы внутри FU, неизвестном successor и несовместимых occupancy/II, включая согласованно перепинованные артефакты. Сохранять предыдущую публикацию. Структурный минимум не учитывает выполнимость предикатов, межтранзакционный интервал и физический timing. Исполнение отложено.

### upd8 — двухканальные shared ADD/MUL в cyclic RAM
- Вход — csharp-hls produce с закреплёнными request, snapshot и producer, --architecture temporal --architecture-unit add2,mul2 --stage-store DIR --resume-stage BIR. Использовать цикл с двумя независимыми ADD и двумя независимыми MUL в каждой из двух фаз. Для --stop-after architecture и hwir ожидать два channelPools, у каждого capacity=2, peakConcurrentIssues=2, уникальные channelIds. В HWIR сверить четыре физических FU, отдельные деревья обоих операндов, fallback и потребителей каждого канала. Дополнительные несвязанные операции могут остаться dedicated.
- При --result-format compilation-v1 сверить pins ram-allocation, lineage, HWIR, RTL, Architecture и HWIR checkpoint, BIR и snapshot. Повторить с восстановлением и сменой add,mul → add2,mul2 → mul3 на совместимом входе. BIR общий, физические ключи различны, одинаковый HWIR digest допустим при одинаковом binding. Проверить старый тройной ram-variants и compare с прежними manifest без channelPools.
- Отказ при нехватке второй совместимой линии, зависимостях через memory/control, подмене канала, mux, opcode, checkpoint или метрик. Сверить hold/reset, одновременную выдачу обоих каналов, завершение и сохранение последней публикации при отказе и отмене. Статическая привязка без динамического арбитража. Исполнение отложено.

### upd8 — ram-variant-set/v2, четыре варианта из одного BIR
- Вход — штатный csharp-hls produce с закреплёнными request, snapshot и producer, --architecture ram-variants --stage-store DIR --resume-stage BIR. Циклический RAM с независимыми парами ADD и MUL в двух фазах, совместимыми с mul3. Для --stop-after hwir ожидать четыре строки и NotRun без записи manifest. Для --result-format compilation-v1 ожидать единый commit v2 в порядке dedicated, add,mul, mul3, add2,mul2 и каталог add2-mul2.
- Открыть и сравнить через csharp-hls open-ram-variants и compare-ram-variants --manifest PATH --manifest-sha256 PIN без исходников и stage store. Сверить общий BIR, checkpoint, loop, producer, отдельные Architecture/HWIR checkpoint pins, HWIR/RTL и lineage. Одинаковые байты HWIR у двух политик допустимы. У четвёртой строки ожидать два пула по два канала, peakConcurrentIssues=2, четыре FU, сверить mux, latency и II. Для ранее опубликованного v1 допустима только исходная тройка.
- Отказ при нехватке независимых операций, пропуске, перестановке или дублировании строки, смешении поколений, подмене checkpoint, provenance, channelPools, loop или RTL, включая согласованное обновление внешних SHA. Отмена после третьей дочерней публикации, отказ четвёртой и сбой до замены общего manifest сохраняют прежний набор и pin. Проверить конкурирующие публикации и читателя. Исполнение отложено.

### upd8 — точная независимая capacity shared ADD и MUL
- Штатный csharp-hls produce с закреплённым циклическим BIR, --architecture temporal --architecture-unit add3,mul1, затем add1,mul3 и add1,mul1 из того же --stage-store. Вход должен иметь соответствующую одновременную нагрузку и независимые использования каждого канала в двух фазах. Сверить тот же BIR pin, разные Architecture/HWIR checkpoints, соответствующие opcode, размеры и peakConcurrentIssues обоих channelPools, реальные FU, mux, потребители, RTL и lineage при публикации и восстановлении.
- Проверить прежние add,mul и add2,mul2, в том числе публикацию и чтение ram-variant-set/v2. Отрицательные входы — ноль, знак, пробелы, ведущий ноль, переполнение, не-ASCII цифры, нехватка одновременных операций или зависимые операции. Ожидать отказ с сохранением прежнего manifest. Для максимального int при малом BIR ожидать быстрый отказ до перебора каналов. Сравнить поведение HWIR/RTL при reset и hold с общим BIR. Исполнение отложено.

### upd8 — выбор capacity в ram-variant-set/v3
- Штатный produce --architecture ram-variants --architecture-unit add3,mul1 --stage-store DIR --resume-stage BIR на циклическом RAM, допускающем общий набор. Проверить --stop-after hwir и --result-format compilation-v1. Во всех строках ожидать единый BIR и BIR checkpoint, в четвёртой add3,mul1, собственные Architecture/HWIR checkpoints, HWIR и RTL pins, каталог add3-mul1, channelPools capacity 3 и 1.
- Открыть и сравнить pinned manifest без stage store и исходников. Сверить v3 capacity, четвёртую строку и lineage. Проверить default add2,mul2 и чтение прежних v1/v2. Отказ при несовпадении capacity с четвёртой строкой, подмене pins, невалидной записи capacity и нехватке операций для выбранной пары. При отмене или отказе сохранить предыдущий manifest с его pin. Исполнение отложено.

### upd8 — несколько пар capacity в ram-variant-set/v4
- Вход — штатный produce --architecture ram-variants --architecture-unit add3,mul1/add1,mul3 --stage-store DIR --resume-stage BIR. Использовать общий циклический BIR с независимыми операциями, достаточными для обеих пар и mul3. Проверить HWIR checkpoint и compilation-v1. Ожидать три базовых варианта и обе пары в порядке CLI, общий BIR и отдельные физические checkpoint pins, верные HWIR/RTL, channelPools и lineage.
- Открыть и сравнить pinned v4 без исходников и stage store. Проверить совместимость v1–v3, одиночный параметр и default. Дубликат, пустой элемент, смешение поколений, пропуск строки или несовпадение порядка с manifest должны дать отказ. Отказ последней пары, сбой или отмена до замены должны сохранить прежний общий manifest и pin. Исполнение отложено.

### upd8 — автоматический подбор capacity в ram-variant-set/v5
- Вход — штатный produce --architecture ram-variants --architecture-unit auto:1-3,1-4 --stage-store DIR --resume-stage BIR. Использовать закреплённый циклический BIR, который допускает все базовые варианты и часть пар диапазона. Сопоставить каждый результат с одиночным запросом addN,mulM. Для --stop-after hwir и compilation-v1 сверить полный список в порядке ADD, затем MUL, общий BIR и отдельные pins Architecture, HWIR, RTL и lineage. Вне диапазона пар быть не должно.
- Для диапазона без допустимых пар ожидать три базовых варианта и пустой capacities. Проверить open-ram-variants и compare-ram-variants по manifest pin вне исходников и stage store, включая прежние v1–v4. Подмена диапазона, перестановка, дубликат или подмена lineage должны давать отказ при чтении, если нарушено соответствующее условие manifest.
- Проверить отказ при нулевых, обратных, неканонических диапазонах и более 256 парах. При отказе базового варианта, нарушении целостности, ошибке backend или отмене сохранить предыдущий manifest и pin. Проверить отдельно ошибку поздней пары после подготовки ранних. Исполнение отложено.

### upd8 — Pareto-фронт ram-variants
- Подать закреплённые manifest v1–v5 в штатный compare-ram-variants без stage store и исходников. Для v5 включить автоподбор с несколькими парами и случай с базовой тройкой. Сверить минимизацию HWIR nodes, operations, registers, muxes, верхней границы latency и объявленного потолка II по разрешённым фронтам.
- Сверить на наборе с доминируемым вариантом, компромиссом и равными векторами. Равные варианты сохраняются, порядок соответствует manifest, весь исходный список остаётся в variants. При повреждении pin или lineage ожидать отказ без выдачи фронта. Метрики структурные и не заменяют измерения синтеза или исполнения. Исполнение отложено.

## Журнал передачи · 17.12.2026 · 8c70e94
В работе в CORE — A §34 Semantic Core, B R4-F34/35/36 mapping, C R4-F28/29/31/33 retention, D T06 atomic publication. Интеграция и журнал у основного агента.

Пауза 17.12.2026. HEAD при передаче 72ebeffc09378fed3117c7c7b0e17b24f770050f, во время работы HEAD менялся. Локальный результат TempEnv/r4-milestone/last-run.log, вход TempEnv/r4-milestone/Program.cs, команда & ./TempEnv/check-r4-local.ps1 (TEMP/TMP внутри CORE), exit 0. Roslyn Emit в памяти 7 production-проектов с локальными DLL и reference pack 11.0.1. Проверены прямой C# и BIR/HWIR для двух переданных объектов, disjoint и MustAlias, 8 итераций, signed wrap, две RAM, 5 вариантов на BIR, автоматическое открытие mul3 с переданным списком корней без extraction. Счётчики fresh накопительные. Ранее прошли RamWiringChecks и оба smoke StudioPublication/EXT14 в памяти, повтор после расширения receivers не запускался. T06 исторический AssertionError не идентифицирован однозначно. Открыты MSBuild, CLI/HB/Studio сквозная публикация, независимая RTL и fresh ADC.

### Передача QA · StatefulRamMilestoneChecks · NotRun

Проверить точные bank IDs и размеры, SSA version и динамические счётчики записей, повторные транзакции со stall/reset, nested helpers и полный набор feasible/infeasible budget rows. Отдельные gates — atomic publication smoke, независимый RTL/formal/PPA и push gate. Исполнение и receipts ожидаются отдельно.

## Передача QA · пакет продолжения 17.12.2026

DEV-21/24, R4-F15/25/31. Проверить новый SDK ExploreRamStructureAsync и CLI ram-structural-v1 при unavailable base selections, zero feasible budget, 256 capacity pairs плюс base triple, bounded report envelope и неизменность старых capabilities/publication readers. Выполнение NotRun.
DEV-19, R4-F20/34–36. Проверить receiver compound unchecked int Subtract/Multiply, alias helper effects, hold last result после completion/relaunch/stall/reset через RamHwirTrace. Выполнение NotRun.
DEV-15/20, R4-F16/19/22/24/26. Проверить explicit BIR prefix discovery с reuse проверенного envelope, corrupt prefix/parent rejection и равенство HB artifact addresses после устранения повторного hashing. HB-enabled Host build остаётся у владельца Host. Проверить bounded generator graph traversal, включая cyclic malformed object graph. Выполнение NotRun.

DEV-01–03/06–13/15/19/19B/20/21/23/24, R4-F16/19/20/22/24/26/27/34–36, AD-01–07. Долг локального среза Core 5aeb39b перечислен в [handoff 18.12](current/CORE_BOUNDED_HANDOFF_20261218.md). Проверки совместных port/channel планов, retained hazard coverage, генераторных pins на всём графе, atomic policy refusal и независимого evidence остаются NotRun. В этой задаче тесты не создавались и не запускались.

Долг 18 декабря по docs/current/CORE_ARCHITECTURE_DELTA_20261218.md:5–12. NotRun для HB negative probes и Csc correlation, generator freshness, policy attempt v2, checked widening, physical plan и exact resume, совместного поиска, учёта decode/reuse, независимой связи candidate/run/tool. Нет подтверждения reader-conformance, last-good при отмене, restart/GC или независимой эквивалентности RTL.

AD-03/04/05 · DEV-01–03/08/09/10–13/19/19B/21/23 · продолжение 18 декабря. NotRun для общего обхода счётных helper loops с early return, alias views, диапазонов индекса и зависимых чтений между банками. Нужна независимая проверка порядка эффектов, готовности зарегистрированных результатов и atomic commit на свежем и сохранённом плане.

AD-03/04/05 · M1/M3/M4 · NotRun. Проверить ноль и максимум итераций helper с маской, early return, условный byte[] view с совпадающими и disjoint backing, отказ при MayAlias и выходе адреса за границы любого банка. Сопоставить guarded writes, read after write и commit с независимым исполнением. Проверить календарь FU и портов при II, wraparound, конфликте, отмене и replay.

AD-03/04/05 · M1/M3/M4 · NotRun. Вложенные циклы с нулевым внутренним пределом, граница бюджета, early return, сумма маскированного смещения и индексов, перенос условного view в следующий helper, совпадающие backing и отказ при неизвестном alias. Сопоставить исходный SSA, RTL, состав каналов и retained replay. Для Calendar.TryPlace проверить единичную и периодическую занятость, порядок lanes, отмену и классификацию превышения physical phases.

AD-03/04/05/07 · M1/M3/M4/M5 · NotRun. Долг для identity общего backing 2–4 корневых массивов при fresh/resume, Range за границей даже при отсутствии чтения, read-only и escape Span, взаимных записей через массив и срез. Сопоставить modulo recurrence, II, residue conflicts, отмену, исчерпание поиска и fixed refusal. Для глобального stall нужны независимые RTL evidence по reset, bubbles, backpressure, стабильности выхода и точным pins ядра и wrapper.

## Передача Core · 836c88a0 · NotRun

AD-01–07, DEV-04/05/08/10–13/15/20/24. [Изменения production и ограничения](current/CORE_ARCHITECTURE_SEARCH_HANDOFF.md). Открыты фактическая совместимость failure envelope со Studio, Slice и Memory SSA, глубина 64 в SDK, ранжирование с точным HWIR, temporal reservations, bounded modulo search, v5 reopen и смена authority, отмена и счётчики batch. Выполнена только выборочная компиляция Roslyn в памяти. Исполнение, E2E и независимая приёмка NotRun.
AD-03/06/07 · e2997d12 · NotRun. Переданы границы ^N для окон, temporal report с ограничением diagnostics, отзыв HB ownership при локальном попадании и несовпадение scope v2 в exact-capture-bind. Подробности в docs/current/CORE_ARCHITECTURE_SEARCH_HANDOFF.md.
AD-03/04/05/06/07 · e2997d12 · NotRun. ReadOnlySpan view, смешанная and,or с инверсией слотов, stall и reset выходного буфера Elastic, повторное открытие scalar BIR по ключу из другой сессии. Передача в docs/current/CORE_ARCHITECTURE_SEARCH_HANDOFF.md.

AD-03/04/05/06/07 · d488c602 · NotRun. Проверить Span(array,start,length) с перестановкой именованных аргументов и readonly, неоднозначность Schedule и повторный admission при смене lease, несовпадение reservations при ranked replay, expiry и откат часов, shared RAM writeback с конфликтом банка. См. docs/current/CORE_ARCHITECTURE_SEARCH_HANDOFF.md.

## U3 · выборочная проверка Studio · 2026-12-21T01:03:26.452Z
Studio HEAD dea1a5c480e7b95f4acd7a723527ad7f0ea8b795; Core HEAD c1eed4df9e4cf289093d2080fbbb46f2cd70b516. CandidatePublicationBoundary.Smoke -c Release --no-restore — PASS, 34 checks. WorkspaceReload.Smoke -c Release --no-restore — PASS. Project references resolved through Integration and ToolProviders. These checks cover refusal/cancel last-good and workspace reload only. U3 CommitUnknown reconciliation remains NotRun, including one-shot claim and race acceptance. ToolProviders build emitted existing CS8602 at CSharpHlsProducerHost.cs:2495.

## Журнал передачи · RepairPlan · 21.12.2026

Заняты H1–H3, P1–P2, R1–R2, X1–X2, U1–U3, SEM1–SEM2, A1–A3, V1–V3 и COST1–COST2. Основной исполнитель ведёт матрицу и журнал. Каждый тестовый Program.cs и fixture закреплён за одним исполнителем.

Передано на отдельный пакетный прогон. Локальные проверки codec/import, policy, BIR replay/retention, manifest CAS, расписания и telemetry прошли адресно. Studio CandidatePublicationBoundary прошёл 52 проверки, WorkspaceReload прошёл. Полный PublicFrontend остановился в исходном split-product сценарии, HB capture fixture — на `CWHLS1017`. EXT13.Physical и ToolProviders selectors заблокированы на подготовке проекта. G1–G5 и COST2 остаются открытыми по входам и владельцам из матрицы. [Матрица, ревизии, изменённые файлы и команды](current/REPAIRPLAN_QA_HANDOFF_20261221.md).

### R2 и U3 · 21.12.2026 · выборочная сверка

Core d3f4b61ae67ad8e53350dbe03ae638ff6041769b, Studio 431bc2186155c2e870168dfaeb6a42c1bc845fe9, HB 4f464621160539522c2f07d40134b8a19c8b6cf8. Повторный dotnet run --project <csproj> -c Release --no-restore после проверки ссылок. CircuitWeave.StudioPublication.Smoke PASS с локально изменённым Program.cs, CircuitWeave.Studio.CandidatePublicationBoundary.Smoke PASS 39 проверок, CircuitWeave.Studio.WorkspaceReload.Smoke PASS. Первые 34 проверки относятся к более раннему срезу.

Временные проверки PowerShell на Release DLL через reflection. ConfirmPointerAfterMoveErrorAsync вернул false для отсутствующего первого указателя и сохранённого отличного от предложения предшественника. Для совпадения всех трёх указателей, чужого указателя и повреждённого артефакта получен CompilerPublicationUnconfirmedException. Проверка полного корректного снимка вернула true. На Windows пара ObserveCatalogMove и RequireCatalogDestination подтвердила переименование и отклонила другой каталог.

Остаток NotRun для R2/U3 — потеря ответа после реального Move с HB pin, отмена во время сверки, stale, конфликт и повторный claim, закрытие сессии, гонки GC и повторное открытие, изолированный native execution. Нужны закреплённый SDK, authority, G3/G4. [Условия и границы](roadmap/RepairPlan/05-workspace.md).

## Результаты пакетного прогона RepairPlan · 21.12.2026

Запущены отдельные команды из [журнала передачи](current/REPAIRPLAN_QA_HANDOFF_20261221.md). Core BridgeV3Import, BridgeV4OutputImport, RunPolicy, ScheduleCertificate и селекторы RAM BIR replay, P08 collection metrics, P08 modulo search и Studio publication CAS завершились PASS. Studio CandidatePublicationBoundary — 52 проверки PASS; WorkspaceReload PASS. HB codec contracts PASS. Блокеры и отрицательные результаты: PublicFrontend без селектора остановился на прежнем split product; HB default и capture селектор отказали на CWHLS1017 из-за неполного synthetic fixture; Studio EXT13/SchemaContract — NETSDK1004, нет assets; ToolProviders селекторы — CS0117 в общей сборке. Analyzer join без точного run directory остался NotRun. dotnet test не исполняет эти executable smoke проекты. Фактические команды, повтор после исправления schedule fixture и выходные коды записаны в журнале.

### Запрос для отдельной сессии QA · U3 HB PendingRamSave · NotRun

Studio 431bc2186155c2e870168dfaeb6a42c1bc845fe9 + рабочие правки, HB 4f464621160539522c2f07d40134b8a19c8b6cf8. [Контракт](roadmap/RepairPlan/05-workspace.md). Нужен утверждённый SDK с ReconcilePhysicalVariant. Проверить обе точки сохранения UIv2 при потерянном ответе Advance, неудачной первой сверке и успешном чтении после выхода из save. Проверить ровно один Retain, исходный exception, тот же workspace/slot, отсутствие повторного CAS, точный pin, одноразовую передачу и pinned open. Негативные случаи — иная head, замена staging/record, недоступный deployment, отмена до и после claim, Dispose в гонке, повторный claim, stale UI, потеря ответа Move после подтверждения pin, закрытие сессии, старый SDK без метода. Проверить last-good, освобождение handles и запрет автоматического release неизвестного pin.

U3 Core · запрос отдельной сессии QA · NotRun. См. фазу 05, CW-COMMITTED/1. Проверить потерю stdout после flush, ошибку до flush, повреждение кадра, чужие challenge/request/manifest, превышение 512 КиБ, exit 2 CommitUnknown, отмену, потерю обоих каналов, старый CLI и Consumer с обычным stdout. Подтвердить полный admission, сохранение last-good и отсутствие повторного CAS. Проверить изоляцию stderr, метки provenance и отказ после подмены inventory.

Запрос U3 private-file/v2 и P2 · NotRun. См. фазы 05 и 02. Проверить выдачу ключа в закрытом staging, удаление до запуска дочерних инструментов, исключение доступа сторонних процессов в WSL, отсутствие ключа в аргументах и сохранённом пакете. Потеря stdout и stderr после подтверждённой записи, отказ до flush, обрыв процесса, подмена MAC, challenge, request, manifest, лишний файл, reparse point, partial stdout, truncation, cleanup, отмена, совместимость с v1 и отсутствие повторного CAS. Для ReadV3 проверить checks 128/129 и размер missingAuthorities по режимам.

U3 и V2 · запрос отдельной сессии QA · NotRun. Studio 2ef8657d5d53f7922f081dff81f9b894adcee962 + правки. Прочитать обычный v5, сохранить и открыть RAM c host receipt v6 для stderr/v1 и private-file/v2. Проверить отказ при смешении версий и полей, неверном digest пустого stdout, изменённых response, stderr, manifest, подмене channel и неизвестной версии. Проверить folded export, scalar, packed и scheduled handoff. Для OpenRoadWslRuntimeSnapshot проверить границы 512 файлов и 4096 элементов, пропажу записи после хеширования и отмену при обходе.

## QA · U3 / P2 · выборочная проверка 21.12.2026

Core 4cb3a906dcc93ebaf9a6ec1f2e11b905e42afbd8, Studio 2ef8657d5d53f7922f081dff81f9b894adcee962, HB 4f464621160539522c2f07d40134b8a19c8b6cf8.

| ID | Проверено | Результат и остаток |
|---|---|---|
| U3 PendingRamSave | [PendingRamSaveSmoke](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/PendingRamSaveSmoke.cs) | PASS на Windows для claim/Dispose, повторного claim, отмены до claim и освобождения handle. Blocked для HB ReconcilePhysicalVariant, обеих точек UI, pinned open и гонок с реальным CAS. Нужен утверждённый SDK с SHA и authority, владелец HB/Studio. |
| U3 CW-COMMITTED/1 | [Core](../tests/CircuitWeave.CWINT05.Cli/CommittedFrameChecks.cs), [Studio](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CommittedResponseSmoke.cs) | PASS для синтетического кадра, stdout/stderr, размера, чужих pins, повреждения, CommitUnknown identity. Полный admission после потери канала, exit 2, отмены и подмены inventory NotRun. Нужны закреплённый producer и изолированный маршрут, владелец Core/Studio. |
| U3 private-file/v2 | [Studio](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CommittedResponseSmoke.cs) | PASS для синтетического файла, MAC, чужого ключа, подмены и отмены. Blocked для WSL isolation, удаления ключа до дочерних инструментов, flush/обрыва и cleanup в реальном процессе. Владелец Core/Studio, нужны утверждённые конфигурация и входы. |
| P2 ReadV3 | [Core](../tests/CircuitWeave.CWINT05.Cli/PolicyRefusalChecks.cs), [Studio](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/PolicyV3SyntheticSmoke.cs) | PASS для трёх режимов, session pin, отказа, числа missingAuthorities и чтения результата Core. Точная граница 128/129 для полного v3 NotRun. Полный ToolProviders smoke Blocked при компиляции, CS0117 для устаревших тестовых вызовов. |

Фактические команды и ограничения записаны в [журнале](current/REPAIRPLAN_QA_HANDOFF_20261221.md). Синтетические данные проверяют только потребителей и локальные границы. Независимая приёмка EvidenceUnavailable.

### Дополнение · U3 / V2 · 21.12.2026

Последний запрос обработан частично. [HostReceiptV6Smoke](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HostReceiptV6Smoke.cs) проверяет MatchesResponse для v5/v6, оба канала, пустые потоки, смену manifest/challenge, подмену ответа и смешение полей. PASS. Синтетический обход OpenROAD проверен на 4096/4097 элементах и при отмене. PASS. Лимит 512 подтверждён как константа. Полный CaptureAsync на 512/513 файлах и исчезновение записи после хеширования NotRun. Для него нужен утверждённый runtime lock и соответствующая поставка OpenROAD, владелец Studio/EDA.

Чтение и сохранение реальных folded export, scalar, packed и scheduled handoff с v6 остаётся Blocked. Нужны закреплённый producer, изолированный маршрут и опубликованные артефакты каждого вида, владелец Core/Studio. Проверка MatchesResponse не подтверждает полный admission или повторное открытие RAM.

U3 · запрос отдельной сессии QA · NotRun. В профиле v5 с утверждёнными Core CLI и launcher проверить --bind-data-stdin-delivery-v1, точные 32 байта и EOF после дескрипторов, отказ при обрыве и лишнем байте, отсутствие ключа на диске, в argv, окружении, логах и stdin дочерних инструментов. Проверить потерю stdout при committed.v2, отмену, cleanup и отсутствие повторного CAS. Для v2–v4 сохранить прежний stdin и stderr/v1. Профиль v5 без capture не должен включать Project capture.

U3 · QA · NotRun. Для профиля v5 проверить discovery --committed-response-capability до передачи секрета. Старый CLI, неверные лимиты, stderr, лишние байты, truncation или ошибка выхода должны остановить вызов до production produce и CAS. Отмена discovery не должна переходить в CommitUnknown. Профили v2–v4 обходят новый probe.

U3 · QA · NotRun. Для receipt v7 проверить обрыв stdout внутри UTF-8 и перед LF, сохранение и повторное открытие RAM, отдельные SHA-256 префикса и полного ответа. Отказ при конфликте байта, длине 0 или >= длины ответа, stderr/v1, непустом stderr, OutputTruncated, отмене, неверном MAC/manifest и смешении полей v5/v6/v7. Проверить last-good и отсутствие повторного CAS.

U3 · QA · NotRun. Core Linux и WSL на реальном mount публикации. При ошибке File.Move различить исходный файл после rename, прежний файл с теми же байтами и подмену копией во время VerifyAsync. Проверить недоступный statx, лишнюю hard link, symlink, смену inode, отказ чтения, отсутствие повторного CAS и закрытие дескриптора при отмене. На Windows прежний идентичный указатель остаётся неопределённым.

## QA · U3 stdin, discovery и receipt v7 · 21.12.2026

Core 9807283cf53261c8f831c1a2c0bc13add31d4071, Studio e750c359641df17a28bafda25a671a2debc297a8. Проверены рабочие деревья с текущими правками.

| Запрос | Результат |
|---|---|
| stdin v5 | PASS для синтетического launcher через [DeliveryLauncherSmoke](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/DeliveryLauncherSmoke.cs) и [DeliveryPipeChecks](../tests/CircuitWeave.CWINT05.Cli/DeliveryPipeChecks.cs). Проверены дескрипторы, 32 байта и EOF, отказ на 0/31/33, отсутствие ключа в argv/env, очистка буфера и отсутствие ключа в cleanup. Старый режим stdin проверен на том же mock. |
| discovery | PASS для отказа Core probe на Windows без Linux. Положительная Linux ветвь, ошибки старого CLI, неверные лимиты, stderr, лишние байты, truncation и отмена до CAS остаются Blocked для полного Host маршрута. Нужны утверждённые Core CLI и launcher, владелец Core/Studio. |
| receipt v7 | PASS для [HostReceiptV6Smoke](https://github.com/yuriyyak23/CircuitWeave.Studio/blob/ca96ad2def56c04e147725c47394a05e91d77c24/tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HostReceiptV6Smoke.cs). Проверены байтовый префикс внутри UTF-8 и перед LF, длины 0/полная/больше полной, SHA префикса и ответа, канал, stderr и смешение v5/v6/v7. Реальное восстановление RAM, конфликт stdout, MAC/manifest при полном admission, OutputTruncated, отмена, last-good и число CAS NotRun. Нужен изолированный маршрут с утверждённым producer, владелец Core/Studio. |

Ключи и дескрипторы в тестах синтетические. Реальный launcher и WSL не запускались. Отсутствие ключа в дочерних инструментах, логах и на диске требует проверки утверждённой поставки. [Команды и ограничения](current/REPAIRPLAN_QA_HANDOFF_20261221.md).

U3 · QA · NotRun. Проверить CSharpHlsPublicationSession в диалоге и resume RAM. Подмена nonce, повторный и параллельный ObserveOnceAsync, отмена, закрытие во время чтения, смена контекста до Retain, замена следующей неопределённой попыткой, ошибка удаления и неподтверждённый cleanup процесса. Проверить освобождение исходной регистрации ровно один раз после чтения, отсутствие повторного CAS, сохранение last-good и запрет admission по одному digest.

A3 · QA · NotRun. Для GraphV2 проверить отказ до публикации при подключении Clock/Reset родителя к Data, Channel или Memory ребёнка одинаковой ширины и при InOut корневого порта. Проверить совпадающие Clock/Reset, прежний Graph и повторное открытие через StudioHierarchyValidator. U3 · проверить EINTR/EAGAIN на statx и общий deadline 15 с, отсутствие второго Move, ошибку очистки при закрытии диалога и при выходе последнего читателя.

A3 · QA · NotRun. GraphV2 проверить 1024/1025 внешних pins, повтор ключа, подмену externalPort, clockDomain с объявлением и без него, valid/ready и отсутствие выведенного по имени протокола. Проверить обе ветви загрузки canonical HWIR и прежний Graph v1.
## QA · U3 publication session, File.Move recovery и A3 GraphV2 · 21.12.2026

| ID | Проверка | Итог |
|---|---|---|
| U3 session | [PublicationSessionSmoke](current/REPAIRPLAN_QA_HANDOFF_20261221.md) (Studio tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/PublicationSessionSmoke.cs) | PASS: exact nonce, однократное чтение digest исходного pointer, повторное чтение и чужой nonce отклонены, cancellation до read не расходует claim, supersession удаляет старый stage. Конкурентный read, close во время read и ошибка удаления stage NotRun. |
| U3 File.Move recovery | [StudioPublication.Smoke](../tests/CircuitWeave.StudioPublication.Smoke/Program.cs) | PASS: одинаковый pointer, существовавший до попытки, без открытого descriptor proposal остаётся CommitUnknown. На Windows прежний pointer с теми же байтами не считается новым commit. Linux statx inode/hardlink/symlink, retries EINTR/EAGAIN, подмена во время VerifyAsync и отмена NotRun. Ubuntu-24.04 установлен, но dotnet отсутствует. |
| A3 GraphV2 | [HierarchyIdentitySmoke](current/REPAIRPLAN_QA_HANDOFF_20261221.md) (Studio tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HierarchyIdentitySmoke.cs) | PASS: совпадающие Clock и Reset принимаются; parent Clock/Reset к child Data/Channel/Memory одинаковой ширины отклоняются; root InOut отклоняется. |

Команды, stdout/exit и ограничения приведены в журнале. Статус worktree Core 5090d7faafd11019e8905f24dfce3ca3ce1d65c2, Studio 858fb74045a250144362ef450261c000c2ad3ff0. В Studio worktree уже содержал изменения production StudioHierarchyValidator и ObjectInspector, в Core есть дополнительные изменения roadmap документов. Их не редактировал. WinUI не читался.

A3 · QA · NotRun. Для двух экземпляров одного модуля с разными родительскими сигналами проверить точные valid/ready, смену Focus occurrence, сброс страницы, отсутствие привязки для внутреннего wire и stale selection. P15 · повторить текущую проверку документации в изолированном Core checkout без соседних репозиториев.

SEM1 · AUD-Δ13 · QA · NotRun. Для SourceLimit и TryInductionExtent проверить отказ при записи в локальный счётчик, границу и промежуточный локальный alias границы в BranchValue, в том числе условие с i++ и присваивание в return. Контрольные случаи — обычный standalone latch, несколько latch с одним шагом, неизменяемая граница и отмена.

SEM1 · QA · NotRun. Сопоставить for и while в bounded helper при чтении счётчика и границы в non-ref initializer и RHS присваивания, включая ноль и максимум итераций. Сверить Memory SSA и результат исполнения с исходным C#. Проверить отказ при перезаписи индукции до latch, ref/out и ref-инициализации, выходе счётчика за тело, неподтверждённой границе и отмене.

SEM1 · сравнить helper while (i < n) и (n > i), (n >= i), (0 < i), (0 <= i) с прямыми формами и for, включая отрицательный шаг, внешний счётчик слева, masked formal, ноль итераций и последний шаг у границы Int32. Проверить отказ при встречном направлении, i < i и изменяемой границе. Сверить исходный порядок операндов в SSA.

SEM1 · QA · NotRun. Для for и while сопоставить i += -2, i -= -2, i = -2 + i, i = i - -2, шаг больше 65534 при малом числе итераций, нулевой шаг, Int32.MinValue, checked, переполнение последнего шага и непредставимую верхнюю границу. Проверить совпадение диапазона Memory SSA и исполняемого helper.

A2 · QA · NotRun. Для ScheduleEnabledModulo и RecurrenceMinimumII проверить invalid kind, EffectOrder с нулевым разделением, Value с задержкой, отличной от результата производителя, и некорректный ID на графе, который иначе дал бы RecurrenceBound. Сверить отказ с verifier, отмену внутри прохода 16384 рёбер и прежние writeback/header fusion certificates.

## QA replay · запросы после последней передачи · 21.12.2026

Проверены запросы A3 (GraphV2 pins и occurrence), P15 (изолированный Core), SEM1 (BranchValue/induction, for/while, отрицательные шаги) и последняя добавленная строка A2 (ScheduleEnabledModulo/RecurrenceMinimumII). Отчёт и фактические команды: [журнал передачи](current/REPAIRPLAN_QA_HANDOFF_20261221.md).

P15 выполнен на чистом detached worktree текущего Core HEAD `c1a77a3e69e5871b8b0c42eb4deb4e727ea6ea37`: live audit PASS, unit tests 2/2 PASS. SEM1 harness был вызван, но preflight завершился Blocked до выполнения сценариев из-за отсутствующих утверждённых `HybridCPU_ISE.dll`, `golden-vectors.txt` и `oracle.json`; SEM1 остаётся NotRun. A3 существующий CandidatePublicationBoundary smoke PASS (118 checks), но новые проверки 1024/1025 pins, duplicate/externalPort, multiple occurrences и focus/page state не выполнялись; ObjectInspector smoke Blocked при `--no-restore` из-за отсутствующего `project.assets.json`. A2 новая строка не запускалась и остаётся NotRun. Эти строки открыты и требуют входов/адресных тестов, указанных в журнале.

A1 · QA · NotRun. Проверить начальный RAM placement при одинаковом opcode и разной ширине/знаковости, точное воспроизведение прежних pool ID и lane после replay, одновременные выдачи на разные lanes, отмену TemporalAllocation и отказ SSP при непредставимом ready cycle. Проверить независимость EnabledCycles и ClockCycles.

A1 · SSP · NotRun. Для CSharpHlsScheduling.ScheduleProblemAsync проверить реальный вывод закреплённого circt SSP, LF/CRLF, внешние отступы, отказ при заголовке в комментарии, лишнем суффиксе, дубликате, чужом digest и operation до instance. Проверить отмену при чтении большого ответа и сохранение прежнего certificate digest.

## QA replay · дополнительно добавленные A1 запросы · 21.12.2026

Проверены доступные локальные schedule/architecture smoke проекты с `--no-restore`: оба PASS. Они не покрывают фактические A1 replay/allocation случаи и не вызывают закреплённый CIRCT SSP. A1 остаётся открытым; полный протокол команд, границы доказательства и входы приведены в [журнале передачи](current/REPAIRPLAN_QA_HANDOFF_20261221.md). Для SSP не предоставлены утверждённые circt binary/configuration и pinned schedule input/response fixture; текущая production граница помечает adapter `NotImplemented`.

Уточнение A1 для QA. SSPAdapter=NotImplemented — строка tests/CircuitWeave.CWINT06.ScheduleCertificate/Program.cs, а не статус production. Проверять Linux --schedule-circt через CSharpHlsCompileService.Solve и CirctSspRunner.ScheduleAsync с утверждённой поставкой и fixture. Native NotRun.

U3 · QA · NotRun. Windows профиль v5, потерянный stdout и точный prefix. Удержать committed.v2 с запретом чтения, снять блокировку между попытками, проверить однократное admission. При постоянном конфликте 32/33 максимум четыре открытия. Отмена в задержке, неверный HMAC, другой request и недоступный файл должны сохранить last-good без повторного CAS.

A2 · QA · NotRun. Проверить отмену ScheduleModulo при подготовке графа до первого placement (32 ресурса, 128 операций, 512 зависимостей), включая ExploreIntervals. Без отмены сверить digest и attempts.

U3 · QA · NotRun. Для профиля v5 при полном stdout проверить совпадающий committed.v2 (обычный receipt v5), конфликт байтов, корректный HMAC с другим manifest, неверный HMAC, два файла и посторонний файл. Проверить обычный успех при полном stdout без файла или с единственным committed.pending, отказ восстановления из pending при пустом/частичном stdout. При конфликте сохранить last-good, не повторять CAS. Повторить v6/v7 и legacy stderr/v1.

V1 · QA · NotRun. StudioRankedPublication → ValidatePublishedInventory. При пересчитанном reportSha256 проверить отказы для перестановки успехов либо отказов, дубликата между группами, пропущенного недоминируемого и включённого доминируемого варианта, смены порядка одинаковых по стоимости вариантов. Допустить корректное чередование исходов в requestedSelections, равные стоимости в порядке запроса и фронт из 259 строк. Сравнить live v3 и сохранённый ranked/v1 по одним и тем же шести structural costs.

## QA replay · запросы после A1 отчёта · 21.12.2026

P08 orchestration smoke PASS и Studio CandidatePublicationBoundary PASS (118 checks). Они дают только локальные/синтетические свидетельства; новые запросы U3 полной Windows admission и V1 полного ranked inventory остаются открытыми. Core CWINT05.Cli запущен, но завершился FAIL на существующем integration assertion v13 (Program.cs:2891), до конца пакетного smoke. Подробный результат и точные границы — в [журнале передачи](current/REPAIRPLAN_QA_HANDOFF_20261221.md). A1 уточнённый Linux route не выполнялся: нет утверждённой CIRCT поставки/fixture.

V1 · QA · NotRun. Проверить Core CLI ranked publication с обновлённым report pin при перестановке успешных либо отказанных строк и корректном чередовании обеих групп. Для Studio live/reopen проверить проигравший Pareto-вариант, победу по второму приоритету, равенство только указанных метрик с ordinal tie-break вопреки порядку запроса, доминируемую строку с меньшим именем и противоречивые счётчики у проигравшего (включая суммы выше Int32.MaxValue). При несовпадении отказ без выбора замены. Сверить с Core OrderFront.

## QA replay · дополнительно добавленный V1 ranked ordering · 21.12.2026

Проверены тестовые источники на прямое покрытие Core `ValidateRankedSelection`/`OrderFront` и Studio live/reopen: отдельного вызова не найдено. Ранее запущенный CandidatePublicationBoundary smoke (118 checks) и Core CLI suite (FAIL на независимом v13 assertion) не закрывают эту строку. V1 остаётся NotRun; нужны focused Core verifier/CLI tests и Studio ToolProviders live/reopen fixture, включая Pareto loser, второй приоритет, ordinal tie-break, доминируемую строку, противоречивые счётчики и отказ без замены. Подробно — в журнале передачи.

H2/H3 · CW-INT-05 Program.cs:2891. Проверить фактический diagnostic generatedRequestRead. В fixture есть analyzer, но вызов generatedManifest.AttachToSnapshot на строке 2658 не передаёт hostAttestation. Для v13 ожидается CWHLS1017 при достижении HasExactReceiptCoverage. Отдельно проверить положительный digest с согласованным attestation/receipt, пересчитанными capture, companion и request pins. Сохранить production admission.

V1 · QA · NotRun. Ranked/v1 live и reopen, Core ReadRankedApprovalAsync. Числовые stages 0..6, CandidateOnly, BackendFailed с RTL Refused и Refused с null stages. Проверить пропуск/повтор/перестановку, лишнее поле, отсутствующий status у NotRun, строковый enum, ложные Completed у verification/promotion. При публикации использовать обновлённый report pin.

H3 · QA · NotRun. Studio CSharpHlsGeneratorRouteHost.ParseAndValidateReceipt — повтор isolationReceiptSha256 в разных ветвях, root и zero-output, включая разный регистр hex, должен отклоняться. Проверить 128 КиБ и +1, сохранение одношагового маршрута и неизменность Steps после admission. Сверить с Core HasExactReceiptCoverage.

H3 · QA · NotRun. Сопоставить ClassifyCapture и Core generator route на глубине 6 (лист) и 7 (отказ), 64/65 дочерних узлах, 256/257 символах ID, duplicate JSON и пустом capture. Проверить отказ validate_step_chain до bind-companion и при чтении bundle для повторного isolation receipt и суммарных 8193 источников. Граница 8192 при допустимых шагах должна проходить эту проверку.

H3 · QA · NotRun. Проверить границы coordinator → Studio observation bundle для generator request 384 МиБ + 1, 768 МиБ и +1, manifest 24 МиБ и +1, attestation 1 МиБ и +1. Для нескольких узлов проверить остаток 1 ГиБ, превышение только из-за заголовков ZIP_STORED, замену файла между lstat/open и рост при чтении. При отказе не публиковать частичный пакет. Отдельный retained handoff сохраняет предел 64 МиБ.

H3 · QA · NotRun. csharp-hls validate-retained-handoff v2/v3 с route receipt v2 и bundle v1. Проверить child-first, root-only, без root analyzer, точный canonical attestation SHA. Отказ при замене projectId, перестановке, разрыве цепочки capture, чужих attestation/request/budget/isolation, подмене zero-output и inputSnapshotSha256 только в bundle.json. Пересчитать внешние pins для проверки внутренних связей. Независимое доверие не выводить.

H3 · QA · NotRun. Для retained handoff v2/v3 проверить attached capture с корректно пересчитанными внешними pins и расхождениями SDK, configuration, версии, project reference, source bytes, generatedSources или import closure. Проверить совпадение с bind-companion/request-from-capture для v13 и v14–v17, null/[] на root и child, отказ при null node/child list без аварийного выхода.

R1 · QA · NotRun. HB WithRetainedCompilerCheckpoint и MarkStages. Проверить прежние адреса и байты для длин 0, 1, 2, 3, 196607/196608/196609 и 64 МиБ, padding и повреждение dependencies до выдачи. Отмена при декодировании либо хешировании должна освободить authority lock без callback потребителя, последующее валидное чтение должно пройти. Проверить GC и discovery без декодирования лишних payload.

R1 · QA · NotRun. CollectUnleasedCaptures после успешного Commit перед sweep. При подмене байтов ledger, смене anchor, появлении prepared, другом recovery floor, недоступном remote.Read или иной generation с тем же digest проверить отсутствие удаления capture, run-keys и stage, отсутствие повторного Advance и сохранение действующих leases. Следующий GC должен пересчитать достижимость. Для совпадения проверить удаление только orphan и дополнительное чтение в счётчиках.

R1 · QA · NotRun. Для открытия workspace и Acquire проверить отсутствие удаления при превышении orphan inventory, позднем linked path, смене authority перед sweep. На уже открытом workspace проверить отказ stale selection, duplicate run и переполнение бюджета до cleanup. Проверить rollover RunsPerSegment, сохранение нового .run-keys, восстановление после отмены и отсутствие дополнительного remote.Read при пустом списке в Acquire.

R2 · QA · NotRun. ReconcileProjectPin при потерянном ответе Advance и истёкшей посторонней аренде: сверить исходную generation без maintenance Advance. Проверить смену головы между двумя Read, конфликт с более поздней ревизией даже при тех же project contents, pending publication и неподтверждённый prepared. Обычный ReadProjectPin сохраняет обслуживание аренд. Отдельно проверить отказ Studio при потере live lease после подтверждения pin.

R2 · QA · NotRun. Для HB/Studio `ReconcileProjectRequest` после потери подтверждения ReplaceProjectPin проверить привязку к исходной попытке, сохранение и точное сравнение request bytes/digest, точную project revision/head и действующую lease. Убедиться, что проверка до и после сериализации не выполняет maintenance write, expiry cleanup, lease renewal либо CAS; смена head/revision между чтениями, clock rollback, истёкшая/чужая lease, подменённые байты, cancellation и повреждённый receipt должны fail closed и сохранить last-good. Studio reflection: отсутствующий/неподдерживаемый метод или несовместимая сигнатура оставляет `CommitUnknown`, без fallback и повторного CAS; совместимый контракт допускает только восстановление в текущей сессии. Не смешивать с обычным `ReadProjectPin`/maintenance поведением.

R2 · QA · NotRun. HB CommitLeaseRemoval из Release и Dispose/ReleaseOwned с несколькими run. Потеря ответа после успешного Advance должна подтвердить отсутствие всех удалённых ключей и точную generation/digest без второго Advance, учесть releases один раз и сохранить неопределённый исход исходного ledger commit. Проверить старый/более новый head, смену между Read, timeout, повреждённый prepared, неопределённое обслуживание до release. Сохранить исходное исключение HB при отказе. В Studio совместить ошибку release с CommitUnknown, stale и отменой в CommitCore либо при проверке запроса, проверить UncertainAdvance, классификацию измерения и Data[«CircuitWeave.Studio.BridgeReleaseFailure»].

R1/R2 · QA · NotRun. HB Acquire и Renew при потере подтверждения Advance. Сверить точные generation/digest, clock, RunKey, LeaseId, capture, snapshot, Until, истечение во время второго remote Read, clock rollback, отсутствие повторной выдачи и повторного продления. Отдельно потерять ответ при удалении истёкшей посторонней аренды до Renew и проверить раздельные счётчики expirations, renewals, releases. Отмена между expiry и Renew не должна продлить аренду. При изменении головы или таймауте сохранить исходную неопределённость и запретить выдачу результата.

U3 · QA · NotRun. Core StudioSnapshotPublisher на Windows x64 NTFS. Проверить штатный PublishAsync с ReOpenFile, замену существующего pointer, потерю ответа Move после установки исходного файла и отказ при идентичной копии либо старом pointer с теми же байтами. Проверить hardlink, reparse, несовпадение FileId/volume, повторное открытие пути после VerifyAsync, sharing 32/33, отсутствие поддержки FileIdInfo, отмену и закрытие дескрипторов. Проверить отсутствие повторного Move и сохранение last-good. Отдельно проверить Linux statx без изменения контракта.

U3 · QA · NotRun. Обычный Core `StudioSnapshotPublisher` с совместным `CW_PUBLICATION_ATTEMPT_V1=1` и delivery pipe v5: при `CommitUnknown` проверить девять полей (прежние шесть плюс `attemptId`, `predecessorManifestSha256`, `deliveryChallenge`), lowercase N GUID, связанный с исходным временным manifest, predecessor как точный lowercase SHA-256 исходного pointer либо null при expected-absent, challenge равен запросному. Проверить замену существующего pointer, expected-absent, потерю ответа после Move, отказ/идентичную копию, отмену и недоступное чтение; при любом исходе не повторять Move/CAS, не выдавать admission/claim, сохранить last-good и `CommitUnknown`. Без opt-in или на старом CLI оставить ровно прежние шесть полей; включить только одну из двух opt-in частей — отказ/legacy envelope согласно согласованному поведению. Вариантный CommitVariantSet и AttachRtlLineage не должны менять схему от этого opt-in. Проверка не подразумевает успешной авторитетной reconciliation.

U3/V1 · QA · NotRun. CommitVariantSet на NTFS и Linux. При create-only с чужой идентичной копией, прежнем pointer с теми же байтами, подмене файла при ValidatePending или недоступном FileId/statx не принимать чужую установку. Подтвердить собственный Move при потере ответа, включая совпадающий predecessor, при полном совпадении дочерних pins. Проверить transient IO, общий deadline, отсутствие повторного Move и удаления повторно занятого temp имени после подтверждения. ReadPinned/ReadSetBytes — рост между проверкой и выделением, усечение, отмена по блокам, digest, reopen v1–v5 и ConfirmInstalledAttachment.

U3 · QA · NotRun. attach-rtl-lineage Windows NTFS / Linux x64 и arm64. Проверить штатный Directory.Move при удержании каталога, потерю ответа после установки, конкурирующий каталог с идентичными байтами, подмену назначения до и после чтения, reparse/symlink, отсутствие FileId/statx, locked directory, истечение бюджета, повреждение артефакта, отказ предварительной проверки staging. Подтвердить один Move, сохранение неопределённого staging, закрытие handles и отсутствие регрессии обычного файла/вариантов. Проверить неизменный CandidateOnly и шестиполевой CommitUnknown.

U3 · QA · NotRun. Для delivery pipe v5 потерять подтверждение Move(committed.pending, committed.v2), затем прервать stdout. Сверить исходный дескриптор, EOF, точные MAC и frame, выход процесса и admission. Отказать при копии с теми же байтами, hardlink, повреждении или наличии только pending. Проверить конкурирующие DeliveryKey.ClaimAsync/Dispose, отмену до и во время чтения, byte-range lock 33 при открытом дескрипторе, замену пути, сохранение лимитов, очистку ключа и временной копии stdin при отказе ToolLaunchSpec. Отдельно проверить, что неподтверждённый Core CommitUnknown не даёт admission или повторного CAS.

U3 · QA · NotRun. Core `StudioSnapshotPublisher.PublicationAttempt<TResult>.ClaimAsync` и `StudioCurrentSnapshotIntegrity.VerifyAsync`: при transient/unavailable первичном read после единственного Move проверить, что только исходное исключение той же попытки получает одноразовый claim и возвращает точный ранее подготовленный result после повторной сверки held witness/FileId, manifest bytes и полного CAS inventory. Проверить подмену/замену pointer, identical bytes другого файла, смену или добавление/удаление supplementary inventory file, изменение artifact length/digest/write time во время inventory, лишний/linked/reparse файл, повреждение self-contained manifest и смену указателя при финальном read. Проверить чужое/повторно использованное исключение, отмену, истечение общего 15s budget и ошибки VerifyAsync: никакого result admission, нового Move/CAS или снятия last-good; CommitUnknown сохраняет предложенный/наблюдённый pins. Проверить успешный claim и обычный успешный commit возвращают только тот же prepared result. Ограничение: claim действует внутри исходного publisher-вызова; межсессионного восстановления нет. Проверки не запускались.

U3 · QA · NotRun. Для StageAndMoveAsync проверить гонку создания/удаления между первым чтением previousPointer и CAS при ExpectedManifestSha256 и RequireMissingManifest. При отказе CreateNew временный файл другого владельца не должен удаляться в finally. Проверить RequireUnchangedInventory для ранее сохранённого и только что записанного снимка, включая невидимые в манифесте файлы.

A3 · QA · NotRun. GraphV2 Core ProjectValidated и StudioHierarchyValidator.Validate при свежем приёме и reopen. Clock либо Reset в роли valid/ready на top и дочернем экземпляре, второе плечо внутренний сигнал или порт, корректные пары Data/Channel. UIv2 ObjectInspector: два экземпляра одного child с разными родительскими сигналами, общий fan-out, просмотр valid/ready в обоих направлениях, Focus parent occurrence, paging, нет дубликатов канала или связи с external IP/другим родителем. Проверить отмену и stale, сохранение прежнего Graph.

## QA replay · новые H2/H3, R1/R2, U3 и A3 запросы · 21.12.2026

На обновлённых Core/Studio worktree выполнены адресные smoke и повторены доступные H2/H3 тесты. Итоги: Core publication smoke PASS, P15 изолированный replay PASS (audit + 2/2), Studio CandidatePublicationBoundary PASS (118 checks), WorkspaceReload PASS. CWINT05.Cli снова FAIL на v13 generated-request/compiler-digest assertion; ToolProviders smoke Blocked при компиляции по CS0117. Остальные fault-injection/native/authority-backed случаи остаются NotRun/Blocked по точным причинам в [журнале передачи](current/REPAIRPLAN_QA_HANDOFF_20261221.md). Пользовательские production изменения сохранены.

A2 · QA · NotRun. Core `RequireBoundaryUses` и Studio `CSharpHlsRamWritebackReader` для full-BIR stage v4–v9. Для boundary-only shared units сверить ровно entry/exit uses с BIR phase operations: ambiguous result, неверные phase/order, opcode, signedness/width/type, переставленные scalar operands, `OriginalNode`, bank/write/ReadyAfter должны fail closed; корректные `bool`/unsigned 1-bit и допустимые add/sub/mul/and/or/xor должны проходить. Проверить, что boundary issues остаются в parent HWIR и исключены только из periodic modulo demand. На Studio consumer проверить canonical phase/BIR placement, два entry/exit uses, certificate, parent rewrite и mapping pins для v7/v9; не считать reader самостоятельным proof boundary operand semantics. Сохранить чтение прежних схем и отказ при stale certificate/HWIR/mapping. Тестов не создавать и не запускать.

Статус этой строки: NotRun согласно явному условию запроса «тестов не создавать и не запускать». Текущие общие smoke не заявляются как покрытие этого контракта; для дальнейшего исполнения нужен отдельный разрешённый запрос на focused tests.

### Передача отдельному агенту QA · H3 и A2

- H3 · CWINT05.Cli Program.cs:2891. Проверить фактический код отказа v13 без attestation после AttachToSnapshot. По CSharpHlsRequestReaderV2.Read → HasExactReceiptCoverage ожидается CWHLS1017. Для положительного сравнения ComputeInputsDigest нужен отдельный канонический запрос с attestation, уникальным isolation receipt и пересчитанными pins. Не ослаблять admission.
- H3 · ToolProviders.Smoke CS0117. Сверить вызовы с текущим CSharpHlsDesignIndexReader.Read и проверять private RequestUsesGeneratorAttestation / ValidateRequestToolchain через штатный вызов host. Сохранить проверки подмены toolchain и отсутствия receipt.
- A2 · актуализация предыдущей строки для отдельной QA-сессии. RequireBoundaryUses заменён на RequireSharedUses. Проверить также смешанный набор (один unit с entry + loop, второй с entry + exit), неверный originalNode, перестановку операндов, повтор SSA, подмену opcode и типа, ненулевые IssueOffset и ReadyAfter в сыром folded checkpoint, 1024/1025 uses, сохранение v3 и last-good при отказе. В текущей сессии NotRun.

**H3/X1 · запрос отдельной QA-сессии, NotRun.** Через PrepareAsync и RunAsync проверить пропуск attestation в соседнем проекте после подписанного узла, повтор isolation receipt с другим регистром, нулевой и ненулевой выход, 64/65 дочерних проектов и глубину 6/7, v8/v9. Для UseSnapshotAddressedTransport проверить отсутствие ложного STALE, исходный request pin в Core и receipt, подмену каждого файла по отдельности, отмену и освобождение обоих handles до cleanup. Сравнить монолитный запрос, переход с вложенным request, context 3 МиБ и превышение на 1 байт.

**H3/X1 · отдельной QA-сессии.** Сопоставить точные байты inventory Python RequestInventory и Studio BuildRequestInventory на root и двух соседних узлах (включая zero-output). Проверить обе semantic-команды и produce с точным покрытием, отсутствующей/повторной/лишней строкой, заменой ZIP entry, отдельного pin, ключа или staged inventory, отменой, освобождением обоих leases, лимитами 16 МиБ документа, 32 МиБ JSON и 16 КиБ PEM. Старое отдельное чтение ZIP не считать admission. Native и fault injection NotRun.

**H3 · отдельной QA-сессии, NotRun.** Сопоставить generator-request → attach-generated → bind-companion → request-from-capture → produce на графе root → project → leaf с наблюдёнными детьми, сгенерированным исходником и zero-output. Проверить подмену дочерней DLL, порядка и ProjectId, несовпадение sandbox path при совпадающем virtual path, отказ компиляции, отмену и отсутствие повторного запуска генераторов. Для retained handoff v2/v3 проверить request codecs v1/v2, противоречивый внутренний digest при пересчитанных внешних SHA, замену source другого узла и неожиданные manifest outputs. Не считать replay подтверждением доверия.

**U3 · передача QA, NotRun.** Для StudioSnapshotPublisher, CommitVariantSet и attach-rtl-lineage проверить Windows и Linux x64/arm64. Подмена временного имени после CreateNew (включая идентичные байты), изменение содержимого без замены inode, отмена при частичной записи и сверке блоков, случайный конфликт каталога, Directory.Move с потерянным подтверждением, чужой объект по прежнему имени, symlink/вложенный каталог и превышение лимита при следующей очистке. Проверить last-good, отсутствие второго CAS, отсутствие удаления чужого объекта, одноразовое снятие ownership и освобождение handles. Для Windows отдельно проверить ReOpenFile и FileDispositionInfo, для Linux зафиксировать границу statx/unlink под lock.

**U3 · порядок approval в одной Studio session, NotRun.** Отдельной QA-сессии проверить два preview с одинаковым digest и разными nonce, завершение B → A и A → B, отказ запуска A при уже удерживаемой B, удержание B во время её чтения, замену A во время чтения, закрытие до approval и между approval и вызовом, отмену до взятия права чтения и после начала чтения. Проверить ровно одно освобождение stage, last-good, отсутствие повторного CAS и невозможность приёма только по pointer.

**V2 · запрос отдельной QA-сессии, NotRun.** OpenRoadWslPhysicalRun.RunCoreAsync на одобренном Windows x64/WSL комплекте. Проверить видимость только 7 файлов /input или 8 с VCD, выполнение ABC wrapper, отказ при reparse/alias, конфликте CreateNew, росте runtime после CaptureAsync, превышении агрегата Yosys, смене SDC/VCD до выдачи результата. Проверить границы 1 МиБ RTL и 128 КиБ VCD, отмену и cleanup без measured evidence при отказе. Не трактовать native smoke как подтверждение происхождения EDA.

**V2 · запрос отдельной QA, NotRun.** YosysWslRuntimeSnapshot.CaptureAsync и оба потребителя YosysWslStructuralRun/OpenRoadWslPhysicalRun. Проверить смену caller-owned pins после начала CaptureAsync, оба профиля с Liberty и без, пустой разрешённый share-файл, превышение остатка TotalBytes, подмену input.sv ссылкой, отмену при копировании и освобождение lease. В этой сессии тесты не создавались и не запускались.

**V2 · запрос отдельной QA, NotRun.** OpenSTA, OpenROAD, nextpnr и провайдер Icarus. Подмена файла между capture и staging на более длинный или короткий при фиксированном lock, отказ до создания файла назначения, тот же размер при неверном SHA-256, отмена и reparse point при обходе Icarus. Проверить обе поддерживаемые пары pins OpenROAD. Тесты здесь не создавались и не запускались.

**V2 · запрос отдельной QA, NotRun.** RunVerifiedPowerExperimentAsync для записанного Icarus v1. Проверить отказ с вручную созданным snapshot без receipt, подмену VCD и testbench pin, отмену, соответствие обоих массивов результата исходным SHA-256 и старый вызов по digest с пустым ActivityReceiptBytes. Тесты здесь не создавались и не запускались.

**U3 · запрос отдельной QA, NotRun.** CSharpHlsPublicationSession.TryTransferResult и CSharpHlsProducerHost. Две успешные публикации A/B одной сессии в обратном порядке, старый A перед Invoke и после проверки receipt, только approval B без передачи, закрытие при передаче, отмена, параллельное ObserveOnceAsync отдельной неопределённой попытки. Проверить last-good, Refused для stale verified, отсутствие повторного CAS и удаление staging ровно одним владельцем.

**U3 · запрос отдельной QA, NotRun.** Изменить доступный через MemoryMarshal массив выданного ProducerResponse, проверить неизменность следующего чтения и scheduled reopen для v5–v7. SaveRamCoreAsync с изменением ещё не записанного блока запроса и отменой в середине копирования должен отказать до HB Retain и Move. Проверить очистку staging и сохранность last-good.

**U3 · QA, NotRun.** SaveRamCoreAsync → PublishAsync. Обычный и восстановленный Move, исключение после rename, замена каталога байтовым клоном, замена request или удаление локального BIR, поздняя отмена и истечение 15 секунд. Проверить один Move, отсутствие повторного OpenPhysical и HB Advance при сверке установки, сохранение last-good и retention при CommitUnknown.

**U3 · отдельная QA, NotRun.** CreateCatalogStage и RemoveLeasedDirectory при заранее занятом имени, несовпадении lease и пути, отказе ACL. Folded export с потерянным подтверждением Move, клоном каталога, заменой отчёта, лишним файлом publication, поздней отменой, превышением 15 секунд. Проверить один Move, сохранение спорных каталогов, отсутствие допуска чужой копии и прежний reopen с parent pin.

**U3 · QA Windows x64, NotRun.** CreateStageRoot через NtCreateFile с удержанным parent, коллизия имени, отказ ACL, длинные пути, создание дочерних файлов при удержании каталога, попытка переименования до выдачи. PendingRamSave с DuplicateHandle при отмене до/после claim, освобождение обоих дубликатов, один Move под witness. Проверить также CreateOwned при обычном завершении producer и EDA.

**U3 · запрос отдельной QA, NotRun.** DeleteEmptyStageRoot на Windows. Подмена пустого каталога после закрытия lease при живом witness, отказ DELETE, непустой каталог и конфликт share mode. Проверить сохранность подмены, обе причины CleanupUnconfirmed при исходной отмене или отказе, отсутствие удаления после неопределённой retention или попытки Move.

**U3/H3 · запрос отдельной QA, NotRun.** Windows RemoveStageContents при подмене файла или каталога после открытия, reparse point, позднем добавлении, отказе DELETE, переполнении 65 536 записей и исчерпании handles. Проверить отмену CopyToOwnedStageAsync SDK и generator, отсутствие повторного обхода и корректную очистку producer runtime/input перед выдачей.

**H1/H3 · запрос отдельной QA, NotRun.** Добавление незаявленных Directory.Build.props, response file, DLL и пустого каталога в staged project/runtime после approval, смена регистра пути, пропавший файл, reparse point и отмена. Проверить отказ до запуска и при изменении состава до чтения результата, оба штатных разрешённых набора входов SDK и generator.

**H1 · отдельная QA, NotRun.** CopyProjectTreeAsync на дереве с 100 000 и 100 001 записями, включая пропускаемые файлы. Граница 20 000 каталогов с учётом корня и очереди. Отмена на широком каталоге до сортировки. Проверить совпадение digest при разных порядках перечисления одного набора, сохранение фильтров и отказ при подмене файла ссылкой.

## QA 21.12.2026 · обработка новых запросов

Ревизии в ходе работы изменялись параллельно. Наблюдавшиеся в конце Core `ed27586fd7d651fc310fa477c7eb666cd29fe0e2`, Studio `dad1831699c326ba9bd4bd118fe7c5efe66fc96d`. Существующие пользовательские изменения сохранены. Синтетические signatures и receipts проверяют только поведение потребителя.

| Запрос | Фактическая проверка | Результат и остаток |
|---|---|---|
| H3 v13 и inventory | `dotnet build tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --generator-inventory-checks` и без аргументов | PASS, оба запуска exit 0. Обновлены фикстуры подписанного v13/v11 и независимых pins. Inventory проверяет отсутствие pin, дубликат, неверный SHA, лимит и отмену. Реальная поставка и native evidence остаются NotRun. |
| A2 RequireSharedUses | `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` | PASS, exit 0. Синтетические mixed units и отказы origin, operand, type, opcode, phase, duplicate и ReadyAfter. Checkpoint 1024/1025 и last-good NotRun. |
| U3 session и stage | `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` | PASS, exit 0, 136 checks. Synthetic проверяет defensive copies v5–v7, порядок approval, отмену и Windows stage ownership/delete. Использованы ранее собранные зависимости, полная пересборка NotRun. Реальные publication/reopen, Move fault injection, ACL и race сценарии остаются NotRun. |
| V2 activity | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` | Первый запуск FAIL CS0103/CS0246 в новых тестах из-за отсутствующего using, исправлено. Повторный запуск выполняется. Реальные Icarus/EDA входы и measured evidence остаются EvidenceUnavailable. |
| Новые H1/H3 и U3 | CopyProjectTreeAsync 100000/100001, подмена staged inputs и RemoveStageContents race | NotRun. Нужны управляемые точки синхронизации, подтверждённые SDK/generator inputs и отдельный Windows fixture. Владелец Studio ToolProviders QA. |

Предыдущие промежуточные запуски CWINT05 обнаружили устаревшие pins и ожидания тестов, после обновления полная проверка выше прошла. Промежуточный Candidate smoke сначала завершился ошибкой старой фикстуры PendingRamSave и затем session approval, фикстуры обновлены. Сборка ToolProviders с оптимизацией остановлена вручную после длительной компиляции. WinUI не читался и не запускался. Полный пакет RepairPlan не запускался.

**X1 · запрос отдельной QA, NotRun.** Подмена semantic context после проверки до открытия lease, reparse point, лишний staged input при discovery и при фактическом запуске, исчезновение ожидаемого входа, поздняя отмена. Проверить обе формы transport и обязательные generator/ranked/scheduled inputs; результат неподтверждённой публикации не допускается.

**A3 · отдельная QA, NotRun.** Core HwirStudioHierarchyProjection и StudioHierarchyValidator: валидные parent clock/reset input bindings, ошибочные cross-kind, parent data, internal net without explicit kind, output parent, типовой mismatch. Проверить прежнюю Graph v2 схему и штатный экспорт.

**X1/A2 · дополнительная QA, NotRun.** PinnedRuntimeLease.OpenAsync: rooted/traversal, colon, case collision, превышение file/count/total, отказ до хеширования, exact length и отмена. FoldedSearch: branch inventory >32 при допустимой baseline, ProfileLimitRefused и последующие варианты/префикс.

## QA · V2 и новые запросы A3 · 21.12.2026

Наблюдавшиеся HEAD Core `4be54da71802658339b7227403e2f5cbb2c7bb9d`, Studio `474edeb732518f7a9b7ac661c5b707dea2c18ac1`. Репозитории менялись параллельно, пользовательские изменения сохранены.

| Запрос | Фактические команды и результат | Остаток |
|---|---|---|
| V2 activity и Yosys | `& 'C:/Program Files/dotnet/sdk/11.0.101/Roslyn/bincore/csc.exe' "@$env:TEMP/cw-v2-qa/build3.rsp"`, затем `dotnet "$env:TEMP/cw-v2-qa/qa.dll"` — PASS, exit 0. Синтетические проверки `VerifiedActivityGuardSmoke`, `VerifiedActivityCompatibilitySmoke`, `YosysRuntimeAdmissionSmoke` используют ранее собранные Release DLL ToolProviders и net11.0 reference assemblies. Проверены отказы при отсутствии receipt, подмене VCD у неподтверждённого snapshot, отказе approval, отмене, legacy digest, отсутствующих файлах и неверных pins. | Это изолированный запуск с временным response-файлом и ранее собранными DLL. Неподтверждённый snapshot отказывает до проверки отдельного testbench pin. Успешный capture, реальная Icarus receipt и measured evidence остаются EvidenceUnavailable. Новые тесты подключены к `--openroad-verified-activity-guard-smoke`. |
| V2 большая сборка | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` — прервана вручную после нескольких минут. | Компиляция началась до исправления недостающего аргумента `OpenRoadWslRuntimeProfile` и добавления Yosys smoke. Финальная сборка проекта с текущими файлами NotRun. |
| A3 Studio hierarchy | `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1`, затем `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, exit 0, 140 проверок. Добавлены отказы output parent, ширины, signedness и отсутствующего parent port. | Использованы ранее собранные зависимости. Прямые проверки Core HwirStudioHierarchyProjection и штатный экспорт Graph v2 остаются NotRun. |
| H1/H3/X1 и U3 новые запросы | Адресные проверки race, пределов каталога, staged inputs и transport не запускались. | NotRun. Нужны управляемые точки синхронизации, подтверждённые SDK/generator inputs и Windows fixture. Владелец Studio ToolProviders QA. |

Субагенты подготовили Yosys admission, V2 адресный запуск и A3 hierarchy. Тестовые входы синтетические. Проект WinUI не читался, не собирался и не запускался.

**A2 · отдельная QA, NotRun.** Суммарная проекция RAM schedule 1024/1025 с банками, shared issues и BIR. Проверить ProfileLimitRefused только при folded search до replay, обычный Create/AnalyzeHeaderFusion и replay отказывают по InvalidDataException, некорректные поля периодической операции остаются отказом, дальнейшие варианты и проверенный префикс сохраняются.

## QA · новые адресные проверки · 21.12.2026

Зафиксированы Core HEAD `786a0dd2fef9e45e2b284955489db39fdf743e69` и Studio HEAD `474edeb732518f7a9b7ac661c5b707dea2c18ac1` в начале работы. Production-файлы содержали пользовательские изменения, они сохранены.

| Запрос | Тест, команда и результат | Непроверенные условия |
|---|---|---|
| X1 runtime inventory | `tests/CircuitWeave.Studio.ToolProviders.Smoke/RuntimeInventoryBoundsSmoke.cs` проверяет синтетические пути traversal/root/colon/backslash, регистровую коллизию, пустой inventory, длину ±1, отмену и успешную точную длину. Изолированная сборка `& 'C:/Program Files/dotnet/sdk/11.0.101/Roslyn/bincore/csc.exe' "@$env:TEMP/cw-lease-qa/build.rsp"` и `dotnet "$env:TEMP/cw-lease-qa/CircuitWeave.Studio.ToolProviders.Smoke.dll"` — PASS, exit 0. Использованы ранее собранные Release DLL и временный response-файл. Добавлен selector `--runtime-inventory-bounds-smoke`. | File/count/total пределы и доказательство отказа до хеширования остаются NotRun. |
| A2 shared uses | В `tests/CircuitWeave.P08.Orchestration/SharedUseChecks.cs` добавлена проверка отмены. `dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` — PASS, exit 0. | Суммарная проекция RAM schedule 1024/1025 и ProfileLimitRefused остаются NotRun. Нужен полноценный RAM loop и transaction-state fixture. Владелец Core QA. |
| A3 Studio hierarchy | `tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/HierarchyCancellationSmoke.cs` проверяет отмену до чтения повреждённого графа. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 141 проверка. | Использованы ранее собранные зависимости. Прямой Core projection и Graph v2 export остаются NotRun. |
| V2 ToolProviders | `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` запущен, компиляция продолжается. | Итог полной сборки на момент записи неизвестен. Сборка началась до добавления нового runtime inventory selector, для него проведён отдельный запуск выше. |

Другие открытые H1/H3/X1, U3 и V2 сценарии перечислены выше в очереди и сохраняют статус NotRun или EvidenceUnavailable согласно требуемым входам. В работе участвовали субагенты Core, Studio и ToolProviders. WinUI не читался, не собирался и не запускался.

**U3 · QA NotRun.** StoreCommittedFrame private-file/v2: штатный Move, потерянный ответ Move после установки, замена pending или ready байтовым клоном, повреждение HMAC/response, ошибка stdout. Проверить один Move, идентичность исходного файла и отказ без подтверждённого хранения; legacy transport остаётся прежним.

**U3 · отдельная QA, NotRun.** Ключ private-file/v2, authenticated committed frame, nonzero exit/OutputTruncated после подтверждённого cleanup, пустой stdout и совпадающий prefix. Проверить удержание точных bytes и digest исходной попытки, конфликтный stdout, неверный HMAC, отсутствующий/current different pointer, отмену и закрытие сессии. Core outcome отображается отдельно, host admission и workspace сохраняют прежний отказ, CAS не повторяется.

**U3 v8 · QA NotRun.** Подтверждённый frame после nonzero exit с пустым stderr, совпадающий пустой/частичный/полный stdout, проверка inventory, replay RAM и scheduled/packed handoff. Отдельно проверить exit 2, 124–255, усечение, отмену, конфликт stdout и чтение v5–v7.

**A2 · QA NotRun.** Итоговый граф с 16 384 и 16 385 рёбрами после добавления служебных зависимостей. Проверить ProfileLimitRefused для текущего folded candidate, сохранение префикса, InvalidDataException при replay и при структурной ошибке.

**A2 · QA NotRun.** Отдельно проверить превышение лимитов входного инвентаря переходов и ветвлений в полной проекции, включая ProfileLimitRefused в folded search и InvalidDataException в обычном режиме. Пустая обязательная часть сведений о ветвлениях остаётся структурным отказом.

**SEM1 · QA NotRun.** Чтение induction local и параметра границы в условии и ветвях обычного условного выражения в helper for/while. Проверить совпадение interpreter и lowering, отклонение ref-условного выражения и записи в счётчик внутри ветви.

## QA · проверка очереди после сборки · 21.12.2026

Сборка `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore -m:1 -nr:false -p:EnableSourceLink=false -p:UseSharedCompilation=false -p:Optimize=false` завершилась PASS, exit 0, 0 предупреждений, 0 ошибок, 8:24. Она началась до добавления selector runtime inventory. Из Studio выполнено `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj -c Release --no-restore --no-build -- --openroad-verified-activity-guard-smoke` — PASS, exit 0, синтетические guard и legacy digest. Подтверждение реального Icarus и measured evidence остаётся EvidenceUnavailable.

В очереди остаются новые U3 private-file/v2 и v8, A2 ограничения графа и SEM1 induction helper. Адресные тесты этих новых условий в данном прогоне не запускались, статус NotRun. Нужны fixture оригинальной попытки и управляемые сбои Move для U3, полный RAM schedule fixture для A2, тесты interpreter/lowering для SEM1. Владельцы соответственно Studio/Core QA, Core architecture QA и Core frontend QA. Пользовательские изменения сохранены.

**SEM1 · QA NotRun.** Отказ при ref local, инициализированном ссылкой на induction local RAM-цикла. Сверить диагностику до lowering и прежнее принятие обычной копии значения.

## QA · U3, A2, SEM1 и реестр RepaiePlanErrorsTask

Проверен `docs/roadmap/RepaiePlanErrorsTask/README.md`. Это реестр открытых критериев и зависимостей, а не перечень подтверждённых дефектов. Существующие пользовательские изменения Core и Studio сохранены. Новые тесты в этом проходе не добавлены.

| Критерий | Фактический результат и остаток |
|---|---|
| SEM1 | Из Core выполнено `dotnet run --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj --no-restore -p:UseSharedCompilation=false` — FAIL, exit -532462766, assertion `Program.cs:839`, ожидался отказ HWR0610 для byte N=16 post-loop expression. Это существующий сценарий, он не проверяет запрошенный induction helper с conditional. Причина расхождения не установлена, владелец Core frontend QA. |
| A2 | Требуемые суммарные 1024/1025 и 16384/16385 остаются NotRun. Existing SharedUseChecks не доказывают границы полного графа. Нужен валидный RAM loop и transaction-state fixture, владелец Core architecture QA. |
| U3 | Existing HostReceiptV6Smoke содержит часть private-file/v2 и отказов stdout, но Move identity, потерянное подтверждение и проверка HMAC оригинальной попытки остаются NotRun. Требуются управляемый fault injection и fixture ключа исходной попытки, владелец Core/Studio publication QA. |
| Реестр H1–H3, P1–P2, R1–R2, X1–X2, A3, V1–V3, COST1–COST2 | Дополнительные адресные тесты не созданы и не запущены. Позитивные G1–G5, авторитетные receipts и production baseline требуют внешних входов, перечисленных в реестре. Остальные доступные локальные ветви требуют отдельной реализации тестов. Владельцы указаны в реестре. |

Три субагента и отдельный агент по реестру провели сверку, но новых проверок не представили. Полный пакет не запускался. Studio WinUI не читался, не собирался и не запускался.

**SEM1 · QA NotRun.** Escape счётчика и локального звена границы через ref local, ref conditional и взятие адреса. Проверить отказ в SourceLimit/Build и TryInductionExtent, сохранение чтения по значению.

**SEM1 · QA NotRun.** TryInductionExtent с записью счётчика в BranchValue и недоказанной границей должен отказать до RamInductionRange. Также проверить неисполняемый вход, несогласованное число рёбер header и прежний корректный preheader/latch.

**SEM2 · QA NotRun.** Replay BIR со span inventory при отсутствии request.Source.Assembly и Windows-разделителях. Проверить выбор того же pinned owner, отказ для чужого assembly, source pin и диапазона span.

**SEM2 · QA NotRun.** Отсутствующий и неоднозначный Roslyn owner, два дерева с одинаковым нормализованным путём и прежний успешный replay с единственным pinned owner. Неоднозначность должна возвращать штатный отказ checkpoint.

**SEM2 · QA NotRun.** Повреждённые JSON plain/grouped/snapshot envelopes, null обязательных полей, неизвестные и повторяющиеся поля, отмена и чтение прежних корректных checkpoint. Ожидается InvalidDataException для неверной структуры и сохранение OperationCanceledException при отмене.

**SEM2/R1 · QA NotRun.** Malformed JSON с совпавшим content address в stage manifest и во вложенном memory payload. Проверить InvalidDataException с исходной JsonException, отсутствие допуска и повторного запуска extraction после отказа, сохранение прежних схем.

**R1 · QA NotRun.** Файл исчезает между перечислением и чтением во время collection. Проверить продолжение обхода без учёта этого файла как удалённого, приоритет отмены и отказ при несовпадении retained bytes.

**R1 · QA NotRun.** Отсутствующий локальный каталог при настроенном retained reader: точный retained checkpoint открывается с проверкой ownership и digest. Проверить отмену, отсутствие retained copy и отказ при ошибке доступа или ссылке.

**R1 · QA NotRun.** Отменить retained read, после чего reader возвращает null, пустой, чрезмерный либо корректный ответ. Open и RecheckAddress должны завершиться отменой и записать Canceled.

## QA · продолжение разбора CWINT06 и новых задач · 21.12.2026

CWINT06: воспроизведено, что `LoopPairReturnExpression16` допускается без диагностики. Production budget — 256 HWIR nodes, N=16 не превышает его. Тест ожидал HWR0610 без измерения фактического размера графа. В тесте ожидание заменено на Admitted и добавлено сравнение с независимым C# oracle на всех 65 536 парах входов. Следующий запуск остановился на отдельном устаревшем подсчёте PopCount8: actual `zext=16, bitcast=40, ashr32_mask5=8, and=8, add=8, trunc=8`, ожидалось `trunc=9`. Это расхождение ещё не разобрано, общий CWINT06 остаётся FAIL/NotRun после последней правки.

U3: в `tests/CircuitWeave.CWINT05.Cli/CommittedFrameChecks.cs` добавлены encoder проверки pins/payload, изменения frame при изменении payload, отказа неверного manifest и oversize. Команда `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --committed-frame` — PASS, exit 0. Core HMAC consumer отсутствует, Studio проверка не выполнена. Потерянный Move и подтверждение staging identity остаются NotRun.

P1/P2 в RepaiePlanErrorsTask: `dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore --no-build -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures` — PASS, exit 0. Existing coverage включает mismatch refusal и LegacyStrict; новых тестов не добавлено.

A2 границы 1024/1025 и 16384/16385 остаются NotRun, необходим полный RAM loop fixture. SEM1 induction helper и SEM2 malformed envelopes текущим проходом не покрыты. Реестр остальных пунктов просмотрен, новых тестов для них не добавлено. Владельцы Core architecture, Core frontend и publication QA.

**R1 · QA NotRun.** Отмена в последнем callback collection, включая неверный размер retained bytes и завершение reader без callback. Проверить Canceled, сохранение счётчиков уже выполненной работы и отсутствие дальнейшего удаления.

## QA · уточнение результатов CWINT06, U3 и P1/P2

Предыдущий промежуточный отчёт выше дополнен результатами завершившихся запусков.

| Критерий | Команда и результат | Ограничения |
|---|---|---|
| CWINT06 / SEM1 | `dotnet run --project tests/CircuitWeave.CWINT06.BoundedLoop/CircuitWeave.CWINT06.BoundedLoop.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591` — PASS. Старое ожидание HWR0610 для N=16 было неверным: текущий результат Admitted при бюджете 256 узлов. Добавлено сравнение всех 65 536 пар байтов с независимым C# oracle. Для PopCount8 актуализирован подсчёт trunc с 9 до 8, при сохранении независимой проверки всех 256 входов. | Запрошенные SEM1 induction helper и SEM2 malformed envelopes остаются NotRun. |
| U3 | `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --no-build -- --committed-frame` — PASS. Добавлены проверки кодирования pins, payload и отказа неверного manifest/oversize. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 142 проверки. Добавлена проверка отказа изменённого HMAC на синтетическом ключе. | Studio использует ранее собранные зависимости. Потерянный Move, staging identity и v8 остаются NotRun. |
| P1/P2 | `dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj --no-restore -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures` — PASS. Добавлен отказ несоответствующей caller/session policy до чтения отсутствующего request с сохранением result и publication. | Production authority для разрешённого режима остаётся Blocked согласно реестру. |
| A2 | Новых тестов не добавлено. | Полные границы 1024/1025 и 16384/16385 остаются NotRun, необходим валидный RAM loop/transaction-state fixture. Владелец Core architecture QA. |

Участники выполняли проверки независимо. Существующие пользовательские изменения production и документации сохранены. WinUI не читался, не собирался и не запускался.

## QA · A2, SEM1, SEM2 и U3 · адресные проверки

| Критерий | Тест и фактический результат | Оставшиеся условия |
|---|---|---|
| U3 private-file/v2 | В `tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CommittedResponseSmoke.cs` добавлен synthetic frame с корректным HMAC после изменения payload, но с исходным digest. Consumer должен отказать. `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 143 checks. | Сборка использовала ранее собранные Release зависимости. Move identity, потерянное подтверждение и v8 остаются NotRun. |
| SEM2 plain checkpoint | `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` через reflection проверяет действующий `MemoryBoundaryCheckpointCodec.Decode`: malformed JSON сохраняет JsonException как причину InvalidDataException, null/отсутствующие/дублированные/неизвестные поля отказывают, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. | Grouped/snapshot envelopes, содержательно валидные старые схемы, replay и pinned owner отдельно NotRun. Reflection выбран для внутреннего codec и проверяет только границу декодирования. |
| A2 | Новых тестов и запусков нет. Проверены места ограничений полной проекции `RamWritebackSchedule.cs:598,705,742,820`. | 1024/1025 и 16384/16385 NotRun. Для проверки требуется валидный RAM loop и transaction-state fixture, владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while и ошибки записи/границы остаются NotRun, владелец Core frontend QA. |

Работа с подзадачами выполнена частично. Субагенты не добавили тестов A2/SEM1/SEM2/U3, указанные выше две проверки добавлены и запущены основным агентом. Изменения production пользователем сохранены. WinUI не читался, не собирался и не запускался.

**R1 · QA NotRun.** Отменить discovery внутри MoveNext перед возвратом true и false. Для индексного и резервного перечисления ожидать OperationCanceledException, освобождение перечислителя и отсутствие выдачи checkpoint после отмены. Отдельно отменить после повторного использования ранее открытого entry и до выдачи совпадения.

## QA · продолжение fixtures A2, SEM1, SEM2 и U3

| Критерий | Фактическая проверка | Остаток |
|---|---|---|
| SEM2 envelopes | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` расширен synthetic fixture. Через reflection вызывается `ReadCheckpointJson<T>` для `MemoryBirEnvelope`, `GroupedEnvelope`, `SnapshotEnvelope`: malformed JSON, отсутствующие и null поля, дублирующиеся и неизвестные свойства дают InvalidDataException с JsonException, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. | Это проверка внутренней JSON-границы, не полный replay, не content-addressed stage и не подтверждение совместимости старых схем. Эти сценарии и Roslyn owner остаются NotRun. |
| U3 | Повторено `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:BuildProjectReferences=false -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, 143 checks. | Использованы ранее собранные Release зависимости. Новый Move/v8 fixture не создан. Нужен управляемый fault injection в host publication flow, проверка Move identity и v8 остаётся NotRun. Владелец Studio publication QA. |
| A2 | Новых тестов и запусков нет. | Валидный synthetic RAM loop/IRamTransactionState fixture для полной проекции не построен. 1024/1025 и 16384/16385 остаются NotRun. Владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while и отрицательные случаи остаются NotRun. Владелец Core frontend QA. |

Субагенты проверили доступные fixtures. U3 smoke повторён субагентом, SEM2 fixture расширен основным агентом. Изменения production пользователем сохранены. WinUI не читался, не собирался и не запускался.

**U3 · RAM variant set, QA NotRun.** При неопределённом исходе единственного Move проверить связь attemptId с исходным proposal и точный predecessor SHA либо null при первой публикации. Проверить прежний отказ без opt-in и привязку deliveryChallenge при opt-in, отсутствие приёма только по диагностике и отсутствие второго Move.

**U3 · RAM set late claim, QA NotRun.** После временных ошибок чтения до поздней сверки проверить возвращение исходного ответа по тому же файловому дескриптору и полному pinned generation. Для отсутствующего указателя, прежнего digest, подмены inode, повреждённого дочернего manifest, отмены и истечения дедлайна поздняя ветвь должна сохранить CommitUnknown. Проверить один Move и освобождение lock.

**U3 · QA NotRun.** Для snapshot и RAM-set после ошибки Move проверить отсутствующий указатель и исходный predecessor при сохранённом private proposal, исчезнувшем proposal и подменённом private имени. Только совпавший исходный дескриптор и точные байты позволяют подтвердить отказ. При неопределённом исходе RAM-поколение сохраняется. Проверить освобождение lock и единственный Move.

**U3 · QA NotRun.** После успешного Move snapshot проверить точное чтение под исходным witness; при временном сбое чтения проверить одноразовый ClaimAsync и возврат исходного ответа. Подмена файла, повреждение и отмена после Move дают CommitUnknown с исходными attemptId и predecessor. Проверить один Move и освобождение lock.

## QA · продолжение fixtures и replay

| Критерий | Запуск и фактический результат | Оставшееся |
|---|---|---|
| SEM2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CheckpointInvalidJsonChecks.cs` добавлен synthetic вложенный JSON с неизвестным полем для каждого из plain/grouped/snapshot envelope на внутренней границе `ReadCheckpointJson<T>`. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --checkpoint-invalid-json` — PASS, exit 0. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:NoWarn=1591 -- --ram-bir-replay` — PASS, exit 0. Existing synthetic replay повторно открывает точный checkpoint, отказывает при другом snapshot без записи и проверяет retained ownership. | Nested тест использует reflection и проверяет JSON-границу. Не доказаны malformed content-addressed stage, неоднозначный owner, старые схемы и полный набор реальных источников. NotRun. |
| A2 | Новых тестов и запусков нет. Найдена RAM fixture Step в `RamVariantPipelineChecks`, но её state/allocation не переданы в полный вызов `AnalyzeHeaderFusion`. | Границы 1024/1025 и 16384/16385 NotRun. Нужен валидный synthetic IRamTransactionState и согласованный allocation, владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Induction helper for/while с conditional и записью счётчика NotRun. Найдены существующие Roslyn helper/CFG fixtures, но требуемый сценарий не реализован. Владелец Core frontend QA. |
| U3 | Новых тестов и запусков нет. | Move identity, late claim и v8 остаются NotRun. Нужны управляемые сбои на границе публикации и pinned generation fixture. Владелец Core/Studio publication QA. |

Три субагента исследовали A2/SEM1/U3, новых тестов не представили. SEM2 расширен основным агентом. Работа остаётся частичной, пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.

**U3 · RAM set after acknowledged Move, QA NotRun.** Подтвердить точное чтение и inventory после успешного Move. При подмене байтов или дескриптора, пропавшем указателе, смене на predecessor, отмене или повреждении поколения ожидать CommitUnknown, сохранённое поколение и отсутствие повторного Move. Временный сбой может разрешиться поздним чтением под исходным witness.

**U3 · QA NotRun.** После подтверждённого workspace commit оставить полный committed.pending и потерять stdout. Проверить одноразовый claim при подтверждённом cleanup и обычную проверку инвентаря. Усечённый файл, ошибочный HMAC, другой challenge, конфликт stdout, оба имени, отсутствие cleanup и отмена должны исключать допуск. Сравнить receipt private-file/v2 с обычным committed.v2.

**U3 · HB physical variant claim, QA NotRun.** При потере подтверждения BindPhysicalVariant проверить точный оригинальный receipt, один claim, отказ чужого engine scope без расходования и повторного Advance, отмену до claim и конфликт authoritative head после claim. Сверить точные roots, retention ID и генерацию.

**R1 · QA Passed, Core P08 targeted.** Субагент core_qa выполнил отдельный сценарий discovery cancellation для MoveNext, возвращающего true и false. Ожидались отмена и освобождение перечислителя. Команда из Core: dotnet run --project tests/CircuitWeave.P08.Orchestration/CircuitWeave.P08.Orchestration.csproj -c Release --no-restore -- --discovery-cancellation. Exit 0, R1 discovery cancellation PASS. Приёмка live lease/authority race не покрыта.

**U3 · HB replacement claim, QA NotRun.** Потерять ответ Advance при ReplaceProjectPin. Проверить атомарную одноразовую сверку, отказ чужого scope и другого Run без расходования, отмену до claim, отказ при изменении authority head и побайтовое совпадение исходного запроса. Advance должен быть вызван один раз.

**U3/R1 · HB stage graph, QA NotRun.** Потерять ответ Advance при PublishCompilerStageGraph. Проверить подтверждение только для точной предложенной generation/digest, project retention, обновлённого списка roots и валидной closure. Изменение head, отсутствие root, повреждённый child и истечение дедлайна сохраняют исходный CommitUnknown. Проверить один Advance и штатный Core retained readback.

**R2/U3 · QA NotRun.** Отложить подтверждение Acquire/Renew HB за expiry и проверить недоставленную аренду при подтверждённом ledger commit. В Core protected reopen симулировать исходный неизвестный stage Advance и Release, продвигающий head либо выбрасывающий ошибку. Наблюдение должно относиться к исходному Advance и выполняться до Release, release должен быть вызван, новый Advance для сверки запрещён.

## QA · продолжение A2, SEM1 и U3

| Критерий | Фактические изменения и результат | Остаток |
|---|---|---|
| U3 | `CommittedResponseSmoke.cs` обновлён под текущую сигнатуру `ReadCommittedFileAsync(directory, entry, ...)`. В `StageDeletionSmoke.cs` добавлена проверка, что `RequireCatalogDestination` принимает два handle одной директории и отказывает для чужой директории. Из Studio выполнены `dotnet build tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -m:1` и `dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj -c Release --no-restore --no-build` — PASS, exit 0, 145 checks. Сборка включает project references. Первое выполнение fixture отказало из-за абсолютного пути entry, fixture исправлен на относительное имя. | Это тест сравнения handle identity, а не воспроизведение потерянного ответа Move, v8, RAM-set late claim или HB claim. Они остаются NotRun и требуют fixtures исходной попытки и управляемых сбоев. |
| A2 | Новых тестов и запусков нет. Найдена RAM fixture Step, путь к полной проверке проходит через `IPersistentHardwareMemoryFrontend.OpenTransactionPlan`, reference и allocation, затем `AnalyzeHeaderFusion`. | Соединить сохранённый BIR, transaction state и allocation с полной проекцией не удалось. 1024/1025 и 16384/16385 остаются NotRun. Владелец Core architecture QA. |
| SEM1 | Новых тестов и запусков нет. | Для `TryInductionExtent` нужен Roslyn helper CFG fixture с addressable memory и проверкой interpreter/lowering. Запрошенные positive и refusal случаи остаются NotRun. Владелец Core frontend QA. |

Субагенты выполняли независимые подзадачи. U3 тесты добавлены и запущены, A2/SEM1 остаются открытыми. Существующие пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.

**U3 · Core pending delivery, QA NotRun.** После подтверждённого commit сорвать Move delivery и запись stdout. Проверить exit 0 только если сохранён точный исходный witness под ready или под pending при отсутствии ready. Повторный Move запрещён. Проверить отказ при конфликтующем ready и подмене pending.

**R1/U3 · QA NotRun.** При CommitUnknown от commitRetained или отмене сорвать cleanup предварительно созданного .cw-stage.pending. Проверить сохранение исходного исключения и статуса, отсутствие повторной записи и отсутствие удаления reparse-point.

## QA · A2 и SEM1 · 21.12.2026

Срез начал работу на Core `95ef145460aabce59ad6a849254ca8223155050f`, во время проверок HEAD изменился на `1975136badc252894b25483e5b0673e5c36f19cf`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Оставшееся |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлена предварительная отмена `ExploreRamStructureAsync` с валидным synthetic RAM checkpoint и проверкой отсутствия LocalWrites. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0. | Границы полной проекции 1024/1025 и 16384/16385, ProfileLimitRefused и replay остаются NotRun. Нужен валидный transaction state/allocation и проверка полной проекции. Владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены три synthetic helper loops с записью induction в условии, аргументе и ветви. Для отдельного запуска добавлен selector `--memory-access-analysis` в PublicFrontend Program. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Все три дают общий HWMEM0002. | Static helper может отказывать до TryInductionExtent, поэтому данные тесты не доказывают induction анализ. Позитивные helper for/while, oracle/lowering и точный отказ записи счётчика остаются NotRun. Владелец Core frontend QA. |
| PublicFrontend полный smoke | `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -m:1` — FAIL, assertion `RamWiringChecks.cs:38`, `Valid split product rejected`, после выполнения новых отказных проверок. Первый параллельный build получил CS2012 из-за занятого Orchestration.dll, последовательный retry собрался. | Причина split product отдельно не установлена, владелец Core RAM QA. Адресный прогон выше прошёл. |

Субагенты реализовали тесты A2 и SEM1. Позитивные admission и независимое покрытие production-контракта этими тестами не подтверждены. WinUI не читался, не собирался и не запускался.

**U3 · pipe-v2 / профиль v6, QA NotRun.** После потери result envelope проверить одноразовый claim в исходном процессе с тем же lock/witness и одним Move. Проверить malformed READY, duplicate, другой challenge и ID, закрытие/отзыв сессии после READY, отмену, EOF и deadline. Receipt после claim должен отклоняться при другом ID, request, MAC или инвентаре, без fallback на MAC обычной доставки. Отдельно проверить v5/pipe-v1, отсутствие файла, полный pending и конфликт stdout. Для native нужны утверждённые Core/launcher и соответствующий профиль.

**A3 · QA NotRun.** Сопоставить Core Graph v2 export и Studio reader для внутренних instance ports с совпадающими и различными width/signedness/four-state. Для channel проверить один бит unsigned two-state, valid/ready alias, ссылку на сам канал, clock/reset и одинаковые направления обоих портов. Проверить чтение прежнего корректного Graph v2.

**SEM2 · QA NotRun.** Проверить ранний отказ для коллекции с 250001 непосредственным элементом, вложенные массивы в пределах лимита, отмену при сканировании, прежний InvalidDataException для malformed JSON и чтение канонических v1/v2/v3 на исходном snapshot.

**R2 · QA NotRun.** Завершить Release после последнего срока RenewLease при подготовленном reopened stage receipt. Ожидать AuthorityUnavailable без receipt, при одновременной отмене Cancelled. Отдельно проверить сохранение исходного неопределённого Advance.

**V1 · QA NotRun.** Проверить отмену compare-ram-variants при чтении дочернего инвентаря и при расчёте фронта Парето, exit 130 без отчёта. Сверить неизменный порядок фронта без отмены.

## QA · A2 и SEM1, дополнительная проверка fixtures

Core HEAD при старте `8b89e5523c0856e99deba1017abd485052538820`, в ходе работы репозиторий менялся параллельно. Пользовательские изменения сохранены.

| Критерий | Проверка и результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` существующая synthetic fixture `Step` теперь вызывает `IPersistentHardwareMemoryFrontend.ExtractMemoryBir`, `OpenTransactionPlan` и `Allocate`, проверяя совпадение BIR pins для state и allocation. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --ram-bir-replay` — PASS, exit 0 после сборки командой SEM1 ниже. | Доступные state и allocation подготовлены, но полная проекция `AnalyzeHeaderFusion`, границы 1024/1025 и 16384/16385 и replay не проверены. A2 остаётся NotRun для этих критериев, владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` создан synthetic Roslyn CFG с `for (int i = 0; i < 4; i++)` и `memory[i]`. Через reflection вызван `TryInductionExtent`, проверен успех с extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. | Проверка на внутренней границе не доказывает helper for/while, отрицательные BranchValue, interpreter и lowering. Эти сценарии NotRun, владелец Core frontend QA. |
| RamWiring | Диагностика `RamWiringChecks` уточнена: первый отказ относится к width=32 signed=true, тогда как текущий `RamArchitectureMetrics.MatchesMul3` ожидает unsigned bitcast. | Причина несоответствия production-контракта и теста не установлена. Нельзя считать это подтверждённым production-дефектом. Полный smoke остаётся FAIL до отдельной проверки. |

Первые сборки во время параллельных изменений завершились CS1061 и CS0246 во временных тестовых правках. Ошибки исправлены до успешных команд выше. WinUI не читался, не собирался и не запускался.

**U3 · QA NotRun.** Отложенная сверка физического варианта должна вызвать HB claim один раз после проверки staging, без предварительного claim или повторного Advance. При истечении бюджета после получения совпадающего receipt ожидать отмену локальной выдачи с ConfirmedVariantPin. Защищённая ветвь ждёт утверждённые SDK DLL и SHA.

**U3 · смена HB session, QA NotRun.** Подменить текущую authority после подтверждённого Retain или после отложенного claim и до проверки staged RAM-пакета. Проверить, что новый session не получает OpenPhysical или Release, пакет не публикуется, staging сохраняется при неподтверждённой компенсации. С исходным session контрольный save и последующее обычное открытие должны сохранять прежнее поведение.

**SEM2 · архивный replay v2/v3, QA NotRun.** Подготовить неизменяемые checkpoint bytes исторического writer df4edbc для обеих схем с source/metadata pins и ожидаемыми canonical graphs. Через штатный Core open/materialize проверить совпадение graph и сохранение binding, а также отказ при подмене соответствующего pin. Готовые архивные fixtures в Core статически не найдены.

## QA · продолжение A2, SEM1 и RamWiring

Core HEAD в начале `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` расширен synthetic Roslyn CFG. Прямой вызов `TryInductionExtent` через reflection проверяет отказ при записи в индекс и второй записи счётчика, успешный bounded loop и ранний выход. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Промежуточные ожидания отказа шага 2 и раннего выхода были ошибочны, скорректированы после фактического запуска. | Helper for/while, BranchValue, interpreter и lowering этим тестом не подтверждены. NotRun, владелец Core frontend QA. |
| RamWiring | Fixture дополнен `HwWireNode` для x/y/z, которые matcher требует в графе. Добавлен selector `--ram-wiring`. `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -t:Rebuild -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, 71 предупреждение, 0 ошибок. До дополнения wires `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --ram-wiring` — FAIL, unsigned width32. Субагент сообщает, что после добавления wires отказ воспроизводится: в `RamArchitectureMetrics.Matches` один из путей registered/mul3 пропускает обход mux и финальная проверка `visited == muxes` отказывает. | Положительное ожидание сохранено. Требуется отдельная проверка production matcher против materializer; изменений production не вносилось. Не считать signedness единственной причиной. Владелец Core architecture. |
| A2 | Новых тестов границ не добавлено. Субагент запустил `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS. Эксперимент полного варианта остановился в `RamControlBinding.ValidatePhysical` с `Transaction control differs from the BIR loop witness` до проекции, экспериментальный вызов удалён. | Границы 1024/1025 и 16384/16385 остаются NotRun. Нужен валидный fixture с согласованным loop witness и physical control. Владелец Core architecture QA. |

Уточнение к предыдущему отчёту: отказ при раннем выходе и неединичном шаге не является общим контрактом TryInductionExtent. Полный PublicFrontend smoke остаётся FAIL на RamWiring. WinUI не читался, не собирался и не запускался.

## QA · продолжение A2, SEM1 и RamWiring

Core HEAD при начале `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` с реальным synthetic BIR/state/allocation добавлены reflection-проверки `InitiationInterval` и `AnalyzeHeaderFusion`: branched loop отказывает по требованию straight-line, отмена сохраняет OperationCanceledException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0. | Успешная полная проекция, границы 1024/1025 и 16384/16385 и replay остаются NotRun. Нужен валидный straight-line fixture с согласованным transaction control. Владелец Core architecture QA. |
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены synthetic Roslyn CFG bounded for, while и conditional memory access с ожидаемым extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. | Внутренний `TryInductionExtent` вызывается через reflection. Реальный helper, сравнение interpreter/lowering и все BranchValue/refusal варианты остаются NotRun. Владелец Core frontend QA. |
| RamWiring | Исправлена synthetic fixture: PC0 reset 1, остальные reset 0, enable регистров `enable`, как у materializer. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-wiring` — PASS, exit 0. | Предыдущее предположение о дефекте matcher из-за `visited` не подтвердилось после исправления fixture. Полный PublicFrontend smoke в этой сессии не запускался. |

Три субагента подготовили и проверили независимые области. Production-код не изменялся, пользовательские изменения сохранены, WinUI не читался, не собирался и не запускался.

**U3 · pipe-v3, QA NotRun.** С утверждёнными Core и launcher pins сорвать файловую доставку после подтверждённого live claim при отсутствии обоих receipt entries. Проверить один stderr receipt, пустой stdout, exit 2, неизменность CAS, штатный допуск после manifest/inventory, reopen v9 и чтение v5–v8. Отдельно проверить отказ разрешения после READY, несовпадение ID, усечение frame, превышение общего бюджета и конфликтующий файл. Для отказов проверить last-good и отсутствие повторного CAS.

## QA · A2 и SEM1, дополнительная проверка

Редактор QA. Core HEAD `6d669bab84993c283474cd5a6f3b6bbaa16b0bec`. Пользовательские изменения сохранены.

| Критерий | Результат | Остаток |
|---|---|---|
| SEM1 | В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлен synthetic `while` с условным чтением `memory[i]`; прямой reflection-вызов `TryInductionExtent` возвращает extent 4. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Промежуточный вариант fixture с ошибкой области видимости и ожиданием отказа после цикла был исправлен до финального прогона. | Это локальная CFG проверка, она не подтверждает сквозной helper-вызов через interpreter и lowering. Эти сценарии и оставшиеся отказные случаи — NotRun, владелец Core frontend QA. |
| A2 | Новых тестов и запусков нет. Существующий BIR/state/allocation fixture имеет branched loop и получает отказ `Writeback requires a straight-line loop body` до полной проекции. | Нужен валидный straight-line state с согласованным allocation и header/latch plan. Положительная проекция и границы 1024/1025 и 16384/16385 — NotRun, владелец Core architecture QA. |

Тесты в этой сессии разрешены прямым запросом пользователя. Межпроектный контракт и production-код не менялись. WinUI не читался, не собирался и не запускался.

## Core/HB · Проверки после локального прохода RepairPlan

| ID | Сценарий и pins | Ожидаемый результат | Статус |
|---|---|---|---|
| H3 · HB G2 | Windows x64, SDK 11.0.101 H/HP Release net11.0, HB 37829c71353362b0a3b6da423554883a21495c01, approved attempt и witness SPKI. Для двух analyzer сборок поменять местами SHA при одинаковых type, hint и байтах выхода, затем заменить projectId или projectSha256. | Отказ до RawRootReady. Корректная попытка сопоставляет все проекты и выходы. | NotRun |
| H2 · Studio Actual8080 | UIv2, cwstudio.solution/v1, SHA-256 studio.project.json 77bfaf7d85b0a8e64e5a8adcbf2ee4fe9a2948affd622613bb69de684d170b62. Открыть Sources, проверить три проекта и обе записи Program.cs. | Доступны 10 файлов, условный код Game1.cs сохранён, статус черновика. | NotRun |

### H2/G2 → H3 · RawRoot и execution-evidence/v4

Windows x64, NTFS, SDK 11.0.101, C/H/HP Release net11.0, Core `e809ebabdea819ae2a844be4eb674a0d02989cac`, HB `c6259268f43e6cbe61e82ca89b6d85f4fa5682e2` с локальным v4. Нужны утверждённые G1/G2, unchanged Actual8080, SDK manifest, attempt, nonce, issued SHA, baseline, compiler image, observation и отдельный SPKI SHA-256 compiler witness. Для всех строк включить проверку отсутствия публикации при отказе.

| ID и владелец | Сценарий | Ожидаемый результат | Статус |
|---|---|---|---|
| H2/G2 · HB observer | Пакет incoming, root и ссылки, leased images, повторяющиеся digest, подмена SHA, hardlink, reparse, лишний файл manifest, границы 2 МиБ/4096/1 ГиБ. Отмена и отзыв lease между файлами. | Только привязанные роли, повторное чтение с проверкой SHA. Конфликт не перезаписывает файл. Частичный набор не получает RawRootReady. | NotRun |
| H3 · G2 collector | В точке потребления изменить один байт при прежних ETW ranges, пропустить зависимость, переставить process key, PID, creation, response и node. Сравнить завершённый callback без выходов с незавершённым, подменить тип, analyzer и hint. | V4 отклоняет расхождение. Подтверждение нулевого выхода требует завершения callback. Хеш staged файла и ETW сами по себе не подтверждают потребление. | NotRun |
| H3 → X2 · Core/HB | Подменить nonce, attempt, подпись, SPKI, отозвать machine pin. Проверить использование ключа observer, лишний witness, downgrade v4 → v3 и чтение v1–v3 без нового pin. | Отказ при конфликте, старые профили доступны в диагностике. Даже согласованный v4 без G1/G2 остаётся NotAdmitted. | NotRun |

### H2/G2 → H3 · execution-evidence/v3

Windows x64, SDK 11.0.101, C/H/HG/HP Release net11.0, TraceEvent 3.0.2. Core `df58b9c4b52e79a07074d2e23bd4d42d7d534061`, HB `7c48d14b224359b2e81e4039e51665707f9e71e4` с изменениями CoreHlsExecutionEvidenceV1 и ScopedExecutionHost/Etw. Для независимого прогона нужны unchanged Actual8080, approved SDK manifest, G1 DLL/MVID, G2 observer key, isolation receipt, challenge, attempt и nonce, pins графа, request, Csc, generator host и raw inventory.

| ID и владелец | Сценарий | Ожидаемый результат | Статус |
|---|---|---|---|
| H2/G2 · HB observer и Core | Сопоставить трассу вне EvaluationContext с independently observed resolver и runtime. Удалить Open/Present каталога или Enumerate, заменить live file object, header, process key, пропустить Missing или изменить счётчик потерь. | При потере связи или события отказ. Открытие каталога сверяется по digest membership отдельно от перечисления. Отсутствие доказательства полноты сохраняет Incomplete. | NotRun |
| H3 · Core/HB | Согласованный v3 и прежние v1/v2. Изменить порядок cscInputs, compilerInput или compilerOutput, argv, PID/creation, байт reference, dependency, внешний response, диапазон ETW. Проверить границы 256 входов, 128 МиБ на узел, 4096 raw, 1 ГиБ и 1 МиБ statement. | Допустимые архивы читаются в диагностике. Подмена, лишние роли, пробел в дочерних чтениях и превышение бюджета отклоняются. | NotRun |
| H3 → X2 · generator host и Core | Выходы и нулевой выход для root и ссылочного проекта. Подменить signed request, generator identity, hint, длину, hash, набор файлов. Отменить экспорт и отозвать lease перед подписью. | Каждая аттестация соответствует своему узлу. При несовпадении, отмене или stale нет допуска или опубликованного результата. Отсутствие G1/G2 оставляет NotAdmitted. | NotRun |

### H2/H3 · evaluation-evidence/v1

Core `bb78fcfb106964cf708f0492c8ee48bcc64f6710`, HB `31fdf391885109bc3c5bae6873ee7390d17e9a20` с локальными изменениями HG/H. SDK 11.0.101, Release net11.0, exact SDK manifest, graph SHA, buildRunId, approved observer/runtime/launcher и исходники Actual8080. Значения deployment pins ожидаются от G1/G2.

| ID и владелец | Сценарий | Ожидаемый результат | Статус |
|---|---|---|---|
| H2 · HB evaluation | Сравнить независимый observer и EvaluationContext на Windows и изолированном Linux x64. Проверить отсутствующий import, package search, условный Exists, пустой путь, файл вместо каталога, denied и появление файла до сериализации. | Регистрируется только фактическое отсутствие. Ошибка доступа, изменение результата, пропуск обязательного Open/Missing или потеря событий дают отказ. | NotRun |
| H2 · Core/HB | Проверить прежний граф, новый блок, SDK с дополнительным resolver path, перестановку import order, подмену Microsoft.Build.dll, process, environment, MVID и превышение 65 536 строк или 4096 символов. | Поддерживаемые графы читаются, подмена и превышение бюджета отклоняются. Полный admission остаётся закрыт без G1/G2. | NotRun |
| H3 · Core/HB | Windows scoped execution, exact process keys и target v2. Подменить node, project/assets path, PID, response, порядок фаз, final analyzer, dependency path или длину при одинаковом SHA. Отдельно проверить legacy Core v1 с двумя фазами, отмену и истечение lease. | Неверные связи отклоняются до admission. Совместимый v1 читается в диагностике. Подтверждённые v2 artifacts сверяются с SDK inventory. Отмена и stale не дают публикации. | NotRun |

### Предыдущий проход

Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HB `5ac03380d89be64209c98ca8fc552a7631e4f531`, Studio `7f6c557c340fe843e7e1dbeb51406c5746d0c7a0`. Windows, SDK 11.0.101. Для protected сценариев закрепить approved DLL/SHA, runtime, launcher, manifest и selection из соответствующих ворот. Точные значения ещё ожидаются.

| ID и владелец | Сценарий и pins | Ожидаемый результат | Статус |
|---|---|---|---|
| H2 · HB evaluation QA | SDK 11.0.101, HG/H/C Release, exact manifest, graph, index SHA и buildRunId. Сравнить независимую оценку и v3 для импортов, Choose, false Condition, двух Update одного item, пустого совпадения, неизменной metadata, Remove и повторного Include с тем же финальным состоянием. | Порядок задан MSBuild, false Condition пропущен, no-op имеет одинаковые снимки, Remove уменьшает count. Различие imports или итоговых items при replay, подмена sequence либо расхождение sidecar и графа дают отказ. | NotRun |
| H2 · Core/HB package QA | Те же SDK и pins, signed и unsigned .nupkg, разные TFM/RID, package lock, sidecar SHA-512 и assets. Изменить байты архива, путь, target и digest отдельно. Проверить v2 без observations и v3 на границах 4096 операций, 65 536 строк, 1 МиБ индекса. | SHA-256 охватывает исходный архив целиком. Подмена, смешанный граф, превышение лимита и Complete отклоняются. Legacy v2 с пустыми коллекциями и согласованный v3 остаются Incomplete. | NotRun |
| X2/R2 · Core host и Studio QA | Stage v1 с точными request/selection, revision/lease и payload pins. Проверить encoded receipt на границе 1 МиБ, отмену при финальной проверке входов, stale и пропажу authority. Использовать approved G1–G3 и R1. | Допускается только подходящий receipt в пределах бюджета. При отмене или stale typed stage не выдаётся. Retained run освобождается, публикация и проверка остаются `NotRun`. | NotRun |
| U3 · Core Publishing и Studio QA | Exact исходная pipe-v3 попытка с действующим claim. После commit сорвать pending → ready так, чтобы exact pending сохранился и ready отсутствовал. | Delivery failure, original pending сохранён. Нет второго канала доставки при занятом pending, повторного claim или CAS. Сохраняется последнее принятое состояние Studio. | NotRun |
| SEM2 · Core frontend QA | C/F Release net11.0, BIR v2/v3 с exact source/metadata и snapshot pins, большой pinned RAM image. Отменить в цикле сравнения. | `OperationCanceledException`, materialization не продолжается. Контрольный replay без отмены сохраняет результат и provenance. | NotRun |
| A3 · Core export и Studio QA | E/C Release net11.0, Graph v2 и pinned HWIR с external instance, по одному варианту типизированного и нетипизированного parent signal. | Нетипизированный сигнал отклоняется. Для типизированного сохраняется структурная связь `ExternalContractUnavailable` и отсутствие квалификации внешнего IP. | NotRun |

## Studio RepairPlan · запросы QA

Среда Windows x64, Studio `c5bc7a64193b84dd53604c013c5b27826b771450` с указанными в handoff изменениями, Core `b6a060cf5ae0c1509aa8940d49afc6379c143863`, HB `9b90fd997b6067b28d89f098292625eb2ff079f7`. Для защищённых строк нужны утверждённые Core/HB DLL/SHA, runtime и launcher, применимые capability, живая workspace authority и exact request/selection pins.

| ID | Сценарий и pins | Ожидаемый результат | Статус |
|---|---|---|---|
| U3 · pipe-v3/v7/v9 | Дополнить сценарий выше точным общим размером 524288 и 524289 байт с READY, включая профиль с большим лимитом stderr. Зафиксировать исходный attempt и request. С Core текущего среза проверить также отказ Move с сохранившимся pending. | Граница принимается только при штатном допуске. Превышение и конфликт дают отказ с last-good, без повторного CAS. При сохранённом pending и exit 2 Host удерживает исходный контекст, допуск не выполняется. | NotRun |
| U1/G4 | Обычное открытие Graph v2 с exact manifest/HWIR. Отменить в удержании файлов и перед lease claim, сменить manifest или артефакт, запустить конкурирующее открытие. | Состояние меняется только после admission актуального запроса. Отказ и отмена сохраняют last-good. | NotRun |
| X2/U2/R2 · reopened-stage/v1 | Исторические receipts с отдельно заданным SHA, approved revision, request/selection/transition pins, границами 1 МиБ receipt, 512 КиБ payload, 96 КиБ inline composition. Отдельно live receipt с утверждёнными G1–G3/R1 после подключения. | Исторический reader показывает CandidateOnly либо BackendFailed с Publication/Verification NotRun. Защищённая ветвь отказывает при stale, отмене, истечении lease и несовпадении pins без публикации или повторной попытки. | NotRun |
| P2 · applied-run/v1 | После P1 atomic writer, применимого lock, isolation receipt и независимого решения повторить с точными request/invocation/result pins, подменённым sidecar и неизвестной версией. | UI показывает фактически применённую policy только для валидного receipt. Отсутствие authority даёт typed refusal и сохраняет действующий LegacyStrict. | NotRun |
| V1/V3 · comparison/v1 | Через reopen RAM candidate изменить одну строку, порядок, structural metric, evidence status либо checkpoint/constraints/HWIR pin между двумя чтениями. Контроль с тем же точным набором и прерванным bounded prefix. | Подмена отклоняется. Точный prefix и подтверждённые structural metrics сохраняются, кандидат остаётся CandidateOnly, measured verdict без независимых свидетельств недоступен. | NotRun |
| COST1 · Retain/Replace | Закрепить request SHA, project/capture/snapshot, ledger и generation для обоих вариантов. Повторить с отменой, stale, неизвестным commit и потерей lease delivery. | Измерение относится к конкретному вызову. UI показывает тип и длительность только для подтверждённого commit и доставленного lease с matching generation/ledger. Baseline после R1/R2 на общих pins и applied policy. | NotRun |

## QA · обработка A2, SEM1 и SEM2

Редактор QA. Наблюдавшийся Core HEAD `bb78fcfb106964cf708f0492c8ee48bcc64f6710`. Изменения пользователя сохранены.

| Критерий | Результат | Остаток |
|---|---|---|
| A2 | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлен synthetic straight-line RAM с маскированным индексом, BIR, transaction plan и dedicated HWIR. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Проверены штатный отказ writeback для записи вне latch и отсутствие новых записей в store. | Положительная полная проекция и пределы 1024/1025 и 16384/16385 NotRun. Для неё необходима fixture с записью в latch. Первые попытки отказали по HWMEM0002 (индекс без маски), затем по отсутствующей sharing group, затем по write вне latch. Владелец Core architecture QA. |
| SEM1 | Добавлены synthetic bounded for и while с conditional вызовом static helper. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0, проверяет действующий fail-closed HWMEM0002 на обеих формах. Предыдущий эксперимент с ожиданием admission завершился FAIL на for с HWMEM0002. | Положительный helper interpreter/lowering и соответствие oracle не установлены. На этом API путь VisitHelper может отказать при отсутствующем receivers, поэтому этот отказ не доказывает проверку induction. Владелец Core frontend QA. |
| SEM2 | В `CheckpointInvalidJsonChecks.cs` добавлены вложенные synthetic массивы 250000/250001 элементов. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --no-build -- --checkpoint-invalid-json` — PASS, exit 0 после сборки A2 выше. Подтверждена классификация guard на внутренней границе codec. | Не является подтверждением archive v1/v2/v3 или полного replay. |

Три субагента прерваны лимитом среды, их незавершённые тестовые изменения проверены и доведены до указанных запусков основным агентом. Межпроектный контракт и production-код не менялись. WinUI не читался, не собирался и не запускался.

## QA · продолжение очереди A2 и SEM1

Редактор QA. Наблюдавшийся Core HEAD `df58b9c4b52e79a07074d2e23bd4d42d7d534061`. Пользовательские изменения сохранены.

| Критерий | Тест и фактический результат | Остаток |
|---|---|---|
| SEM1 | Добавлен `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` с synthetic receiver helpers и циклом for/while. Штатные `ExtractMemoryBir` и `OpenTransactionPlan` допускают fixture; interpreter сверяется с независимым scalar oracle для count 0,1,2,5,10, проверяются два receiver и stall. `dotnet run --project C:/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -- --sem1-conditional-helpers` — PASS, exit 0. | Проверка не сопоставляет materialized HWIR с interpreter и не закрывает все запрошенные отказы induction. Эти сценарии NotRun, Core frontend QA. |
| A2 | В `RamVariantPipelineChecks.cs` добавлен вызов full-BIR `RamWritebackSchedule.Create` через reflection на synthetic straight-line state/allocation с записью вне latch. Ожидается InvalidDataException. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. | Положительная full projection и численные пределы 1024/1025 и 16384/16385 NotRun. Перенос записи в for-iterator не создал физическую запись в latch. Требуется валидный latch-write fixture, Core architecture QA. |

Первый SEM1 compile получил CS0103 из-за отсутствующего using, исправлено перед финальным запуском. Межпроектный контракт и production не изменялись. WinUI не читался, не собирался и не запускался.

## QA · продолжение A2 и SEM1

Редактор QA. Core HEAD при начале `9098c1719438cec825f9c0d08298ad03a6987bb7`. В сессии проверены действующие локальные fixtures, пользовательские изменения сохранены.

| Критерий | Фактический результат | Остаток |
|---|---|---|
| SEM1 | Текущая `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` дополнительно сравнивает reference interpreter и materialized HWIR для receiver helper for/while, count 0,1,2,5,10, bank images и stalls. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Новых тестовых изменений в этом ходе нет. | Конкретные оставшиеся отрицательные BranchValue/ref и запись счётчика требуют отдельного охвата. Данная synthetic fixture не является независимым G5 evidence. |
| A2 | `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. В существующей проверке legacy interval 2 и 1024 допустимы, 1 и 1025 отвергаются, non-latch write отказывает с сохранением checkpoint. Попытка заменить исходный for на while не прошла проверку LoopBound и отменена. | Это границы интервала, а не количества операций 1024/1025. Положительная full projection и границы количества операций/рёбер остаются NotRun. Нужен валидный извлечённый latch-write BIR, владелец Core architecture QA. |

Во время параллельной сборки наблюдался временный lock apphost; финальные адресные прогоны завершились успешно. Production и межпроектный контракт не менялись, WinUI не читался, не собирался и не запускался.

H2/G2 → H3 · HC · NotRun. Windows x64, SDK 11.0.101, .NET 11.0.1, Roslyn a8dd230136b9707f97901fe1ace580a8f8e5eaa5, HB Tools/RoslynWitness/LocalBuild.sha256, unchanged Actual8080 с утверждёнными baseline и policy. Сверить response, metadata, source, additional, embedded, config, analyzer и зависимости, BOM, нулевые и непустые callbacks с независимым observer. При shared, пропуске, подмене роли или байтов, cancellation, stale, конфликте выходного файла или сбое generator исключить admission. Unsigned не проходит v4, повторная попытка не переиспользует nonce и lease.

H1/G1 · ExecutionV2 · NotRun. Изолированная Windows x64, PowerShell 7.6, утверждённые Principals v2, Signers v1, Deployment v1, governance и witness SHA-256 с AttemptId. Проверить чистую установку и принятие выделенной пустой цепочки, отказ на чужом ACL, непустом ключе, повторе, неверной подписи и подмене pin. Ожидается ReadPolicy/ReadSigners и VerifyGovernance на исходном challenge, разграничение Attempts/Spent и прав дочерних ключей, отказ после частичной записи и отсутствие повторной выдачи. Подтверждённые входы отсутствуют в доступном Desktop inventory; установка не выполнялась. Проверить installer-to-reader policy interoperability и failure recovery.

## QA · продолжение A2 и SEM1 · 21.12.2026 21:47 UTC

Редактор QA. Core HEAD `d49edb2c38f78e7c3fc497a10a69bd71a6696096` при фиксации результата. Существующие пользовательские изменения и ранее внесённые записи сохранены.

| Критерий | Тест и фактический результат | Остаток / статус |
|---|---|---|
| A2 · latch projection | В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлен synthetic `for` с записью в incrementor. Штатные `ExtractMemoryBir` и `OpenTransactionPlan` формируют BIR/state/allocation; проверяется, что запись имеет latch phase, и полный `RamWritebackSchedule.Create` принимает точные state/allocation при заданном II. Также сохранены refusal для записи вне latch и отсутствие новых записей в stage store. `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. | Полный Create проверен через внутреннюю projection boundary, не end-to-end materializer/replay. Проверки границ II=2/1024 PASS, II=1/1025 отказаны существующим legacy guard; это не числа операций/рёбер. 1024/1025 операций, 16384/16385 рёбер, профильный отказ, exact replay и SearchExhausted — NotRun, Core Architecture QA. Попытка do-while отказана штатным `CW-RAM-FE-001` (backedge target должен сравнивать local induction value); итоговый fixture использует поддерживаемый `for` incrementor. |
| SEM1 · helper semantics and refusals | `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` сверяет for/while receiver-helper reference interpreter и materialized HWIR со scalar oracle при count 0,1,2,5,10, bank snapshots и stalls. `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены отказы для variable stride, noncanonical `!=` condition и дополнительной branch mutation; существующие случаи проверяют assignment в condition/address/branch. `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0, ожидаемый fail-closed HWMEM0002 сохранён. | Это локальные synthetic fixtures, не независимое G5. Точные отказы для ref-conditional memory access, полного unknown-bound scenario, архивного v2/v3 replay и расширенной alias/effect матрицы — NotRun; владелец Core Frontend/Semantics QA. SEM1 не объявлен полностью закрытым. |

Тесты выполнены адресно, без restore; полный пакет не запускался. Studio WinUI не читался, не собирался и не запускался. Production-код и межпроектный контракт не менялись.

Во время записи отчёта рабочий HEAD продвинулся до `5c9e225`; оба test-файла теперь совпадают с прошедшими прогоны версиями. Тестовые изменения уже присутствуют в HEAD, поэтому локальный `git status --short` после обновления отчётов показывает только `docs/TEST_TODO.md` и `docs/roadmap/RepairPlan/handoff-core-hb.md`.

## QA · продолжение TEST_TODO: SEM1 refusal coverage · 21.12.2026

Core HEAD `5c9e225dbcced6dd526efdadb5132feff22bc71e` при начале проверки. В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлены два synthetic helper-loop отказа: неизвестная верхняя граница `i < limit` и conditional-ref массивный доступ внутри bounded loop. Оба проходят через `AnalyzeMemorySsa` и требуют отказа с `HWMEM0002`.

`dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. Существующие warnings транзитивных Core проектов выводились; ошибок компиляции или теста нет.

| ID | Результат | Остаток |
|---|---|---|
| SEM1 | Unknown-bound и conditional-ref refusal покрыты и проверены адресной командой выше. | Точное source-level attribution для отказа не проверяется; архивный replay v2/v3 и независимое G5 остаются NotRun. |
| A2 | Новых тестов в этом ходе нет. | Полные BIR limits 1024/1025 операций и 16384/16385 зависимостей, ProfileLimitRefused, SearchExhausted и exact materializer/replay остаются NotRun. Нужен валидный извлечённый BIR/transaction witness, который сохраняет согласованность CFG, typed phase operations/transfers, memory SSA и allocation. Владелец: Core Architecture QA. |

Тесты выполнены адресно с `--no-restore`; полный пакет не запускался. Production и межпроектный контракт не менялись. Studio WinUI не читался, не собирался и не запускался.

Во время фиксации результатов HEAD продвинулся до `7c0a8bb381bdf0eda534d525d7c688c9444b9154`; отчёт сохраняет HEAD на момент начала запуска. Пользовательские и параллельные изменения не отменялись.

## QA · продолжение TEST_TODO: A2 verifier limits и SEM1 · 21.12.2026

Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66` при прогоне. В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` добавлен `CheckModuloVerifierBounds`: через штатный `ScheduleCertificateVerifier.VerifyEnabledModuloCycles` подтверждены успешные сертификаты на 1024 operations и 16384 dependences, а 1025/16385 дают точный bounded-input refusal `Clock profile, II, or bounded immutable input collections are invalid.` Это проверка consumer verifier, не full-BIR projection.

В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` текущие SEM1 fixtures включают неизвестную loop bound и conditional-ref доступ. Положительные receiver-helper for/while проверяются отдельно по interpreter/HWIR и scalar oracle.

Фактические адресные команды, все **PASS**, exit 0:

- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection`
- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis`
- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers`

| ID | Результат | Остаток |
|---|---|---|
| A2 | Локальные schedule-verifier limits exact-boundary проверены; full-BIR latch-positive projection и вне-latch отказ продолжают проходить в том же selector. | Full-BIR profile refusal, `SearchExhausted`, и end-to-end materializer/exact replay остаются NotRun. Verifier limit test не доказывает границы в `RamWritebackSchedule.Project`. Владелец: Core Architecture QA. |
| SEM1 | Unknown-bound и conditional-ref refusal плюс положительная helper interpreter/HWIR сверка проверены адресно. | Полный alias/effect matrix, архивный replay v2/v3 и независимое G5 остаются NotRun. Владельцы: Core Frontend/Semantics QA и независимый квалификатор. |

Полный пакет не запускался. Production и межпроектный контракт не менялись. Studio WinUI не читался, не собирался и не запускался.

## QA · продолжение TEST_TODO: A2 exact verifier limits · 21.12.2026

Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` усилен A2 тест exact refusal reason для 1025 операций и 16385 зависимостей. Адресный запуск подтвердил принятие ровно 1024/16384 и отказ при превышении с сообщением `Clock profile, II, or bounded immutable input collections are invalid.`

Повторно выполнены команды:

- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0.
- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0.
- `dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0.

Это проверяет ограничения bounded enabled-modulo verifier, не все внутренние `RamWritebackSchedule.Project` thresholds. Full-BIR profile refusal, `SearchExhausted` и exact materializer/replay остаются NotRun. SEM1 helper positive and fail-closed selectors прошли; архивный replay v2/v3 и независимое G5 остаются NotRun. Полный suite не запускался. Production не изменён; Studio WinUI не читался, не собирался и не запускался.

## QA · A2 full-BIR transfer profile guard · 21.12.2026

Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` расширен действующий положительный latch-write fixture: используется реальный synthetic BIR, transaction state и allocation, а consumer получает только oversized synthetic phase-transfer inventory. Внутренний full-BIR `RamWritebackSchedule.Create(... fullBirSchedule:true, reportProfileRefusal:true)` отказывает типом `RamWritebackProfileLimitException` и точным сообщением `Full BIR writeback exceeds the phase transfer bound.` при 16385 transfers. Это проверяет именно ранний consumer guard; synthetic rows не заявляются как допустимый BIR и отказ происходит до проверки их семантических связей.

`dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. В том же selector verifier boundaries 1024/1025 operations and 16384/16385 dependences, положительная latch projection и отказ non-latch write проходят.

| A2 критерий | Результат | Остаток |
|---|---|---|
| `Project` phase-transfer profile guard | Oversized 16385 inventory даёт точный `RamWritebackProfileLimitException`; PASS. | Ровно 16384 full-BIR transfers с полноценной CFG/SSA связностью пока NotRun. |
| verifier operation/dependence limits | 1024/16384 приняты; 1025/16385 отвергнуты точным bounded-input reason; PASS. | Это verifier consumer boundary, не операция-порог `RamWritebackSchedule.Project`. |
| full-BIR operation overflow, `SearchExhausted`, exact replay/materializer | NotRun. | Нужен валидный boundary-sized checked BIR/allocation и отдельно управляемый search exhaustion. Core Architecture QA. |

Полный пакет не запускался. Production и межпроектный контракт не менялись; Studio WinUI не читался, не собирался и не запускался.

## QA · продолжение TEST_TODO: A2 full-BIR refusals и SearchExhausted · 21.12.2026

Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/RamVariantPipelineChecks.cs` с реальной извлечённой latch-write базой, reference state и allocation добавлены consumer refusal checks: synthetic 1025 phase-operation inventory даёт `InvalidDataException` с `Full BIR writeback requires bounded checked phase dataflow.`; 16385 transfer inventory даёт `RamWritebackProfileLimitException` с `Full BIR writeback exceeds the phase transfer bound.` Оба guard завершаются до проверки тела oversized synthetic inventory. Отдельно `ModuloScheduling.ScheduleModulo` с searchBudget=1 и зависимостью, требующей второго placement, возвращает `SearchExhausted`, attempts=1, без certificate.

`dotnet run --project C:\Users\Yuriy\Desktop\CircuitWeave-main\tests\CircuitWeave.CWINT06.PublicFrontend.Tests\CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Output confirms latch projection, 1025/16385 refusals, enabled-modulo verifier exact boundaries 1024/1025 operations and 16384/16385 dependences, and `SearchExhausted`.

| A2 критерий | Результат | Остаток |
|---|---|---|
| `Project` 1025 phase operations | Exact fail-closed bounded-dataflow InvalidDataException, PASS. | 1024-row full-BIR aggregate boundary не проверена через связный BIR. |
| `Project` 16385 phase transfers | Exact `RamWritebackProfileLimitException`, PASS. | Приём ровно 16384 transfers с корректными BIR CFG/SSA связями — NotRun. |
| `ModuloScheduling` SearchExhausted | Deterministic one-attempt search returns no certificate and SearchExhausted, PASS. | Не является end-to-end ExploreRamStructure synthesis path. |
| enabled-modulo verifier limits | 1024/16384 accepted, 1025/16385 rejected, PASS. | Это отдельный verifier API, не Project. |
| full replay/materializer | NotRun. | Нужен exact retained allocation/HWIR и replay fixture; Core Architecture QA. |

Полный пакет не запускался. Production и межпроектный контракт не менялись. Studio WinUI не читался, не собирался и не запускался.


## QA · SEM1 reset и повторный запуск · 21.12.2026

Core HEAD `5ae486cd1de04d572b48b4533fb0ad7b1f310c66`. В `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Sem1ConditionalHelperChecks.cs` synthetic receiver-helper fixtures for/while дополнены проверкой reset завершённого reference interpreter и повторного запуска с тем же count: ожидаются `OutValid`, scalar oracle и обе банки. Дополнительно проверяется неизменность принадлежащих вызывающему коду входных массивов. Проверка повторного запуска относится к interpreter, не к HWIR replay и не заменяет проверку порядка эффектов или alias.

Команда дважды, включая финальный вариант после исправления начального состояния reset: `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. До запуска рекурсивно проверены project references и явные imports в Directory.Build.props и проектах; запретного WinUI среди ссылок нет. Полный suite не запускался.

| ID | Проверено / прежнее покрытие | Остаток и владелец |
|---|---|---|
| SEM1 | Reset и повторный interpreter run, неизменность inputs; прежнее сравнение interpreter/HWIR и oracle для for/while, counts 0,1,2,5,10 и stalls — PASS. | Alias/effect matrix и HWIR reset replay — NotRun; Core Frontend/Semantics QA. Независимое G5 — EvidenceUnavailable; владелец независимой семантической/RTL квалификации. |
| A2 | Ранее проверены latch projection, ранние oversized guards и отдельный `SearchExhausted`. | Связный BIR/CFG/SSA/allocation на 1024 operations и 16384 transfers, сквозной `ProfileLimitRefused`/`SearchExhausted` и verified plan → materializer — NotRun; Core Architecture QA. |
| SEM2 / exact replay | Ранее проверены отдельные codec guards. | Архивные v2/v3 с exact source/metadata/snapshot pins и retained certificate/HWIR/mapping — Blocked: подлинный комплект не найден, Core Architecture/Retention владеет поставкой. |
| U3 | Имеющиеся локальные отказы не подтверждают protected live route. | Blocked: HB deployment, Core Publishing и Studio должны предоставить approved DLL/SHA, runtime/launcher pins, live authority/lease и G4 acceptance. |
| A3 | Graph v2 reader статически согласован; полная интеграционная проверка здесь не запускалась. | NotRun: typed/untyped parent signal с pinned HWIR; Core Export и Studio QA. Расширение Blocked до physical mapping/protocol/IP provenance от Core Export и владельца IP. |

Субагенты проверили A2, SEM1, replay/SEM2 и U3/A3; только SEM1 изменил тест, общий файл и документацию вёл редактор QA. Production не изменялся. Никаких утверждений о независимой RTL equivalence нет.
## COST1 · Studio · соответствие измерения выданному lease · NotRun

UIv2 Release x64 win-x64 с утверждёнными BridgeCaptureAssembly/SHA-256 и живой HB authority. Для Retain и Replace закрепить approved request SHA-256, project ID, snapshot/capture/compiler graph SHA-256, generation и ledger SHA-256. Сверить показ длительности после FinishRetentionAsync при совпадении всех pins. По одному менять request, operation и поля ревизии при прежних generation/ledger, включая смену current во время await. При расхождении, неизвестном commit или отсутствии доставки длительность скрыта. Проверить очистку при отмене и следующем открытии, отсутствие повторного CAS и сохранение last-good при отказе. Результат admission учитывать отдельно.

## H2/H3 · G2 · replay ETW и compiler witness v4 · NotRun

Владельцы Core CLI, HB observer и независимый QA. Windows x64, SDK 11.0.101, Release net11.0 C/H/HP, approved G1, unchanged Actual8080. Закрепить весь HC по Tools/RoslynWitness/LocalBuild.sha256, approved compiler/probe, deployment, manifest, selection, AppContainer SID, observer/witness key SHA-256, attempt/nonce/run, runtime/v2, files/v1, observer interval и raw digests. На согласованном наборе сверить один и 65 запусков с response и callback pins. Проверить чтение прежних поддерживаемых архивов. На независимо переподписанных отрицательных наборах менять по одному PID, FILETIME, probe image/path/time, worker SID одного узла, источник response, момент создания до snapshot или sample после result. Добавить лишний compiler image на другом key, цикл родителей, read/enum без завершённого Open того же процесса и пути, Open после запроса и повторно использованный witness другой попытки. Ожидание — отказ на соответствующем слое до принятия evidence. Валидный diagnostic остаётся NotAdmitted. Проверить отдельно live FileObject, negative probes resolver, signed NuGet и Update/Remove, cached и zero-output callbacks. Независимые свидетельства не получены.

## P1 · publication и isolation · NotRun

Владельцы Core Policy/Publishing и QA. Release net11.0 SDK 11.0.101 с approved deployment, DLL SHA/MVID, request/snapshot/session, producer image/source, isolation, compilation, inventory, design-set, lock и qualification pins. Сейчас ожидать LegacyStrict по умолчанию и typed refusal с effectiveMode=null до явной публикации. После подключения writer проверить одну invocation и атомарную публикацию точного результата, поочерёдно заменить каждый pin или отозвать authority до commit. При расхождении ожидать отказ без публикации.

## U3 · Studio · исходный READY и claim сессии · NotRun

UIv2 Release x64 win-x64, opt-in v7/pipe-v3 и pipe-v2, утверждённые Core/HB DLL/SHA, runtime/launcher pins и live authority. Закрепить approved request/challenge, staging, READY attempt ID, manifest и receipt v9. Проверить конкурирующие одобрения с двумя READY, повторный callback с тем же или другим ID, закрытие сессии и отмену до/после выдачи. Ожидается одно разрешение на попытку и максимум один активный claim в сессии. Успешный ответ без READY или с изменённым launcher ID не принимается. Неопределённый исход после разрешённого claim сохраняет исходный staging и ID до диагностического чтения. Допуск и last-good не меняются по результатам одного чтения. Проверить отсутствие повторного CAS, совместимость pipe-v1 и чтение v5–v9.


G2 · evaluator Open/read replay · NotRun
Core Release net11.0, SDK 11.0.101, production call ReviewExecution → ReviewKernelTraces; approved unchanged Actual8080 ETW files/v1, runtime/v2, observer-interval/v1 and inventory pins. Include successful evaluator Open with no positive Read completion, successful Open followed by Read, and unmatched/failed Open probes. Expect every evaluator success Open path and positive Read path to be backed by observer probe or loaded image under the existing interval and process identity checks. No schema or pin changes. Native/race and independent approved evidence remain separate.

## QA · повторная сверка A2 и SEM1 · 22.12.2026

Core HEAD `2ae4fe88396d0cd45c878df65b3c657d0c5d02c4`; `git status --short` пуст при начале проверки. HEAD содержит ранее добавленные assertions `PackedHelperAliasChecks`: helper-alias effects упорядочены по `Sequence`, проверяются уникальность sequence, read version, write dependency `Before` и write version. Это расширяет проверку SSA, но не исполняет полный packed-state HWIR effect trace.

Адресные команды на текущем HEAD:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Подтверждены текущий положительный latch projection fixture, ранний overflow guard 1025 operations/16385 transfers, enabled-modulo verifier limits 1024/1025 и 16384/16385, отдельный deterministic `SearchExhausted` и retained checkpoint refusal. Synthetic oversized rows не подтверждают валидные CFG/SSA границы `Project`.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false --` — FAIL, exit 1. После прохождения SEM1 alias, memory analysis и typed transition checks, RAM end-to-end fixture падает с `InvalidDataException: Transaction control differs from the BIR loop witness` в `RamControlBinding.ValidatePhysical`, вызов из `RamVariantPipelineChecks.Run` line 156. Это не опровергает адресный projection selector, но блокирует подтверждение полного пакета.

| ID | Проверенное свидетельство | Результат / ограничение |
|---|---|---|
| A2 | `--ram-straight-projection`: linked extracted latch-write base; exact refusal guards и отдельный modulo verifier/search budget. | Доступные API checks PASS. `Project` acceptance на 1024 согласованных operations и 16384 связанных transfers — NotRun; нужны extracted BIR + CFG/SSA/allocation fixture на границе. Full suite additionally FAIL в physical transaction control; владелец Core Architecture QA. |
| SEM1 alias/effect | `PackedHelperAliasChecks`: Sequence order, state SSA versions, alias read observes preceding write; отказ different/reassigned identity. `--memory-access-analysis` PASS на ordered read/write и отказах dynamicIndex/alias/conditional. | Локальные SSA/analysis PASS. Полный runtime interpreter↔HWIR matrix для alias/effect порядка всё ещё NotRun; владельцы Core Frontend/Semantics QA. Независимое G5 — EvidenceUnavailable. |

Полный проект запущен, поэтому это не только адресные проверки; он завершился указанным FAIL. Production в этой QA правке не менялся. Studio.WinUI не читался, не собирался и не запускался. Нужен валидный извлечённый boundary witness A2; не создавать его из несвязных synthetic rows. Для сквозного SEM1 результата нужен доступный fixture/consumer, сохраняющий alias и effect trace до HWIR исполнения.

## QA · SEM1 packed alias writes и A2 повторный прогон · 22.12.2026

Core HEAD `2ae4fe88396d0cd45c878df65b3c657d0c5d02c4` до локальной QA правки; исходные локальные изменения документации сохранены. В `PackedHelperAliasChecks.cs` assertions на `ExtractPackedClockedTransition` уточнены по действующему контракту `ClockedStateWriteV1`: для helper `Step` producer выдаёт ровно X/v1 и Y/v1; X не имеет state reads; Y содержит один read собственного входного Y/v0; Y RegisterInput — `packed_value_6`. Это сверяется вместе с ранее проверенными SSA alias source order и write→read dependency. Утверждение относится к packed producer records и accepted HWIR, не к исполнению RTL или независимому G5.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` — проект прошёл `PackedHelperAliasChecks` и предыдущие проверки до RAM end-to-end сценария, затем FAIL, exit 1 в `RamControlBinding.ValidatePhysical`: `Transaction control differs from the BIR loop witness` (вызов `RamVariantPipelineChecks.Run`, line 156). Ошибочные первые ожидания `Y.Reads.Count=2` и дополнительная временная диагностика исправлены; текущая ошибка расположена позднее и не связана с alias assertions.

A2 address selector ранее на этом HEAD завершился PASS с full projection base, ранними refusal guards, verifier limits и отдельным `SearchExhausted`. 1024/16384 connected `RamWritebackSchedule.Project` boundary всё ещё NotRun: доступный BIR extractor не произвёл граничный valid witness, а synthetic disjoint rows не являются допустимым свидетельством. Владелец входа — Core Architecture QA.

| ID | Результат | Ограничение / владелец |
|---|---|---|
| SEM1 alias/effect | Producer assertions pass до позднего suite failure: accepted packed HWIR, X/v1,Y/v1, state read Y/v0 и selected input pin; SSA проверяет порядок и dependency. | Полный runtime interpreter↔HWIR alias effect replay и независимое G5 не установлены; Core Frontend/Semantics QA и независимый qualifier. |
| A2 connected boundaries | Существующие адресные refusal/verifier checks PASS. | Связный 1024-operation/16384-transfer witness и connected Project boundary — NotRun; Core Architecture QA должен предоставить допустимый extracted boundary fixture. Общий suite FAIL из-за transaction-control witness inconsistency в существующем end-to-end fixture. |

Production не менялся. Studio WinUI не читался, не собирался и не запускался.

## QA · SEM1 source-pinned alias read и suite rerun · 22.12.2026

В текущем `PackedHelperAliasChecks.cs` packed producer check сверяет accepted transition, ровно X/v1 и Y/v1, отсутствие reads у X, один входной Y/v0 read у Y с source path `State.cs` и положительным source span, а также непустой lowered register input. Предыдущий эксперимент сравнить этот lowered input с регистровым X input был удалён: по действующему contract это разные уровни представления и равенство не заявлено. Alias read-after-write доказывается предыдущим SSA assertion через resolved executable instruction operand; `ClockedStateWriteV1.Reads` здесь фиксирует source-state read footprint.

Адресные команды после правки, оба PASS, exit 0:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis`
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers`

Полный проект, запущенный после этой правки, прошёл `PackedHelperAliasChecks` и более ранние проверки, затем завершился FAIL, exit 1 в `RamControlBinding.ValidatePhysical` с `Transaction control differs from the BIR loop witness` из `RamVariantPipelineChecks.Run` line 156. Текущий результат не свидетельствует о сломанном alias path; end-to-end RAM fixture остаётся отдельной причиной failure.

A2 connected `RamWritebackSchedule.Project` boundaries 1024 operations/16384 transfers остаются NotRun. Existing addressable refusal checks не имеют linked positive boundary BIR. Владелец: Core Architecture QA, который должен предоставить/построить штатным extractor согласованный boundary witness с CFG/SSA/allocation. Не подменять его detached inventories.

| ID | Проверенное | Статус / следующий вход |
|---|---|---|
| SEM1 alias/effect | SSA order, versions, alias read-after-write operand; packed output write set and source-pinned Y/v0 read record. Addressed helper/memory selectors PASS. | Полный runtime interpreter↔HWIR alias effect replay и независимое G5 — NotRun/EvidenceUnavailable; Core Frontend/Semantics QA и независимый qualifier. |
| A2 | Ранее прошёл addressable latch projection + refusal/verifier checks. | Connected Project boundary, `ProfileLimitRefused` propagation, end-to-end search→verified plan→materializer остаются NotRun; Core Architecture QA. |

Production не менялся. Studio WinUI не читался, не собирался и не запускался.

## G2/H3 · HC process-key/v1 · NotRun

Владельцы HB observer, Core Capture, независимый signer и QA. Windows x64, SDK 11.0.101, Release net11.0 H/HP/C, утверждённые machine ExecutionV2 и полный HC по шести независимым pins. Нужен unchanged Actual8080. Закрепить Core/HB commits и DLL/MVID, manifest/selection, SDK, probe, compiler, host, issuer, AppContainer и worker SID, независимые observer/witness key SHA, attempt, nonce, reservation, run, launch и node, runtime/v2, files/v1, response, analyzer, generator и target receipts.

1. Проверить выдачу ключа только для приостановленного дочернего процесса под Job, включая параллельные узлы. Проверить ETW delivery до resume, чтение запроса в private TEMP и чтение unsigned результата probe после выхода. Проверить Pipe ACL, доступность peer image/token для разных ролей, отражение pipe I/O в ETW и отсутствие потерь. При подмене parent/child PID либо FILETIME, reservation, ключа, SID, image, DACL, LPAC, capabilities, Job, истечении 30 секунд или отмене ожидать отказ без fallback и cleanup с подтверждённым завершением.
2. Убрать или заменить каждый HC companion либо наблюдаемое обращение к нему, пропустить AnalyzerDependency, переставить inputs, callbacks и hints, изменить analyzer digest или подменить unsigned node другой попыткой. Для изменённого подписанного агрегата нужны независимые подписи QA. Ожидать отказ HP/HB или Core на соответствующей границе. Проверить весь архив без нового поля и отказ смешанного покрытия. Проверить запрос 2 МиБ и превышение, 256/257 файлов, 128 МиБ суммарно, 65/66 узлов, 4096/4097 callbacks. Нулевые outputs, повторное использование incremental результатов и независимые события исполнения actions учитывать отдельно.
3. Подтвердить неизменные source/metadata pins, Update/Remove, negative probes resolver вне EvaluationContext и signed NuGet в той же попытке. Валидный диагностический результат остаётся NotAdmitted. Native/Race NotRun, G1/G2 EvidenceUnavailable.

## QA · SEM1 packed helper alias selector · 22.12.2026

Добавлен selector `--packed-helper-alias` в `tests/CircuitWeave.CWINT06.PublicFrontend.Tests/Program.cs`, который вызывает только `PackedHelperAliasChecks.Run`. Точная команда `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --packed-helper-alias` завершилась PASS, exit 0 (`Packed helper alias/effect checks PASS`). Это независимо проверяет alias/effect SSA order, version/read-after-write, отказы и pinned producer write/read records без последующего RAM suite failure. Полный runtime interpreter↔HWIR replay и G5 не утверждаются. A2 connected 1024-operation/16384-transfer `RamWritebackSchedule.Project` boundary остаётся NotRun до валидного producer-generated BIR/CFG/SSA/allocation witness; Core Architecture QA владеет этим входом. Production не менялся; Studio WinUI не читался, не собирался и не запускался.

## QA · A2 connected fixture inventory · 22.12.2026

`CheckLatchWriteProjection` теперь сохраняет размер именно producer-generated inventory из `reference.GetPhaseOperations()` и `GetPhaseTransfers()`, проверяя непустой checked operation list, валидные `InputOrders`/opcodes и заполненные transfer identities. Адресная команда `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. На текущей latch-write fixture получено 21 phase operation и 18 phase transfers. Это новая измеренная producer baseline, не connected boundary acceptance.

A2 limits остаются: для Project periodic budget нужно наращивание от этой real fixture с учётом phase-control rows; 16384 linked transfers ещё не проверены. Следующий тестовый этап должен строить исходник через штатный extractor, измерять точные inventories и подавать extracted state/allocation в `Create`, не overlay detached rows. Владельцы: Core Architecture QA. Production не изменён; WinUI исключён.

## V1 · Studio · interrupted prefix и exact HB replay · NotRun

UIv2 Release x64 win-x64, pinned Core, WSL runtime, request/snapshot/intent/BIR и stage/HWIR pins. Для prefix/v1 и v2 прервать поиск после подтверждённой строки, проверить timeout во время разбора и расхождение schedule в v2. Ожидается выдача только полностью проверенных строк в пределах одобренного бюджета, в обоих входах UI publication/verification NotRun и сохранение последней принятой публикации. Для exact replay с действующей HB authority сверить входной BIR с reacquired BIR, Architecture и HWIR. Повторить с тем же ярлыком checkpoint, но изменёнными входными bytes. Ожидается отказ до запуска и сохранение CandidateOnly. Отдельно проверить pinned certificate/mapping для folded и ranked report для ranked replay. Независимый G5 требует утверждённые EDA runtime lock, provenance и evidence для точных реализаций.

## A3 · Graph v2 и canonical clock/reset · NotRun

UIv2 Release x64 win-x64, pinned project manifest, Graph v2 и canonical HWIR/v1. Проверить допустимые Rising/Falling, Synchronous/Asynchronous и ActiveHigh/ActiveLow. Подставить неизвестный edge в девятом домене и некорректные reset signal/kind/polarity при пересчитанных pins. Ожидается отказ до workspace admission с сохранением last-good. Проверить обычный Graph v1 и Graph v2 с внутренним port binding, channel payload и valid/ready. Для внешнего IP ожидается ExternalContractUnavailable до поставки authority и точных provenance pins.

### G2/H3 · Actual8080 · callbacks v2 / ETW v3 · NotRun

Windows x64, SDK 11.0.101, Release net11.0, утверждённые G1 principals, LPAC/Job, независимый ETW и signer. Комплект HC по Tools/RoslynWitness/CallbacksV2.sha256, C/H/HP по [handoff](roadmap/RepairPlan/handoff-core-hb.md#hc-actions). Неизменённый проект SHA-256 88ca3e5ac5d4b53b55305e3d1a368e32b5a0f55a0aa42be834419351470b31e6. Исторический appcontainer-8080-csc-inputs.json cacbf0eb1640eeb6617aa7076064f6f93dcfcc5ac41e643168974c0a35e959c3.

Сопоставить вызовы Initialize и output actions по generator/slot с независимым наблюдением той же попытки, kernel key, interval, response, consumed inputs и SHA узла. Проверить отдельно реальный возврат без файлов, пустой вход, Disabled, Removed и CachedNode/Table/Entry. Ожидается учёт только пар Enter/Return. Повторно инициализированный driver отклоняется. Для границ 65536 действий/узел и 131072 событий/попытку проверить лимит и превышение. Потеря, дубликат, перестановка, незакрытый вход, смешение полного reuse с вызовом, подмена PID/key/nonce/digest, нарушение isolation и отмена исключают admission. Архив v1/v2 читается отдельно. Native/Race NotRun.

## X2 · Studio · reopened-stage/v1 composition · NotRun

UIv2 Release x64 win-x64, исторический receipt из FreezeReopenedStage и независимо закреплённый SHA-256. Сверить scalar-stage-v2 с корректным inline и не inline composition по обе стороны 96 КиБ, проверить scalar-mapping-v3/v4. В отрицательных сценариях убрать composition при наличии PhysicalBindings или добавить дайджест не inline при отсутствии PhysicalBindings. Ожидается отказ исторического reader, без admission или выдачи replay authority.

### G2 H2/H3 · Потоки HC и границы изоляции · NotRun

Windows x64, SDK 11.0.101 Release net11.0, LPAC/Job и независимые ETW sessions, pins C/HP/H/HC по [hc-threads](roadmap/RepairPlan/handoff-core-hb.md#hc-threads), unchanged Actual8080 по G2 callbacks v2. На утверждённой отдельной попытке проверить первичный поток, отсутствие impersonation, порядок проверки isolation → чтение запроса → start, синхронные Enter/Return в одном интервале TID и отсутствие вызовов при reuse. Ожидается отказ при раннем событии, другом PID, impersonation или недоступном token, лишнем потоке до выдачи ключа, пропуске ThreadStart/Stop, повторном TID между Enter и Return, выходе за 131072 интервала или 4096 незарегистрированных PID. Архив v2 читается без повышения статуса. Новая попытка не подтверждает исторический receipt.

## QA · A2 граница связного BIR · 22.12.2026

Core HEAD `8c67871e7fb2511f8c65b8dbfee378be3fda8d47`. В `RamVariantPipelineChecks.cs` добавлен генератор исходника с зависимыми вычислениями внутри latch-write loop. Для каждого варианта штатные ExtractMemoryBir, OpenTransactionPlan и Allocate создают согласованные BIR, CFG/SSA и allocation. Полная проекция вызывается с reportProfileRefusal=true.

| Statements | Phase operations | Transfers | Результат |
|---:|---:|---:|---|
| 4 / 16 / 64 / 96 | 47 / 143 / 527 / 783 | 18 | Project PASS |
| 123 / 124 / 125 | 999 / 1007 / 1015 | 18 | Project PASS |
| 126 | 1023 | 18 | RamWritebackProfileLimitException с причиной periodic operation bound |
| 127 / 128 | недоступны | недоступны | Extractor отклонил phase dataflow по operation bound |

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0 после исправления классификации отказа. Первый запуск расширенного probe завершился FAIL на ожидаемом исключении extractor, промежуточный compile получил CS0136, исправлен. Проверяются точный тип и причина отказа Project. Порог periodic operations включает служебные фазовые строки. Число transfers в этой серии остаётся 18. Связная граница 16384 transfers и передача verified plan в materializer остаются NotRun, владелец Core Architecture QA. Production не изменён.

## U1/G4 · Workspace и root admission · NotRun

UIv2 Release x64 win-x64, два root под одним pinned Graph v2/HWIR manifest, с сохранёнными tabs, source и bindings. Проверить отмену чтения lease до наблюдения, конфликт digest lease и позднюю отмену при доставке отказа, затем тот же отказ после superseding ticket. Last-good сохраняет Session, bindings и документы. Только владелец текущего ticket помечает состояние stale по наблюдённому отказу, superseded не меняет новую публикацию. Проверить также отмену и конфликт при ordinary OpenAsync и переключении root.

## R2 · RAM reopen · exact record и request · NotRun

UIv2 Release x64 win-x64, утверждённые SDK/runtime pins, живая HB authority, pinned receipt v5–v9 и BIR. Подменить request.json или variant.cw-ram после выбора и до reopen. Ожидается отказ до HB reacquire. Подменить record при задержке HB. Ожидается отказ после reacquire, без передачи BIR для запуска. Сверить отмену и успешный reopen с точными record/request/capture/snapshot/retention/checkpoint pins и сохранением last-good при отказе. Protected ResumeApprovedAsync вне этого сценария.

## QA · A2 проверка передачи placement · 22.12.2026

Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. В `RamVariantPipelineChecks.cs` для каждой принятой связной BIR-проекции выполняются allocation-aware Verify и RequirePendingImagePlacement с набором записываемых банков. Изменённый PlanSha256 и сдвинутый capture отвергаются с точными причинами. На 1015 phase operations проверка проходит, на 1023 срабатывает periodic operation bound, на 127/128 statements extractor отказывает раньше. Transfers в этих fixtures равны 18.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Отдельные verifier limits и SearchExhausted также PASS. Первый вариант проверки изменённого pin ожидал сообщение другой перегрузки, ожидание исправлено.

Полный materializer и связная граница 16384 transfers остаются NotRun. Для первого Core Architecture QA требуется поддерживаемый маршрут до HWIR с verified placement, для второго Core Architecture QA требуется исходник, дающий соответствующий связный inventory через extractor. SEM1 полный alias/effect interpreter↔HWIR replay остаётся NotRun, владелец Core Frontend/Semantics QA. Независимое G5 — EvidenceUnavailable. Production не изменён в этой QA правке, WinUI исключён.

### H2/H3 G2 · Job v2 и analyzer reads · NotRun

Windows x64, SDK 11.0.101, Release net11.0, утверждённые G1 principals, LPAC, ETW и независимый signer. Отдельная попытка unchanged Actual8080, pins и proposed identity по [hc-job](roadmap/RepairPlan/handoff-core-hb.md#hc-job). До запуска утвердить фактические SDK/import, analyzer, reference и generated pins. Проверить именованный Job с query-only observer, флагами 0x2208, 32 процессами, 4 GiB, accounting 1/1/0. При чужом Job, уже существующем имени, недоступном QUERY, подмене reservation, PID/FILETIME, breakaway, иных limits, лишнем процессе или отмене ожидается отказ до выдачи ключа. Закрытие worker после выдачи не должно оставлять Job открытым наблюдателем. При чтениях analyzer до start, после Initialize, с разрывом, чужим process key или неоднозначным путём исключить подтверждение. Несколько генераторов одной assembly требуют покрытия до первого Initialize. Сопоставить вызовы без файлов и reuse по TID, подтвердить неизменность источников и отсутствие admission без подписанного полного комплекта. Native/Race NotRun.

## QA · SEM1 aliased helper receivers · 22.12.2026

Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. `Sem1ConditionalHelperChecks.cs` проверяет одинаковый и раздельные receiver objects двух ветвей. Для for/while и count 0,1,2,5,10 oracle учитывает общий accumulator при alias. Штатные extraction, interpreter и compiled HWIR сверяются с oracle по результату и банкам, с stalls, reset/replay и проверкой неизменности входов.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Перед запуском проверены 12 транзитивных project references, WinUI отсутствует. Это покрытие alias receiver при disjoint RAM inputs. Alias входных RAM-банков и полный набор effect-ordering сценариев не подтверждены. Packed source-order проверки описаны выше. Core Frontend/Semantics QA владеет оставшейся матрицей, независимый qualifier владеет G5 EvidenceUnavailable.

## COST1 · UUID исходного Retain/Replace · NotRun

UIv2 Release x64 win-x64 с утверждёнными HB DLL/SHA, runtime pins и live authority. Сделать два вызова с одинаковым request, проверить разные UUID. При повторном чтении измерения исходного lease проверить тот же UUID, reviewed/confirmed project/snapshot/capture/graph и generation/ledger, request, runtime и исход операции. Проверить stale authority, отмену, конфликт и неподтверждённый commit. UI показывает длительность и UUID только при подтверждённом совпадении pins и доставке lease. Сквозная серия требует selection/stage и applied policy после R1/R2.

### QA · A2 public materializer и pinned replay

Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. Дополнен `RamVariantPipelineChecks.cs`. На связном latch fixture штатная компиляция создаёт parent HWIR, PipelineFullBirRamWritebackAsync материализует validated HWIR и certificate, ReplayFullBirRamWritebackAsync проверяет точные certificate/HWIR pins. Подмена certificate отклоняется без записи checkpoint.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Public materializer подтверждён для dedicated, 58 phase operations и 24 transfers на текущем preheader-read fixture. Связная граница 16384 transfers и публичное распространение ProfileLimitRefused/SearchExhausted остаются NotRun. Core Architecture QA владеет граничным исходником и поисковыми fixtures. Полный suite не запускался.

## P2 · applied-run/v1 и typed preflight · NotRun

UIv2 Release x64 win-x64 и подготовленные Core sidecars с независимыми pins. Проверить границы 65536/65537 байт для envelope/session/result, duplicate fields, неверные request/session/result/decision/isolation/inventory pins и отсутствие обязательных lock/qualification pins. Все расхождения дают refusal. Проверить LegacyStrict и отказ explicit Prototype/Engineering/Qualification в StudioRoot и HardwareSourceExportDialog. Ожидается local preflight с effectiveMode=null, publication/verification NotRun, без запуска producer. Устаревший RAM ticket не заменяет сообщение текущего. Позитивный production applied-run ждёт P1.

### QA · A2 folded search negative path

На том же Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d` публичный ExploreFoldedRamAlternativesWithPrefixAsync возвращает ordered UnsupportedLoop для fixture с неeligible header. Отмена до старта возвращает пустой cancelled prefix, изменённый request pin отклоняется. Положительный folded route и ProfileLimitRefused/SearchExhausted на нём остаются NotRun. Владелец Core Architecture QA. Повторный адресный запуск --ram-straight-projection с командой выше PASS, exit 0.

### H2/H3 G2 · Actual8080 standalone в одном интервале · NotRun

Windows x64, MSBuild 18.12.4, SDK 11.0.101, ref pack 11.0.1, Release net11.0, HC/HP/H/C по hc-job и входы по [binding proposal](roadmap/RepairPlan/handoff-core-hb.md#actual8080-binding-proposal). После утверждения сопоставить resolution и pinned runtime images, отрицательные пробы Open с kernel status и Csc target-time input inventory в том же issued attempt, nonce и lease. Проверить отказ при недостающей или противоречивой OS-пробе, другом resolver image, смене pack, несовпадении generated input или evidence от другой попытки. Ровно 176 references, 10 analyzers и 9 sources относятся к диагностической проекции. Сверить любые дополнительные inputs из утверждённых targets по manifest, receipt и успешным OS reads. Native/Race NotRun.

## U2 · scalar Host result → UIv2 admission · NotRun

UIv2 Release x64 win-x64, обычный Core CompilationResult/v1, pinned request/producer/response/manifest и atomic receipt. Проверить совпадающий Host inventory и по одному изменить относительный путь, длину или SHA артефакта при том же manifest pin в typed handoff. Для recovered receipt проверить конфликт authenticated commit request/manifest/response. Ожидается отказ до выдачи PreparedScalarPublication, с сохранением last-good. Для согласованных pins проверить одноразовый Consume, отмену и конфликт lease до PublishAccepted. Protected ResumeApprovedAsync вне сценария.

### QA · SEM1 shared RAM read/write replay

Core HEAD `4e6a32c9ca4d949e70b73655143a3c668ab4401d`. `Sem1ConditionalHelperChecks.cs` дополнен записью state после helper и режимами AllSameStorage/Disjoint. Oracle читает актуальное значение общей памяти на каждой итерации. Проверяются один/два физических банка, результат и содержимое после interpreter/HWIR, stalls и reset. Отдельно варьируется alias receiver objects и for/while.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Прежняя отметка о неподтверждённом RAM alias уточнена этим прогоном. Полная матрица порядка эффектов и частичных ExplicitGroups остаётся NotRun, Core Frontend/Semantics QA. Независимое G5 — EvidenceUnavailable.

### 2026-12-22 · COST1 · точный origin измерения lease · NotRun

Studio QA, UIv2 Release x64 win-x64 и ToolProviders с утверждёнными BridgeCaptureAssembly/SHA и live HB authority. Для Retain/Replace с одинаковыми request/project/capture, reviewed pin и confirmed revision подать измерение с другим correlation UUID, затем отдельно изменить producer identity/image/source, system runtime и firtool pin. Lease и исход admission сохраняются, чужая длительность и UUID в истории отсутствуют. Контроль с точным origin и доставленным lease показывает измерение подтверждённой revision. Отдельно проверить отсутствие измерения у совместимого provider. Live pins и серия R1/R2 ожидаются от владельцев.

### H1/G1 и SEM2 · 22.12.2026 · NotRun

H1, владелец HB deployment QA. Windows x64, standalone Actual8080, SDK 11.0.101/ref 11.0.1, Release net11.0, manifest SHA-256 46d349c895d7a318ed03f4c8f1313eb269e28c4d0a19e490f6f3fc9cb74fc378. При расхождении 51 HG pin ожидать остановки до выдачи полномочий на запуск. После передачи утверждённых deployment, selection и подписанного controller plan проверить точный комплект и привязку issued receipt к согласованной попытке. NotRun.

SEM2, владелец Core QA. SDK 11.0.101, F Release net11.0. Передать исторические writer checkpoints v2/v3, SHA каждого checkpoint, source и metadata, snapshot pin где применим, ожидаемую BIR identity и canonical graph. Проверить replay на точной версии для каждого профиля, включая отказ при несовпадении snapshot. Exact replay и Native/Race NotRun.

### 2026-12-22 · V1 archive/v1 и A3 export-reader/v2 · NotRun

V1, Studio Publishing/Core comparison: предоставить production variant.cw-ram, исходные BIR bytes, bounded prefix со stop reason/остатком, ordered comparison rows, request/snapshot/target/tool/runtime pins и ожидаемые exact replay bytes одного профиля. Окружение — UIv2 Release x64 win-x64, точные producer pins и для BridgePin утверждённые HB DLL/SHA/authority. Проверить OpenRamVariantAsync → ReadSavedPhysicalAsync и последующий штатный replay, совпадение bytes/rows и отказ при перестановке, сохранение last-good. В проверенных каталогах архив не найден, профиль и pins EvidenceUnavailable.

A3, Core Export/Studio QA: после поставки согласованного protocol/mapping и IP provenance проверить OpenCoreAsync → StudioHierarchyValidator.Validate → ObjectInspectorPanel на двух instances с одинаковыми signal names, неверном binding/domain/protocol и IP digest. Ожидается однозначное соответствие InstancePathId, отказ до admission при конфликте, видимое отсутствие protocol до расширения и structural trust. Окружение UIv2 Release x64 win-x64, exact canonical HWIR/intent/export и IP pins из поставки. Native/Race NotRun.

P1/P2 · NotRun · Core Policy, Publishing и Studio QA. Windows x64, SDK 11.0.101 CLI Release net11.0, applied-run/v1. Предоставить approved invocation isolation receipt, request/snapshot, session/result, compilation/inventory/design-set pins, Engineering lock и Qualification decision по режиму. Проверить одну публикацию трёх документов при успешном claim, совпадение pins на reader, отказ при изменении invocation и отмене перед claim, коллизии id/имени и границы 65536/65537. Без authority ожидать AppliedRunAuthorityUnavailable, effectiveMode=null и отсутствие публикации. LegacyStrict проверять отдельно.

P1 · 22.12.2026 · Core Policy/Host QA · NotRun. Windows, Core CLI net11.0 Release SDK 11.0.101, exact protected host/producer и независимо закреплённые invocation, attempt, manifest, applied envelope и execution pins. Отозвать live lease после staging и до File.Move, ожидать сохранения прежнего указателя. При CommitUnknown заменить manifest/attempt либо отозвать lease во время peer acknowledgement, ожидать CommitUnknown без повторного CAS. Проверить отмену, exact claim один раз, отдельно LegacyStrict. Требуется независимая выдача host authority.

### 2026-12-22 · P2 applied-run/v1 admitted inventory discovery · NotRun

Studio QA. SDK 11.0.101, UIv2 Release x64 win-x64 --no-restore без bridge flags для discovery. Вход — manifest-pinned три CandidateRunProvenance csharp-hls-run-policy-session/result и csharp-hls-applied-run, имена <id>.json, каждый 1–65536 bytes. Проверить штатный StudioWorkspaceLoader.OpenPinnedAsync → immutable session → ProjectOverview/статус. Отсутствие всех трёх допускает прежние архивы. Partial/duplicate/неверный kind/filename/размер/digest, изменившийся manifest и cancellation отказывают до admission, last-good сохраняется. Проверить удаление private capture после load и замену файлов исходного package: deferred TryRead использует исходные captured bytes. Подмена policy на record copy нарушает MatchesAdmission; selection сохраняет исходный bundle. Valid three documents без независимых execution pins показывают effectiveMode=null и EvidenceUnavailable. Для проверки успешного TryRead требуются независимо утверждённые StudioRunPolicyRequestPins/StudioAppliedRunPinsV1 того же invocation, полный набор artifact pins и WriterReady Core. Подмена одного поля или envelope/session/result bytes отказывает. Explicit режимы остаются typed Refused до trusted lease/authority. Live pins и положительный applied mode EvidenceUnavailable, Native/Race NotRun.

### QA · SEM1 mixed explicit memory groups

Core HEAD `87eec2b7d892e6e989de5d60f065db0e6c17280e`. В проверке SEM1 added третий memory mode с тремя byte[] formals: первые два разделяют backing, третий использует отдельный. Штатный extractor получает явную таблицу `0→0, 1→0, 2→2`, transaction state содержит две физические банки, затем interpreter и HWIR сравниваются с oracle. Входное чтение и запись state происходят в общем backing. Добавлен требуемый контрактом временный stage store.

Первый запуск завершился compile error из-за отсутствовавшего immutable namespace. После исправления первый сценарий упёрся в обязательный store для CompileRamAsync при receiver/group inputs. Store добавлен, повторный запуск прошёл: `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Coverage относится к одному shared group и одному disjoint backing. Другие разбиения групп и общий effect-order matrix остаются NotRun, Core Frontend/Semantics QA.

P1 parent handoff · NotRun. Windows, SDK 11.0.101 net11.0 Release Core CLI, approved G3 launcher/peer, pinned producer invocation, attempt, manifest, exact envelope and independent execution pins. Verify wrong invocation, changed attempt/manifest and revoked lease deny pre-CAS, exact commit attaches independently supplied pins, and cancelled/unknown commit transfers none. Verify Studio exact manifest and envelope, and typed refusal when protected parent is absent. Owners Core Host, Core Publishing and Studio QA.

### QA · текущий повтор A2 и SEM1 · 22.12.2026

Core HEAD `87eec2b7d892e6e989de5d60f065db0e6c17280e`. На этой ревизии повторно PASS с exit 0:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — full-BIR Create/Verify/pending placement, public dedicated materializer и pinned replay, refusal при certificate pin mismatch, folded search cancellation/provenance и ineligible-header refusal, отдельные SearchExhausted и verifier bounds. Connected Project inventory: 1015 operations accepted, 1023 refused, 127/128 statements refused extractor. Connected transfers remain 18.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — for/while, helper receiver alias/distinct, AllSameStorage/Disjoint/ExplicitGroups, interpreter↔HWIR oracle, count boundaries, stalls and reset.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --packed-helper-alias` — PASS source effect order/SSA and pinned writes.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS ordered access and dynamic-index/alias/conditional refusal.

No full suite was run. Connected 16384-transfer Project boundary and public folded ProfileLimitRefused/SearchExhausted remain NotRun. SEM1 complete effect-order matrix and independent G5 remain NotRun/EvidenceUnavailable. Owners Core Architecture QA and Core Frontend/Semantics QA respectively. Production was not edited as part of this QA change. WinUI remains excluded.

X1/G3 для P1 · NotRun. Core Host/HB deployment + Studio QA. На утверждённом launcher/runtime с точными lock SHA, launch identity, containment и отдельным endpoint проверить совпадение OS peer с исходным producer. Сменить образ, PID lifetime, peer или challenge, отозвать lease и отменить вызов до публикации. Ожидать typed refusal до передачи pins. Положительный случай связывает original invocation/attempt/manifest с независимым envelope SHA и Studio request/applied pins после exact commit. SDK 11.0.101, runtime и OS pins поставляет deployment.

A3 · structural ready/valid · NotRun. Core Architecture QA, SDK 11.0.101 Release net11.0, текущий canonical HWIR и exact BIR/snapshot pins при наличии. Подать валидный однобитный valid/ready, затем ширину 2 для каждого endpoint отдельно. Ожидать штатную проверку первого и HWI0107 до admission для двух остальных. Keep existing Graph v2 schema.

A3 sidecar/v1 · NotRun. Core/Studio QA. SDK 11.0.101 Release net11.0, exact canonical HWIR, source sequential intent SHA и inventory sidecar pin. Проверить distinct controls, signed/four-state/wide control refusal, duplicate rows, stale HWIR/intent и отсутствие sidecar для Graph v2. Ожидать только typed declaration при валидном sidecar и отсутствие stall behavior verdict.

A3 · NotRun. SDK 11.0.101, HWIR Release net11.0. Exact canonical HWIR/intent bytes and pins: compare separate 1-bit payload/valid ports with a declaration aliasing payloadPort to validPort. Expect CW-INT13-015 for alias before declaration admission. Core Architecture QA.

### QA · A2 malformed dependence guards и SEM1 induction forms · 22.12.2026

Core HEAD `87eec2b7d892e6e989de5d60f065db0e6c17280e`. Обновлённые адресные проверки:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Для ScheduleEnabledModulo и independent VerifyEnabledModuloCycles проверены invalid enum kind, EffectOrder с нулевым разделением, Value separation против producer latency и неизвестный endpoint на графе с положительным циклом. Scheduler бросает InvalidDataException до классификации RecurrenceBound. Старые Project boundaries, SearchExhausted и public materializer/replay прошли тем же запуском. Connected Project inventory остаётся 1015 accepted, 1023 refused, 18 transfers.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — PASS, exit 0. TryInductionExtent сравнивает эквивалентные роли `<`, `>`, `<=`, `>=`, descending for и уникальный local limit, принимает только доказанную неизменяемую границу и отказывает при записи в limit.

Сначала probe source столкнулся с дублирующим parameter `limit`; тестовый local переименован в `end`. Полный suite не запускался. Непосредственная отмена внутри полного 16384-edge pass и 16384 connected-transfer Project boundary остаются NotRun. SEM1 полный execution/effect-order matrix остаётся NotRun, Core Frontend/Semantics QA. Independently-qualified G5 — EvidenceUnavailable. Production не изменён в QA правке, WinUI исключён.

### QA · уточнение A2/SEM1 адресных результатов · 22.12.2026

Core HEAD `87eec2b7d892e6e989de5d60f065db0e6c17280e`. A2 malformed kind/EffectOrder/Value/endpoint cases добавлены в `RamVariantPipelineChecks.CheckModuloVerifierBounds`. Сверяются и независимый `VerifyEnabledModuloCycles`, и `ScheduleEnabledModulo` через точный InvalidDataException. Это PASS, но не проверяет cancellation в середине прохода. По API `ScheduleModulo` общий graph bound составляет 128 operations/512 dependences; связный RAM Project имеет свои 1024/16384 guards. Для полного графового cancellation нужны управляемые точки внутри вычисления без недетерминированной гонки, в текущем API они не предоставляются.

SEM1 direct `TryInductionExtent` probes расширены comparison polarity (`i < 4`, `4 > i`, `i <= 3`, `3 >= i`), descending `i=3; i>=0; i--`, unique local limit и отказ при его изменении. `--memory-access-analysis` PASS, exit 0. Компилятор отказов production не выявил.

SEM2 · 22.12.2026 · NotRun. Core QA, F SDK 11.0.101 Release net11.0. Exact archived writer BIR v2/v3 with large RAM image and pinned source, metadata and snapshot. Cancel during Decode → ParseInitialElements. Expect OperationCanceledException before materialization; repeat without cancellation and compare canonical BIR bytes and expected graph.

### 2026-12-22 · A3 channel-intent/v1 reader-first · NotRun

Studio QA/Core Export, SDK 11.0.101 UIv2 Release x64 win-x64 --no-restore без bridge flags. Вход — manifest-pinned CandidateRunProvenance csharp-hls-channel-intent.json и csharp-hls-sequential-intent.json с exact canonical HWIR, плюс independently supplied SHA исходного intent. Проверить согласованный JSON schema обеих сторон: каждый JSON до 256KiB/depth8, до 512 channel rows и каждого source array, не более 81 HWIR modules, 1024 UTF8 bytes/identifier, duplicate/unknown fields отказ. Все каналы source intent/HWIR и ordered sidecar rows должны совпасть. Проверить distinct controls, payload alias, opposite control directions, payload width/sign/fourState, input Clock/clockDomain и orphaned module/node. Отсутствие optional sidecar сохраняет Graph v1/v2. Неполный комплект, malformed bytes и missing independent intent pin оставляют protocol EvidenceUnavailable; отдельно admitted structural Graph v2 остаётся доступен. Source SHA из sidecar не заменяет independent pin. Подмена sidecar/source/HWIR, numeric enum, неверный регистр и неизвестные поля отклоняются reader. Hold while stalled отображается только declaration, qualification не добавляется. После cleanup private captures Read должен использовать захваченные bytes. Selection сохраняет same captured publication reference; copy substitution нарушает MatchesAdmission. Runtime/CrossProject evidence unavailable до producer WriterReady и реального intent input; Native/Race NotRun.

A3 source reader · NotRun. Core Architecture QA, SDK 11.0.101 HWIR Release net11.0. Use exact source bytes plus independent SHA and pinned candidate canonical HWIR. Check changed SHA/HWIR, duplicate/unknown fields, mismatched enum case, missing optional-as-null fields, 512/513 rows, oversized UTF-8 identifier and cancelled read. Expect refusal before projection, and valid declared intent with no behavior verdict.

A3 digest domains · NotRun. SDK 11.0.101, canonical HWIR from the same exact BIR/snapshot, independent intent SHA and raw inventory artifact pin. Use SHA-256(domain prefix plus canonical bytes) in both intent bindings; replace it with raw artifact SHA in either document. Expect refusal of protocol disclosure even when raw HWIR inventory remains valid. Core/Studio QA.

A3 projection · NotRun. SDK 11.0.101 E Release net11.0, Core/Studio QA. Use exact canonical HWIR, pinned source bytes and unordered valid source channel declarations. Expect original source bytes unmodified and sidecar ordered by ordinal module/channel, exact clock binding, domain-separated HWIR SHA and raw source SHA. Refuse stale pin or payload/control mismatch. Verify no sidecar in ordinary Graph v2 export.

V1 folded prefix lineage · NotRun. CLI Release net11.0 SDK 11.0.101, pinned baseline BIR/request/snapshot and exact variants. Compare cancelled ordered prefix with full run. Reject reordered rows, swapped parent architecture/HWIR pins and completion mark on short prefix before serialization. Verify existing v2 reader accepts valid prefix. Core/Studio QA.

A3 cross-project · NotRun. Feed exact Core CanonicalHwirCodec bytes including toolchain, exact raw admitted artifact SHA and independently pinned sequential intent to StudioChannelIntentReader. Positive result requires separate domain-separated digest in source and sidecar, ordered declared rows. Negative: substitute raw digest in either A3 artifact while preserving valid HWIR inventory. No protocol disclosure. Core/Studio QA, SDK 11.0.101, bounded A3/v1.

U3 live claim · NotRun. Linux CLI net11.0 Release SDK 11.0.101, approved pipe-v2/v3 launcher/runtime, exact original receipt, challenge and attempt. Drive duplicate and concurrent callback requests, empty attempt and cancelled/failed first delivery. Expect one ready frame maximum, refusal of subsequent requests, no second CAS. Core Publishing / Studio QA. Native/Race NotRun.

P1/U3 predecessor after callback · NotRun. SDK 11.0.101 Core CLI Release net11.0, staged manifest and exact predecessor. Change stable pointer during controlled authorizeMove callback, then return true. Expect CWSP1307 before replacement and no retry. Also check unchanged pointer, cancellation, and first creation with competing pointer. Core Publishing QA.

### QA · A3 Core Graph v2 producer · 22.12.2026

Core HEAD `87eec2b7d892e6e989de5d60f065db0e6c17280e`. Добавлен `GraphV2CoreChecks.cs` в `tests/CircuitWeave.Visualization.Smoke`, вызов подключён к существующему `Program.cs`. Synthetic source design содержит два экземпляра одного child module и проверяет occurrence-specific typed bindings, Clock/Reset kinds и сохранение Graph v1. Проверены отказы при parent Data → child Clock и parent Clock → child Data/Channel/Memory, а также mismatch canonical HWIR pin.

Перед запуском подтверждены пять транзитивных project references, WinUI отсутствует. `dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore -p:UseSharedCompilation=false` — PASS, exit 0. Первый запуск FAIL был вызван неверным expectation Data → Channel, которое допускается контрактом. Исправлен fixture на parent Clock → child non-clock kinds, все три отказа прошли.

Evidence относится к Core producer и synthetic graph. Studio reader integration, reopen, сохранение last-good при publication refusal и full physical protocol/IP provenance остаются NotRun/Blocked по входам очереди. Владельцы Core Export и Studio QA, для protocol/IP pins — Core Export и IP owner. Production не изменён этой QA правкой; WinUI исключён.

P1 post-commit pins · NotRun. CLI SDK 11.0.101 Release net11.0, approved protected parent and exact original invocation/attempt/manifest. Revoke lease after confirmed commit before result handoff. Expect confirmed manifest preserved, no AppliedRunPins, no repeat CAS/claim. With same live authority expect exact independent pins. Core/Studio QA.

A3 publication opt-in · NotRun. SDK 11.0.101 Release net11.0, exact indexed Graph v2 canonical HWIR root and independent source intent SHA. Check both indexed provenance artifacts committed together; no changes if root or source pin differs, name conflicts or cancellation. Ordinary Graph v2 remains without sidecar. Core Publishing / Studio QA.

R1 owned-stage bytes · NotRun. O SDK 11.0.101 Release net11.0. Retain one exact pinned BIR plus prefix graph using authorized callback. Verify caller array mutations cannot mismatch encoded bytes and payload SHA. If callback mutates offered bytes, returned retained copy must match exact original manifest or publication refuses before local cache. Verify exact Open and recovery under original ownership. Core/HB QA.

### QA · повтор адресных прогонов после интеграции · 22.12.2026

Core HEAD `80a727ddb1f183f7a66dc8eb16163a50fd010360`, `git status --short` в конце содержит только локальное изменение TEST_TODO.md; рабочие test changes вошли в HEAD, прочие shared изменения были сохранены.

На этом HEAD повторно PASS с exit 0:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — connected full-BIR Project и limits, malformed dependence typed refusals, direct SearchExhausted, public materializer и pinned replay, folded search refusal/cancellation/provenance.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — helper receiver aliases, shared/disjoint/explicit memory groups, for/while, oracle vs interpreter/HWIR, stalls/reset/counts.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — induction comparison forms and changed-limit refusal, ordered access and memory guards.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --packed-helper-alias` — PASS alias/effect SSA and checked HWIR write/read metadata.
- `dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore -p:UseSharedCompilation=false` — PASS Core-only Graph v2 synthetic producer fixture and existing Graph v1 smoke.

Connected `Project` 16384-transfer boundary and folded positive/materializer dispositions remain NotRun. SEM1 packed-effect runtime interpreter consumer and full semantic effect matrix remain NotRun because no such packed consumer is exposed in the available test route. SEM2 authentic v2/v3 writer fixtures remain EvidenceUnavailable. A3 Studio reader integration and protocol/IP provenance require owner inputs. Full public frontend suite was not run. WinUI remains excluded.

### QA · SEM2 malformed local checkpoint selector · 22.12.2026

Core HEAD `80a727ddb1f183f7a66dc8eb16163a50fd010360`. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --checkpoint-invalid-json` — PASS, exit 0 (`SEM2 malformed checkpoint and cancellation PASS`). Это подтверждает действующие malformed-checkpoint guards и cancellation. Подлинные архивные writer v2/v3 fixtures и точные source/metadata/snapshot pins всё ещё отсутствуют; исторический replay остаётся EvidenceUnavailable, владелец Core QA/Retention.

V2 · NotRun. Studio ToolProviders and supplier QA, approved Ubuntu 24.04 OpenROAD runtime and exact SKY130 HD collateral. Pin exact distribution package, license, SBOM, runtime lock and Liberty/tech LEF/cell LEF. Reject a package-list digest mismatch even at identical package count; reject missing license/runtime and mismatched collateral before associating measurements with candidate. Verify provider-reported numeric values carry no inferred evidence kind. G5 and actual tool execution NotRun.

### 2026-12-22 · V2/V3 provider target values evidence labels · NotRun

Studio QA, UIv2 Release x64 win-x64 SDK 11.0.101 без bridge flags. Использовать exact pinned ram-target-review/v1 с разными metrics и двумя совпадающими target/tool/producer/constraints/context (context supplied independently). InspectRamTargetAsync single review и comparison должны явно показывать Provider-reported target values и estimate/measurement classification EvidenceUnavailable. Проверить unchanged values/units, exact context refusal и unavailable side для отсутствующей метрики. Cycle pair нельзя называть structural автоматически, поскольку Core Target v2 принимает observed latency/II. RAM catalog, architecture presentation и pinned candidate dialog должны показывать comparison.TargetMeasurements как Target evidence status (EvidenceUnavailable). CandidateOnly/Verification NotRun сохраняются. Нужен также архив без target observations — только structural bounds и target NotRun. Настоящие EDA provenance/SBOM/runtime pins ждут owner; G5/Native/Race NotRun.

SEM2 canonical re-encode · NotRun. SDK 11.0.101 F Release net11.0, BIR v2/v3 with large pinned RAM image. Cancel during Encode from extraction and during canonical round-trip from Decode. Expect cancellation before result or checkpoint publication. Repeat without cancellation and compare historical exact bytes and canonical graph. Core QA.

### QA · попытки открыть A2 folded positive witness · 22.12.2026

На Core `80a727ddb1f183f7a66dc8eb16163a50fd010360` добавлен и проверен отдельный harmless preheader memory read, чтобы producer создавал дополнительную CFG фазу и связные transfers. Он сохраняет PASS full-BIR dedicated materializer/replay; connected base для public test теперь 58 operations/24 transfers. HeaderFusionEligible остаётся false, поэтому это не positive folded evidence и не mapping-pin replay.

Две дальнейшие попытки выделить header через внешний preheader control flow отказали на доступной producer границе: ранний return получил `Expected a single byte or int result and explicit transaction memory effects`; ветвевое изменение локального scalar привело к `HWMEM0002: Unbounded index, alias, unsupported effect, or unsupported operation in memory CFG.` Оба варианта удалены, контрольный адресный `--ram-straight-projection` снова PASS. Для folded positive/replay нужны producer-accepted CFG/SSA fixture с отдельным eligible header, без дополнительных возвратов и неподдерживаемых conditional effects. Владелец Core Architecture QA. Mapping-pin replay остаётся NotRun.

V2 raw report cancellation · NotRun. O SDK 11.0.101 Release net11.0, exact candidate/BIR and pinned report inventory including a large artifact. Cancel during SHA-256 computation. Expect cancellation before result is returned. Verify exact digest when uncancelled and refusal on mismatch. Core QA.

V2 malformed pinned evidence · NotRun. O SDK 11.0.101 Release net11.0. Use exact independent digest for malformed binding or manifest JSON, including duplicate fields. Expect InvalidDataException before review result. Core QA.

### QA · повтор A2/SEM1 на текущем HEAD · 22.12.2026

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. Текущие адресные команды прошли с exit 0:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — 1015 connected operations accepted, 1023 refused, generator refuses at 127/128 statements, preheader-read fixture Project/Create/Verify/public dedicated materializer/pinned certificate+HWIR replay PASS. Separate verifier exact 1024/1025 and 16384/16385, malformed kind/effect/value/endpoint and direct one-attempt SearchExhausted PASS. Folded cancellation/provenance and ineligible-header refusal PASS; positive folded header/mapping replay remains NotRun.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — for/while, helper receiver alias/distinct, RAM AllSameStorage/Disjoint/ExplicitGroups, oracle vs interpreter/HWIR, counts/stalls/reset PASS.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --memory-access-analysis` — comparison polarity, inclusive and descending induction, immutable limit/changed-limit refusal and prior access guards PASS.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --packed-helper-alias` — alias/effect SSA order and pinned write/read metadata PASS.

No full suite was run. Connected 16384-transfer Project acceptance and a positive folded materializer remain NotRun because no suitable producer-generated CFG/SSA/allocation fixture is available. Packed effect runtime interpreter consumer and full SEM1 effect matrix remain NotRun. SEM2 authentic archive v2/v3 replay remains EvidenceUnavailable. Owners are Core Architecture QA, Core Frontend/Semantics QA and Core Retention QA respectively. Production `RamEvidenceImport.cs` has a parallel modification and was not changed by this test pass. WinUI remains excluded.

Дополнение к проверке HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`:

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --checkpoint-invalid-json` — PASS, exit 0. Malformed checkpoint и cancellation.
- `dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore -p:UseSharedCompilation=false` — PASS, exit 0. Core-only synthetic Graph v2 producer assertions и Graph v1 smoke. Studio reader compatibility не устанавливает.

### QA · SEM2 RAM BIR replay и retained ownership · 22.12.2026

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0 (`SEM2 RAM BIR snapshot replay and R1 retained ownership PASS`). Покрыт локальный synthetic fixture, snapshot-bound RAM BIR replay и retained ownership callback. Этот consumer check не подтверждает историческое точное replay writer v2/v3. Подлинные архивные bytes и exact source/metadata/snapshot pins всё ещё требуются от Core QA/Retention.

### QA · V2 malformed pinned evidence · 22.12.2026

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217` с локальным изменением `RamEvidenceImport.cs`. Добавлены `RamEvidenceMalformedChecks.cs`, selector в `Program.cs` и вызов проверки manifest в `RamVariantPipelineChecks.cs`. Синтетические malformed binding bytes с точным SHA проходят до JSON reader через OpenBound/OpenBoundContext. Проверены повреждённый JSON, duplicate/unknown fields, отсутствующие обязательные поля, несовпадающий pin и отмена. Manifest cases передаются в Open с реально скомпилированным RAM RTL candidate и точным SHA manifest.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-evidence-malformed` — PASS, exit 0. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0, включая manifest cases и прежние A2 checks. Это проверка отказа JSON reader. Supplier evidence и реальное измерение остаются EvidenceUnavailable, Core/EDA owner.

Дополнение V2. На реально выпущенном RAM RTL candidate проверен синтетический Target report с артефактом 2 MiB + 17 байт, точным digest и сохранением lut=42. Изменённый последний байт отклонён. Управляемая отмена при чтении элемента inventory отклонена до возврата результата. Отмена непосредственно внутри SHA-256 остаётся NotRun, поскольку точка синхронизации внутри hash API отсутствует. Реальные измерения остаются EvidenceUnavailable, владелец Core/EDA.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0 после исправления CS1061 в тесте. Проверки синтетического отчёта выполнены вместе с A2.

### QA · P1/U3 predecessor после callback

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. В `tests/CircuitWeave.CWINT09.Publishing/Program.cs` добавлена проверка публичного PublishWithResultAsync с управляемой точкой authorizeMove. Изменённый predecessor отклонён с CWSP1307, конкурентные bytes сохранены, move вызван один раз, claim не вызван. Проверены отмена в callback, успешный commit и конкурирующее первое создание без перезаписи. Использован synthetic managed candidate.

Проверены 13 транзитивных проектов, WinUI отсутствует. `dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, exit 0. Первый запуск завершился CS0160 из-за наследования исключения в тесте, исправлено. Symlink-negative — NotRun (IOException на хосте). Protected live authority/independent evidence остаются Blocked, Core Publishing / Studio QA. Production не изменён этой проверкой.

### QA · R1 owned-stage bytes

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. В `RamVariantPipelineChecks.cs` добавлен публичный compile/replay с synthetic retained authority. Для каждого предложенного manifest сверяется SHA payload, сохраняется независимая копия, затем callback меняет offered array. Локальный checkpoint совпадает с сохранённой копией. Отдельный callback возвращает изменённые bytes и получает отказ до появления локального checkpoint; проверены отсутствие pending и один commit. Recovery из пустого каталога открывает точный pinned BIR без повторной публикации.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-bir-replay` — PASS, exit 0. Это проверка managed store с synthetic authority, независимая защищённая workspace authority остаётся Blocked, Core/HB QA. Исторический SEM2 replay по-прежнему EvidenceUnavailable.

### QA · A3 channel intent и opt-in publication

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. Добавлены `ChannelIntentCoreChecks.cs` и `ChannelPublicationChecks.cs`, вызовы в соответствующих `Program.cs`. На синтетическом HWIR проверены два канала, порядок, clock, исходные bytes и domain/raw digest, отказы pins, alias/control/hold/orphan, UTF-8/row bounds, duplicate/unknown/missing fields, enum и отмена. Публикация проверяет отсутствие sidecar по умолчанию, совместную индексацию обоих файлов, SHA сохранённых bytes, stale root, повторный opt-in и сохранение pointer при отмене.

`dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, exit 0. `dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false` — PASS, exit 0 после исправления пути чтения manifest artifact относительно workspace. Проверенные ранее project references исключают WinUI. Studio reader integration, protocol behavior и IP provenance не подтверждены; нужны Studio QA и независимые Core Export/IP inputs.

### QA · V1 folded parent lineage

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. В `RamVariantPipelineChecks.cs` изменены отдельно architecture checkpoint pin и HWIR digest родителя с согласованным descriptive metrics. Public folded search отклоняет обе подмены после открытия реального родителя. Отдельно сохраняется проверка request pin и pre-cancelled empty prefix. Полная сериализация непустого отменённого prefix и перестановка нескольких родителей остаются NotRun. Для них нужны несколько admitted variants и управляемая точка отмены между строками, Core/Studio QA.

Проверены 12 транзитивных проектов, WinUI отсутствует. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0 после исправления CS4033 в синхронном test helper. Положительный folded materializer остаётся NotRun.

### QA · SEM1 порядок RAM effects и HWIR reset

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. В `Sem1ConditionalHelperChecks.cs` расширена матрица for/while, alias/distinct receiver и трёх схем RAM alias. Проверяются дополнительная запись в тот же адрес до helper и после финальной записи, независимый scalar oracle, interpreter и lockstep HWIR. На том же HWIR trace проверены reset после завершения и reset при enable в ходе транзакции, восстановление исходного банка и повторный результат.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem1-conditional-helpers` — PASS, exit 0. Packed-state runtime consumer и независимое G5 остаются NotRun/EvidenceUnavailable, Core Frontend/Semantics QA и независимый qualifier соответственно.

### QA · A2 pending-image handoff refusals

Core HEAD `7b6afcd3fe233dee6a542da231310536b38c6217`. В `RamVariantPipelineChecks.cs` проверка реального producer certificate дополнена отказами при отсутствующем commit, повторном capture, неверном resource instance и resource identity, а также отменой. Положительный handoff проверяется на том же certificate. Это граница RequirePendingImagePlacement, связная граница 16384 transfers остаётся NotRun.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --ram-straight-projection` — PASS, exit 0. Владелец недостающего producer witness — Core Architecture QA.

X1/G3 · NotRun. Ubuntu-24.04 WSL, exact 11.0.101 runtime-lock/v2, approved launcher, firtool lock and parent plan. Negative peers (different PID/starttime/UID/GID, image, cgroup, exited process, reused socketpair from parent) refuse before authority handoff; repeat live checks at commit/claim. G3 authority approval/Studio integration required. No test execution.

### X1/G3 · runtime-lock/v2 SDK compatibility · NotRun
Studio QA, UIv2 Release x64 win-x64, SDK 11.0.101, bridge flags off. Pins Core 7b6afcd3fe233dee6a542da231310536b38c6217, lock 79b26b2fc5cd0dbabdee8d044a33fd47ab1a14e9e6315258ce3a14dd04c1fd20. Проверить обычный v2 reader на историческом 11.0.100 и новом 11.0.101, отказ при неверных полях/лимитах/версии и изменённом lock. Ожидается принятие корректного pinned inventory и отказ при нарушении. Live peer и P1 требуют утверждённого supervisor и authority, EvidenceUnavailable.

### QA · SEM2 historical writer replay

Core HEAD `2c195d27342e58100477b651f99cb110a98e36ab`. Из исторического commit `df4edbce4ede09244d9b0f2e9ae9987c50ca5587` через git archive извлечены только разрешённые Core projects. Writer SDK 11.0.101 создал синтетический исходник и настоящий historical BIR с typed schema 3, затем исторический materializer выдал canonical HWIR digest. Fixtures, код writer и pins сохранены в `tests/fixtures/sem2-df4edbc`. Это новый вывод исторического writer, происхождение исходного production архива не заявляется.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem2-historical` — PASS, exit 0. Проверены source/metadata/BIR/boundary pins, открытие и совпадение historical HWIR digest, отказ при неподходящем snapshot. Первый запуск имел ошибку регистра JSON property в тесте, исправлено. Проверены 12 транзитивных проектов, WinUI отсутствует. Typed schema 2 historical fixture и исходный snapshot-bound архив остаются EvidenceUnavailable, Core QA/Retention.
Повтор на HEAD 851471e7925caa8be31a03747374ed4905f2e95c после параллельной интеграции fixtures и теста — PASS, exit 0 той же команды --sem2-historical. Изменения интеграции сохранены.

### QA · SEM2 historical typed v2 и v3

На HEAD `851471e7925caa8be31a03747374ed4905f2e95c` добавлен `tests/fixtures/sem2-2304b5c`. Изолированный writer из commit `2304b5c847697fe818a7d8794050d376d90101a0` создал typed schema 2 с pinned receiver image, двумя RAM banks и helper update. Сохранены точные source, BIR, код writer, metadata SHA и canonical HWIR SHA. Текущий materializer воспроизвёл оба исторических HWIR digest для schema 2 и 3. Проверены отказ snapshot mismatch и отмена v2. Оба fixture созданы историческими writer на синтетических исходниках. Исходный production snapshot-bound архив остаётся EvidenceUnavailable, Core QA/Retention.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --sem2-historical` — PASS, exit 0. Проверены 12 транзитивных проектов, WinUI отсутствует. Исторический writer запускался отдельно из git archive разрешённых проектов.

X1/G3 handoff/v1 · NotRun. Ubuntu-24.04 WSL, approved supervisor/image/runtime/containment, dedicated parent-to-Studio key and original request/commit pins. Verify wrong peer/PID lifetime/cgroup, wrong original attempt or manifest, authority lost after confirmation, malformed or replayed frame and changed MAC all prevent disclosure. Verify a valid frame is consumed once for its original Studio session. No producer test run. Core Host and Studio QA.

X1/G3 endpoint lifetime · NotRun. Approved Ubuntu WSL supervisor/producer and independent monotonic session deadline. Close or half-close the accepted connection while the guest remains alive, and expire deadline during peer observation or commit callback. Expect no handoff frame and unchanged commit history. Core Host QA.

X1/G3 pre-move pin binding · NotRun. Approved Linux supervisor and runtime pins, one original invocation/challenge. Authorize one attempt/manifest with independent pins, then change tuple or any pin before handoff. Expect no frame. Valid exact confirmation may emit one frame. Core Host/Studio QA.

### X1/G3 authenticated handoff/v1 · Studio QA · NotRun
Studio 93bf2dccd9e841ba425334e1c50950369e63e03b + StudioG3AppliedPinSession.cs, Integration Release net11.0 SDK 11.0.101. Проверить exact frame/schema, несовпадение исходных tuple/pins, malformed/duplicate/extra JSON, numeric mode, изменяемый входной buffer, отмену sessionLifetime до disclosure, Dispose, повторное Consume и mismatch admitted applied-run. Ожидается единственная выдача для согласованных независимых pins и отказ во всех отрицательных сценариях с сохранением last-good у consumer. Live окружение требует Core Host approved caller и provisioning, EvidenceUnavailable. Candidate lock 8b0eb49ce1081d786d04ae0cec29c0eaaf9bcf6a3d56e417552ab35a68fa33f7 не заменяет authority.
X1/G3 protected caller adapter · NotRun. Approved Linux launch/peer and exact independent commit pins. Verify exclusive accept and cleanup, Studio provisioning receives fresh key/context once before frame, refusal and revocation when provisioning fails or session closes, and no retry or CAS replay. Core Host/Studio QA.

X1/G3 TLS provisioning/v1 · NotRun. Approved Linux TLS client and exact Studio receiver certificate/hostname/ALPN, independently pinned original session. Refuse wrong certificate/client identity, wrong ALPN, missing ACK and expired session; verify no key before handshake and one frame after exact commit, no fallback/retry. Core Host and Studio QA.

### X1/G3 transport/v1 TLS receiver · NotRun
Studio QA. Studio93bf2dccd9e841ba425334e1c50950369e63e03b + StudioG3TlsReceiver/AppliedPinSession, SDK11.0.101 Integration Release и UIv2 Release x64 win-x64, bridge off. Core helper9cfa1af1c94efe1a758b5e4be2bed7ca95374df3673fb0f1724ffcb7e0825fad. Проверить TLS13 ALPN client chain+DER identity, точный independently held context, truncation/duplicate/extra fields/length bounds, один PIN frame, ACK только после Consume, bounded unwrap/ShutdownAsync, timeout/revocation/disconnect и last-good в consumer. Ожидается единственная validated выдача и scoped revoke без повторного CAS. Среда требует approved credentials/launcher и authority, пока EvidenceUnavailable. Тесты не запускались.
### U3/G4 · transport cancellation normalization · NotRun
Studio QA,93bf2dccd9e841ba425334e1c50950369e63e03b +StudioG3TlsReceiver.cs, Integration Release net11.0SDK11.0.101 no restore. Pins bundle606271c3b981fad0d4c297fd14f6a3f3f835bf7a54d1c2b0a466ed21a8a59bcc/helper9cfa1af1c94efe1a758b5e4be2bed7ca95374df3673fb0f1724ffcb7e0825fad. Отменить linked token при handshake/read/ACK/shutdown, включая stream disposal. Ожидается OperationCanceledException с canceled token и сохранением last-good consumer; без отмены исходные IO/Auth errors сохраняются. ApprovedTLS/authority среда пока EvidenceUnavailable.
### 2026-12-22 · H1 и X1/G3 · NotRun

Core/HB root. [Ревизии, конфигурация и pins](roadmap/RepairPlan/handoff-core-hb.md#actual8080-manifest-plan), записи 2026-12-22.

- H1 · NotRun. После утверждённой установки HG recovery (origins.csv 7b8c83720eef9b2432d1017d73ce6314f40a09a5a8333ae17b02f9df2b7ad8dc) подтвердить все 4462 pins по исходным путям, отказ при drift, отсутствии подписей deployment/plan и смене root до выдачи identity. Исключить подстановку путей.
- X1 · NotRun. Enrollment b8cc20c32030bc24c970001b3b4e86784c437f44a39e4f1c4642ff1e891bf8c1, изолированный Core 7b6afcd3fe233dee6a542da231310536b38c6217 + RID locks и helper 88edf7011e5d7d1fc5edfeb59d9f2a58acd8dacc23f751a5378ceba02ee6d9eb, SDK 11.0.101 Release linux-x64 self-contained bridge off. После поставки CA и launcher подтвердить отказ для linked/writable credential paths и доступного другим ключа, неверных цепочки/SAN/DER, ALPN и отзыва до ACK. Проверить один Consume, завершение обоих lifetime и сохранение last-good без повторного CAS. Live EvidenceUnavailable.

### 2026-12-22 · H1/H2 · NotRun

Core/HB root, HB 3993446a1efdefc3f2c8b0169edf0e769ecc19e7, governance-review.zip 299482e88932c18d43a77ace3c1935845a97237481fc08508e4b48cfac6fedcd. После G1 проверить отказ при расхождении selection/SID с deployment до выдачи. Под исходным lease сопоставить 195 кандидатов с фактическим Csc, отдельно подтвердить обе generated Compile вне baseline, четыре resolver images и результаты 33 OS probes. Не засчитывать статический inventory за трассу.

### A2 · переход занятости через период в связном RAM replay · NotRun

Core Architecture QA, Core 0dbc5008d7ac8c451a2d035d5747cec5056a0e75, выборочная конфигурация O Release net11.0 SDK 11.0.101 без bridge flags. На одном pinned BIR/snapshot с exact source/metadata связывать allocation, certificate и HWIR. Для привязки с фактической двухцикловой занятостью на последнем цикле II подтвердить резервирование последнего и нулевого слота. Конфликтующий use той же lane в нулевом слоте должен получить отказ до materializer. Положительный вариант с законным размещением должен сохранить порядок RAM effects, пройти verifier и воспроизвести canonical HWIR и состояние при exact replay. Сохранить одновременно календарь и факт материалации или отказа, включая линию folded pending image. Повторить для допустимой границы II и выхода за неё при согласованном connected BIR. Нужен валидный witness от Core Architecture QA. EvidenceUnavailable.

### QA · X1/G3 runtime-lock/v2 ReaderReady check · 22.12.2026

Studio HEAD `93bf2dccd9e841ba425334e1c50950369e63e03b`. В `tests/CircuitWeave.Studio.ToolProviders.Smoke/ProducerRuntimeLockV2Smoke.cs` добавлен synthetic SDK lock reader selector. Проверяются точные SDK 11.0.100 и 11.0.101, malformed/unknown поля, неподдержанный SDK, digest casing, limits, типы чисел, publish profile, неверный внешний lock pin и изменённый inventory файл. Synthetic apphost и launcher не исполняются. Это проверяет managed reader, без live Core supervisor или защищённого peer.

Перед запуском подтверждены 9 транзитивных project references без WinUI. Первый `dotnet run ... --no-restore -p:NoWarn=1591 -p:UseSharedCompilation=false -- --producer-runtime-lock-v2-smoke` был прерван после долгого compile, когда SourceLink пытался писать общий `obj/...sourcelink.json`; результата теста нет. Адресная сериализованная сборка `dotnet build tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:NuGetAudit=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors, 7m09.91s. Затем `dotnet run --project tests/CircuitWeave.Studio.ToolProviders.Smoke/CircuitWeave.Studio.ToolProviders.Smoke.csproj --no-build --no-restore -- --producer-runtime-lock-v2-smoke` — PASS, exit 0. ReaderReady synthetic boundary подтверждён. Предоставленный 334-file protected runtime v2 lock, SDK payload pin и live route остаются NotRun/EvidenceUnavailable, Core QA владеет exact inputs.

### R1 · локальный collector при параллельном чтении · NotRun

Core QA, Windows, Core 4ccb5922588a12629e347f3e64dbc8ebd5f3a813, O Release net11.0 SDK 11.0.101. Подтвердить точные retained bytes двух локальных копий. Удерживать читателя первой копии с FileShare.Read через проход --bridge-collect. Первая копия должна остаться, вторая удалиться, счётчик удалений должен отражать только вторую. Закрыть читателя и убедиться, что следующий проход удаляет первую копию. Сверить неизменный authoritative ledger и читаемость обоих retained roots. Проверить отмену и отказ при несовпадающей копии. Native/Race NotRun.

### A3 · kind канальных портов в pinned intent · NotRun

Core/Studio QA. Для HWIR с Graph v2 и согласованным origin, clock, pin и противоположными направлениями valid/ready заменить по одному порту payload, valid или ready на типово и направленно совместимый Clock/Reset. WithPinnedChannelIntent должен отказать до выдачи обоих документов с причиной CW-INT13-015 на preflight. Проверить вариант с Clock в роли однобитного входного payload. Для прежней корректной привязки Data/Channel/Memory сверить exact source, sidecar и pins, затем disclosure в Studio только с независимым pin. Graph v2 без opt-in должен сохранить прежнее поведение. Live EvidenceUnavailable.

### SEM2 · отмена перед выдачей BIR или архитектуры · NotRun

Core QA. На production snapshot-bound RAM checkpoint с exact source/metadata проверить отмену во время HashBoundary после сериализации и при сравнении последнего блока RAM. Ожидается OperationCanceledException до выдачи BIR с digest или архитектуры. При живом токене сверить exact checkpoint bytes, SHA BIR и canonical HWIR для того же комплекта. SDK 11.0.101, F Release net11.0. Архив v2/v3 EvidenceUnavailable.

### V1 · отмена при повторном чтении manifest и перед stdout · NotRun

Core QA. На exact сохранённом RAM set с admitted BIR, runtime pins и ordered comparison отменить сборку набора при очередном чтении manifest дочернего результата после его публикации. Проверить отмену до установки нового stable set и сохранение прежнего set. Для open/compare отменить после проверки последнего артефакта при сериализации ответа и подтвердить exit 130 без отчёта в stdout. В обычном режиме сверить прежний ordered comparison и точные replay bytes. C Release net11.0 SDK 11.0.101 без bridge flags. Native/Race NotRun, production archive EvidenceUnavailable.

### COST1 · граница подтверждения ledger и исходный UUID · NotRun

Studio/Core/HB QA. После R1/R2 на одинаковых request/project/snapshot/capture/graph, selection/stage/runtime pins и applied policy сохранять исходный UUID операции и exact input revision после acquire. Проверить две успешные формы подтверждения: прямой ответ и readback исходной попытки. Время подтверждения должно заканчиваться до передачи lease и UI admission. Развести changed ledger и idempotent no-op, оставить отмены, неподтверждённый CommitUnknown, readback и отсутствие доставки отдельными исходами. Зафиксировать единицы, повторы, cold/warm и причины исключения. При неподтверждённом исходе не выдавать длительность подтверждения и не выполнять повторный CAS. Точную production серию пометить EvidenceUnavailable до approved live deployment.

### A2 · лимит семантического validator в folded-header lowering · NotRun

Core Architecture QA, O Release net11.0 SDK 11.0.101 без bridge flags. На связном BIR/allocation и verified folded placement подобрать валидированный pending image, для которого итог folded HWIR имеет 2048 nodes при нуле instances. Проверить сохранение canonical HWIR, certificate и mapping при exact replay. Согласованный вариант с прогнозируемыми 2049 nodes должен получить NodeBudgetRefused при folded search до вызова validator и emission. Обычный replay должен вернуть InvalidDataException. Сверить, что canonical codec сохраняет собственный предел 4096. Не засчитывать искусственный массив несвязанных nodes как принятую форму. Witness и Native/Race NotRun.

### V3 · distinct implementations во всём target ranking · NotRun

Core QA. Для одного BIR и одинакового admitted target context открыть три независимо закреплённых observations с разными selection и exact invocation. Пары HWIR/RTL во второй и третьей строках совпадают и обе отличаются от первой. Rank должен отклонить набор в любом порядке. Для трёх разных пар сохраняются прежние порядок, цели и candidate status. Повторить с неполным набором без продвижения qualification. O Release net11.0 SDK 11.0.101 без bridge flags. Независимые observations и G5 EvidenceUnavailable.

### V2 · границы чтения OpenROAD runtime lock и collateral · NotRun

Studio/Core QA. На точном утверждённом профиле сверить идентичные SHA lock, runtime, Liberty и обоих LEF после bounded capture. Прервать чтение на коротком вводе и при изменении длины между проверкой и EOF. Подтвердить отказ до private staging, ограничение чтения закреплённой длиной, отмену и отсутствие producer observation. Сохранить отказ для правильной длины с неверным SHA и для лишнего inventory файла. S Release net11.0 SDK 11.0.101 без bridge flags. Native/Race NotRun, live V2 EvidenceUnavailable.

### H2 · рост или укорочение закреплённого входа при хешировании · NotRun

HB QA. Через HG проверить изменяющийся SDK файл и .nupkg на Linux. Хеширование читает до pinned length и проверяет EOF. Рост, укорочение и несовпадение digest должны прервать admission. Для неизменных файлов проверить сохранение SHA-256 и NuGet archive/content hash. HG Release net11.0 SDK 11.0.101 с отдельным ArtifactsPath. Live EvidenceUnavailable.

### H2 · exact NuGet sidecar · NotRun

HB QA. При неизменных .nupkg и .nupkg.sha512 подтвердить совпадение archive SHA-512 и NuGet content hash. При том же размере и изменённом SHA-256 sidecar, коротком чтении или росте ожидается отказ до package admission. Проверить прежнюю BOM/Trim семантику с независимо закреплёнными bytes. HG Release net11.0 с отдельным ArtifactsPath.

### H2 · evaluation manifest exact read · NotRun

HB QA. Проверить manifest на границе 2 МиБ и за ней, короткое чтение, рост при чтении, неизменную длину с неверным SHA и исходный одобренный manifest. При отказе SDK evaluation не начинается. HG Release net11.0 SDK 11.0.101 с отдельным ArtifactsPath.

### H2 · exact bytes project.assets.json и packages.lock.json · NotRun

HB QA. Для каждого документа проверить unchanged digest, UTF-8 BOM, подмену содержимого при той же длине, короткое чтение и рост файла после открытия. Отказ должен произойти до разбора и построения package closure. Сверить прежнее поведение для valid lock и отказ при duplicate fields. HG Release net11.0 SDK 11.0.101, отдельный ArtifactsPath. Native/Race NotRun.

### A1 · координаты конфликта фиксированного размещения · NotRun

Core Architecture QA, O/C Release net11.0 SDK 11.0.101. Через direct RAM writeback получить отказ при двух занятиях одной lane на одном периодическом слоте. Сверить operation, resource, lane и slot в message при прежнем reasonCode FixedPlacementConflict. Для отказа по dependence проверить исходную пару producer/consumer из verifier. Сверить сохранение typed reason для ResourceBound/RecurrenceBound и exact certificate для корректного placement. Связный BIR, runtime и Native/Race NotRun.

### SEM1 · отмена во время memory SSA · NotRun

Core QA. На связанном BIR с loop-carried phi и alias/effect dependencies проверить отмену в проходе доминаторов и fixed point reaching reads/writes. Ожидается OperationCanceledException до выдачи analyzedGraph и BIR. Для живого токена сверить прежний порядок эффектов, reaching definitions, версии и canonical BIR. F Release net11.0 SDK 11.0.101, Native/Race NotRun.

### SEM1 · границы CFG до обхода рёбер и эффектов · NotRun

Core QA. При размере predecessor/successor списка больше числа блоков или сумме 513 effects в нескольких блоках подтвердить HWMEM0003 до перечисления этих коллекций и построения SSA. Проверить граф с ровно 512 effects и допустимым числом рёбер, включая back edge. Для admitted входа сравнить versions, phi и effect dependencies с прежним результатом. F Release net11.0, SDK 11.0.101.

### U3 · claim exact RAM и приватные дочерние публикации · NotRun

Core/Studio QA. На approved комплекте запросить live claim для отдельной exact/ranked RAM publication. При неопределённом подтверждении после Move проверить одну привязку claim к исходному attempt и exact receipt, bounded отказ при превышении frame до CAS и CommitUnknown при сбое доставки. В составе RAM set подтвердить, что приватные children не потребляют claim, а исходный stable set может получить единственный. Проверить отмену, сохранение last-good и отсутствие повторного CAS или Move. Native/Race NotRun, G4 EvidenceUnavailable.

### P1/U3 · malformed authority read после подтверждённого commit · NotRun

Core/Studio QA. На approved live path authority принимает exact proposal до commit, но при финальной проверке pins возвращает InvalidDataException. Ожидается исходная Committed публикация с exact manifest, отсутствие AppliedRunPins и disclosure, один переход ledger. До commit тот же отказ должен исключить запись. Прежняя GUI state сохраняется при отказе admission. Native/Race NotRun, live EvidenceUnavailable.

### 2026-12-22 · V1 · RAM variant-set/v5 artifact kind · NotRun

Core CLI Release net11.0, SDK 11.0.101. На одном комплекте v5 проверить `open-ram-variants`, `compare-ram-variants` и pre-commit `ValidatePending`. Сохранить валидный manifest pin для каждого сценария. Проверить согласованные kinds в разных wire casing, затем сменить kind только в одном inventory с сохранением ID/path/size/artifact bytes, сменить kind у обязательного RAM evidence в обоих inventory, подставить число и неизвестное имя. Ожидается отказ для всех подмен до отчёта либо CAS. Правильный v5 сохраняет порядок и значения строк, v1–v4 сохраняют прежнее чтение. Вход для отдельной exact replay приёмки — production `variant.cw-ram`, BIR/snapshot/runtime pins и ожидаемое сравнение. Native/Race NotRun.

### 2026-12-22 · R1 · HB recovery floor при reopen/reconcile · NotRun

В утверждённом HB workspace с remote authority на одной исходной попытке сверить `ReadRecoveryFloor` при restart и `ReconcileProjectPin` при потере ACK. Валидная machine `generation.v1` длиной 33–4096 байт должна давать прежний точный head после проверки slot/workspace. Сценарии с длиной 32/4097, усечением или ростом после проверки длины, дополнительным байтом, изменённой записью либо floor другого workspace должны отказывать. Проверить при доступном конкурентном writer и подтвердить прежний original generation/ledger, отсутствие повторного Advance и отсутствие выдачи retained root при отказе. Native/Race NotRun, live G1 и R1 ledger evidence ожидаются от HB deployment/authority.

### 2026-12-22 · R1 · Core retained manifest и workspace key · NotRun

На Core CLI с утверждённым HB SDK выполнить штатный retained open с исходными request/retention pins. Входы — manifest от 1 байта до 1 МиБ и key ровно 32 байта. Проверить валидный manifest с pinned SHA и key, manifest 0 и 1 МиБ + 1, key 31/33 байта, shrink/grow после чтения длины и отмену до возврата bytes. Превышение лимита, EOF раньше размера, лишний байт, изменившаяся длина и отмена должны исключать открытие HB workspace. Сохранить исходный lease/ledger и refusal. Проверка Native/Race и protected build ждёт независимо утверждённые SDK DLL/SHA и G1.

### 2026-12-22 · A2 · отсутствующий resource ID в enabled verifier · NotRun

Core Verification/Orchestration, SDK 11.0.101, Release net11.0. В `VerifyEnabledModuloCycles` подать bounded problem с ресурсом без ID или с пустым ID и словарём typed descriptors стандартного .NET. Ожидается `Feasible=false` с отказом resource model до lookup/digest и до создания `VerifiedHeaderFusionPlacement`. Для валидных ID, включая typed RAM pool, сверить прежний problem digest, assignment и результат. В штатном folded replay сохранять exact BIR/certificate/mapping/HWIR. Mixed-use и controlled overlap требуют отдельного connected witness. Native/Race NotRun.

### 2026-12-22 · H2 · per-node Update/Remove snapshot budget · NotRun

Core CLI Release net11.0, SDK 11.0.101. Через `CSharpHlsExactCaptureBindingV1` проверить pinned closure с 4096/4097 показанными Update/Remove rows в одном node и последовательными sequence. Для второго набора независимо проверить сумму beforeCount/afterCount 65 536/65 537 в одном node, включая несколько snapshots с допустимыми индивидуальными counts. До границы ожидается прежний Incomplete, выше — отказ до diagnostic index и Csc correlation. Проверить прежнее чтение v2 без observations и отсутствие изменения pins для admitted v3. Live SDK/OS probes, signed NuGet и independent observer interval на approved Actual8080 остаются отдельной приёмкой H2/G2. Native/Race NotRun.

### 2026-12-22 · U3 · исходный срок сверки RAM set · NotRun

Core CLI Release net11.0. Для одного RAM set commit задержать callback таймера и завершить чтение witness после 15 s от исходного Move. Ожидается CommitUnknown с тем же AttemptId, proposed/predecessor pins, удержанием исходной генерации и сохранением last-good. При истёкшем сроке до claim проверить отсутствие нового claim; при истечении во время claim сохранить единый attempt и отсутствие повторного Move/CAS. Отдельно проверить подтверждение до срока и ветку подтверждённого private proposal при Move error. Protected G4 требует approved Core/HB DLL/SHA, runtime и живой lease. Native/Race NotRun.

### 2026-12-22 · SEM2 · primary source pin в BIR v3 · NotRun

Через retained `OpenTransactionPlan` и materialization переоткрыть snapshot-bound BIR v3 с основным pinned Roslyn tree и операциями памяти только в pinned helper. При exact primary SHA из request и точных helper spans ожидается прежний canonical BIR/HWIR. При расхождении primary SHA с request либо compilation tree отказать до planning/materializer, даже если helper spans совпадают. Проверить вариант с primary spans, helper mismatch и historical v2 без spans как отдельный replay. Нужен production archive от Core Retention/QA; Native/Race NotRun.

### 2026-12-22 · X1 · живой UID/GID guest · NotRun

На approved Linux launcher для исходных invocation/challenge и того же конечного PID проверить `GuestPeerLease` при соединении и повторных pre-CAS, recovery и delivery checks. Все четыре real/effective/saved/FS UID и GID должны совпасть с deployment pins. Несовпадающий ID, исчезнувшая или неоднозначная строка status и завершение PID должны исключить выдачу даже при исходном SO_PEERCRED. Сверить тот же pinned executable, cgroup, lifetime и IPC. Production evidence ждёт approved lock, launcher и authority. Native/Race NotRun.

### QA · SEM1 Memory SSA consumer bounds и cancellation · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлен и через linked `--memory-access-analysis` включён synthetic direct consumer test для `HwMemoryRegionAnalyzerV1.AnalyzeControlFlow`. Loop CFG с back edge и exactly 512 effects сохраняет phi и reaching-write dependencies. 513 effects в нескольких блоках получает HWMEM0003. Instrumented predecessor и successor lists с размером больше числа blocks дают HWMEM0003 до перечисления. Controlled collection отменяет токен в момент materialization ordered loop effects; SSA fixed-point pass наблюдает отмену и выбрасывает `OperationCanceledException`, без выдачи результата. Это consumer boundary с synthetic CFG; отмена внутри source dominator construction и BIR/source-bound loop-carried witness не проверялись. Они остаются NotRun.

`dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors, 3.99 s для финальной редакции теста.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --memory-access-analysis` — PASS, exit 0. Прямые project references просмотрены; в цепочке нет `CircuitWeave.Studio.WinUI`. Полный suite не запускался. Production не изменён.

### QA · A2 resource identity в enabled modulo verifier · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

В `RamVariantPipelineChecks.CheckModuloVerifierBounds` добавлены refusal cases для `null` и пустого `ScheduleResourceCapacity.Id` с stale digest. Ожидается точный resource-model refusal до digest comparison; оба случая PASS. Валидный `mul/32/u` typed RAM pool сверяет повторяемость enabled digest, сохранение assignment и одинаковый Feasible result. Это покрытие verifier boundary. Отдельная штатная folded BIR/certificate/mapping replay ветка уже подтверждается selector, но mixed-use, controlled overlap и exact 16384 connected `Project` transfers остаются NotRun; нужен Core Architecture QA witness.

`dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors, 5.21 s.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0. Вывод включает connected dedicated materializer/pinned replay, operation/transfer boundaries, malformed verifier dependence refusals, `SearchExhausted` и новые resource identity assertions. Полный suite не запускался, production не изменён.

### QA · A3 channel port byte boundary вне intent · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

В `tests/CircuitWeave.Visualization.Smoke/ChannelIntentCoreChecks.cs` добавлен synthetic canonical HWIR module с extra input port, не названным в sequential intent. Положительные 1024 ASCII UTF-8 bytes проходят и сохраняют source bytes, canonical HWIR domain pin и sequential-intent SHA в sidecar. 1025 bytes (`я` × 512 + `x`) и 1026 bytes (`я` × 513) получают штатный refusal. Существующий refusal helper расширен для reader `InvalidDataException` и projection `StudioVisualizationException`. `Program.cs` получил адресный selector `--channel-intent`.

`dotnet build tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors.

`dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-build --no-restore -- --channel-intent` — PASS, exit 0. Первая итерация harness завершилась exit 1 на expected refusal, потому что helper ловил только `InvalidDataException`, тогда как byte-bound refusal выдаёт `StudioVisualizationException`; helper исправлен. Между итерациями адресный build один раз завершился CS0246 из-за отсутствовавшего `CircuitWeave.Visualization` using, добавлен using, финальный build прошёл. Полный A3 production HWIR/snapshot с independently pinned intent и cross-project Studio consumer остаётся NotRun; synthetic boundary не доказывает production witness. Владелец Core/Studio A3 QA.

Studio consumer boundary дополнена отдельным новым проектом `tests/CircuitWeave.Studio.ChannelIntent.Smoke` на Studio HEAD `7303b17881eb6da90ee337a786a55df91254952a`. Он вызывает `StudioChannelIntentReader.Read` на synthetic canonical HWIR, pinned sequential intent и sidecar. Ровно 1024-byte extra port вне intent читается с ожидаемой channel mapping; 1025/1026-byte extra port отвергается при согласованных пересчитанных pins; неверный sidecar pin отказывается. ProjectReference только на `CircuitWeave.Studio.Integration`, транзитивный reference list не включает WinUI.

`dotnet restore tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --disable-parallel` — PASS, 4 из 5 проектов restored; требовался отсутствовавший assets file нового smoke проекта. `dotnet build tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:NuGetAudit=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors. `dotnet run --project tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --no-build --no-restore` — PASS, exit 0. Эта связанная consumer smoke остаётся synthetic reader boundary: production Core HWIR/BIR/snapshot и independently approved intent/pins не предоставлены. Полный A3 ProductionConnected/CrossProjectIntegrated остаётся NotRun, owner Core/Studio A3 QA.

После первоначального consumer PASS дополнен refusal matrix на stale independent HWIR artifact pin, stale sequential-intent pin, изменённые intent bytes при исходном pin и уже отменённый token. Финальный Studio build на том же HEAD повторён: `dotnet build tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:NuGetAudit=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings/errors, 2.60 s; `dotnet run --project tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --no-build --no-restore` — PASS, exit 0. Console подтверждает exact pins, cancellation и 1024/1025/1026-byte boundary. Synthetic/live limitation выше не меняется.

### QA · повтор SEM1 alias/effects и A2 projection · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

Рабочая матрица: A2 `16384 connected phase transfers` — прежнее покрытие: валидный извлечённый latch BIR/CFG/SSA/allocation до 1015 operations, exact 1025-operation и 16385-transfer refusals, materializer/certificate/HWIR retained replay, verifier bounds 1024/1025 и 16384/16385, `SearchExhausted` — этот адресный прогон подтвердил перечисленное, но ровно 16384 валидных связанных Project transfers и положительный folded mapping/materializer/replay остаются NotRun; нужен producer witness от Core Architecture QA. SEM1 helper alias/effect — existing connected for/while execution and HWIR checks плюс packed helper SSA/HWIR boundary — повторно PASS на текущем HEAD; полный effect-order matrix/G5 остаются NotRun/EvidenceUnavailable.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem1-conditional-helpers` — PASS, exit 0. Промежуточная сборка показала nullable/analyzer warnings в транзитивных проектах; selector подтвердил for/while, alias/disjoint/grouped RAM, ноль/максимум итераций, interpreter/HWIR, reset и replay.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --packed-helper-alias` — PASS, exit 0; source order для aliased helper effects, read-before-write dependency, argument evaluation и generated HWIR mapping/refusals.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0. Connected generated Project принял 58/143/527/783/999/1007/1015 operations и отверг 1023/overflow inputs; dedicated public materializer и pinned replay PASS; malformed modulo guards и однопопыточный `SearchExhausted` PASS. Oversized 16385 inventory отказал до проверки тела oversized данных; это не доказывает ровно 16384 valid connected transfers.

Ошибочная команда `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-latch-projection` использовала отсутствующий selector и поэтому запустила default program; exit 1 в `CompileRamVariantsAsync` с `Transaction control differs from the BIR loop witness.` Не засчитывать как A2 результат. Повторить failing baseline отдельно после согласования актуального RAM fixture; владелец Core Architecture QA. Полный suite не запускался. Production edits не делались. WinUI не читался и не затрагивался.

### 2026-12-22 · A3 · порты канального модуля вне intent · NotRun

На production canonical HWIR с Graph v2 и independently pinned sequential intent проверить `WithPinnedChannelIntent` → `ProjectDeclaredChannels` → Studio `StudioChannelIntentReader.Read`. Оставить valid/ready/payload и pins согласованными для каждого case, варьировать имя другого порта канального модуля на 1024/1025 UTF-8 bytes, включая многобайтные символы. Отдельно проверить лимит module ID. 1025 должен отказать до выдачи sidecar, допустимый вход сохраняет exact raw HWIR digest, domain-separated HWIR SHA и приёмку прежнего формата Studio. Production BIR/snapshot и independent intent остаются входом. Native/Race NotRun.

### 2026-12-22 · COST1 · точный вход ReplaceProjectPin · NotRun

Studio/Core/HB QA. После R1/R2 на утверждённой protected сборке проверить повторный Replace при продвижении ledger во время input acquire. В measurement исходного UUID сравнить reviewed pin, `PreCommitGeneration`/`PreCommitLedgerSha256` и confirmed pin. PreCommit должен совпасть с authenticated revision, которую передали в `ReplaceProjectPin`; для no-op `LedgerAdvanced=false` даже при более поздней входной generation, для реального перехода сравнить исходный и подтверждённый ledger. Отдельно проверить отмену, Busy и ошибку до чтения revision (PreCommit null), а также CommitUnknown и подтверждение через readback (точная исходная revision без повторного CAS). Время Task.Run, AcquireDeployment и HB lock/IO проверять отдельно от подтверждения ledger. Native/Race NotRun.

### 2026-12-22 · COST1 · метрики одной операции HB ReplaceProjectPin · NotRun

В approved HB SDK после R1/R2 выполнить measured ReplaceProjectPin с UUID Studio и exact pre-CAS revision. Сверить scope authority lock acquisition/hold и read/commit ticks, bytes и counts с исходным вызовом. Для прогретого no-op без recovery ожидается read, ноль commit и тот же project pin. Для смены capture ожидается accepted advance и ненулевые prepared bytes. Сверить при конкурирующем UUID другого workspace, исключении и повторном вызове на том же потоке, чтобы данные не перетекали в другой sample. Ошибка до начала workspace scope оставляет measurement пустым, отказ внутри scope сохраняет наблюдённые частичные диагностические данные. CommitUnknown сохраняет исходную попытку, без повторного CAS. Сравнить legacy overload и новый SDK API по результатам/отказам на исходной revision. Native/Race NotRun.

### 2026-12-22 · COST1 · Studio consumer HB per-attempt measurement · NotRun

После R1/R2 на утверждённой HB DLL/SHA собрать ToolProviders с `BridgeProjectPinMeasurementsV1=true`. На одном `LeaseObservedProjectAsync` сопоставить UUID из Studio Origin и HB sample, pre-CAS generation/ledger и исходный retain/replace. Для no-op и смены capture сверить HB lock acquisition/hold и Ledger/Prepared read/commit. Для старого SDK и выключенного opt-in исходный `ReplaceProjectPin` вызывается один раз, HB sample отсутствует. При неверном UUID диагностическое измерение отбрасывается без повторной записи и без изменения подтверждённого pin. Для отказа после начала HB scope сохранить только имеющуюся diagnostic measurement; CommitUnknown остаётся на исходной попытке. Busy и отмену до HB считать отдельными исходами. Зависимости: independently approved SDK, R1/R2, baseline остаётся NotRun; Native/Race NotRun.

### 2026-12-22 · P1 · отзыв при текущем ReadLivePins · NotRun

Core CLI Release net11.0. На одном ParentInvocationLease в исходном invocation/attempt/manifest удержать authority callback на границе до CAS, затем отдельно при recovery и при выдаче после committed. В другом потоке выполнить Dispose и убедиться, что он завершается до возврата callback. Поздний результат должен дать отказ и no AppliedRunPins; подтверждённая публикация остаётся Committed, CommitUnknown сохраняет исходную попытку, повторного CAS нет. Проверить отмену, смену attempt/manifest и обычный последовательный read. G3 live acceptance требует утверждённые launcher/runtime, endpoint/credentials и independent pin authority. Native/Race NotRun.

### 2026-12-22 · X2 · истечение после проверки InputLease · NotRun

В protected `ResumeApprovedAsync` оставить исходные invocation/attempt/request/snapshot, retained identity и pins прежними. После `ReopenCoreAsync` с ещё допустимым deadline задержать внешний `inputs.CheckLive` до истечения последней аренды. Ожидается `AuthorityUnavailable` без typed receipt; отмена сохраняет существующий Cancelled. Контроль до срока сохраняет exact reopened-stage/v1 bytes без поля deadline на wire. Проверить, что Release проходит один раз и подтверждение не подменяет original attempt. Нужны approved HB DLL/SHA, G1–G3/R1 и решение live transport. Native/Race NotRun.

### 2026-12-22 · H3 · полное чтение unsigned HC node · NotRun

В Core `ReviewExecution` для measured compiler-witness/v2 + runtime/v3 использовать exact signed node и независимо закреплённый launch SHA. Сверить успешные reads того же parent process key после child exit в рамках одного validated interval. Один непрерывный read либо части, покрывающие весь сериализованный node, должны подтверждать доступ. Усечённый диапазон, пропуск, выход за размер или чтение другим процессом должны давать отказ до admission. Для v1 исторический scope сохранить. Не выдавать static replay за live observer или проверку file-object identity. G1/H2/G3 и Native/Race NotRun.

### 2026-12-22 · V3 · distinct implementations при неполном наборе observations · NotRun

Через `RamTargetComparison.Rank` проверить exact issued candidates одного request/snapshot/BIR с различными selection. Повтор exact HWIR/RTL pair должен давать отказ до ranking, даже если у одной либо обеих строк нет target observation. Для различных implementations без полного набора наблюдений ожидается прежний NotRun; полный сопоставимый набор остаётся review-only. V1/V2/A2/U3, применимая P2 и независимый G5 требуются отдельно. Native/Race NotRun.

### QA · V3 no-evidence ranking с двумя exact issued implementations · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

В `RamVariantPipelineChecks.CheckPublicWriteback` дважды вызван штатный RAM producer: dedicated checkpoint и отдельный `add` architecture checkpoint, оба по одному source/snapshot/BIR. Получены exact issued `CompilationResult` с distinct HwirSha256 и одним BirSha256. Передавая оба в `RamTargetComparison.Rank` без target observations, проверяем ровно `NotRun/CompleteComparableTargetObservationsRequired`, пустые selections/Pareto/ordered observations. PASS. Первый fixture вариант передал `add` temporal selection в dedicated architecture checkpoint и получил ожидаемый production отказ `Memory temporal unit differs from the admitted architecture checkpoint`; setup исправлен на отдельный `add` checkpoint, ranking в финальном запуске проходит.

`dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors, 5.06 s.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0. Итоговый selector включает новые V3 assertions, A2 connected materializer/pinned replay, malformed verifier, limits и `SearchExhausted`. Duplicate exact HWIR/RTL pair при разных selection остаётся NotRun: в штатных dedicated/add producer outputs пара различается, а clone не заменяет issued result. Для проверки нужна штатная публикация двух разных selections с одинаковой exact HWIR/RTL pair. Review-only ranking, V1/V2/A2/U3/P2/G5 также остаются отдельными зависимостями.

### 2026-12-22 · H3 · граница хеширования Csc файлов · NotRun

Через штатный Csc capture сверить exact valid inputs, outputs и unsigned HC node с прежними pins и с observation чтения. Усечение, лишние bytes, изменение длины или отмена во время чтения должны исключить pin для повреждённого файла. Проверить прежние per-file/aggregate limits отдельно, включая пустой допустимый input и границы unsigned node. Live H3 остаётся зависимым от G1/G2 и independent interval. Native/Race NotRun.

### 2026-12-22 · U1 · однозначность файлов CAS snapshot · NotRun

Через текущую публикацию и read-only recovery проверить valid snapshot с indexed и unindexed artifacts. При duplicate property во внутреннем manifest либо двух файлах, отличающихся только регистром (включая unindexed), ожидать отказ CWSP1309 до принятия snapshot, даже если его bytes адресованы и pointer согласован. Проверить прежнее чтение валидного snapshot, исходный attempt в recovery, last-good и отсутствие повторного CAS. Для live приёмки нужны approved Core/HB DLL/SHA, runtime и G4. Native/Race NotRun.

### QA · U1 current CAS duplicate manifest property и case-colliding paths · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

В `tests/CircuitWeave.CWINT09.Publishing/Program.cs` на штатно опубликованном synthetic snapshot добавлены два refusal cases. Внутреннему `studio.project.json` добавлен duplicate `schemaVersion` property при восстановленном current pointer; subsequent CAS получает `CWSP1309`, last-good pointer bytes остаются exact. Затем stable pointer изменён так, чтобы две artifact paths совпадали под `OrdinalIgnoreCase`, с пересчитанным pointer SHA; current-CAS refusal снова `CWSP1309` и publisher не ремонтирует/не перезаписывает pointer. Это проверяет managed publisher boundary, без protected recovery authority.

`dotnet build tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 errors, 2 nullable warnings в `StudioCompilationPublicationService.cs` (parallel production modification), 7.75 s.

`dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj --no-build --no-restore` — PASS, exit 0. Включённый suite подтвердил A3 opt-in paired publication, P1/U3 predecessor и cancellation/last-good. Дополнительно тест включил Windows case-sensitive mode на пустой synthetic snapshot directory, создал два физических unindexed файла `CaseOnly-U1.bin` и `caseonly-u1.bin`, подтвердил раздельное перечисление, затем получил CWSP1309 от штатного publisher с сохранением stable pointer. Console: `U1 physical unindexed case-only file collision PASS`. Protected G4/read-only recovery, original attempt correlation, отсутствие повторного CAS на protected маршруте и Native/independent evidence остаются NotRun по исходному U1 критерию.

### QA · повтор SEM1, SEM2 и A2 адресных selectors · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

Свежий адресный прогон подтвердил существующую SEM1 матрицу: conditional helper receiver на `for`/`while`, alias и независимые receiver, disjoint/aliased/grouped memory, эффект до/после helper, 0/1/2/5/10 iterations, interpreter против generated HWIR, stalls, reset и replay. `PackedHelperAliasChecks` отдельно утверждает точный порядок aliased helper write/read/write, read-before-write dependency, аргумент до helper, generated HWIR state mapping и отказ для unproven/reassigned receiver. Это покрытие конкретных supported сценариев, но не полный effect-order matrix/G5 и не interpreter consumer для packed-state projection.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem1-conditional-helpers` — PASS, exit 0. Компиляция транзитивных проектов вывела nullable/analyzer warnings; selector прошёл.

Подлинные исторические writer fixtures SEM2 с синтетическими исходниками и точными source/metadata/BIR/boundary pins: `sem2-2304b5c` typed schema v2 и `sem2-df4edbc` typed schema v3. Проверено canonical HWIR replay и refusal mismatch/cancellation cases, где контракт fixture это задаёт. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --sem2-historical` — PASS, exit 0, вывод PASS для обоих historical writer fixtures. Это не production snapshot archive; exact production BIR/snapshot с согласованными metadata pins остаётся EvidenceUnavailable, владелец Core QA/Retention.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0: доступный generated Project range 58–1015 operations, отказ 1023/overflow, full-BIR dedicated materializer и pinned replay, verifier malformed/limits и `SearchExhausted`. Это не доказывает ровно 16384 valid connected transfers и positive folded mapping/materializer; нужен согласованный producer witness от Core Architecture QA. Эти пункты остаются NotRun.

Полный suite не запускался. Production code в этом QA проходе не менялся. WinUI не читался, не строился и не запускался.

### QA · A2 duplicate physical resource backing pool · Core f7b5c5e85a73fee6a5ee745793f9b2c2bcbc790f

После параллельной правки `ModuloScheduling`/`ScheduleCertificateVerifier` в `RamVariantPipelineChecks.CheckDuplicateBackingPools` добавлена paired consumer проверка: два отдельных functional-unit resource ID с одинаковыми `(Kind, BackingId)` получают отказ в verifier до принятия certificate и scheduler выбрасывает точный duplicate-pool отказ; два resource ID с различными backing pools принимаются scheduler/verifier. Это проверяет новое resource identity правило и positive control, но не закрывает A2 connected 16384-transfer Project или folded producer→materializer/replay.

Перед запуском подтверждены Core test-project references; WinUI отсутствует. `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 errors, 71 транзитивных nullable/analyzer/XML warnings, 35.26 s. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0; stdout содержит `A2 enabled scheduler/verifier reject aliased backing pools and accept distinct pools PASS`. Первичная попытка fixture с slash ID отказала на существующем scheduler identity grammar; тест исправлен на валидные standard IDs до итоговой успешной сборки и запуска. Production changes не редактировались в этом QA проходе.

### 2026-12-22 · R1 · отмена ожидания retained snapshot gate · NotRun

Удержать общий gate того же HB snapshot store в одном вызове. Отменить ожидающий FindCompilerCheckpoints или WithRetainedCompilerCheckpoint и проверить OperationCanceledException до освобождения владельца gate, без вызова CaptureWorkspace и callback. Отдельно проверить отмену на границе успешного входа, успешный повторный read после освобождения и синхронное удержание AuthorityLock с конкурирующим GC. Для protected evidence использовать approved G1 и одну live workspace authority с исходными ledger pins. Native/Race NotRun.

### 2026-12-22 · V1 · дочерние artifact paths и точная длина · NotRun

Для open/compare v5 и ValidatePending проверить два разных ID с одинаковым relativePath, paths, отличающиеся только регистром, и ID для внутреннего studio.project.json. Обновить дочерний и внешний pins в каждой записи, чтобы отказ исходил из проверки inventory. Для корректно pinned payload с неправильной заявленной длиной ожидать отказ до выделения буфера; отдельно проверить рост, усечение и отмену при чтении. Сверить прежние ordered comparison и bounded prefix при exact replay из production variant.cw-ram с исходным BIR/snapshot и runtime pins. Native/Race NotRun.

### 2026-12-22 · A2 · один ResourceId на backing pool · NotRun

Для exact enabled-modulo problem подать два ResourceId одинакового Kind и BackingId. Включить варианты с совпадающими cycle residue/lane и с unused alias; scheduler должен отказать до расчёта lower bound, verifier должен вернуть Feasible=false, даже если digest пересчитан. Проверить distinct backing IDs и MemoryReadPort/MemoryWritePort для одного банка, прежнее exact folded replay с тем же BIR/allocation и перенос occupancy через границу II. Mixed-use и controlled overlap подтверждать в отдельном production snapshot-bound replay. Native/Race NotRun.

### 2026-12-22 · SEM2 · внутренняя identity snapshot-bound straight-line RAM · NotRun

На writer-produced snapshot-bound straight-line RAM проверить exact reopen, включая guarded store. Отдельно изменить ExactSymbol или SemanticTextSha256 во внутреннем canonical BIR, сохранив исходные snapshot, внешний origin и остальные поля. Подать checkpoint по корректно адресованной записи и ожидать InvalidDataException до выдачи BIR SHA или materializer. Архивные unbound v2/v3 и cyclic closure проверить отдельно с их исходными pins. Production archive с exact source/metadata и expected canonical graph ожидается от Core semantics/QA. Native/Race NotRun.

### 2026-12-22 · U3 · монотонный срок Studio publication witness · NotRun

Для одного File.Move задержать сверку witness до истечения 15 s, пока callback таймера ещё не обработан. Проверить normal post-Move, failed-Move readback с exact installed bytes, failed-Move readback с исходным proposal still private и host claim с задержкой до/после readback. После deadline результат CommitUnknown с исходными attempt/proposed/predecessor pins, без повторного Move/CAS, выдачи результата или замены last-good. Сверить подтверждение до deadline и явную отмену caller. G4 требует approved Core/HB DLL/SHA, runtime pins и live evidence той же попытки. Native/Race NotRun.

### 2026-12-22 · R2 · отмена входа в HB snapshot gate при renewal и сверке pin · NotRun

Удержать gate того же snapshot store конкурентным вызовом. Отменить ожидающий RenewLease, ReadProjectPin/ReconcileProjectPin и ClaimProjectReplacement. Каждый должен выйти до освобождения владельца gate с OperationCanceledException, не выполняя renewal advance, readback или claim. Проверить отмену у границы входа, повторное authoritative read и успешную одноразовую сверку после освобождения. При потерянном ACK подтвердить исходную generation и отсутствие повторного CAS. Для resumed acceptance нужны approved X2/G4, точный receipt и live authority. Native/Race NotRun.

### 2026-12-22 · H3 · exact bounded Csc response и копия · NotRun

На исходной Csc попытке проверить exact response до 2 МиБ и совпадение сохранённых responseBytes/SHA, argv и consumed inputs. Проверить пустой файл, длину 2 МиБ+1, усечение или рост после снятия длины, изменившуюся копию и отмену при её проверке. Для несогласованного response ожидается отказ до launch дочернего Csc и до выдачи принятого response-snapshot. В live приёмке связать тот же response и оригинальные receipts с единственным подписанным интервалом H2/H3. Native/Race NotRun.

### 2026-12-22 · P1 · отмена ожидающего чтения live pins · NotRun

Удержать первое чтение authority внутри callback, начать второе для того же lease. Отдельно отменить токен второго чтения и отозвать lease через Dispose с default token у второго. Ожидать соответственно OperationCanceledException и null до завершения первого callback, без второго обращения к authority. Поздний результат первого после Dispose не закрепляется. Проверить последовательные чтения с тем же invocation/attempt/manifest и pins, и отказ на drift после claim. Live acceptance ждёт protected caller и approved G3. Native/Race NotRun.

## 2026-12-22 · ADR-0031 · сценарии RepairPlan и QualificationTrustPlan

Все строки NotRun. [Фазы](roadmap/RepairPlan/README.md) · [квалификация](roadmap/QualificationTrustPlan/README.md). При передаче указать HEAD, локальные изменения, profile, flags, pins и исходный attempt.

| ID | Статус | Сценарий и ожидаемый результат |
|---|---|---|
| RP31-P | NotRun | SDK/CLI/Studio, матрица mode × profile, старый v1, неизвестный формат, дубль, overflow, подмена receipt, strict без provider. Local без CA проходит при валидных входах, отказ не снижает профиль |
| RP31-H | NotRun | Две fresh Actual8080 без HC, поздний Analyzer, пустой/неизвестный generator output, Update/Remove, смена reference/SDK. Точный capture либо явное ограничение, без ложного reuse |
| RP31-XRU | NotRun | Ordinary и resumed раздельно, истечение lease, подмена stage, отмена до и после CAS, потеря ACK, restart, GC, concurrent writers, CommitUnknown. Один claim и last-good |
| RP31-SA | NotRun | Смена CA сохраняет semantic key, дрейф source/metadata инвалидирует replay. Alias/effects, overlap, limits, intent mismatch и sidecar disclosure одинаково проверяются во всех режимах |
| RP31-VC | NotRun | Exact RAM archive, bounded prefix, смена collateral и локальный OpenROAD. CandidateOnly. COST1/2 с пропуском sample и разными cohort не смешиваются |
| RP31-UI | NotRun | UI-RP-23/24, settings, per-run override, readiness, stale, отмена, перенос старого workspace, отсутствие секретов в логах, история без ложного applied |
| RP31-PQ | NotRun | PQ-01…20, отказ при изменённых pins, потере trace, replay, отзыве, неверном SAN и повторном Consume. Проследить от G1 до G5, scope verdict, отказ чужой попытке и сохранение истории |

### 2026-12-22 · RP31-P · P1.1/P2 preflight draft 1 · NotRun

Core `7e6dabf62605fd62a606d517ed08d7077ec08c4f` с локальным typed preflight, SDK 11.0.101, Release net11.0 без RID и bridge flags. Передать один и тот же pinned request SDK и CLI. Engineering с пропущенным profile возвращает Standard, `AppliedRunAuthorityUnavailable`, `applied=null`, `authority=None`, compilation/verification/publication NotRun. Для Engineering/Qualification + StrictIndependent без mandatory provider ожидается `PolicyProviderUnavailable`; для Prototype + StrictIndependent, unknown enum, duplicate flags, повторного provider ID и смешения typed SDK/CLI/v1/v2 — `InvalidPolicyRequest`. Unsupported requirements version даёт typed refusal. Проверить exit 2, отсутствие новых файлов, отказ до чтения workspace и употребления private receipt input. Повторить legacy без policy, explicit v1 и refusal-v3 на исходных pins. Protected reopen с v2 параметрами отказывает до AcquireDeploymentLease. После согласования reader и X1 проверить все P1/P2 boundaries из RP31-P, включая last-good и отсутствие повторного CAS. Native/Race NotRun.

### QA · RP31-P typed preflight consumer · Core 7e6dabf62605fd62a606d517ed08d7077ec08c4f

В `tests/CircuitWeave.CWINT05.Cli/RunPolicyPreflightChecks.cs` добавлен addressable selector для pure `PreflightRunPolicyV2` и настоящего `CSharpHlsProduceCommand.RunAsync` route. Typed SDK request и CLI options сопоставлены по Engineering/Standard и StrictIndependent; дополнительно покрыты Qualification/ExtendedLocal, provider-present, unsupported requirements, invalid enum, Prototype/Strict, duplicate/invalid provider IDs, typed request + CLI flag conflict и unknown CLI mode. На CLI route отсутствующие request/workspace paths остаются отсутствующими: refusal `exit=2`, `authority=None`, все stages `NotRun`; no-policy control сохраняет legacy маршрут.

`dotnet list tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj reference` — только Core `CircuitWeave.Cli`. Итоговый `dotnet build tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 errors, 4 nullable warnings в существующем широком CLI test `Program.cs`, 17.27 s. `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-build --no-restore -- --policy-preflight-v2` — PASS, exit 0: `RP31-P typed SDK and CLI preflight/refusal matrix PASS; exit=2; request/workspace untouched; applied=null; stages=NotRun`.

Это CLI early-refusal boundary, не successful end-to-end CLI/SDK publication или protected receipt evidence. RP31-P matrix (legacy v1/unknown wire format, receipt manipulation, protected reopen/authority) остаётся NotRun; approved reader/host pins отсутствуют. Production не менялся в этом QA проходе.

Дополнительный адресный повтор после добавления duplicate-flag CLI case: повторный `--evidence-profile` в `applied-run/v2` даёт `InvalidPolicyRequest`, exit 2 до чтения отсутствующего request и создания workspace. `dotnet build tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 errors, 4 nullable warnings в существующем Program.cs, 17.55 s. Повторный `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-build --no-restore -- --policy-preflight-v2` — PASS, exit 0 с тем же summary.

### 2026-12-22 · RP31-H/XRU · H1, X1 и U1 preflight · NotRun

Вход H1: host-selected SDK/toolchain dossier и подтверждённое завершение дерева. Для неизменённого Actual8080 сравнить два штатных запуска по known inputs и фактическим paths/length/SHA/MVID; заменить отдельно resolver selection/ref pack/task/runtime и потребовать invalidation. Подтвердить отсутствие пересечения с внешним shared compiler server. Для X1/U1 проверить host-owned context, срок lease, отмену, смену generation/claim, отдельные ordinary/resumed/recovery routes и сохранение последней принятой версии. Для WSL зафиксировать фактические bubblewrap/cgroup flags, runtime pins и cleanup, отдельно от PID посредника. Нужны ReaderReady P2 draft 1, комплект H1/H3 и Host scope. Native/Race NotRun.

### 2026-12-22 · RP31-SA · SEM2 cyclic boundary symbol binding · NotRun

Для production snapshot-bound RAM FSM сохранить исходные snapshot, selected symbol, упорядоченные source/metadata, v2/shared BIR и expected canonical graph. Успешный replay сверяет тот же exact Roslyn method и выдаёт ожидаемый graph. Отдельно проверить несовпадение boundary identity при корректном outer Origin и drift фактического Roslyn source/symbol, ожидая InvalidDataException до allocation/materialization. Сверить grouped/shared backing, multi-file helper closure с closure digest, старый v2 без spans, v3 со spans и cancellation. Исторический unbound v1/v2/v3 проверить с pins его writer. SDK 11.0.101, Release net11.0 без RID и bridge flags. Native/Race NotRun.

### 2026-12-22 · Studio P2 draft 1, U1, A3, V2 · NotRun

- P2 draft 1 Local Standard и ExtendedLocal. Использовать exact host ExpectedContext и одну подтверждённую commit-запись по исходному claim. Проверить raw SHA, длину 65 536/65 537, depth 16/17, 128/129 checks, 256/257 UTF-16 units, duplicate/unknown fields, leading/trailing bytes, подмену одного документа и отдельного receipt/inventory. При loss дополнительного observation ожидается Incomplete и принятый CandidateOnly. Обязательные failed/missing checks, revoke/expiry, новый attempt и чужой ticket исключают disclosure. Отдельно v1/refusal-v3, StrictIndependent без provider и rollback capability. Точные DLL/SHA Core/HB и host/runtime pins приложить при поставке writer/scope.
- U1 исторический GetLow и повторное открытие, Studio `df2f4ad608ede18ab05af00178b98a48b091f9d5` плюс изменения P2, SDK 11.0.101, Release x64 win-x64 без bridge flags. Manifest SHA `4de97a0a98448cd5d4b78611f287dd96c4e9f3d4e2f8994355327199d15efdaa`. Проверить старый workspace с сохранёнными локальными путями, но текущим profile, historical Unknown для C# HLS без policy, смену root/ticket и отказ на drift под PublicationCommitLease. При отказе или stale сохраняется last-good. Live resume/recovery и конкуренцию проверять отдельно.
- A3 при поставке production channel-bearing HWIR. Проверить согласованный exact tuple и отдельно замену HWIR, source intent, artifact ID, manifest membership и cross-instance mapping. Непредставленные protocol facts остаются unavailable. Graph v2 сохраняет своё содержимое. PQ-13 требует отдельного verdict.
- V2 Actual8080 profile SHA `8e5cb9e83250fcf0037a869e3443bc82f2fb857c2fd1a1741a5f7cdb7cd64824`, lock `fe1f321f1b93f922200968146c8725835bebceb0d1bbb7a6546e9873eb4ef78b`, Ubuntu-24.04, GetLow RTL `04d821940c7e5cdcdd17ba62e62a2d8305c82b2f248daab5e9a3369601217b4e`. Проверить metrics-only и основной Tcl path раздельно, сохранение ошибок Tcl, один metrics frame, прерванный процесс и закрытие guest scope. При drift collateral отказ до EDA. Local candidate не подтверждает target timing или G5. Эти сценарии NotRun, выполняемый вручную production run и его результат фиксируются отдельно в handoff Studio.

### 2026-12-22 · H1 · VerifyDeployment pinned image facts · NotRun

HB `23507614c5ead05ee21667b907690d5034db3792` с локальным разделением чтения фактов, H/HP Release net11.0, SDK 11.0.101 без RID/legacy fixtures. Проверить совпадающие known pins bridge/CoreLib/process image, изменённый digest, отказ на bad SHA до PE metadata, изменение длины после её чтения, отмену и отказ на redirected image. Для managed образов сверить MVID и assembly version в том же открытом файле. Protected deployment и lease проходят исходную независимую проверку. Для live приёмки нужен approved комплект владельца deployment; локальные H/HP build digests закреплены в handoff. Native/Race NotRun.

### QA · повтор A2, SEM1 и SEM2 на current Core HEAD · Core 1904b25ecfa66e7aae663a3965b7d3a83899f65f

Проверены текущие файлы на HEAD `1904b25ecfa66e7aae663a3965b7d3a83899f65f`; рабочая копия чистая до этой записи. `dotnet build tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore --disable-build-servers -m:1 -p:NoWarn=1591 -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:EnableSourceControlManagerQueries=false -p:DebugType=none -v:minimal` — PASS, 0 warnings, 0 errors, 8.29 s.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0. Повторно подтверждены full-BIR dedicated materializer/replay, generated Project 58–1015 operations и 1023/overflow refusals, malformed verifier, exact verifier collection limits, aliased backing-pool refusals с distinct-pool positive control и `SearchExhausted`. Это не закрывает ровно 16384 valid connected transfers и positive folded route/materializer; согласованный producer witness нужен от Core Architecture QA.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem1-conditional-helpers` — PASS, exit 0, транзитивная сборка вывела nullable/analyzer warnings. `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --packed-helper-alias` — PASS, exit 0. Поддерживаемые for/while, alias/disjoint/grouped memory, effect placements, interpreter/HWIR, reset/replay, source-order and HWIR-mapping assertions сохраняются; полная effect matrix/G5 и отдельный packed-state interpreter consumer остаются NotRun/EvidenceUnavailable.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --sem2-historical` — PASS, exit 0 для historical writer typed v2 `sem2-2304b5c` и typed v3 `sem2-df4edbc`, с сохранёнными exact synthetic source/metadata/BIR/boundary pins. Production snapshot-bound archive с исходной provenance всё ещё отсутствует: EvidenceUnavailable, владелец Core QA/Retention. Полный suite не запускался; WinUI не читался, не строился и не запускался.

Рабочая матрица продолжения: A2 exact connected Project 16384 transfers и positive folded route — NotRun, нужен согласованный producer witness (Core Architecture QA); SEM1 полный effect-order matrix/G5 и packed-state interpreter consumer — NotRun, доступные for/while, alias, effects, interpreter/HWIR и packed alias наборы уже PASS, нужен поддерживаемый consumer boundary (Core Frontend/Semantics QA); SEM2 authentic production archive replay — EvidenceUnavailable, нужны source/metadata-pinned writer fixtures (Core QA/Retention); U3 exact reconciliation, one-shot claim/Retain, race and pinned open — Blocked, нужен approved SDK с `ReconcilePhysicalVariant`, HB authority/pins/deployment и UIv2 save seam (Studio Host/UIv2 + HB); A3 synthetic consumer pins/bounds/cancel — PASS, production producer witness и channel-bearing HWIR остаются NotRun (Core producer/Studio consumer owners).

Вызваны субагенты с отдельными границами: SEM1 сверил `Sem1ConditionalHelperChecks.cs` и `PackedHelperAliasChecks.cs` и не добавлял дубль; U3 обнаружил, что `CWINT09.Publishing` не является U3 seam и что доступные CandidatePublicationBoundary/WorkspaceReload smoke не имеют approved reconciliation boundary; A3 сверил текущий ChannelIntent consumer smoke (Studio HEAD `98cb4112acf0f60e56c6895657e1110002852f53`) и не добавлял дубль синтетических bounds/pin/cancel тестов. Причины и владельцы приведены в матрице выше. Синтетический consumer input не засчитывается как production witness.

Полный HEAD перед записью: Core `1904b25ecfa66e7aae663a3965b7d3a83899f65f`; Studio `98cb4112acf0f60e56c6895657e1110002852f53`. Фактический Core `git status --short`: `M docs/TEST_TODO.md`, `M docs/roadmap/QualificationTrustPlan/01-ui-v2.md`, `M docs/roadmap/RepairPlan/01-capture.md`, `M docs/roadmap/RepairPlan/04-host.md`, `M docs/roadmap/RepairPlan/handoff-core-hb.md`, `M docs/roadmap/RepairPlan/handoff-studio.md`. Фактический Studio status: `M src/CircuitWeave.Studio.UIv2/Application/StudioRoot.cs`, `M src/CircuitWeave.Studio.UIv2/Import/CSharpHlsBuildCoordinator.cs`, `M src/CircuitWeave.Studio.UIv2/Import/HardwareSourceExportDialog.cs`, `M src/CircuitWeave.Studio.UIv2/Settings/QualificationReadiness.cs`; эти параллельные правки сохранены. HB repo path недоступен в текущем workspace, поэтому его HEAD/status здесь не подтверждены. WinUI не читался, не собирался и не запускался.

### 2026-12-22 · X1/H1 · LocalCompilerHost Windows lifetime · NotRun

HB `23507614c5ead05ee21667b907690d5034db3792` плюс LocalCompilerHost/CscCaptureHost, H/HP Release net11.0 SDK 11.0.101 без RID/legacy fixtures. Использовать явно разрешённые AppContainer SID и ACL, выделенный пустой TEMP, canonical fixed-volume root, exact dotnet/SDK csc/supporting pins из доверенного host и bounded прямые Csc args. Проверить тот же invocation, attempt, digest и generation при completion; чужой host, повторное потребление, revoke до и после начала, deadline при задержанном callback, отмена до resume, child descendants, job assignment failure, подмена/рост файла и cleanup failure отказывают до выдачи completion. Сверить PID/creation time и отсутствие чужого shared compiler. Отказ для response files и shared options. Freeze selection после выдачи lease. Финальная привязка MSBuild graph/response/runtime и generated output, WSL containment, read of P2 and atomic workspace CAS остаются в RP31-H/XRU/P. H/HP digest и build flags в handoff. Native/Race NotRun.

### 2026-12-22 · Qualification & Trust UIv2 v3 · NotRun

UI-RP-01/02/04/23/24. SDK 11.0.101, Release x64 win-x64, без bridge flags. Открыть локальные preference payload v1 и v2, проверить прежний mode и Standard как default для будущего v2. Сохранить v3, закрыть и повторно открыть Settings. Проверить Cancel, Reset, отдельное изменение профиля и appearance, отказ на LegacyStrict + ExtendedLocal, сохранение неизвестной версии при обычном открытии workspace, отказ при alias/duplicate qualification fields. Открыть C# import с explicit mode и ExtendedLocal. Проверить snapshot выбранного профиля в окне и блокировку запуска до compatible v2. LegacyStrict читает старый workspace с historical Unknown. Strict Independent и live readiness проверить отдельными сценариями после подключения провайдеров. Тесты и smoke этого этапа NotRun.

### QualificationTrustPlan 01 · разовый Evidence Profile и readiness · NotRun

UI-RP-02/04/11/21, Studio `98cb4112acf0f60e56c6895657e1110002852f53` плюс финальная правка Import/QualificationReadiness, SDK 11.0.101, Release x64 win-x64 без bridge flags. Открыть C# import с сохранённым режимом; проверить Standard → Extended Local → Strict Independent и отмену выбора. При отсутствии provider ожидается PolicyProviderUnavailable для явного strict Engineering/Qualification, InvalidPolicyRequest для strict Prototype и AppliedRunAuthorityUnavailable для local explicit. Ни один отказ не запускает LegacyStrict или компиляцию. Для LegacyStrict проверить явную пару с Legacy request и сохранение прежнего маршрута. Закрыть окно и проверить сохранённые настройки и новый выбор.

Settings: проверить readiness для Standard, Extended Local и Strict Independent. Сверить scope и timestamp, отличить missing capability/provider от not checked. При удержании операции до 5 секунд проверить timeout, затем доставить поздний ответ. Отдельно отменить, сменить draft, категорию и workspace revision до доставки и начать следующий запрос. Устаревший ответ не меняет UI. Проверка не запускает инструменты, не выдаёт release grant или verdict. Live provider scenarios ждут Core Host и PQ credentials. Tests и native smoke NotRun.

### QualificationTrustPlan 01 · PolicyAttempt binding · NotRun

UIv2 Release x64 win-x64. Выбрать Evidence Profile и завершить chooser при живом ticket. Сопоставить новый UUID с исходным Studio UI revision, ticket, mode и profile. При смене workspace или отмене во время chooser не допускать возвращённый выбор. Повторить явный запрос с той же настройкой и проверить отдельный UUID. Standard/ExtendedLocal без capability и Strict без provider должны вернуть CWHLS2010 до вызова Host, applied=None, publication NotRun. Явная legacy-пара сохраняет прежний маршрут. Проверки NotRun.

### X1/H1–H3 · Local MSBuild IPC v1 · NotRun

HB `dd098dbfb42a4f5a7856999433f9834e7ce163e1` с финальными локальными CscCaptureHost, LocalCompilerHost и LocalMsBuildCompiler. H/HP Release net11.0 SDK 11.0.101 без RID/legacy fixtures, exact DLL pins в handoff. На доверенном Windows project/TFM/RID/configuration с Csc, AppContainer и раздельными TEMP, response/generated/capture roots подтвердить связку MSBuild PID/creation → probe PID/creation/live Job → тот же selected SDK csc. Проверить чужой процесс того же пользователя, подмену probe, повторный запрос, разрыв до и после compiler result, отмену/expiry и неподтверждённое завершение дерева. Проверить исходный response до 2 МиБ, лишние direct argv, вложенный response, изменение bytes, свежий generated root, empty receipt и failed compile без receipt. Сравнить ordered source/reference/analyzer и SDK closure отдельными H2/H3 входами, включая повтор unchanged Actual8080. Live ExpectedContext и CAS требуются до writer, ни одна ошибка не выдаёт claim. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification policy by attempt · NotRun

UIv2 Release x64 win-x64. Send explicit Standard/ExtendedLocal without capability and StrictIndependent without provider. After closing Import, open Verification for the same workspace. Match attempt UUID and original revision with the refusal; check requested mode/profile, applied None, compilation/qualification NotRun, and the missing prerequisites. A repeat refusal should replace the displayed latest attempt and show its own UUID. Switch workspace/root or cancel/supersede the chooser before delivery; do not attach the refusal to the new workspace. Reopen an older publication and inspect Unknown for unconfirmed policy/outcomes, including a publication with merely captured applied-run bytes. Check that the ordinary Verification report and traceability views remain available. NotRun.

### H2/H3 · Local ordered Csc inputs и private import log · NotRun

H/HP Release net11.0, SDK 11.0.101 без RID/legacy fixtures. На той же Local lease включить private import log для trusted project. Сверить scope, embedded import graph и exact response с упорядоченными source/reference/analyzer inputs, bytes (включая encoding), SHA, generated inventory и ref pack. Проверить unsupported options, alias, дубли, replacement/cancellation, missing/oversize log и mismatch snapshot/symbol. Допуск exact/reuse закрыт до полного сравнения. Проверить, что log не входит в workspace publishing. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification local durable history · NotRun

Record two explicit refused attempts from an admitted workspace, restart Studio, reopen exact project ID and local publication path, and compare UUID/revision/mode/profile/outcomes/reason for each entry. Repeat with a different workspace, concurrent append, a failed write, malformed/oversize entry, stale read after navigation, and orphan temporary file. The old entries remain immutable. A preflight refusal has no implementation or evidence reference. Positive Host execution, implementation-bound evidence navigation and independent verdict history require a separate exact admitted record. UI, Native/Race and tests NotRun.

### QualificationTrustPlan 01 · authenticated scalar publication history · NotRun

Use the scalar import route with live publication claim. Match the Verification history UUID to the authenticated Host claim and the HWIR/RTL ID and SHA-256 to the accepted manifest. Reopen that publication and open the two exact artifacts from history. With a different manifest or stale workspace, leave links unavailable. Preserve existing v1 refused entries. Old receipts missing the claim UUID leave no successful history row. No applied policy or qualification is inferred from a CandidateOnly publication. UI/Native/Race NotRun.

### H2/H3 · local import replay and ordered snapshot reader · NotRun

На одной Windows Local lease сохранить private binlog и DeclaredInputs; статически сравнить import projection и SDK selection, исходный response SHA и affected root. Проверить raw SHA mismatch, truncation/oversize/decompression limit, неверный project context, перестановку source/reference, replacement bytes, snapshot/symbol mismatch, отказ на generated/project-reference snapshots. Для положительного flat scalar входа ожидается InputsMatched, closure Incomplete и publication NotRun. Exact closure и production admission требуют связи с Host output той же попытки. C/HG Release net11.0 SDK 11.0.101 без RID/bridge flags. Native/Race NotRun.

### QualificationTrustPlan 01 · provider references in local Settings · NotRun

Open nested settings v1 and migrate with empty provider references. Save nested v2, change evidence profile and reopen, compare every ID; Cancel discards and Reset clears references. Verify refusal for paths, endpoint URLs, duplicates, unknown members and overlong IDs, and preservation of later versions. Compare unset references with present but unresolved references in readiness. Workspace import cannot set these IDs; configured IDs cannot activate strict or grant authority. Verify protected resolution after Host/deployment configuration is supplied.

### H2/H3 · Local attempt envelope join · NotRun

Одна Local Windows attempt, Core 1904b25ecfa66e7aae663a3965b7d3a83899f65f и HB a6d356085bf8f62153d5804f9fc2584c02b53d5d с локальными изменениями из handoff. Запустить HG projection с binlog pin Host Completion, затем EncodeObservation с projection SHA и exact flat scalar logical paths, передать Core CLI с отдельно закреплённым SHA envelope. Ожидается InputsMatched/Incomplete для той же попытки. Отдельно заменить projection другой попыткой, raw binlog pin/length, project root, SDK/TFM/configuration, snapshot/symbol или переставить declared inputs. Проверить отказ на RID, неподдерживаемые analyzer inputs и duplicate/oversized JSON. Writer/CAS не вызываются. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification history cursor · NotRun

Record more than 64 refused or authenticated attempts, including equal observation ticks with distinct UUIDs. Navigate older pages and return to latest. Check no missing or duplicate rows across page boundaries and append a new attempt while on an older page. Change workspace during a read and verify no stale history is shown. Evidence opening retains same manifest and artifact SHA requirements.

### QualificationTrustPlan 01 · Verification scalar provenance · NotRun

Admit a scalar publication with a confirmed claim and approved producer image/source pins. Match one history v3 row against the original claim, admitted root, request, snapshot, producer pins and raw receipt digest. Verify both exact artifact links and refusal of a link that instead targets another root in the same manifest. Reopen older v1/v2 history and verify browsing remains available. No applied policy or verdict should be derived from this provenance. NotRun.

### H2/H3 · Host → HG → Core, embedded imports · NotRun

Windows Host-owned scope, pinned HG/Core/dotnet and dependencies, production flat snapshot with exact SymbolDigest и private AppContainer roots. Выполнить один RunAndVerifyAsync и сверить IDs, raw binlog pin, positive import paths и SHA raw embedded bytes, response, ordered input bytes и Core projection. Проверить отмену/expiry между детьми, failed child/drain, archive duplicate/missing/oversize и чужой projection. При отсутствии resolver/runtime, assets/lock или final Analyzer lineage exact closure/reuse остаются закрыты. SDK 11.0.101 Release net11.0, H/HP/HG/C без RID. Writer/CAS не вызываются. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification journal replay and partial read · NotRun

Deliver the same authenticated scalar claim twice to the same workspace with two observed timestamps, including concurrent Studio windows in one Windows session. Expect one original row and unchanged evidence. A contradictory row for the same attempt is refused. Place one damaged row between valid records, then repeat with all 32 rows of a page damaged. Valid rows stay visible, unavailable count is shown and Older still advances. Confirm no writes during browsing, no links for unreadable rows and no result after workspace retirement. Tests/Native/Race NotRun.

### QualificationTrustPlan 01 · UI-RP-08 · deployment manifest inspection · NotRun

Choose a bounded local JSON object through Qualification & Trust and compare SHA-256 against its raw bytes, including whitespace. Reject repeated members, invalid JSON, a non-object root, over 1 MiB, depth over 32, a linked or unreadable file and content length drift. Switch category, edit draft or close Settings while inspection is pending; no previous completion appears in the new scope. Timeout at 5 s; preserve the saved opaque manifest reference and show approval NotChecked. No signing, trust activation, compile or provider call. UI/Native/Race and tests NotRun.

### QualificationTrustPlan 01 · UI-RP-05/06/07/20 · public certificate preview · NotRun

Choose CA, client, server and no-EKU public DER .cer files and compare the reported SHA-256, UTC validity dates, CA constraints and explicit EKU flags. Refuse PFX/PEM renamed to .cer, concatenated/trailing bytes, inaccessible or linked files, and sizes over 64 KiB. Change draft or navigate while reading and check no stale result. The preview leaves trust/credentials unchanged and reports chain/revocation NotChecked. UI/Native/Race and tests NotRun.

### H2/H3 · Actual8080 final Csc analyzers и restore input pins · NotRun

Путь и проект/assets SHA в записи Actual8080 preflight. Проверить одну новую Local попытку с актуальными runtime/SDK pins и private AppContainer scope; сверить Csc task identity, порядок всех фактических Analyzer items и bytes/SHA тех же /analyzer args, отсутствие события не интерпретировать как пустой список. Отдельно проверить drift assets/lock path, digest, resolver SDK path и MVID совпавшего loaded image, missing asset property и failed task. Historical 10 Analyzer rows используются только для сравнения. Полный resolver/runtime coverage и generator snapshot admission обязательны до end-to-end verdict. H/HP/HG/C SDK 11.0.101 Release net11.0, flags и refs в handoff. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification scheduled candidate history · NotRun

Complete scheduled HWIR-only and scheduled HWIR+RTL import with original authenticated publication claim. Match history v4 UUID, manifest, and implementation SHA to the accepted transition result. Confirm the HWIR-only row links only HWIR and the RTL row links both artifacts. A missing claim, mismatched response or rejected workspace yields no scheduled history entry. Reopen exact admitted files to check evidence links and reject changed implementation/artifact digests. Applied policy and qualification remain Unknown. Tests/UI/Native/Race NotRun.

### QualificationTrustPlan 01 · Verification packed history · NotRun

Import a packed candidate with a live authenticated claim. Match the journal UUID and revision to the original claim, and the HWIR/RTL IDs and digests to the admitted packed catalog. Reopen exact bytes and verify both links; a different catalog, manifest, missing claim or rejected delivery must not supply a link or new history row. Existing v1–v4 entries remain readable. Applied policy and qualification remain Unknown. Tests/UI/Native/Race NotRun.

### QualificationTrustPlan 01 · Verification transition provenance links · NotRun

Admit a scheduled and a packed publication with authenticated claim. Compare the transition-provenance artifact digest in each journal row to the admitted manifest. Reopen exact publication bytes and inspect the provenance link. Verify no link against a stale or different manifest or a mismatched implementation. Replay an old v4/v5 attempt and retain its original row. Tests/Native/Race NotRun.

### QualificationTrustPlan 01 · Verification provenance text preview · NotRun

Open a pinned transition-provenance link from a scheduled/packed attempt. Verify it displays bounded read-only UTF-8 rather than metadata alone, with same ID/SHA/length at read time. Change bytes or revision before read completes; verify the preview refuses or discards the result. Include invalid UTF-8, text above the existing 256 KiB preview limit, and a provenance file with no declared digest. No outcome or trust is inferred from viewing the text. Tests/UI smoke NotRun.

### QualificationTrustPlan 01 · Verification Host response binding · NotRun

Record authenticated scheduled and packed candidates and compare journal request/response SHA-256 with the authenticated claim. Reopen a scheduled publication with matching manifest but a different result binding and check that its history artifact links are unavailable. Replay the same attempt against an older v6/v7 record without Host pins, then against a new record with conflicting pins. The former preserves the original and the latter is refused. Tests NotRun.

### 2026-12-23 H2/H3 Local attempt v2 · NotRun
Core 1904b25ecfa66e7aae663a3965b7d3a83899f65f и HB a365bf100a5ef5a2dbde2140506964b81464cdfd + local edits. DLL SHA и flags в handoff-core-hb за 23 декабря. Windows private AppContainer/Job, SDK 11.0.101, Actual8080 standalone fresh request. Сравнить final 10 vs early 2 Analyzer rows, ordered additional/config/embedded, пустой и отсутствующий receipt, extra/missing generated file, hint/type, подмену project SHA, runtime MVID/SHA, assets/lock без pin, отмену до HG/Core drain. Ожидается отказ при расхождении, неизвестные loads оставляют Incomplete. При совпадении InputsMatched, publication NotRun. Проверить чтение v1 и отказ applied-run. Native/Race NotRun.

### QualificationTrustPlan 01 · Verification backend failure history · NotRun

Trigger a legacy C# HLS backend failure whose bounded diagnostic matches the expected snapshot. Reopen the same admitted workspace and match the original invocation, request and snapshot pins, BackendFailed and qualification NotRun. Partial HWIR appears as a diagnostic digest without an artifact link. Repeat an invocation, then try a ReportedOnly snapshot and a stale import owner. Verify one original row and no entries for the latter cases. UI/Native/Race NotRun.

- 2026-12-23 — Studio UI-RP-22, NotRun (Native/Race). UIv2 Release x64 win-x64. Find older rows by exact attempt UUID and implementation SHA-256, page and clear the filter, and switch workspaces during a search. Expected: only the current workspace and exact identity are displayed. Check publication of admitted rows and NotRun on preflight and backend failures. Mismatched artifact pins prevent opening evidence.

- 2026-12-23 — UI-RP-19/22, NotRun. Reopen Verification and locate saved provider and authority refusals by UUID. Expect distinct missing prerequisites after the live preflight is gone. For an admitted legacy candidate, expect CandidateOnly, Admitted, Unknown qualification and an explicit missing recorded verdict for the selected attempt and implementation.

- 2026-12-23 — UI-RP-22, NotRun. Leave Verification open with an exact UUID/SHA filter, append a matching record from another Studio instance, refresh history, and verify that the filter remains applied. Repeat on an older page and switch workspace during refresh. Expected: current cursor and identity remain in scope and a retired read cannot replace the new workspace's history.

### QA · повтор адресных A2/SEM1/SEM2 selectors · Core f7faac9f37c0f4b2c1ef2e99c589848a5327b18b · 2026-12-23

Полный HEAD перед прогоном: `f7faac9f37c0f4b2c1ef2e99c589848a5327b18b`. Перед прогоном `git status --short`: `M docs/TEST_TODO.md`; иных Core изменений не было.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem1-conditional-helpers` — PASS, exit 0. Повторно проверены conditional helper receivers, for/while, alias/disjoint/grouped RAM, effect placements, итерации 0/1/2/5/10, interpreter/HWIR и replay. Компиляция транзитивных проектов вывела nullable/analyzer/XML warnings.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --packed-helper-alias` — PASS, exit 0; алиасированный helper write/read/write порядок, read-before-write dependency, аргументная evaluation и generated HWIR mapping/refusals.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --ram-straight-projection` — PASS, exit 0. Extracted Project принял 58–1015 operations и отверг 1023/overflow; full-BIR dedicated materializer/pinned replay, malformed verifier, dependency/pool refusals, distinct-pool positive control и `SearchExhausted` прошли. Connected latch fixture имеет 21 checked phase operation и 18 transfers; его 1025 operation / 16385 synthetic-transfer refusals проверены. Ровно 16384 transfers на штатном согласованном producer witness и positive folded route/materializer остаются NotRun; нужен Core Architecture QA witness. Verifier collection 16384/16385 dependence boundary не заменяет Project boundary.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-build --no-restore -- --sem2-historical` — PASS, exit 0 для typed v2 `2304b5c` и typed v3 `df4edbc` historical fixtures с exact synthetic pins. Production snapshot-bound archive с исходными source/metadata pins остаётся EvidenceUnavailable; владелец Core QA/Retention. Full suite NotRun; WinUI не читался, не строился и не запускался.

- 2026-12-23 — UI-RP-12/19/22, NotRun. Compare saved preflight refusal, snapshot-matched backend failure with a partial HWIR digest, and admitted legacy candidate. Verify separate Verification NotRun/NotRun/Unknown, no implementation pin for the first two, and exact manifest SHA-256 for the admitted candidate.

- Studio UI-RP-24, NotRun. Use valid settings with outer schema 3 and a future QualificationTrust schema whose field types differ. Also exercise ambiguous outer Version and a whitespace-free valid v1/v2 legacy file. Expected: future/ambiguous documents stay byte-identical across attempted settings saves, C# HLS refuses, and the supported legacy file remains readable.

### 2026-12-23 H2/H3 fresh Host v1 · Native/Race NotRun
HEAD, flags, DLL pins и scope см. handoff-core-hb DiagnosticSnapshotCreated, попытка 1f958ec1636d4e0dbbe09ee0ce0f2fcf. Живой production diagnostic не является тестовым прогоном. Windows SDK 11.0.101, Actual8080, isolated package root. В очереди — неверный SID, лишний ACL, отказ положительного AccessCheck, unpinned load, подмена assets/response/embedded project или Analyzer, второе Csc, истечение при Core readback, повреждение execution receipt, отмена и разрыв pipe. Ожидать refusal без публикации. При совпадении diagnostic snapshot и GetValue, 81 unresolved import events не дают exact. Отдельно проверить production companion, strict refusal и отсутствие applied-run capability.
H2/H3 2026-12-23 companion binding NotRun. На pins и попытке из handoff проверить stale context, другой declaration span, подмену origin, generator output, другой snapshot, повторное чтение binding и отказ legacy strict. При совпадении ожидается CompanionResolved без права публикации.
H2/H3 Local scalar admission NotRun. Попытка e875a0ddfbf74d9dad4ec01d921e242d и pins в handoff. Проверить invalid intent/context, отмену и deadline до и после Core, отказ на generated output за пределами текущего scope и сохранение CWHLS1017 для legacy. Положительный scope CandidateOnly, publication NotRun.
H2/H3 Local generator evidence v2 NotRun. Pins и окружение в handoff для 70cb7d4fcf6f43eaad065e626db18bc9. Сценарии: NoAnalyzerInputs, ObservedEmpty, ObservedOutputs, legacy v1, отсутствующий receipt, подмена PID/SHA/response/порядка, число Analyzer вне HG, отмена до readback. При несовпадении ожидается отказ, при совпадении пустого состава CandidateOnly и publication NotRun.

- 2026-12-23 — Studio UI-RP-04/11, NotRun. Compare Strict Independent under Prototype and Engineering and Standard under Engineering across Settings readiness, one-off launch preview and the actual CWHLS2010 attempt. Expected respectively InvalidPolicyRequest, PolicyProviderUnavailable and AppliedRunAuthorityUnavailable. No explicit selection reaches the legacy route.

- Studio UI-RP-19/24, NotRun. Reopen legacy C# HLS workspaces with and without a loader-admitted applied-run/v1 envelope. Expect the observed digest and missing independent execution pins only in the first case, and Unknown historical policy/outcomes in both.

- 2026-12-23 — Studio UI-RP-19/22, NotRun. Compare existing journal versions 1 to 8 with copies containing duplicate AttemptId or digest properties, an unknown nested member, or excessive JSON depth. Expected: supported intact rows remain visible, ambiguous rows counted as unavailable, no artifact link or overwrite.
H3 Local Analyzer provenance NotRun. Pins попыток 08d5caee7df74139a567ff1b68783c3c и 9515c58979aa40d6ae7a1eb42d60a9de в handoff. Очередь: duplicate assembly/type с разными SHA, отсутствующая роль, подмена PE/metadata/receipt/hint, bounds. Unresolved attribution сохраняет статус, подмена bytes отклоняется. Runtime coverage не повышается.

- 2026-12-23 — Studio UI-RP-21/22, NotRun. Record a snapshot-matched backend failure with Verification mounted for the same workspace. Expect history to refresh with its existing filter/cursor. Switch workspace before the callback and verify the previous attempt cannot refresh the new workspace.

- 2026-12-23 — Studio UI-RP-07/08/11, NotRun. Preview a deployment manifest and a public DER in either order. Expect both scoped observations next to their controls. Change draft or workspace and verify neither stale preview is rendered. The manifest approval, certificate chain and revocation remain NotChecked.

- Studio UI-RP-06/07/11, NotRun. Preview public DER files before NotBefore, within the declared validity period and after NotAfter. Check UTC observation time and all three states; chain and revocation remain NotChecked and launch readiness stays unavailable.

- Studio UI-RP-08/11, NotRun. Supersede an in-flight manifest preview with a certificate preview and reverse the order. The superseded callback must not publish a result or leave a permanent reading status.

- Studio UI-RP-21/22, NotRun. Reappend one refusal under the same attempt and revision, then under a different revision. Retry with multiple files for the exact UUID. Expect idempotency only for a single equivalent record, conflict otherwise, and no existing bytes changed.

- Studio UI-RP-19/22, NotRun. Record a snapshot-matched CWHLS2018 with a reported checkpoint SHA, reopen and find it by invocation UUID. Expect v9 diagnostic SHA only, no protected artifact link or implementation pin. Confirm v8 remains readable and replay preserves its bytes.

### QA · SEM1 Roslyn memory SSA cancellation · Core 033d9f7d5963d3c6d3874cb74cadd32f5f085ea8 · 2026-12-23

В `tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/RoslynMemoryAccessAnalysisChecks.cs` добавлен pinned source binding для штатного `AnalyzeMemorySsa` с уже отменённым token. Ожидается и получен `OperationCanceledException`. Существующая проверка отдельно отменяет `HwMemoryRegionAnalyzerV1.AnalyzeControlFlow` в fixed-point loop через управляемую enumerating collection.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --memory-access-analysis` — PASS, exit 0. Selector также подтвердил 512 effects, 513 refusal и CFG/SSA boundaries. Транзитивная сборка вывела nullable/analyzer/XML warnings. Проверена linked project reference; полный package NotRun. Это подтверждает pre-cancelled вход и внутреннюю fixed-point cancellation, но не задержанную отмену во время Roslyn CFG/SSA построения. Остаток SEM1 full effect matrix/G5 и packed-state runtime interpreter consumer остаётся NotRun/EvidenceUnavailable.
H3 Local EventPipe NotRun. Точный SDK/DLL и попытка 4c261f51e6b842d3ab38b4be468cb216 в handoff. Очередь: подмена PID/raw/projection, превышение размеров, потеря событий, multi-context load, неизвестный requester, отсутствие либо парность callbacks, отмена до projection drain. При отсутствии callback статус Unavailable, старое чтение сохранено.
H3 Local CompilerReported NotRun. Pins попытки d8fe894392834eb2898850a5eaecc773 в handoff. Сценарии — несовпадающий PID, другой report SHA/assembly identity, две строки типа, неполный отчёт, иная локаль, foreign output, отмена. Ожидается отказ при несоответствии обязательных pins и Unavailable при недостаточности дополнительного наблюдения, без публикации.

- 2026-12-23 H3 Local nonempty scalar v2 — NotRun, Native/Race NotRun. Windows LPAC SDK 11.0.101 Release net11.0, pins из handoff 8da3d4f6-2874-469e-ab98-63a0a79ae3f1. Actual8080 + GeneratedRegex/GetValue ожидает CandidateOnly, Incomplete, publication NotRun. Подмена output SHA, чужая попытка, дубликат пути, пропуск timing row, потеря событий или отзыв lease должны исключить admission. Изменение analyzer inputs должно менять digest.

- P2/U3 draft 1 Local Host binding — NotRun. Проверить один invocation/attempt/request/snapshot и исходный claim от запуска до CAS и Studio admission. Cancel/expiry после последнего чтения, stale predecessor, concurrent writer, повторная доставка и CommitUnknown должны сохранять last-good и исключать второй CAS. Все шесть raw pins и workspace manifest должны совпасть с independently supplied live ExpectedContext. Capture success и прошлый scalar-stage не выдают CommitConfirmed. Текущий live маршрут Blocked, см. handoff 2026-12-23 P2/U3 Local Host binding review.

- P2/U3 LocalPublicationScope v1 — NotRun, Native/Race NotRun. Opt-in RunForPublicationAsync, H Release net11.0 no RID/flags SDK 11.0.101. Проверить handle только внутри Host callback, Dispose/expiry/cancellation, хранение ссылки после callback, две попытки с одинаковым claim, stale predecessor между capture и callback и во время callback. Подмена snapshot/result origin, intent, projection, execution/context pins должна исключать retention. Различать source и semantic SymbolDigest. Writer/ExpectedContext/CAS не включены, durable retention/recovery не реализованы. Pins и сборка в handoff Core/HB Local publication scope v1.
P2/U3 PersistRetained Local v1 NotRun — cancellation/expiry during writes, process interruption before/after directory promotion, duplicate attempt, tampered raw bytes, concurrent retention writer, workspace ledger writer outside retention lock. No workspace CAS or recovery authority claimed.
P2/U3 shared workspace CAS lock Local gate NotRun. Cancellation/expiry during lock wait, claim/origin mismatch, stale ledger generation, concurrent ProjectPin writer, change immediately after validation returns. Validation must not be reusable as authority for later CAS. Writer remains off.
P2/U3 CommitCore guard NotRun — cancellation/expiry after Prepared write and before authority advance; verify no confirmed commit and no retained lease delivery. Local scope callback wiring pending.
Local store admission NotRun. Capacity, duplicate attempt, expiry before authority advance, cancellation after prepared, corrupted input, GC, restart, original predecessor conflict. Active lease cleanup/recovery and full closure persistence pending.
Local lease lifecycle NotRun — cancellation/expiry before Dispose, duplicate disposal, mismatching LeaseId, absent active lease after GC, cleanup failure/CommitUnknown. Ensure revoked in-process handle cannot authorize commit even if durable cleanup fails.

- Studio UI-RP-22, NotRun. Add a malformed-length JSON filename to a local history directory, search by UUID and page through records. Expect the unavailable count to include the malformed file without displaying its content.
Local readback NotRun — expired/removed/mismatched lease, corruption, oversized blob, cancellation during final read, foreign attempt. Read bytes must not renew Host scope or authorize CAS.

- Studio UI-RP-22, NotRun. Rename a valid journal file to another canonical-length attempt filename, then search the original UUID. Expect unavailable count, no result under either identity, and cancellation on workspace change during scan.

- Studio UI-RP-22, NotRun. Search an attempt with multiple pages and a renamed mismatched journal file newer than the cursor. Expect the unavailable count on both pages and unchanged pagination.
Local admission CommitUnknown NotRun. Ensure exact original proposal readback, preserved origin metadata, no second CAS on retry, expiration during readback refuses lease delivery.
P2/U3 pending cleanup identity NotRun — revoke before/after registration, admission commit success followed by expiry before delivery, Dispose concurrent with admission. Cleanup identity must never grant capture read authority; CommitUnknown must not authorize second admission.
LocalAdmissionContext NotRun — concurrent ledger change between initial preflight and locked read must refuse, expiry after last byte must refuse, returned context observation must not authorize later CAS.
ResolvedLocalPolicy NotRun — unknown enum/version, malformed/duplicate provider and observation IDs, Prototype strict rejection, unavailable required providers, immutable request after resolve, empty observation set with honest completeness. Host constraints and digest integration pending.
Resolved policy encoding NotRun — canonical bytes/digest stable, ordered observations/providers, boundary65536, no Applied grant on successful resolution, SDK/CLI duplicate and unknown request refusals unchanged.
P2/U3 Local binding v1 NotRun — HB 4ef0c76 + adapter local edit, HP Release net11.0 pins in 2026-12-23 handoff. Replace active ID, expiry, snapshot, claim or ledger generation before advance, cancel after Prepare, expire during read. Expect refusal, no replacement of last-good, no project publication. Reconcile uncertain advance only by original lease and attempt.
P2/U3 Host execution pins v1 NotRun — 2026-12-23 HP/H Release net11.0 handoff. Change separately supplied tools or SID, reorder runtime pins or substitute execution after capture. Expect refusal before admission. Expire callback before context read. Expect no publication.
P2/U3 Host containment observation NotRun — same HP Release net11.0 as 2026-12-23 handoff. Refuse on token mismatch, live descendants or revoked context. No admission receipt or project publication on refusal.
P2/U3 Core containment verifier NotRun — C Release net11.0 no bridge flags, 2026-12-23 handoff. Present isolation with different SID, false token or either undrained job refuses before compilation. Historical omitted observation retains existing snapshot behavior.
P2/U3 admission reconciliation NotRun — HB H Release net11.0 as 2026-12-23 handoff. Lost acknowledgement for owned lease advance must accept exact recovered live lease only. Wrong head, expiry, cancellation and different predecessor retention must refuse without a second CAS.
P2/U3 internal Local bundle v2 NotRun — reuse an earlier lease/bundle after revocation, swap attempt/claim or deadline, confirm refusal under workspace lock. HP Release net11.0 pins in handoff.
P2/U3 atomic admission observation NotRun — concurrent admission/read/dispose under HP/H Release net11.0. Reader sees no admission or one complete lease and admitted revision pair; revoked scope refuses.
P2/U3 verification-only Local context read NotRun — H/HP Release net11.0. Blob substitution, cancellation during hashing, expiry and changed ledger refuse context. Successful explicit read preserves exact bytes.
P2/U3 pinned retention intent NotRun — HP/H Release net11.0. Substitute projectId or claimId on the separately supplied Host arguments and expect refusal before MSBuild and Local admission.
P2/U3 predecessor binding NotRun — change ledger once between intent freeze and scope creation, once between compile and admission; expect pre-MSBuild and under-lock refusal respectively.
P2/U3 candidate binding NotRun — replace invocation, attempt or capture envelope SHA in scalar result; expect refusal before Local admission.
P2/U3 scope deadline NotRun — UTC jumps past original persisted deadline while monotonic budget remains, or caller cancels in final binding check. Expect no acceptance of expired scope or canceled admission.
P2/U3 admission and disposal ordering NotRun — dispose wins scope gate before commit and refuses admission, or admission wins and cleanup releases the exact durable lease. Exercise cancellation and uncertain advance. No project publication.
P2/U3 exact admission ticket NotRun — concurrent read, revocation and uncertain advance. Lease ID, revision and capture SHA must all come from one confirmed store admission.
P2/U3 candidate policy verification: production-positive policy-pinned scalar readback is recorded in handoff entry for attempt `f5e89d83-1b70-46f4-b7b2-51ac0f2e4855`; missing/mismatched digest and policy/no-policy symmetry remain NotRun. Replaying connected negatives is Blocked in this worktree: approved HB SDK source/artifact, `BridgeCaptureAssembly` absolute path + SHA and matching policy/workspace inputs are absent. Owner: Core/HB production QA.
P2/U3 no-policy candidate binding NotRun — feed a policy-bearing candidate into a no-policy attempt. Expect refusal. Omitted or null digest retains no-policy diagnostic compatibility.
P2/U3 cleanup error ordering NotRun — original CAS uncertainty and lease cleanup failure must preserve original proposed identity and close held file handles; standalone cleanup failure fails the command.
P2/U3 HP LocalAdmissionUnknown NotRun — inject unreconciled original admission advance and verify stderr identity, exit 2 and no automatic CAS retry. Cleanup uncertainty without original admission tags stays generic.
P2/U3 guarded machine advance NotRun — fail head install or ledger promotion after guard; expect LocalAdmissionUnknown original attempt, bundle and proposed head, null generation. Before-advance refusal discards owned proposal and retains original failure.
P2/U3 machine exact readback NotRun — fail promotion after machine head install, confirm exact recovered attempt and lease. Predecessor or foreign head must leave LocalAdmissionUnknown. No maintenance advance or second CAS.
P2/U3 duplicate candidate fields NotRun — duplicate invocationId, manifestSha256 or verifiedPolicySha256 in retained Core document. Refuse before Local admission even when the last value matches. Connected check waits for the approved retained input package from Core/HB QA; do not substitute a synthetic consumer fixture.
P2/U3 HP output ordering NotRun — post-callback stale revision, cancellation or lease cleanup failure must suppress LocalRetained stdout; ordinary success preserves existing diagnostic fields.
P2/U3 invocation binding NotRun — change scope invocation after freezing intent, expect refusal before MSBuild and retention.
P2/U3 scope generation and timeout NotRun — change separately supplied scope generation or timeout ticks after intent freeze; refuse before MSBuild and Local admission.
P2/U3 scope root NotRun — replace root with a different valid ancestor while preserving file pins. Expect refusal before MSBuild and Local admission.
R1/R2 GC no-op NotRun — collect with all captures pinned by live leases or last-good and verify unchanged ledger revision; collect released capture and verify write/readback then unlink. Unconfirmed advance must defer deletion.
R1/R2 stage-only GC NotRun — no orphan capture files, retired stage present. Verify head immediately before unlink; changed head refuses and cancellation stops remaining deletions.
R1/R2 GC cancellation NotRun — cancel after ledger preparation and before authority advance. Verify owned preparation cleanup, unchanged authoritative head and preserved blobs.
R1/R2 GC prepared guard NotRun — leave an unresolved preparation referencing an otherwise unpinned blob or stage. Collection must defer before deleting files or committing a replacement ledger.
R1/R2 GC prepared guard ordering NotRun — combine unresolved prepared ledger with expired lease. Collection must defer before expiry advance or any unlink.
P2/U3 unresolved preparation NotRun — leave unmatched prepared ledger, then enter AdmitLocal; expect refusal without replacing preparation or issuing a new lease.
P2/U3 unresolved preparation on cleanup NotRun — unresolved admission and another expired lease; Dispose preserves preparation and original uncertainty, without a new ledger advance.
P2/U3 admission verification without maintenance NotRun — expire unrelated lease before live context read; verify ledger unchanged. Expire exact lease and verify refusal. Pending publication must not be finalized by the read.
P2/U3 Local predecessor read NotRun — expired unrelated lease does not advance ledger during intent freeze or scope construction; pending publication refuses.
P2/U3 admission without maintenance NotRun — unrelated lease expires during the Host attempt; no expiry advance from AdmitLocal, exact predecessor retained. At capacity refuse until maintenance; own expired lease refuses.
P2/U3 exact cleanup scope NotRun — dispose Local scope with unrelated expired lease; unrelated row remains, own exact lease removed, no separate expiry advance.
P2/U3 final head check NotRun — authority advances during long capture read. Context and bytes both refuse stale admission under the lock.

### QA · продолжение A2 / SEM1 / SEM2 / U3 / A3 · Core `90c71b10391f9419e2a822a8dad58b6a28bd90f4`

Рабочая матрица:

| ID | Открытый критерий | Существующее/добавленное покрытие | Результат / следующий вход |
|---|---|---|---|
| A2 | Валидные 16384 связанные Project transfer rows; `ProfileLimitRefused`; folded mapping/materializer/replay | Extracted CFG/SSA/allocation Project проходит до 1015 operations; 1023 отказ; Project 1025 operations и 16385 synthetic transfers отказывает; verifier 16384/16385 dependence, `SearchExhausted`, full-BIR materializer и certificate/HWIR retained replay проходят | Частично PASS. Точный valid-16384 producer witness и положительный folded mapping/replay — NotRun; нужен Core Architecture producer fixture/owner. Synthetic overflow refusal не закрывает валидную границу |
| SEM1 | Helper loops, alias и порядок эффектов interpreter ↔ HWIR; полный G5/effect matrix | Existing for/while × helper alias × RAM alias/disjoint/grouped × before/none/after matrix, расширена до `byte.MaxValue`; packed helper alias assertions и Roslyn memory SSA cancellation | Доступные селекторы PASS. Полная effect matrix/G5 и packed-state runtime interpreter consumer — NotRun/EvidenceUnavailable; нужен поддерживаемый consumer boundary, Core Frontend/Semantics |
| SEM2 | Exact retained archive replay с authentic production source/metadata pins | Historical typed v2 `sem2-2304b5c` и v3 `sem2-df4edbc`; replay, source identity substitution и BIR-byte mutation refusal | PASS для исторических fixtures с synthetic inputs и точными pins; production snapshot-bound archive — EvidenceUnavailable, Core QA/Retention должен предоставить archive/source/metadata package |
| U3 | Exact reconciliation, one-shot claim/CAS lifecycle, controlled races и pinned open | Текущие Core checks покрывают synthetic frame/CommitUnknown identity, не live reconciliation seam | Blocked: нужны approved SDK/DLL+SHA, HB authority/runtime pins, live ExpectedContext и Studio UIv2 save seam; владельцы Core/HB + Studio Host/UIv2 |
| A3 | Exact channel node/port tuple binding и consumer handoff на production witness | Synthetic pinned positive tuple и новая перестановка channel node IDs при сохранённых портах, bounds/schema/cancel refusals | Synthetic producer consumer-boundary test PASS; production channel-bearing HWIR/BIR/snapshot и independently pinned intent — NotRun, Core producer + Studio consumer |

Фактические адресные команды на этом HEAD:

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --ram-straight-projection` — PASS, exit 0. Extracted Project 58–1015 operations / 18–24 transfers; отказ 1023/overflow, full-BIR materializer и pinned certificate/HWIR replay, malformed verifier, limits, backing-pool refusals и `SearchExhausted` прошли. Точный valid-16384 Project inventory и положительная folded path не доказаны. Отдельная временная попытка размножить extracted transfers в overlay завершилась отказом Project на нарушенной header SSA связи; overlay удалён и результат не засчитывается.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem1-conditional-helpers` — PASS, exit 0; full доступная helper/alias/effect matrix, interpreter/HWIR, stalls, reset/replay, включая count 255. Транзитивные nullable/analyzer/XML warnings.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --packed-helper-alias` — PASS, exit 0.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --memory-access-analysis` — PASS, exit 0; 512 effects / 513 refusal, loop phi/dependence, fixed-point cancellation и pre-cancelled Roslyn entry. Delayed cancellation внутри построения CFG/SSA не доказывается.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical` — PASS, exit 0 для v2/v3 historical fixtures, включая новые pin/BIR substitution refusals. Production archive остаётся EvidenceUnavailable.

`dotnet run --project tests/CircuitWeave.Visualization.Smoke/CircuitWeave.Visualization.Smoke.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --channel-intent` — PASS, exit 0. Проверены synthetic pinned positive tuple и refusal при переносе допустимых по отдельности port tuples на другие node IDs, плюс прежняя refusal matrix. Production witness отсутствует.

Перед запуском PublicFrontend транзитивный ProjectReference closure проверен: перечисленные Core проекты не включают `CircuitWeave.Studio.WinUI`. Полный suite не запускался. Субагенты: SEM1 владел `Sem1ConditionalHelperChecks.cs`; SEM2 — `HistoricalRamBirChecks.cs`; A3 — `ChannelIntentCoreChecks.cs`; U3 провёл read-only audit без правок. Shared `Program.cs`, общие fixtures и оба журнала редактировал только основной исполнитель. Параллельная правка CLI `src/CircuitWeave.Cli/CSharpHlsLocalRequestFactory.cs` сохранена.

### QA · проверка готовности отложенного P2 policy-pin маршрута · Core `90c71b10391f9419e2a822a8dad58b6a28bd90f4`

Сверены `CircuitWeave.Cli.csproj`, текущая параллельная правка `CSharpHlsLocalRequestFactory.cs` и handoff записи P2 policy pin. Handoff уже содержит ограниченное production-положительное наблюдение: реальный policy-pinned Local route достиг `LocalRetained`, а `verifiedPolicySha256` в scalar-stage совпал с frozen Host intent и admission SHA (попытка `f5e89d83-1b70-46f4-b7b2-51ac0f2e4855`, policy SHA `790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4`). Это не закрывает ошибки mismatch и symmetry, CAS или Studio publication.

Повторить текущий end-to-end маршрут по утверждённым входам в этом worktree нельзя: HB source/deployment root отсутствует (`C:\Users\Yuriy\Desktop\HybridCPU_Compilers`, `HybridCPU-Compilers`, `HybridCPU-main` не найдены), нет provisioned `BridgeCaptureAssembly`/SHA и нет переданного isolated workspace/raw policy package. Защищённые флаги без этих pins не включались; Restore/build/run не выполнялись. Не добавлялись локальные synthetic consumer checks. Следующий владелец — Core/HB production QA: предоставить точный absolute SDK path + SHA, согласованные C/H/HP revisions/build flags и policy/workspace input package. После этого остаются обязательны: mismatch digest refusal до admission, policy-bearing result на no-policy scope refusal, missing/duplicate retained fields, lifecycle/race и подтверждённый Studio ExpectedContext/CAS.
P2/U3 Local readback floor NotRun — missing enrolled head or mismatched recovery floor after bundle verification refuses context and bytes.
P2/U3 unenrolled remote NotRun — configured authority returns absent head; Local preflight and mutations refuse without enrolling or promoting a machine-only revision.
P2/U3 fresh intent bounds NotRun — oversized intent, duplicate scope/claim fields, cancellation during held-handle read. Expect refusal before MSBuild.
R1/R2 Local quota diagnostics NotRun — exhaust each limit independently and verify refusal before consuming attempt or installing capture.
R1/R2 encoded budget NotRun — raw total fits but Base64 exceeds bundle limit; reject before reading crossing document. JSON metadata overflow remains final refusal.
P2/U3 Local staging cancellation NotRun — revoke or cancel during a large retained document read; next chunk refuses before workspace lease mutation.
P2/U3 exact bytes cancellation NotRun — revoke or cancel during ReadAdmittedCapture after the initial SHA verification; no partial bytes returned.
P2/U3 returned bytes integrity NotRun — require exact original bundle bytes on successful copy, and refusal if the bytes read differ from admission SHA.
P2/U3 prepared guard on reads NotRun — leave an unmatched preparation and request Local predecessor or context; refuse without maintenance or replacing the proposal.
P2/U3 predecessor diagnostic projection NotRun — require exact original predecessor digest/generation with no retention payload in LocalAdmissionUnknown.
P2/U3 callback entry NotRun — advance ledger after store admission but before callback guard, expect refusal and no callback. Advance during callback, expect final refusal and exact lease cleanup.
P2/U3 admission staging guard NotRun — revoke while authority Load or quota check is running; no capture blob installation or consumed attempt.
P2/U3 bundle install guard NotRun — revoke scope after pending bundle flush but before install. No new capture path or lease; pending file handled by existing orphan recovery.
P2/U3 post-flush refusal cleanup NotRun — revoke after flush, confirm original refusal and owned temporary file removal. Cleanup fault must preserve original error.
P2/U3 guarded external advance NotRun — change external head or cancel before final guard. Expect pre-advance refusal, owned preparation cleanup and no authority advance.
P2/U3 prepared write cancellation NotRun — cancel during write or revoke after flush. No new authority head. Existing orphan handling covers interrupted temporary write.
P2/U3 Local candidate HWIR bytes NotRun — replace or remove pinned scalar-stage.json.hwir.json, expect refusal before admission. Preserve historical result without an artifact pin. Verify exact stored artifact bytes and independent domain HWIR digest.
P2/U3 retained companion NotRun — missing or changed sidecar with retainedCompanion marker refuses before admission. Historical results without marker remain retention compatible. Check 17-document ceiling and unchanged total byte cap.
P2/U3 retained validator digest NotRun — missing accepted domain validation refuses Core candidate output, malformed supplied digest refuses retention, archived diagnostic candidate without digest remains readable.
P2/U3 staged design index NotRun — missing or changed sidecar with pin refuses admission. Verify staged root/design artifact, companion, snapshot and validator linkage. No outer workspace manifest or UI publish from staged index alone.
P2/U3 semantic profile pin NotRun — mismatched or oversized candidate semanticProfile refuses before admission. Omitted field remains historical diagnostic-compatible.
P2/U3 staged index semantics NotRun — valid artifact SHA with inconsistent root, snapshot, companion, HWIR, symbol or validator binding must refuse before store admission.
P2/U3 staged validator diagnostics NotRun — preserve bounded warnings and truncation in the Local index, verify index digest in live admission, publication remains NotRun.
P2/U3 draft 1 staged encoder NotRun — match closed fields and raw SHA digests against Studio reader with separately trusted confirmed commit; reject missing/duplicate/undeclared or failed mandatory checks, expired session and invalid digests; preserve Incomplete for optional observation failure.
P2/U3 frozen draft 1 session NotRun — preserve exact session and policy bytes across execution, link execution to original session SHA, reject expired or canceled session during staging.
P2/U3 execution facts binding NotRun — reuse valid check outcomes and pins from a different session, invocation, attempt, request, snapshot or runtime. Staging refuses each mismatch before encoding.
P2/U3 live design artifact pins NotRun — successful admission yields exact raw HWIR, companion and design-index pins. Diagnostic captures without sidecars have null pins. Index with missing subject sidecar refuses.
P2/U3 trusted producer provenance intake NotRun — require exact approved source/image pair from independent caller pin, refuse mismatched image, malformed, duplicate or unpinned data before MSBuild. Existing diagnostic route without pin remains retention-only.
P2/U3 workspace snapshot preparation NotRun — same inputs produce identical legacy manifest and snapshot digest after extraction, no workspace touched during preparation, existing publisher CAS/recovery unchanged.
P2/U3 workspace proposal API NotRun — require exact byte parity with successful publisher manifest and snapshot for identical validated input. Verify immutable proposal and cancellation, and absence of workspace writes during preparation.
P2/U3 staged draft 1 workspace package NotRun — require five exact artifact pins and design-set digest in the proposal, no commit entry. Refuse predecessor mismatch, duplicate applied-run supplement or unindexed design set. No workspace I/O.
P2/U3 staged HWIR subject NotRun — refuse a validly hashed index naming a different snapshot, validator or indexed root HWIR. Retain exact matching proposal bytes and no pointer mutation.
P2/U3 Local design proposal NotRun — preserve candidate on optional proposal refusal, confirm manifest exact pins and publication NotRun. Never accept preview as applied-run manifest or project CAS receipt.
P2/U3 content-addressed staging API NotRun — stage a proposal under the publisher lock, verify exact immutable snapshot, reuse only on exact bytes, fail on damage or symlink, keep previous stable project pointer byte-for-byte unchanged.
P2/U3 retained diagnostic proposal NotRun — missing or mismatched pinned manifest refuses admission, absent/null field remains compatible. Diagnostic proposal confers no project commit.
P2/U3 one-shot Host decision NotRun — duplicate authorization, refusal, cancellation or ledger change while awaiting answer must prevent authorized proposal delivery. Exact admitted identity and both manifest pins survive successful decision.
P2/U3 claim callback binding NotRun — diagnostic retention scope has no authorization source, trusted Host scope calls only its original decision callback for the exact staged pins, revocation during callback prevents delivery.
P2/U3 locked decision validation NotRun — copied decision with identical fields, expired lease or advanced ledger refuses. Genuine decision remains bound to its two original manifest pins.
P2/U3 linked authorization lifetime NotRun — callback using caller token None observes issuing Host cancellation and no decision is delivered. A callback returning true after expiry must still fail validation.
P2/U3 decision authority readback NotRun — change external or machine head after initial ledger load, expect refusal before decision delivery. Expire during head read and verify final lease check refuses.

P2/U3 Local CAS and exact Host decision NotRun — with original invocation, attempt, claim, predecessor and lease, race cancellation or expiry immediately before retention ledger advance under AuthorityLock and verify last-good project pin. Mutate the caller's manifest buffers after authorization starts and verify immutable bytes and SHA. Cover size limits, capture damage during callback, head changes, duplicate delivery, and unavailable diagnostic callback. Project CAS and live Studio ExpectedContext remain gated.

P2/U3 approval visibility NotRun — let trusted callback retain the candidate reference and try validation before its return, during locked capture/head verification, after success, and while racing scope disposal. Only confirmed live decision passes validation. Cancellation or deadline before recording must leave no approved reference.

P2/U3 Local lease namespace NotRun — legacy SDK lifecycle and publication methods refuse reserved Local run identities, preserve last-good and the active Host lease, and avoid additional ledger advances. Host can read and release its existing Local lease using the prior durable key. Ordinary, protected and resumed standard run IDs retain their existing key encoding.

P2/U3 Local producer provenance CLI NotRun — pass an independently approved Core image/source pair via the two provenance flags, compare the pinned retained provenance and HostExecution fields. Incomplete groups, duplicates, relative paths and malformed SHA refuse before opening the workspace key. Wrong approved-image link refuses before MSBuild; established policy-only invocation remains compatible.

P2/U3 pre-authorization manifest binding NotRun — require exact draft 1 document pins and retained indexed design-set under the original project ID. Refuse a validly formed substituted workspace manifest, wrong retained policy or design digest, duplicate artifact IDs/JSON properties, missing draft rows, trailing bytes, lengths outside bounds and expiry during matching. A successful precommit match permits the trusted callback and issues no commit acknowledgment.

P2/U3 complete staged authorization NotRun — replace one document with a rehashed document from another attempt, or mutate the caller buffers while the Host decides. Verify exact immutable bytes and lengths across all five artifact rows; refuse mismatched live invocation, snapshot, semantic profile, approved producer source, deadline or execution links. A complete staged bundle leaves publication PendingCommit until the separate Host-confirmed CAS.

P2/U3 Local admission reconciliation NotRun — lose the exact ledger advance acknowledgment and compare the retained typed attempt/claim/lease/predecessor. Scope disposal must preserve the proposed ledger, and historical readback under lock must accept only the original authenticated SHA and generation with intact capture. Reject foreign workspace, newer latest, expired lease reuse, substituted capture and any successor advance. Successful Local retention continues normal cleanup.

P2/U3 Local recovery-only opener NotRun — close the original engine after an uncertain admission and keep the original pending exception. Reopen using the trusted workspace key and capacities. Exact proposed bytes can be confirmed under the same machine lock before maintenance. Refuse a different workspace or latest revision without enrollment, lease expiry write, orphan deletion or new publication.

P2/U3 restart Local recovery pin NotRun — persist the original Host pin, restart and confirm the same authenticated proposed head through the recovery-only opener. Reject wrong workspace anchor/slot, later generation, edited claim or intent, predecessor or lease, and damaged capture. Historical receipt must never authorize new work. No project CAS is performed.

H1/P2 MSBuild host image NotRun — mismatched QueryFullProcessImageName prevents resume and drains the attached Job. Core reader rejects wrong executable path/digest, extra fields and invalid bounds against the pinned intent. Historical capture without msBuildHostImage remains readable and supplies no image observation.

H1/P2 ordered runtime observation NotRun — remove or reorder a binlog load; substitute load context, MVID, hash, byte length or version; mix observations from two attempts; verify Core refuses inconsistent projection and counts. Historical rows without observation remain readable. Matched reported subset retains Incomplete closure.

P2 Local compilation trace NotRun — omit either invocation or stages, reorder or duplicate rows, claim a legacy stage was completed, or pair a scalar-stage with a different attempt. HB rejects inconsistent evidence under the original scope. Historical paired absence remains readable. Source admission and HWIR validation stage observations do not populate unrelated required policy checks.

P2/X1 Local isolation observation NotRun — corrupt or substitute observation bytes, process identities, MSBuild host pin, deadline or scope from a different attempt. Verify Core and live claim refuse mismatched pins and do not accept a missing expected receipt. Historical records without receipt retain their old diagnostic route. Expiry before CAS still refuses publication.

P2/H1 runtime inventory artifact NotRun — replace the inventory with internally consistent bytes from another attempt, corrupt bytes, add a field, alter MSBuild/compiler pins or claim closure Complete. Reader and claim must refuse mismatched live pins. Historical missing runtime artifact remains diagnostic and does not qualify for the gated claim.

P2 draft 1 precommit assessment NotRun — omit, duplicate or introduce a check ID, fail a mandatory check, change requested/applied selection, misreport optional evidence, claim independent qualification or alter the frozen policy bytes. Refuse before trusted callback. Optional NotRun with reason and complete mandatory facts yields Incomplete, pending real CAS.

U3 gated Local project CAS NotRun — staged verified manifest pair, original confirmed decision, active matching lease, exact prior Local pointer and authority revision. Attempt concurrent replacement, cancellation, stale claim, lease expiry and GC under the same lock. Refusal preserves last-good, successful advance retains exact capture and assigns one positive generation. Lost acknowledgement retains original proposal for future publication reconciliation. Production activation remains gated.

U3 Local publication receipt replay NotRun — confirm one Local CAS, repeat within the same live scope and require the identical receipt and no next advance. Simulate lost ACK and match the original persisted workspace/slot/project/attempt/claim/predecessor/both manifests/capture/generation against the exact authenticated proposed ledger. Reject a newer latest, wrong scoped authorization or damaged capture. Recovery never issues a new lease.

U3/P2 confirmed commit context NotRun — require exact original decision, capture, lease, project pointer, ledger SHA and generation. Read before confirmed CAS must refuse without writing; repeated reads after confirmed CAS return identical canonical commit bytes and SHA. Cover machine-authenticated publication generation, enrolled authority generation, stale or expired scope, and loss of delivery. Deliver through the original Studio admission ticket only.
`nU3 staged snapshot witness NotRun — missing, extra, linked or altered files, wrong content address, canceled verification, rename during CAS. Require last-good preservation on refusal.
U3 detached manifest binding NotRun — stage a self-consistent snapshot address with changed detached metadata or artifact rows despite matching individual file pins. Refuse before CAS and preserve last-good.
U3 Host staging workspace NotRun — replace the invocation staging root or supply a relative path, require refusal. Resolve snapshot from original canonical root under CAS lock. Historical retention with no staging field remains eligible for retention.
U3 live commit readback NotRun — after confirmed advance remove or modify a staged file, change the detached manifest or expire the original lease. Live delivery refuses; ledger outcome remains confirmed and no second advance occurs.
U3 unknown outcome replay NotRun — after loss of advance ACK, repeat read or commit within original scope even if predecessor head appears current. Require same uncertainty and recovery pin, no ledger load or second advance.
P2/U3 predecessor pin NotRun — staged session with foreign predecessor or null replacing nonempty Local publication refuses before Host callback, intervening ledger advance refuses under CAS, first publication accepts independently observed null.
P2/U3 confirmed in-process delivery NotRun — cancellation or expiry while awaiting the consumer, ledger change between receipt and admission, captured validation callback after delivery, and no advance during revalidation.
P2/U3 expected context projection NotRun — map authenticated Host projection to draft 1 reader, substitute each payload independently, require reader refusal on mismatch and live scope revalidation at admission.
U3 staged authorization NotRun — trusted callback returns approval but snapshot is absent or altered, or scope expires during file checks. No confirmed authorization or ledger advance.
U3 staged inventory fence NotRun — add an unindexed file after initial pinning, during ledger prepare or during live readback and verify the corresponding final inventory check refuses.
U3 Host staging directory identity NotRun — attempt to rename the staging root or a parent during MSBuild, authorized callback and CAS. Verify identities are held until scope disposal and released after refusal or cancellation.
P2/U3 HWIR manifest pin NotRun — omit root artifact or replace its bytes or kind while retaining exact design-index bytes. Refuse before trusted Host callback.
R1/U3 idle workspace admission NotRun — workspace clock predates the new attempt by over an hour. Admission updates clock in the original guarded proposal, readback accepts active lease and project stays unchanged. Clock rollback or deadline expiry refuses.
P1.1/P2 policy bounds NotRun — Standard with any declared observation and ExtendedLocal with union 129 refuse InvalidPolicyRequest. ExtendedLocal exactly 128 and existing Standard canonical bytes remain valid.
U3 durable snapshot address NotRun — require original addressed directory in live receipt and reject altered or foreign snapshot address in lost-ACK recovery.
U3 recovery artifact readback NotRun — original receipt with removed or replaced snapshot, substituted outer manifest and later ledger. Artifact-aware recovery refuses; exact originals are eligible for historical readback without lease or CAS.
U3 Local ledger versions NotRun — round-trip 13–16 configurations and refuse mixed version/authority/physical/Local flags. Existing 9–12 ledger without Local publication keeps wire version and old archives read as before.
U3 durable single-use claim NotRun — reuse a confirmed claim after a successor publication or on another project, including after consumed archive rollover. Require rejection before advance. Same-scope confirmed readback returns original receipt.
U3 predecision replay NotRun — previously consumed claim refuses without callback. Claim consumed by another attempt while callback awaits refuses registration. CAS still rejects intervening changes.
U3 receipt claim archive NotRun — require exact original claim in current consumed set or authenticated segment. Reject missing claim or damaged segment. A full replay archive may still confirm an existing receipt.
R1/U3 original admission replay index NotRun — require exact original attempt in consumed identity index during immediate reconciliation and restart. Missing identity rejects even when original lease and capture match.
P2/R1 exact raw snapshot request link NotRun — replace same semantic snapshot request bytes, preserve semantic digest, or substitute raw HWIR with conflicting result digest. HB must reject mismatched exact request or artifact pin before store admission.
P2 staged authorization exact Core binding NotRun — historical retained capture without verified request SHA or domain trace remains readable, but does not reach trusted publication callback.
P2/X1 deadline binding NotRun — mismatched receipt and execution deadlines, non-UTC offset and duplicate receipt fields reject. Historical execution without deadline remains readable.
SEM1/SEM2 BIR binding order NotRun — replay a pinned snapshot archive with valid canonical but foreign symbol/source. Require rejection before typed graph materialization for straight-line and cyclic routes. Historical synthetic archive behavior separately verified by schema.
SEM1/SEM2 memory source span order NotRun — canonical v3 with wrong tree SHA, missing tree or out-of-range span refuses before typed BIR materialization; v1/v2 historical no-span checkpoints retain compatibility.
V1 RAM manifest bounds NotRun — oversized capacities/refusals or empty/truncated/misordered variant/publication arrays reject before materializing variant metadata or opening child snapshots. Production archive admission remains open.
R1/U3 Host-linked store operations NotRun — hold snapshot gate or delay pinned read and revoke Host while caller supplied CancellationToken.None. Wait/read/advance must stop at cancellation boundary; cleanup may release original lease independently.
R1/U3 expired lease capacity NotRun — full workspace with expired and live leases, admit one Local attempt with the original predecessor. Verify only expired slots retire in same ledger write; last-good and all capture bytes survive.
U3 publication lease lineage NotRun — replace original lease ID, deadline or intent SHA in recovery tuple or live receipt. Require refusal with no advance. Original tuple validates against committed row only.
V1 RAM v5 artifact budget NotRun — empty invocation, oversized entry or aggregate payload refuse before child artifact reads. Preserve historical reader bounds for v1–v4.
P2/U3 evidence delivery NotRun — missing, duplicate, oversized, substituted or different-attempt inventory/isolation receipt refuses before authorization and preserves original Local capture. Exact evidence bytes retain independent Host pins through confirmed delivery.
P2 compilation receipt delivery NotRun — replace, omit, duplicate or oversize scalar-stage.json after Local admission. Callback refuses before decision; exact pin remains available to live delivery.
P2 producer provenance delivery NotRun — preserve trusted file encoding and exact bytes; missing, ambiguous or mutated provenance refuses gated callback. Historical retention without provenance remains available.
U3 predecision staging NotRun — missing or wrong staged snapshot, legacy project ownership, or a stale Local predecessor refuse before callback; changes during callback refuse confirmation.
U3 authorization capture pin duration NotRun — while staged snapshot is being verified, attempt to replace admitted capture. Confirm capture and staged files remain held through the last head/lease check.
U3 receipt capture pin duration NotRun — during final staged inventory and live lease checks, attempt to replace the retained capture. Verify capture remains pinned through checks in live readback and artifact-aware recovery.
P2 staged workspace provenance NotRun — omit or substitute workspace SourceDigest while maintaining exact session, index and HWIR. Reject before snapshot preparation.
U3 unindexed snapshot payload NotRun — staged publisher output containing build-state and provenance must match full content address. Missing, added, altered, linked or oversized sidecars refuse before advance.
U3 staged build state NotRun — build a consistent content address with mismatched project, source, validator or candidate status. Live Host authorization and CAS reject before publication.
U3 confirmed CAS / failed delivery NotRun — consumer refusal or cancel preserves original exception and confirmed recovery pin and avoids a teardown ledger advance. Historical readback confirms exact head without a second CAS. Later head may make readback unavailable.
U3 Host final readback failure NotRun — fail or cancel after confirmed CAS but before RunVerifiedAsync returns. Original failure carries confirmed recovery pin; teardown does not issue successor advance.
P2 gated Host preflight NotRun — explicit staging workspace with missing or mismatched policy/provenance pins refuses before MSBuild. Ordinary retention without either pin continues.
U3 Host CAS plus delivery NotRun — missing consumer refuses before mutation, uncertain CAS does not call consumer, confirmed CAS delivers only original context, and delivery failure preserves receipt for recovery without a second advance.
U3 Host-bound consumer NotRun — staged attempt with no consumer refuses before MSBuild; same-scope CAS and live redelivery use only the original Host-supplied callback.
U3 concurrent live delivery NotRun — second concurrent delivery or reentrant callback refuses without invoking consumer. After original callback ends and its validator is revoked, same live scope can redeliver original receipt.
U3 ACK lost after successful delivery NotRun — lose the outer ACK after successful CAS, delivery and Host exit. Verify the Host capability is revoked and teardown leaves the original ledger head available for exact readback. The durable lease expires normally. Verify ordinary retention and pre-CAS refusal still release immediately.
U3 delivery revocation failure NotRun — register a throwing cancellation callback, with both a successful and a failed consumer. Verify receipt recovery, original admission error precedence, ticket revocation and no second CAS.
U3 final live readback NotRun — change the authoritative head during staged inventory verification or expire the original lease before final head read completes. Refuse live delivery and preserve the original receipt for exact recovery without issuing another CAS.
P2 reserved staged artifacts NotRun — stage a valid five-document set plus csharp-hls-applied-run-commit-v2 or another reserved ID. Verify refusal before the authorization callback and no ledger advance.
U3 pre-CAS authority drift NotRun — change the authority head during the final staged inventory verification. Verify refusal before mutation, original last-good retained, and no confirmed receipt delivered.
U3 store admission authority drift NotRun — replace the authoritative head during admission prepare and after advance before admission delivery. Verify only the acknowledged original revision with the active lease reaches the Host retention callback.
U3 staged snapshot count NotRun — a manifest with 152 indexed files plus the detached manifest refuses before opening artifact handles, including in artifact-aware recovery. A flat valid 152-file payload including manifest and sidecars stays within the count bound.
R1 pre-callback capture replacement NotRun — replace the admitted capture or revoke its lease after store advance and before the Host retention callback. Verify rejection before invoking the callback.
H2 Local projection status NotRun — submit a same-attempt projection with missing or unsupported closure status and matching outer pins. Verify Core factory refuses before snapshot creation. Incomplete projection can still reach fresh-only admission with independently verified current compiler inputs.
H2 diagnostic pathless imports NotRun — VerifyLocalCaptureAsync accepts ordered pathless unresolved events with ImportIgnored=false alongside pinned resolved imports, rejects malformed order or a missing resolved root, and retains Incomplete.
H2 staged restore archive NotRun — omit, duplicate, or change the embedded project.assets.json row while preserving the evaluated path. Verify refusal before Core admission. Exercise optional embedded lock mismatch with a supported locked restore caller.
H2 Core restore verification NotRun — with a present assets pin and matching outer pins, substitute the evaluated project/asset path or archive SHA. Verify refusal before Core snapshot creation.
P2 independent Host selection NotRun — modify staged policy or session selection, or remove or alter the retained Host policy before authorization. Verify refusal before CAS. Valid committed delivery uses the mode/profile/requirements version frozen from the Host pin, not a selection supplied at delivery.
P2 strict UTF-8 before CAS NotRun — preserve document length and update staged SHA after inserting malformed UTF-8. Host refuses before authorization and leaves the project ledger unchanged.
U3 cancellation at delivery entry NotRun — cancel the Host lifetime after confirmed CAS and before delivery reaches the consumer. Expect zero callback invocations, an exception carrying the original confirmed recovery pin, and no teardown advance or second CAS.
R1 admission cancellation boundary NotRun — pre-cancelled call does not consume admission. Cancel after durable advance or final reads but before delivery and verify no lease ID, context or bytes are returned; an already committed admission remains single-use.
R1 consumed attempt binding NotRun — present a matching active lease and valid capture with absent original consumed identity. Verify refusal under AuthorityLock. Repeat with identity archived in an authenticated run page and verify acceptance.
U3 artifact-aware recovery preflight NotRun — pass an invalid staging path or out-of-bound/mismatched manifest with a valid recovery pin. Verify refusal before loading the proposed head. A valid artifact-aware recovery still requires exact head, claim, capture and content address.
R2 renewed capture retention NotRun — replace retained capture bytes or cancel during renewal. Verify corrupt capture cannot extend the lease and a cancellation after acknowledged renewal does not deliver a live deadline. Compare supported resumed and fresh outputs with exact approved DLL/runtime pins.
R2 protected input expiry at renewal NotRun — expire or dispose the original InputLease while renewing the retained store lease or during final release. Expect a typed refusal and no reopened receipt. Repeat with live challenge and exact approved DLL/runtime pins to verify retained-stage/v1 bytes.

- Studio UI-RP-19/22, NotRun. Reopen a journal with two canonical files for one UUID, with different timestamps. Check default browsing and both UUID and implementation SHA searches. Expect conflicted rows counted as unavailable without artifact navigation. Unrelated attempts remain visible.
U3 original Host context at decision NotRun — preserve lease and attempt while substituting intent SHA, deadline or predecessor manifest in authorization. Scope validation under AuthorityLock refuses without recording a decision or advancing the ledger.
U3 spent claim at staged admission NotRun — reuse an already consumed publication claim with a fresh Host attempt and otherwise valid predecessor. Expect rejection before capture write or admission advance, with last-good publication retained.

- Studio UI-RP-11, NotRun. With Standard saved, check Extended Local and confirm the result scope displays ExtendedLocal while reopening Settings retains Standard. Check Standard with Extended Local saved. Cancel an in-flight check and change the draft before completion.
U3 staged admission over legacy pin NotRun — stage a Local request against a project retained by the legacy route. Verify refusal before issuing a durable lease or writing capture. Ordinary retention remains available.

- Studio UI-RP-21/22, NotRun. Leave Verification open, trigger a new refusal or journaled backend failure for the same workspace while an older read is pending, and change revision independently. The older page and artifact links should disappear when its scope changes and must not return from the retired read.
U3 staged build state readback NotRun — change the build-state bytes between inventory capture and parsing, including by appending bytes. Before authorizing/committing, verify rejection if the parsed input would differ from the content-address pin.
P2 design-index raw SHA NotRun — preserve the advertised supplement SHA and replace its bytes with a valid index. Verify refusal before parsing or preparing the workspace proposal. Repeat with an oversize index.

- Studio UI-RP-19/22, NotRun. Reopen an admitted scalar workspace with an exact v3 journal row and open its RTL/HWIR evidence. Repeat with the same manifest and artifact pins but a mismatched request, snapshot, producer image or producer source in the journal. Keep the row visible as history, withhold links on each mismatch. Verify older rows without provenance use their existing manifest and artifact checks.
P2 staged design-index ownership NotRun — modify caller-owned index bytes after their bounded copy is taken. Verify that only the verified copy is parsed and included in the immutable proposal.

- Studio UI-RP-15/19/22, NotRun. Record a v3 scalar history entry, restart Studio, open the exact manifest through the ordinary picker with no producer receipt, and open the stored HWIR and RTL links. Alter the manifest, root or artifact pin and verify links are withheld. With an admitted receipt, repeat with mismatched receipt provenance.
P2 staged HWIR ownership NotRun — supply a mismatched raw HWIR pin or mutate caller-owned HWIR bytes after validation. Reject a mismatched pin and include only the verified canonical serialization in the proposal.
U3 original consumed attempt at receipt readback NotRun — a matching publication row without the original consumed attempt identity cannot confirm a receipt. Verify exact historical readback with both consumed identities after Host capability revocation and before the head advances.

- Studio UI-RP-19/22, NotRun. Reopen an admitted scalar publication with its matching receipt and v3 history row. Reopen with receipt JSON differing only in whitespace while the other receipt checks still pass. The original receipt allows history evidence links, the byte-different receipt leaves the row visible with links unavailable. Plain reopen still uses manifest, design root and artifact pins.
U3 cancellation during lock acquisition NotRun — cancel between machine and workspace lock acquisition, or before returning both handles. Verify acquired handles close, no ledger load or advance occurs, and a subsequent legitimate caller acquires both locks.
U3 Host predecessor capture NotRun — cancel or change the authoritative head during predecessor read. Scope creation refuses before issuing admission; no project pin advances.
P2 supplement bound NotRun — 124 caller supplements refuse before staging or copying the design index. 123 valid caller supplements plus the five draft 1 documents fit the publisher count bound.
U3 manifest binding at live readback NotRun — preserve attempt and claim but substitute project, outer manifest, applied-run manifest or predecessor on the confirmed receipt. Refuse ExpectedContext delivery and do not issue a second CAS.
P2 authorization evidence cancellation NotRun — revoke the original Host lifetime during readback of a retained authority document. Verify no decision callback or CAS is reached. Missing bound consumer also refuses before authorization.
U3 scope at archive rollover NotRun — fill the consumed identity segment and expire/revoke the Host during the next admission or staged commit. Verify segment and capture installs are guarded and last-good head remains available on refusal.
U3 artifact recovery ordering NotRun — with a valid original recovery pin and prepared state, remove or corrupt a staged artifact. Verify artifact-aware recovery refuses before promoting prepared ledger bytes. Valid snapshot handles persist through exact receipt readback.
U3 recovery receipt before ledger installation NotRun — use the exact proposed head with a mismatched receipt row or missing consumed identity. Verify refusal before installing prepared state. Verify an exact receipt remains recoverable without a second CAS.
U3 recovery capture bytes NotRun. Corrupt or remove the capture referenced by otherwise valid prepared ledger bytes and verify refusal before installation. Verify the valid capture handle remains pinned through receipt readback.

### QA · A2/V1 producer-issued exploration report bounds · Core `4647d6e23356cacf36982f7ad0c2630b610a45b5`

В `RamVariantPipelineChecks.CheckPublicWriteback` добавлена проверка штатно созданного `ExploreRamStructureAsync` отчёта через `RamStructuralComparison.Rank`: положительная ранжировка согласованного report; refusal при укороченной `Variants`, укороченных `StructuralRows`, лишнем `Infeasible` outcome и переставленных заявленных `Pareto.Objectives`. Первая версия теста переставляла только `Pareto.Selections` и показала, что consumer нормализует такой порядок; эта невалидная mutation удалена, тест теперь меняет именно canonical objective order.

`dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --ram-straight-projection` — PASS, exit 0. Прогон прошёл с существующими транзитивными nullable/analyzer/XML warnings. Этот producer-issued synthetic request/report проверяет report consumer arrays/frontier после штатного producer API. Он не подтверждает production archive admission или positive folded mapping; эти независимые критерии остаются NotRun и требуют production archive либо валидный folded producer witness, owner Core Architecture QA/Retention.

Рабочая копия перед записью содержала `M docs/roadmap/RepairPlan/04-host.md`, `M docs/roadmap/RepairPlan/handoff-core-hb.md`, `M docs/roadmap/RepairPlan/handoff-studio.md` из параллельной работы; сохранены без редактирования. В этом проходе тестовый файл менял основной исполнитель; shared `Program.cs` не менялся.
R1 admission recovery ordering NotRun. Supply an exact prepared head with a mismatched original attempt header and verify refusal before ledger installation. With matching pins recover only the historical revision.
U3 cancellation after final validation NotRun. Cancel immediately after the final scope validator returns and before authority advance. Expect prepared-state cleanup, last-good head and no receipt. Cancellation after external advance begins must preserve outcome recovery.
P2 isolation receipt deadline NotRun. Use a digest-consistent isolation receipt with a different Host deadline or attempt identity. Expect refusal before the authorization callback.
P2 runtime inventory identity NotRun. Supply an otherwise digest-consistent inventory for a different invocation, attempt or intent, or with an unsupported closure. Expect refusal before the authorization callback.
P2 producer provenance at authorization NotRun. Supply a pinned provenance document with a different image or source snapshot from the admitted Host execution. Verify refusal before the authorization callback.
H3/R1 Core attempt identity NotRun. Replace the invocation or attempt in an otherwise valid snapshot request or scalar result. Verify refusal before Local retention, admission and callback.

- Studio P2/U3, NotRun. When a trusted Host caller is available, consume ExpectedPublicationContext under the original ticket, verify all six documents and CAS generation, then release the lease only after UI admission. Exercise lost ACK, expiry, stale predecessor, duplicate claim and recovery.

### QA · SEM1/SEM2/A2/A3/U3 follow-up · Core `4647d6e23356cacf36982f7ad0c2630b610a45b5`

| ID | открытый критерий | существующее покрытие | этот проход / статус |
|---|---|---|---|
| SEM1 | Точный порядок helper effects, зависимости SSA и сравнение interpreter/HWIR на всех поддерживаемых формах | Синтетический conditional packed-helper alias и проекция; полный G5 и interpreter consumer не подтверждены | `PackedHelperAliasChecks` проверяет последовательность X Read → Y Read → X Write → Y Write, уникальные sequence ID и incoming/produced versions; `--packed-helper-alias` PASS. Полная матрица остаётся NotRun; runtime consumer evidence — EvidenceUnavailable. |
| SEM2 | v3 source SHA/tree/span до typed materialization; v1/v2 historical no-span compatibility; архивный BIR binding order | Historical fixtures имеют exact source/metadata/BIR pins; v2/v3 positive replay и symbol/BIR mutation refusal | `HistoricalRamBirChecks` добавляет отказ публичного consumer для неверного source SHA, отсутствующего pinned tree и span вне source; `--sem2-historical` PASS, v2/v3 positive replay PASS. Synthetic fixtures, production archive EvidenceUnavailable; foreign-source binding для cyclic route остаётся NotRun. |
| A2 | Полная dependency boundary `RamWritebackSchedule.Project`; публичная передача `ProfileLimitRefused`, `SearchExhausted`, проверенный план до materializer; exact retained replay | Scheduler `SearchExhausted`, внутренний profile bound, full-BIR dedicated materializer и pinned certificate/HWIR replay — PASS. Публичная передача refusal и положительный folded producer mapping не доказаны | Предыдущий `--ram-straight-projection` PASS проверил report consumer arrays/frontier и extracted projection bounds. Валидные связанные 16 384 transfer rows и положительный folded route остаются NotRun: Core Architecture QA должен предоставить producer fixture с настоящими block arguments/incoming mappings и согласованными BIR/CFG/SSA/allocation pins. |
| A3 | Production retained replay с certificate, HWIR и mapping pins; producer-to-consumer boundary | Synthetic channel intent consumer tests проверяют mapping, bounds, pin mismatches и cancellation | Существующий `CircuitWeave.Studio.ChannelIntent.Smoke` — PASS, exit 0; production retained archive/pins отсутствуют — EvidenceUnavailable, владелец Core QA Retention. |
| U3 | Host-bound CAS/delivery/recovery, controlled authority races, lifecycle and callback counts | Публичный Core test seam не принимает утверждённые Host authority/lease/staging inputs и callback | Новый тест не добавлен: Blocked до доступности provisioned non-WinUI Host caller, approved SDK/HB pins, authority config и staging fixture; владелец Core/HB QA и Host integration. |

**Команды и результаты на HEAD `4647d6e23356cacf36982f7ad0c2630b610a45b5`:**

- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --packed-helper-alias` — PASS, exit 0. Synthetic Roslyn fixture; SSA/HWIR boundary only.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical` — PASS, exit 0. Pinned historical synthetic v2/v3 fixtures; not production archive evidence.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --ram-straight-projection` — PASS, exit 0 (previous focused result recorded above).
- From `C:\Users\Yuriy\Desktop\CircuitWeave-Studio-main`: `dotnet run --project tests/CircuitWeave.Studio.ChannelIntent.Smoke/CircuitWeave.Studio.ChannelIntent.Smoke.csproj --no-restore` — PASS, exit 0. Synthetic intent consumer only; references are Studio Integration → Contracts/Model/Traces, with no WinUI reference.
- Test project direct/transitive references are Frontend.Roslyn, Backend.Circt, Orchestration and Verification; no WinUI reference. `git diff --check` — PASS (Git reports configured LF→CRLF normalization warnings only).

Core HEAD `4647d6e23356cacf36982f7ad0c2630b610a45b5`; Studio HEAD `e9235bdc719a326ed678c88172691c3947f661fe`. Existing `04-host.md`, Studio handoff, and `src/CircuitWeave.Cli/CSharpHlsCompileService.Reopen.cs` edits were preserved. No production code, shared `Program.cs`, or WinUI files were changed.

### Studio whole-CPU reader and pinned UI follow-up · whole-cpu-studio-20261224-2317

Status: NotRun. Requested verification only; this workstream did not create, change or execute tests/smoke.

- Studio Integration owner: exact numeric packed-v2 companion and binding acceptance; historical string Ref refusal code `packed_binding_state_ref_kind`; missing nullable enablePort refusal; retain snapshot row/capture joins, nullable policy/provenance checks, per-file snapshot 384 MiB vs RTL 16 MiB and old refusal inventory.
- ToolProviders/HB owner: cancellation/deadline and Host revalidation on both sides of callback, exceptions and Host failure after candidate callback cannot emit success; original source/assets graph with SourceLink compiler input; preserve old failed attempt identities.
- UIv2 owner: startup --project-sha256 on direct publication and resolved .cwsolution, malformed/missing/conflicting pin refusal, changed manifest refusal, stale operation cancellation and selected snapshot transitions; ordinary unpinned picker and trusted Local/scheduled/RAM reload compatibility.
- Core/HB + Studio owner: strict applied-run/v2 six-document and LegacyStrict/exact refusal-v1/v3 compatibility retained; proposed v3 is unimplemented and cannot authorize publication. Fresh packed publication requires real trusted inventory, original Host ticket/claim/lease, one CAS and same-attempt accepted consumer.

### ST08 current operational caller · st08-host05-06-comparison-20261224-01
NotRun verification request, no tests created/changed/run by this pass. Owner Studio caller QA: absence vs present-empty nullable ReadOnlyMemory documents for policy/provenance; exact original Host pins and one final success only after whole awaited Host operation. Owner HB QA: compare staged project import/source-control closure inside repository vs external CW-S2, preserve unsupported /sourcelink bounded refusal until reviewed file-bearing option contract exists. Host05/06 and fresh CandidateOnly run do not cover SourceLink-containing inputs. Cancellation/expiry/revalidation callbacks remain source-reviewed here; mutation scenarios NotRun.

### Studio HWIR state projection · studio-hwir-state-20261225-01
NotRun requested verification only; do not create/change/run tests during this workstream. Studio Integration owner: canonical register projection width/state, required clock/nextValue refs, nullable enable/reset, omitted enablePolicy, optional initialValue, self-next hold edge, exact typed clock/reset/enable/data connections; numeric and string signedness/default type fields per existing contract; malformed field/ref/type refusal. Compare actual wholeCPU sixteen state nodes/175 total bits; keep Source→RTL Unmapped and trust StructuralOnly. Legacy graphs without explicit register kind unchanged. UI callback cancellation/state selection remains separate from graph parsing.

### Studio explicit pinned startup root · studio-startup-root-20261225-01 v1
NotRun requested verification only; no tests created/changed/run. UIv2 owner: duplicate/missing/malformed --csharp-root-id, root without independent manifest pin, root on Reload/Local/scheduled/RAM conflicting context, absent/ambiguous indexed root and changed raw pins; cancellation/stale callback during canonical selection must retain last-good workspace. Ordinary unpinned picker remains unselected, explicit startup root must use existing secure selector and never imply authority or Source→RTL mapping.

### RepairPlan H1–H3 and A1–A3 · 2026-12-25

No tests were created, changed or run. Production runtime evidence is in `C:\Users\Yuriy\Desktop\CW-S2\repair-capture-20261225`. Follow-up verification debt: prove v3 refusal for absent/multiple SourceLink, changed response bytes, path escape/reparse, duplicate role paths, source/embedded mismatch, and 15-versus-14 embedded closure; exercise the Studio v3 reader/callback once its agreed contract is implemented; independently establish analyzer/generator callback coverage; exercise retained original journal digest mismatch and candidate mismatch through the actual publication consumer. Current v3 HB compile is CandidateOnly, and journal publication runtime is NotRun.

### RepairPlan SourceLink and confirmed delivery followup · 2026-12-25

NotRun verification debt for current binaries. Check v1/v2 rejection of unbound SourceLink and unmatched embedded rows, v3 role collisions and oversized pinned inputs before allocation. Check sequential success and fault replay, concurrent refusal, and revoked authority before cached delivery. BuildConfirmed only. No tests created, changed or run.

2026-12-25 · RepairPlan R1/R2 X2 U3 H2/H3 SEM · NotRun. Нужны live resume с lease expiry между выходом Core и проверкой receipt, recovery с manifest без root, изменение ancestor .editorconfig между evaluation и финальной проверкой, сверка вложенного BIR на неизменяемом снимке входа.

### QA · R1/R2 X2 U3 H2/H3 SEM · Core `4bf1dffe710eea930e9789b43e2bf21f74a2258b`

| ID | Проверка | Результат |
|---|---|---|
| H2/H3 | `EditorConfigProbeChecks` проверяет неизменный набор, изменение и удаление ancestor config, создание ранее отсутствующего project config | PASS для capture/verify probe. Гонка полного MSBuild capture остаётся NotRun, владелец Core/HB capture. |
| SEM | `HistoricalRamBirChecks` проверяет bound extraction/replay, отказ при подмене snapshot, требования pin, frontend digest и nested symbol | PASS на synthetic producer-issued BIR. Конкурентная мутация входного буфера остаётся NotRun, владелец Core frontend QA. |
| R1/R2 X2 U3 | Live lease expiry и recovery без root | Blocked до доступности утверждённого HB authority harness, исходного retained run и live lease. Владелец Core/HB integration. |

- `dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --editorconfig-probes` — PASS, exit 0.
- `dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical` — PASS, exit 0.

Субагенты capture и SEM добавили тесты, агент recovery проверил доступность authority harness. Основной исполнитель подключил selector. Параллельные production изменения сохранены. WinUI исключён.

2026-12-25 · RepairPlan live reconciliation and capture/replay followup · NotRun. Cover original scope lost ACK readback with one commit and one consumer outcome, expired and changed scope refusal, ancestor .editorconfig access denial, and expected BIR digest mismatch before materialization.

2026-12-25 · RepairPlan caller, capture and RAM replay · NotRun. Observe original lost ACK through штатный Host caller with one successful CAS, exact recovery and one terminal consumer outcome. Cover failed readback, file mutation during capture and mismatched retained BIR before decoding.

2026-12-25 · RepairPlan checkpoint retention, initial evaluation, RAM inputs · NotRun. Verify missing or altered predecessor capture at admission, CAS and recovery, ancestor config changes during first evaluation, and stable RAM image lineage throughout replay.

2026-12-25 · RepairPlan approved scalar resume · NotRun. Run independently approved selection through original Host scope and compare fresh/resumed output. Cover wrong selection, policy, deadline, repeated handle invocation, one CAS and restart. Include analyzerconfig mutation and invalid RAM alias/backing.

### QA · capture access, asset length and BIR pin · Core 73c185e20274f672971f7d4e8cb3b0c806ac705e

H2/H3: EditorConfigAccessChecks exercises actual Windows read denial and restores the ACL. Initial run failed during ACL restoration. Removing the deny rule explicitly fixed the fixture. PASS on retry. CaptureAssetLengthChecks passes exact, empty, excess and truncated streams. The FileStream length-change race remains NotRun.

SEM: HistoricalRamBirChecks checks the public cyclic transaction with a mismatched retained BIR pin and invalid nested bytes. The pin refusal precedes decoding. PASS on synthetic bound input. Concurrent mutation remains NotRun.

- dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --editorconfig-access — PASS exit 0 after fixture fix.
- dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-build --no-restore -- --capture-asset-length — PASS exit 0.
- dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical — PASS exit 0.

R1/R2 and X2/U3 lost ACK with one CAS and one terminal consumer outcome remain Blocked pending approved Host authority, original ticket and controlled ACK loss. Owner Core/HB integration. Subagents added capture and BIR tests. The main agent wired selectors and corrected ACL cleanup. WinUI excluded.

2026-12-25 · X2 live selection approval · NotRun. Exercise accepted, refused, altered and deadline-expired selections via LocalProjectHost, then observe one resumed outcome and corresponding U3 receipt and restart reconciliation. Cover analyzerconfig growth between stat and open.

### QA · RAM lineage and scalar selection · Core bb94d7106c79f2ba4848c0f39f4dba16d0d4b259

SEM: RamImageLineageChecks verifies replay after the source bank is modified following its copy, and refusal of changed images, invalid alias values and incompatible backing. Synthetic producer-issued BIR; live Host concurrency remains NotRun.

X2: ScalarResumeSelectionChecks verifies pinned codec roundtrip and refusal of wrong approval hash, duplicate stage pins, unsupported stop, wrong schedule digest and changed wire. The schedule bytes are synthetic and provide codec evidence only. Live approved selection, deadline, repeated handle and CAS remain NotRun.

- dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical — PASS exit 0.
- dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -p:BridgeProjectPinV1=true -p:BridgeCaptureAssembly=C:\Users\Yuriy\Desktop\CW-S2\x2-input-deadline\hb\HardwareBridge.CSharpCapture.dll -p:BridgeCaptureAssemblySha256=F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C -- --scalar-resume-selection — PASS exit 0.

RAM and scalar subagents added tests. The main agent wired the scalar selector. R1/R2 predecessor capture at admission/CAS/recovery remains Blocked pending original Host scope, approved checkpoint inputs and authority. Owner Core/HB integration. WinUI excluded.

2026-12-25 · RepairPlan approved selection admission · NotRun. Cover missing, duplicate, altered and oversized approval documents, exact capture pin through CAS and restart, changing SDK-generated file length, and invalid checkpoint scalar type shapes.

2026-12-25 · X2 approval delivery · NotRun. Verify selection read, absent approval, changed staged bytes, admission revision change and expiry under one live callback.

### QA · controlled BIR mutation and capture growth · Core bb94d7106c79f2ba4848c0f39f4dba16d0d4b259

SEM: RamImageLineageChecks now also overwrites the caller BIR during bank enumeration. Replay retains the original canonical digest after the payload copy. This is a deterministic mutation at a public API boundary. Simultaneous Host execution remains NotRun.

H2/H3: CaptureAssetGrowthChecks checks exact, excess and truncated reads through ReadExactAsset. The stat/open race remains NotRun. X2: ScalarResumeSelectionChecks additionally rejects injected policy/deadline fields and a changed schedule digest with a recomputed outer pin. Live Host scope and CAS remain NotRun.

- dotnet run --project tests/CircuitWeave.CWINT06.PublicFrontend.Tests/CircuitWeave.CWINT06.PublicFrontend.Tests.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --sem2-historical — PASS exit 0.
- dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -- --capture-asset-growth — PASS exit 0.
- dotnet run --project tests/CircuitWeave.CWINT05.Cli/CircuitWeave.CWINT05.Cli.csproj --no-restore -p:UseSharedCompilation=false -p:EnableSourceLink=false -p:NoWarn=1591 -p:BridgeProjectPinV1=true -p:BridgeCaptureAssembly=C:\Users\Yuriy\Desktop\CW-S2\x2-input-deadline\hb\HardwareBridge.CSharpCapture.dll -p:BridgeCaptureAssemblySha256=F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C -- --scalar-resume-selection — PASS exit 0.

Capture and scalar subagents extended tests. The main agent added the BIR mutation assertion and connected the capture selector. R1/R2 and live X2/U3 still require the original approved Host scope and retained capture. Core/HB integration owns these inputs. WinUI excluded.

2026-12-25 · Source and RAM replay · NotRun. Compare UTF-8 BOM and parsed checksum with the real compiler, verify non-UTF8 refusal, replay same pinned snapshot-v2 straight-line and cyclic boundaries, and check altered closure and interface refusals.
2026-12-25 · X2 lease deadline · NotRun. Observe expiry during resumed Core execution and confirm job drain and absence of admission or CAS.
2026-12-25 · X2 predecessor lease capped at Host deadline · NotRun. Confirm equal expiry preserves authority revision and resumed execution remains bounded by that expiry.
2026-12-25 · X2 approval deadline · NotRun. Observe callback cancellation and no resume, admission or CAS when the predecessor lease expires before the Host deadline.
2026-12-25 · X2 retained receipt extent · NotRun. Observe cancellation during receipt read and refuse a length change before decode or store admission.
2026-12-25 · H2 generator input budget · NotRun. Capture inputs at the aggregate bound and refuse the next oversized input before allocating its payload.
2026-12-25 · U3 original scope binding · NotRun. Confirm refusal before promotion when the pending receipt does not match the live admission or authorization.
2026-12-25 · U3 scope change during recovery · NotRun. Verify that scope expiry, cancellation or a changed admission during staged-byte verification prevents live recovery promotion and delivery.
2026-12-25 · U3 recovered lease row · NotRun. Observe live recovery refusal with absent, different or expired proposed lease, then verify historical restart receipt handling.
2026-12-25 · X2 paired admitted evidence · NotRun. Verify wrong independent pin, lease expiry and revision changes during paired read.
2026-12-25 · X2 Core drain deadline · NotRun. Observe refusal if the renewed lease expires as the Core reader finishes draining.
2026-12-25 · X2/U3 late authorization · NotRun. Verify that a pending external decision at deadline never confirms the claim or reaches CAS.
2026-12-25 · H2 editorconfig ordering · NotRun. Exercise changed order with identical config membership and hashes across the two MSBuild evaluations.
2026-12-25 · H2 MSBuild compiler input ordering · NotRun. Confirm reorder detection with identical filenames and SHA across the two evaluations.
2026-12-25 · External editorconfig capture · NotRun. Verify raw response order, ancestor scope, bytes and SHA. Cover path traversal, oversized aggregate, and staging with anchored sections before enabling replacement operands.
2026-12-25 · SEM replay origin validation · NotRun. Verify mismatched instruction and state-read paths/spans are refused before materialization.

### QA · local source and scalar approval document · Core 7bdbf240c299b289d65e56a1bea474c86e15a2de

- `--local-source-text` — PASS. Tests UTF-8 BOM/no-BOM source and SHA-1/SHA-256 checksum behavior through the actual SourceText helper. Full parse-response refusal for non-UTF-8 manifest encoding remains NotRun.
- Pinned `--scalar-approval-document` — PASS using the approved HB DLL SHA-256 F2B7F160BBDB085E3FA52A40C1183C72F5CFFF1A8E216537C939A79C4930A38C. Checks missing and duplicate properties, altered bytes, empty/oversized input and invalid schedule digest. This is the Core selection document codec. HB governance approval, live policy/deadline admission and CAS remain NotRun.
- `--sem2-historical` was rerun and passed after adding canonical source projection and interface mismatch refusals. Positive source-bound replay passed.

The full capture race between stat and open has no synchronization seam. Live R1/R2 and X2/U3 still require the original approved Host scope and retained capture. No WinUI access.

2026-12-25 · X2 atomic predecessor lease swap and retained BIR projection · NotRun. With an original approved Host scope, predecessor lease and exact deployed pins, observe one live admission proposal verify/remove the exact still-live predecessor row while adding the new lease; prove stale, expired, revoked and changed-row refusals leave authority unchanged, exact confirmed readback clears live tracking, and legacy explicit release remains valid. For SEM, observe a matching retained scalar BIR projection accepted and a changed/mismatched typed projection refused before use. Record one outcome per original handle and no duplicate CAS/publication. No synthetic authority or fixture substitutes for the production inputs.
2026-12-25 · X2 live approver lease budget · NotRun. Observe callback beyond the provisional lease window, bounded by the renewed lease, with exact original selection and no approval after expiry.
2026-12-25 · X2 retained callback lifetime NotRun. Verify late callback cannot commit or deliver after cancellation and original scope disposal.
2026-12-25 · SEM semantic checkpoint reprojection NotRun. Exercise pinned source replay and changed checkpoint/projection refusals across both production callers.

### 2026-12-25 · RepairPlan runtime debts · NotRun

- X2/R1/R2 · Machine-head lost ACK during ReleaseLocal and expiry cleanup. Confirm exact proposed head, clock and removed rows via bounded readback, no second write. Mismatched readback must preserve uncertainty. Observe authority revisions and live readers under the original Host scope.
- U3 · DeliverOnceAsync cancellation and deadline. Observe cancellation while consumer task is pending, late completion and duplicate delivery on the cached outcome. Verify revalidation, confirmed commit retention, no second CAS and no stale UI switch. Synchronous consumer work and blocking cancellation callbacks require separate observation.
- SEM1/SEM2 · Bounded checkpoint output. Exercise Encode and Decode canonical reserialization at 64 MiB and one byte beyond, verify rejection before output-buffer growth, and compare exact bytes with the prior serializer on accepted input. Record serializer working memory separately. Cover request/v1 refusal and request/v2 flag mismatch through both AnalyzeAsync resume and FindScalarBirAsync.
- A1 · Mutated plan and caller paths. Change nested plan collections after initial encoding and before a new write or Reopen. Confirm fresh bytes or refusal, cancellation around encoding, and no reuse of stale reference-keyed bytes. Record the remaining mutation window after validation and batch cost separately.
- U3/X2 · Exercise actual RunLocalPublicationAsync caller and its claim-bound consumer under approved SDK, policy/provenance pins, original claim and staged workspace. The separate RunClaimBoundLocalPublicationAsync wrapper is unreferenced by the current caller; adopting it needs a separate caller change and same-attempt evidence. Observe lost ACK, delivery cancellation and restart without a second CAS. External inputs remain required.

2026-12-25 · H2 staged closure · NotRun. Observe full ordered compiler-input staging and retained handles under the Host, duplicate analyzer and embedded-source reuse, raw pin mismatch and file/directory collision refusals before I/O. Compare RequiredDirectoryHandles after successful Stage with actual retained handles. No new cap is defined; resource exhaustion and cleanup/quarantine after partial failure remain open. Verify Host authority separately, Roslyn response grammar and logical-path behavior with independently pinned inputs. StageAndPlan grants no compiler authority.

### 2026-12-25 · RepairPlan current runtime debts · NotRun

- H2 · Comma-bearing /embed. Verify exact original fully quoted token at the pinned response position, source membership and raw bytes across HB and Studio. Reject ambiguous commas, altered position or bytes. Host direct argv must use ProcessStartInfo.ArgumentList and account for executable and outer switches. Grammar and logical-path equivalence remain separate.
- R1/R2/X2 · Observe orphan sweep and exact machine-head lost-ACK readback without another write, including refusal/cancellation after orphan removal. For R2 compile and run the opt-in project-pin path only with independently approved SDK and SHA. Observe original input lease expiry/revocation with and without a consumer, including final return after run disposal.
- R2/U3 · A consumer may ignore cancellation or block before returning its task. Observe quiescence of the original pending task, late completion and revalidation, synchronous blocking and blocking cancellation callbacks separately. A noncooperative consumer can hold the scope indefinitely. Preserve the committed outcome, prohibit a second CAS and stale UI delivery.
- SEM · Exercise typed BIR Encode and Decode canonical output at the 16 MiB boundary and above, including cancellation during writes and byte compatibility with prior serialization. Serializer working buffers and DTO memory remain outside the output bound.


### 2026-12-25 · current SEM/Host runtime debts · NotRun

- U3/X2 · Supersedes bounded WaitAsync expectation. Verify original consumer and retained task quiescence after linked cancellation, including a consumer ignoring cancellation indefinitely. Observe lease cleanup ordering, revalidation, one cached outcome and no second CAS. A noncooperative callback can delay termination indefinitely.
- Host · Verify bounded capture and predecessor BIR readback rejects growth or truncation after initial length check and before SHA acceptance. Observe live authority and subsequent mutation boundaries.
- SEM · Compare exact old/new memory envelope bytes for unbound, snapshot v1/v2 and grouped forms, including null omission, ordered fields and raw pins. Exercise 8 MiB envelope and 16 MiB typed BIR output limits and cancellation during writes. Serializer working buffers and existing DTO/BIR memory remain outside these caps.

### 2026-12-25 · H2 Host command plan · NotRun

Verify duplicate /noconfig and Windows command-line bounds before physical stage and again after projection. Observe mutable ProcessStartInfo, inherited environment and changes after planning; Host must independently authorize and pin runtime dependencies, retain the stage/tool lease through child exit and own cleanup. Exercise large independently pinned tool files and record I/O/time without assuming a new cap. No process starts in planning. Host invocation, Roslyn response grammar and logical-path equivalence remain separate runtime debts.

### 2026-12-25 · U3/R2/SEM/A1 current runtime debts · NotRun

- U3 · Reconcile the original claim after commit when ACK is lost. Preserve the committed outcome and verify exactly one delivery without a second CAS. UI acknowledgement failure or loss remains unresolved. Test cancellation with a consumer that ignores its token and can hold the scope indefinitely, plus recovery after completion.
- R2 · Build and run the opt-in Core project-pin path only with the approved SDK and independent DLL SHA. Observe input lease expiry/revocation during reopened work and before return.
- SEM · Confirm exact serialized bytes for typed BIR and memory envelopes at limits and across legacy/snapshot/group variants. Observe cancellation during serialization and repeated decode/reprojection. Independent semantic equivalence remains separate.
- A1 · Observe mutation of nested prepared plan after checkpoint encoding and immediately before/during Reopen, cancellation and repeated batch cost. Current check does not protect later mutation.
- H2 · Resolve comma-bearing /embed only with aligned HB/Studio token validation, exact quoted original position, source membership and raw pins. Actual invocation, Roslyn grammar and path equivalence remain NotRun.

### 2026-12-25 · Current production follow-up · NotRun

- H2 external EditorConfig · Observe exact quoted comma-bearing `/embed` token position, source membership and raw bytes across HB capture and Studio parser. Keep refusal until both validators agree. Observe actual Host invocation, runtime dependencies, child lifetime and cleanup. `ProcessStartInfo` and inherited environment remain mutable; planning is not authority. Verify Roslyn grammar and logical path equivalence separately. No new tool-file length cap was added.
- SEM1/SEM2 · Shared Core CLI Release retry passed after the first build failed with CS0246 (`HardwareBindingSource` scope); failure and retry logs are in `a1-ssp-final-build.log` and `a1-ssp-retry-build.log`. Runtime and independent semantic equivalence remain NotRun. Compare serialized bytes, exercise cancellation and concurrent mutation at extraction; copies are not atomic against concurrent writers.
- A1 · Exercise admitted plan mutation after encode and before/during Reopen, caller paths and batch cost. Reopen returns the original admitted plan, so later mutation remains outside the check. Pass journal publication and Studio acceptance remain NotRun; candidate validation is not equivalence.
- U3 · Caller production build remains NotRun. Reconcile commit with lost UI ACK and restart without another CAS or redelivery. Treat `UntrustedLocalRecoverySidecar` as diagnostic only, never proof of UI acceptance. Observe consumer cancellation, late completion and indefinite scope retention when a consumer ignores cancellation.

### 2026-12-25 · Durable UI ACK and current bounded-snapshot follow-up · NotRun

- U3 durable UI ACK `studio-host-durable-ui-ack-20261225-01 v1` is Proposed only. Before reader/writer activation, agree the bounded immutable DTO and canonical/authentication rules, prove the UI receipt is emitted only after accepted-state assignment, define Host-owned durable receipt location/atomicity/retention/recovery locking, and pin the approved paired binaries/SDK/assets. Then observe same-attempt expiry, duplicate, lost ACK and restart recovery with exactly one original CAS and no redelivery. Treat restart sidecar fields as untrusted diagnostics; caller build/runtime and durable ACK are NotRun.
- H2 · Observe environment assignment/removal and later mutation of `ProcessStartInfo`; verify Host baseline environment, runtime dependency closure and child lifetime independently. Field observation is not a launch gate. H2 comma-bearing `/embed`, Roslyn grammar and logical-path equivalence remain NotRun.
- SEM · Exercise snapshot-v2 replay with mutable source `ParameterTypes` and RAM inputs; copies are bounded but not atomic against concurrent mutation. Compare byte compatibility and independent semantic results and observe cancellation/refusal behavior.
- A1 · Exercise nested plan mutation after encode/replay checks and measure production caller paths/batch cost. Pass-journal publication and Studio acceptance remain NotRun.

### 2026-12-25 · Latest H2/SEM/A1/U3 follow-up · NotRun

- H2 complete child environment · Verify exact set/removal and rejection of null removals, inherited-variable clearing and absence of unexpected variables at observation time. Then separately establish Host-approved runtime closure, actual launch binding, process lifetime and cleanup. Environment planning/observation grants no authority; no entry cap was added. Keep comma-bearing `/embed` refused until HB/Studio token position, source membership and raw pins agree.
- SEM deep snapshot · BuildConfirmed. At runtime observe count-change refusal and element mutation during the non-atomic copy. Compare checkpoint bytes and independent semantic results across projection, digest and replay; exact authority remains NotRun.
- A1 · Observe post-check nested plan mutation and actual caller/batch cost; verify journal publication and Studio acceptance separately from identity/candidate validation.
- U3 durable UI ACK · Contract remains Proposed until DTO/authentication, UI commit proof, Host durable receipt/recovery, approved deployment pins and same-attempt evidence are agreed. Keep restart-sidecar outcome untrusted; observe lost ACK without second CAS or redelivery only after those inputs exist.

### 2026-12-25 · Final H2 companion and SEM snapshot follow-up · NotRun

- H2 companion inventory · The unbounded `companionFiles` API was removed. Do not restore it or invent caps. Obtain an approved deployment inventory and justify bounded file count, per-file and aggregate sizes with aligned validators before reintroducing companion capture. Then observe handle lifetime, cleanup, raw pins, actual launch and complete runtime dependency closure. The Studio build retry passed after CS0111; the initial log was not saved. No launch/runtime proof exists.
- SEM deep request/binding snapshot · Runtime observe changed list count refusal and mutation during copy; the copy is not atomic against element mutation. Verify copied request lists and binding `Source.ParameterTypes`, `Policy.RequiredLadder`, `Evidence` feed the exact same frontend projection and digest/replay inputs. Compare exact checkpoint bytes and independent semantics; BuildConfirmed alone does not close these outcomes.
- U3 durable UI ACK · Remains Proposed until bounded authenticated DTO, post-assignment UI proof, Host durable receipt/recovery contract and approved same-attempt deployment inputs are agreed. Keep restart sidecar diagnostic only; no reader/writer activation or second CAS.

### 2026-12-25 · H2 HB raw sidecar callback/launch · NotRun

The HB first slice returns the unchanged external EditorConfig v1 sidecar bytes/SHA through `CaptureObservation`; initial Release failed CS1503 and retry passed after switching to cancellable `HashDataAsync`. Observe callback request construction from original scope/response/sidecar/ordered declared inputs/tool pins, ordered projection-row validation, and compiler consumption. Runtime, Studio callback and staged launch remain NotRun. Csc currently accepts `@response` operands; agree direct argv or a separately validated compiler-compatible generated response path before launch. No schema/bounds/authority or semantic equivalence are established by the build.

### 2026-12-25 · SEM batch request identity and H2 deadline carry · NotRun

- SEM batch RAM · BuildConfirmed only for Core Orchestration Release `--no-restore`. Exercise unchanged request acceptance, changes in each serialized request field/nested bytes refusal before any per-variant store write, and acceptance of ordering differences handled by existing normalization. Observe concurrent mutation during copy/hash; no atomic snapshot claim. Runtime and independent semantic equivalence remain NotRun.
- H2 Host deadline · The optional UTC value is created at `RunVerifiedAsync` as `UtcNow + scope.Timeout`; it is carried only and no consumer validates or enforces it. It does not prove an earlier enclosing Host deadline. Observe deadline provenance/expiry, monotonic-time behavior and cancellation only after an authorized consumer exists; callback, projected Csc invocation, runtime and compiler equivalence remain NotRun.

### 2026-12-25 · HB/Studio indexed H2 planning and SEM bounded copy · NotRun

- H2 integration · Verify `ArgumentIndex` joins against original response-expanded argv, distinct from sidecar `Ordinal`, through the same-attempt HB callback and Studio `StageAndPlanIndexedV1`. Supply callback-visible deadline, exact response/sidecar/raw declared rows with SHA/length/indexes and approved tool/runtime pins first. These inputs are absent; Host launch, complete trusted closure, Roslyn response grammar/path equivalence, compiler consumption, runtime and cleanup remain NotRun. The carried UTC deadline is created at `RunVerifiedAsync` from `UtcNow + scope.Timeout`; it does not establish a prior Host deadline and has no current consumer. Studio indexed planning build alone is not integration evidence.
- SEM typed BIR · Observe acceptance at the existing 250,000 per-collection boundary and refusal before DTO allocation above it; include nested operands, ROM words, state reads/write inputs and maps. Exercise changed-count/short/extra enumeration refusal, cancellation, same-count mutation, schema v1/v2/v3 exact bytes and 16 MiB output boundary. BuildConfirmed only; no atomic copy or byte-equivalence claim.

### 2026-12-25 · R1/H2/A1 latest production follow-up · NotRun

- R1 lost-ACK reconciliation · Exercise a real uncertain original Local admission with matching and mismatching attempt, invocation, claim, lease, capture, snapshot, predecessor, deadline and request pins. Confirm read-only reconciliation restores only that original live-scope admission and cleanup identity, never retries the advance, and preserves refusal on ambiguous/unreadable state. First HB Release build failed CS1501; retry after adding the snapshot-store forwarding overload passed. Runtime remains NotRun; admission reconciliation is not publication CAS or Studio acceptance.
- H2 strict csc-input-projection/v1 reader · BuildConfirmed only, not ReaderReady. A concrete production caller, callback/request envelope and independently sourced ExpectedContext are missing. After those inputs are supplied, observe strict mismatch refusal before staging, raw closure and staged readback pins, cancellation, mutable-list refusal, compiler grammar/path behavior, launch lifetime and cleanup. Current reader plan cannot authorize compiler execution; no writer is active. Runtime remains NotRun. The adjacent companion cleanup had an initial CS0111 then a successful retry after duplicate-overload removal; initial log was not saved and that build is not reader integration evidence.
- A1 owned architecture reopen · Exercise exact retained v1 bytes against same and changed admitted plans, malformed/incomplete payloads, and nested mutation around the check. Compare byte-exact full re-encode and downstream caller behavior; measure batch/caller cost. Projection copy is not atomic against concurrent mutation. Final Release build passed; runtime reopen, independent semantic equivalence, publication authority and Studio acceptance remain NotRun.

### SEM · retained RAM payload cancellable copy · NotRun

For `ReadMemoryBirEnvelope` direct consumers (`SelectMemoryArchitecture`, `GetMemoryBirSha256`, `OpenTransactionPlan`, `OpenTransaction`, replay/materialization), observe cancellation before allocation and during each 64 KiB copy chunk at the existing 8 MiB payload limit. Confirm cancellation occurs before outer/nested parsing or materialization and that completion preserves exact payload bytes and schema pins. Concurrent mutation of caller-owned memory during the copy is not atomic; do not treat the copy as an independent semantic snapshot. Runtime cancellation, byte compatibility and semantic equivalence remain NotRun.

### SEM · typed BIR ingress-copy cancellation · NotRun

For `MemoryBoundaryCheckpointCodec.Decode` callers (retained scalar replay and RAM paths), observe cancellation before allocation and during each 64 KiB copy chunk under the existing 16 MiB input bound. Confirm the scanner/parser/validation operate only on the owned copy, and compare exact schema v1/v2/v3 bytes and refusal behavior. The input copy is not atomic against concurrent mutation. Runtime cancellation, byte compatibility and independent semantic equivalence remain NotRun; no tests were run.

### 2026-12-25 · SEM typed BIR / HB original deadline / H2 independent context · NotRun

- SEM ingress · Exercise cancellation before allocation and mid-copy for `MemoryBoundaryCheckpointCodec.Decode` across its retained scalar and RAM callers, preserving 16 MiB bound and exact schema v1/v2/v3 bytes. Copy is non-atomic against concurrent mutation; runtime cancellation and byte compatibility remain NotRun.
- HB original deadline · Observe one fixed UTC deadline and original monotonic start across setup, source capture, admission, resume, approval and delivery. Check expiry at setup/resume and verify cancellation/refusal without publication. UTC can differ slightly at the boundary, but only monotonic elapsed time/cancellation bounds Host lifetime. First CS0136 build was corrected by renaming the local; retry passed 0 errors/5 CA1416. Runtime remains NotRun.
- H2 reader · Supply a concrete production caller, callback/request envelope, independent ExpectedContext and approved raw/tool/runtime pins before calling the Studio reader ReaderReady. Then observe mismatch refusal before staging, raw closure and staged readback, runtime launch lifetime and cleanup. Current BuildConfirmed reader has no authority or production caller; integration/runtime are NotRun.

### SEM · cancellation-aware projection freeze · NotRun

For `SemanticCheckpointCodec.Encode` and `Decode`, observe cancellation during every projection-list and operand copy and while sorting/serializing ordinals. Confirm exact checkpoint byte compatibility and refusals for short/extra enumeration or changed reported counts. No new caps were added; intermediate arrays still scale with existing projection collection counts, and same-count concurrent mutation remains non-atomic. Runtime cancellation, mutation outcomes and independent equivalence remain NotRun. Final Orchestration build passed after an initial CS1503 and an intermediate superseded retry; all logs are in the final inventory.

### 2026-12-25 · final SEM freeze review and H2 direct context blocker · NotRun

- SEM projection freeze · First build failed CS1503 on `IReadOnlyDictionary` vs `ImmutableDictionary`; intermediate retry compiled but was superseded after review found cancellation from the `Array.Sort` comparer could be wrapped. Final token-polling merge-sort implementation built Release with 0 errors/2650 warnings. Exercise cancellation through list/operand copies and ordering, changed-count refusal, and exact checkpoint bytes. No new caps; arrays scale with existing collection lengths and same-count concurrent mutation remains non-atomic. Runtime and independent equivalence remain NotRun. Exact inventory has all failed/superseded/final logs.
- H2 independent ExpectedContext · Reader remains BuildConfirmed, not ReaderReady: no production caller/source, callback/request envelope or approved same-attempt raw/tool/runtime pins exist. Provide these first; then observe context mismatch before staging, raw closure/readback pins, launch lifetime and cleanup. No authority or runtime result exists.

### SEM · cancellable streaming request/binding digests · NotRun

For `SemanticCheckpointCodec` request and binding digest callers, compare the token-aware streaming SHA against the existing byte-array hash over representative complete wrapper values and exact property/domain ordering; exercise cancellation during emitted chunks. No new cap was added; source values and serializer working buffers remain outside a bound. Runtime byte identity, cancellation behavior and independent equivalence remain NotRun.

## 2026-12-26 · Repair26 · изолированные копии · редактор Core docs

Core f90cf480b9fb8763def171ef6c4dac4bd6a73f92, HB 7ad54033173b6ed54ea01b9980ee511544235ba5, Studio 50bcd2d48fc17e47c7f9d58bf7f0946dc1e5b4ac. На старте у Core локально изменён промпт Core-Studio-HWBridge, у Studio пять файлов Actual8080, HB чист. Владельческие деревья Desktop доступны только для чтения.

Все пункты ниже остаются NotRun. Привязка к шести патчам Repair26 в handoff-core-hb и handoff-studio.

- R1/R2/X2. Проверить подавленную ошибку, повтор и чужой поток callback, конкуренцию GC с reader, повреждение delivery copy и отзыв lease. Зафиксировать revision до и после, фактическое состояние локальной копии и отсутствие побочной публикации.
- X2. Сравнить fresh/resume, отказ на stale checkpoint и expiry, потерю ACK до и после перехода head, exact restart без повторного callback или CAS.
- P2/U3. Зафиксировать отказ при пустых обязательных checks, конфликте provider/profile/qualification, вложенной revalidation и повторе после отказа. Durable UI ACK проверить отдельно после назначения состояния и перезапуска.
- SEM1/SEM2/A1. Проверить отмену, изменение буфера при разборе, перестановку operands, canonical bytes, пиковую память и независимую equivalence на production archive.
- V1. Проверить битые адреса проигравших строк, чужой BIR, несовместимый logical edge budget и сохранение порядка валидных результатов.
- H2. Проверить /embed до и после source, дубликат source, чужой staged path при совпадающем SHA и quoted comma на обоих концах.

- 2026-12-26 Repair26Live H2 · Studio/HB. Проверить quoted /embed с запятой до и после соответствующего quoted source, отказ для некавыченного /embed, чужих pins и смешанных кавычек. Отдельно проверить расхождение для source без кавычек с запятой. Runtime NotRun.

- A1 journal streaming preflight: verify canonical v1 byte compatibility, escaped names, duplicates, 16384/16385 entries, 128/129 children and malformed nesting, plus allocation behavior. NotRun under current test/runtime prohibition. Core 5d5f592 with local A1 diff.

- A1 schema preflight/cancellation: verify canonical v1 bytes and SHA, all 14 fields, escaped and duplicate names, unknown nested fields, boundary counts and cancellation before/during/after scan. NotRun under current prohibition. Core 5d5f592 with local A1 diff.

- A1 raw scalar preflight: verify canonical v1 byte/SHA compatibility for UTF-8, surrogate pairs and escaped strings at existing 128/256/16384 limits, plus overlong names/options and cancellation. NotRun under current prohibition. Core 5d5f592 with local A1 diff.

- A1 numeric journal preflight: verify max 11-byte Int32 tokens, canonical negative/enum/flags forms, exponent/decimal rejection, SHA and cancellation. NotRun under current prohibition. Core 5d5f592 with local A1 diff.

## 2026-12-27 · HB Local cleanup propagation · NotRun

- Exercise `LocalPublicationScope.Dispose` with predecessor cleanup success plus `ReleaseLocal` failure, both cleanup failures, cancellation/expiry and `OutOfMemoryException`. Verify the local failure is surfaced, combined metadata retains both failures, lease identity is unchanged and no second CAS occurs. Runtime and tests were not run in this pass.

A1 · FrozenSessionVerificationMaterialProvider generated-output bound preflight · BuildConfirmed. `WriteGenerated` checks UTF-8 byte count and cancellation before allocation; `WriteGeneratedBytes` checks cancellation before file creation. 4 MiB per-artifact bound and wire identity unchanged. Release `CircuitWeave.Verification --no-restore -m:1 -p:UseSharedCompilation=false`: 0 warnings, 0 errors. Tests/runtime/smoke/restore NotRun.

- A1 journal cancellable serialization: exercise cancellation before snapshot freeze, during bounded stream writes and after SHA calculation through Coordinator and Publisher; verify canonical bytes/SHA remain unchanged when not cancelled and no partial artifact is published on cancellation. Runtime/tests remain NotRun under the current prohibition.

### 2026-12-27 · V1–V3 retained inventory identity · NotRun

В Core publishing исправлена подтверждённая дыра retained CAS inventory: metadata-only повторная проверка могла пропустить same-length replacement с сохранённым `LastWriteTimeUtc`. Inventory теперь сохраняет SHA и повторно хеширует каждый файл перед принятием snapshot. Release `CircuitWeave.Visualization.Publishing --no-restore` BuildConfirmed (0 ошибок, 114 существующих предупреждений), `git diff --check` прошёл. Tests/runtime/smoke/restore NotRun. Нужна runtime-проверка замены файла, одинакового размера и метки времени, с обязательным отказом; authority/pointer/recovery acceptance остаются незакрыты.

- SEM1/SEM2 journal revalidation cancellation · BuildConfirmed source fix in `HardwarePassJournalCodec`: `Deserialize(payload, token)` now propagates cancellation through `Seal`/`Freeze` and final canonical `BodyBytes`; verify cancellation before/during/after freeze and serialization, exact canonical bytes/SHA, mutable collection refusal and bounded peak memory. Release build passed 0 errors/1047 warnings. Tests/runtime/restore remain NotRun.

### 2026-12-27 · ST09/P2 · receipt digest casing regression · NotRun

В разрешённом `CircuitWeave.Studio.Integration/CSharpHlsCaptureBindingReceiptReaderV1.cs` исправлена подтверждённая identity-регрессия: SHA-256 поля допускались валидатором в обоих hex-регистрах, но сравнивались регистрозависимо и отклоняли uppercase receipt pins. Сверки receipt, request, snapshot, content и explicit-transition scalar теперь регистронезависимы при сохранении формата 64 hex и null-семантики. Release Integration build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `435C4022F7877DEB2E5A18A8C325CC6E15BF431853334C58668980C4D01C7B77`. Тесты/smoke/runtime не запускались по RepairPlan; добавить runtime-проверку mixed-case/uppercase pins в существующую ST09/P2 очередь после разрешения запрета. Host raw receipt/observation pins, lifetime/roles и live ExpectedContext остаются внешним blocker.

- SEM1/SEM2 journal hashing cancellation · BuildConfirmed: token-aware journal serialization/revalidation now hashes canonical bytes in 64 KiB chunks with cancellation checks; legacy hash API and canonical bytes remain unchanged. Verify cancellation during hashing and exact SHA/bytes equivalence. Release build 0 errors/1047 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 recovery staging identity · NotRun

`PublicationDirectoryWitness` больше не делает recursive delete после retained identity check: это могло удалить injected nested content, появившееся после проверки. Cleanup удаляет только пустой каталог, оставляя непустой stage следующему bounded проходу. Release `CircuitWeave.Visualization.Publishing --no-restore` BuildConfirmed (0 ошибок, 1161 существующих предупреждений). Тесты/runtime/smoke/restore NotRun. Нужен runtime-сценарий с nested entry race и подтверждённая recovery authority от Core/Deployment.

### 2026-12-27 · ST09/P2 · pinned-file length race · NotRun

В `CircuitWeave.Studio.ToolProviders/External/CSharpHlsGeneratorRouteHost.cs` добавлена post-read проверка длины и EOF в `ReadPinnedFileAsync`. До исправления размер проверялся только до чтения; изменение длины после открытия могло оставить принятой первоначальную порцию файла до SHA-сверки. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `AAB6ED77ECC7F33D1572202AC5B2B3ECDB41F75F67BB9E728890A7144AFE553D`. Тесты/smoke/runtime не запускались по RepairPlan; добавить fault-injection на append/truncate/replace во время чтения. Внешний blocker: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext; writer activation возобновляется после их поставки.

- A1 generated artifact write cancellation · BuildConfirmed: `WriteGeneratedBytes` now performs bounded 64 KiB writes with token checks before each write and flush; 4 MiB cap, SHA and wire unchanged. Verify cancellation during disk write, partial artifact cleanup and exact readback SHA. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 failed-rename ownership · NotRun

`PublicationDirectoryWitness.MoveTo` теперь возвращает ownership только после подтверждения, что исходный staging path с прежней identity всё ещё существует после failed rename. Это закрывает бесхозный stage при раннем отказе `Directory.Move`; ambiguous rename остаётся consumed. Release BuildConfirmed: 0 ошибок, 114 предупреждений. Тесты/runtime/smoke/restore NotRun. Нужен runtime-сценарий destination-exists/ambiguous rename и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · Host profile length race · NotRun

В `CSharpHlsProducerHost.ReadAsync` добавлены post-read проверки исходной длины и EOF для bounded Host profile. До исправления файл мог измениться после initial length check, а reader продолжал JSON parse первоначального prefix без отказа по lifetime. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `F260ABAEA6195156E395095AE40C553A700661C906FE473BBE028F99835BC2C8`. Тесты/smoke/runtime не запускались; добавить fault-injection на append/truncate/replace во время profile read. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, роли/lifetime и live ExpectedContext.

- A1 generated artifact partial-file cleanup · BuildConfirmed: failures/cancellation before successful `Track` now best-effort delete the newly-created artifact, preserving original exception and preventing stale `CreateNew` blockers. Verify partial cleanup, retry, readback SHA and no deletion of foreign files. Release build 0 errors/1008 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 cleanup identity handle lifetime · NotRun

`TryRemoveStaging` удерживает проверенный destination handle до `Directory.Delete`, закрывая окно подмены между identity-check и cleanup. Release BuildConfirmed: 0 ошибок, 2543 существующих предупреждения. Тесты/runtime/smoke/restore NotRun. Нужен runtime nested-replacement race на Windows/Linux и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · external profile length race · NotRun

`ExternalToolProfileReader` теперь сверяет исходную длину и EOF после bounded `ReadExactlyAsync`. Это закрывает gap, при котором append/truncate/replace после initial length check мог не быть отражён в отказе до JSON admission. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `B719668DEDA7EFD47274E9FEA2D0D32233760B51CD57235F863289FBCB816E87`. Тесты/smoke/runtime не запускались; добавить fault-injection profile read. Внешний blocker и условие возобновления writer activation прежние: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 cleanup ownership guard · BuildConfirmed: partial-artifact deletion is now gated by successful `CreateNew`; pre-existing foreign files are preserved on create failure. Verify foreign-file preservation, retry and cancellation cleanup. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 abandoned marker identity · NotRun

Abandoned project markers теперь удаляются только при совпадении retained file identity; path-only delete устранён. Release BuildConfirmed: 0 ошибок, 574 предупреждения. Тесты/runtime/smoke/restore NotRun. Нужен runtime marker replacement race и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · design-index artifact length race · NotRun

`CSharpHlsDesignIndexReader.ReadBoundedArtifact` теперь отказывает при изменении длины или наличии trailing bytes после bounded `ReadExactly`, до SHA/manifest admission. Тесты/smoke/runtime не запускались; добавить fault-injection на append/truncate/replace артефакта во время read. Release Integration build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `B7185E729EC1135CEFC59736178BB34A0584976B9EEF58AF3F045BFE8536497D`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 foreign replacement cleanup guard · BuildConfirmed: cleanup deletes only when current destination bytes still equal the bytes written by this call; replaced/foreign content is preserved. Verify replacement race, retry, cancellation cleanup and SHA/readback integrity. Release build 0 errors/1640 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 Windows marker cleanup share · NotRun

Abandoned marker recovery handle теперь включает `FileShare.Delete`; identity-aware conditional delete больше не блокируется собственным read handle на Windows. Release BuildConfirmed: 0 ошибок, 2672 предупреждения. Тесты/runtime/smoke/restore NotRun. Нужен Windows runtime marker cleanup и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · attachment artifact length race · NotRun

`CSharpHlsPublicationAttachmentResponseReader.ReadBounded` теперь отказывает при изменении длины или trailing bytes после bounded read, до проверки SHA attachment artifact. Добавить fault-injection на append/truncate/replace во время attachment read. Release Integration build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `6EF09AD905EBE5C330C16377335D74E8529ED9F561CF9AF2E35AC7C80976F09D`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 bounded cleanup readback · BuildConfirmed: cleanup checks destination length before reading replacement bytes, preventing unbounded allocation on oversized foreign files. Verify oversized replacement preservation, retry and exact SHA/readback integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 unsupported-platform ownership · NotRun

Failed rename ownership теперь восстанавливается только при наличии подтверждённого staging identity; на unsupported platform ambiguous marker остаётся consumed. Release BuildConfirmed: 0 ошибок, 114 предупреждений. Тесты/runtime/smoke/restore NotRun. Нужен runtime ambiguous rename на platform без identity и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · downloader report length race · NotRun

`ExternalDownloadReportReader` теперь отказывает при изменении длины или trailing bytes после bounded read до JSON admission. Добавить fault-injection на append/truncate/replace downloader report во время чтения. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `54BC9CBEE5944DE6017DD688D71EBC17A62C22BB2793F17BE6A237E380503527`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 fixed-size cleanup readback · BuildConfirmed: cleanup uses fixed-size streamed comparison with EOF check, closing stat/read TOCTOU and preventing oversized allocation on a growing replacement. Verify replacement race, retry and exact SHA/readback integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 witness construction cleanup · NotRun

`PublicationDirectoryWitness.CreateNew` удаляет свежий пустой staging directory, если identity witness не удалось открыть; orphan marker больше не остаётся после неудачной инициализации. Release BuildConfirmed: 0 ошибок, 1161 предупреждение. Тесты/runtime/smoke/restore NotRun. Нужен runtime identity-open failure after mkdir и recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · installation report length race · NotRun

`InstallationReportReader` теперь отказывает при изменении длины или trailing bytes после bounded read до JSON admission. Добавить fault-injection на append/truncate/replace installation report во время чтения. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `FCA876EE586722B8238DEB4108CED3F76D1D1B0C89FAF9BE64C16A2AB91FF336`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 cancellable cleanup readback · BuildConfirmed: `ReadSameBytes` now propagates cancellation before open and per read while preserving original write/verification failure. Verify cancellation during cleanup readback, replacement preservation, retry and exact SHA. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 Linux conditional unlink · NotRun

Убран небезопасный Linux path-based delete после inode check в `TryRemoveProposal`; marker сохраняется до появления conditional-unlink recovery primitive. Release BuildConfirmed: 0 ошибок, 1161 предупреждение. Тесты/runtime/smoke/restore NotRun. Нужен Linux replacement race и Core/Deployment recovery authority с безопасным unlink API.

### 2026-12-27 · ST09/P2 · Intel8080 runtime lock length race · NotRun

`Intel8080BridgeRuntimeLock` теперь отказывает при изменении длины или trailing bytes после bounded lock read до SHA/schema admission. Добавить fault-injection на append/truncate/replace runtime lock во время чтения. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `304DB9C06255A771BCFD8848D9F19E8EFFD342D898A60AE65F838BC68F90BD0B`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 final cleanup cancellation boundary · BuildConfirmed: `ReadSameBytes` checks cancellation after EOF/readback and before exact comparison. Verify end-boundary cancellation, replacement preservation, retry and exact SHA integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 Linux staging cleanup · NotRun

Отключён небезопасный Linux path-based `Directory.Delete` для retained staging после identity check; stage сохраняется до conditional-unlink primitive. Release BuildConfirmed: 0 ошибок, 574 предупреждения. Тесты/runtime/smoke/restore NotRun. Нужен Linux directory replacement race и безопасный conditional-unlink API/recovery authority Core/Deployment.

### 2026-12-27 · ST09/P2 · Intel8080 runtime entry length race · NotRun

Pinned runtime entries теперь повторно проверяют `input.Length` после `SHA256.HashDataAsync` перед SHA admission. Добавить fault-injection на append/truncate/replace runtime entry во время хеширования. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `86BF103DCA9CE167D04719CF2EFDF3EE7F6DC7511E60F46A9CC93F767E49F074`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 stable cleanup readback sharing · BuildConfirmed: cleanup readback uses `FileShare.Read`, preventing concurrent write/delete during exact comparison. Verify concurrent replacement refusal, retry and exact SHA integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 abandoned child identity · NotRun

Попulated abandoned staging больше не удаляет children по имени после directory-only проверки; stage остаётся fail-closed до conditional child-unlink primitive. Release BuildConfirmed: 0 ошибок, 114 предупреждений. Тесты/runtime/smoke/restore NotRun. Нужен runtime child replacement race и Core/Deployment recovery authority.

### 2026-12-27 · ST09/P2 · capture runtime file post-hash race · NotRun

`CSharpHlsCaptureRuntimeSnapshot.FileMatchesAsync` теперь повторно проверяет размер после SHA-256 хеширования runtime file. Добавить fault-injection на append/truncate/replace во время hash. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `D6294A47ABC9C013C4B9F63BE722EEECA6AB0931F0B535E467457BFB2F854991`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

### 2026-12-27 · V1–V3 Linux empty marker cleanup · NotRun

Пустые abandoned staging directories больше не удаляются path-based на Linux после identity check; marker сохраняется до conditional directory-unlink primitive. Release BuildConfirmed: 0 ошибок, 114 предупреждений. Тесты/runtime/smoke/restore NotRun. Нужен runtime empty-directory replacement race и Core/Deployment recovery authority.

### 2026-12-27 · ST09/P2 · constraints artifact post-hash race · NotRun

Constraints artifact validation в `CSharpHlsProducerHost` теперь повторно проверяет размер после SHA-256 перед receipt admission. Добавить fault-injection на append/truncate/replace во время хеширования constraints artifact. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `933DED11100B87FD33C6C66640A252CEC0E43F4974E2A90F0E2D055F88954E8D`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

### 2026-12-27 · ST09/P2 · atomic receipt artifact post-hash race · NotRun

Atomic receipt artifact validation в `CSharpHlsProducerHost` теперь повторно проверяет размер после SHA-256 перед pointer admission. Добавить fault-injection на append/truncate/replace во время хеширования atomic receipt. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `9065C3C3F7647E1C540343DC306A352EFB271C78974DF3A5AEE4A07AD21EEF23`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 formal snapshot cancellable writes · BuildConfirmed: formal source/target/candidate snapshots use chunked token-aware writes instead of `File.WriteAllBytes`; file bytes and paths unchanged. Verify cancellation during snapshot materialization, partial cleanup and exact artifact integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 bounded marker root inventory · NotRun

Abandoned marker scan ограничен `MaximumSnapshotFiles + 1`; marker flood больше не делает recovery unbounded под commit lock. Первый build встретил внешний CS0103 в Verification, повторный Release BuildConfirmed: 0 ошибок, 1621 предупреждение. Тесты/runtime/smoke/restore NotRun. Нужен runtime marker flood и Core/Deployment recovery authority.

- A1 formal snapshot partial cleanup · BuildConfirmed: cancellable snapshot writes now ownership-gated cleanup their own partial file on failure/cancel, preserving pre-existing files and retry behavior. Verify cancellation cleanup, retry and exact artifact integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 bounded raw root scan · NotRun

Recovery сначала ограничивает raw root inventory до `MaximumSnapshotFiles + 1`, устраняя unbounded enumeration до marker-фильтрации. Release BuildConfirmed: 0 ошибок, 114 предупреждений. Тесты/runtime/smoke/restore NotRun. Нужен runtime noisy-root/partial-scan workload и Core/Deployment recovery authority.

### 2026-12-27 · ST09/P2 · producer/firtool runtime entry post-hash race · NotRun

Core producer runtime и firtool closure entries в `CSharpHlsProducerHost` теперь повторно проверяют размер после SHA-256 хеширования. Добавить fault-injection на append/truncate/replace runtime entries во время hash. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `36D27C407F82E0B2E316C5014D173B31A66E0E458FF43886C83FD7A5E0CB0644`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 formal cleanup content guard · BuildConfirmed: cleanup deletes only when destination size and bytes still match this call; replacement/foreign files are preserved. Verify race, retry and exact artifact integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · ST09/P2 · staged project post-hash race · NotRun

`CSharpHlsProjectCaptureHost.VerifyProjectFileAsync` теперь повторно проверяет размер staged project file после SHA-256 перед capture approval. Добавить fault-injection на append/truncate/replace после staging и во время hash. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `84D0AA30EA8EE892099428038554A7B0015F6ACE0BA1E52FA42428527768086A`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

### 2026-12-27 · V1–V3 bounded recovery read-only recheck · NotRun

Проверены raw root cap, marker filtering/order, child bounds и identity cleanup; нового подтверждённого production-дефекта не найдено. Marker order недетерминирован, но текущая fail-closed логика сохраняет safety/refusal semantics. Production-код не изменялся. Runtime/tests/smoke/restore NotRun; требуется runtime replacement workload и Core/Deployment recovery authority.

- A1 formal fixed-size cleanup comparison · BuildConfirmed: cleanup uses fixed-size `ReadSameBytes` with `FileShare.Read` and EOF check instead of unbounded `ReadAllBytes`. Verify growth replacement, retry and exact artifact integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · ST09/P2 · capture runtime staging length race · NotRun

`CSharpHlsCaptureRuntimeSnapshot.CopyAndVerifyFileAsync` теперь отказывает, если source runtime file изменил длину после staging read, до SHA admission. Добавить fault-injection на append/truncate/replace во время copy. Release ToolProviders build `--no-restore` прошёл (0 предупреждений/ошибок), DLL SHA256 `887A9997C6A8E6BB8356498207067633B65BA73E50C7AB897E4A1D94745927EB`. Внешний blocker и условие возобновления writer activation: независимые Host receipt/observation pins, lifetime/roles и live ExpectedContext.

- A1 formal cleanup readback cancellation · BuildConfirmed: `ReadSameBytes` propagates the original token before open, per read and before final comparison. Verify cancellation during cleanup, retry and exact artifact integrity. Release build 0 errors/460 warnings; tests/runtime/restore NotRun.

### 2026-12-27 · V1–V3 bounded recovery follow-up · NotRun

Read-only review found no new confirmed production defect after raw-root capping. Remaining blockers are deployment-authority recovery, full pointer inventory, FS/ACL and retention policy inputs. No production code change or new build; tests/runtime/smoke/restore NotRun.
