# 02. HardwareBridge — пофазный план

Владелец: HardwareBridge в HybridCPU-Compilers, путь Compilers/HybridCPU_Compiler/HardwareBridge. [Политика](01_POLICY.md), [общий план](README.md). Режимы не делают HB аппаратным компилятором.

Основания: [HB current status](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md), [HLS modernization R01–R16](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/HLS_Modernization_Roadmap_20261129.md), [HB-INT-01–06](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/CircuitWeave_Pipeline_Integration_Plan.md).

## U0-HB — сборка и инвентарь (HB-INT-01/05/06)
- [ ] Зафиксировать чистые SHA, SDK, реальный Compile/ProjectReference и сборку portable capture отдельно от Companion. Восстановление #38 — авторитетные производственные CompilerEmissionPackage/CompilerSidebandEnvelope/DescriptorEnvelope/TypedSlotFactsEnvelope/CompilerEvidenceEnvelope/SidebandRequirement/DescriptorAbiStatus с владельцем; никаких stubs/borrowed PE и удаления вызовов.
- [ ] Сверить tracked inventory HB-INT-05, отдельные raw hashes и размеры, причины CI. Защищённый HB-INT-06 не обходить; локальный P — другой маршрут.
- Выход: отчёт build/restore с exit, матрица доступных компонентов; если Companion не нужен для generic capture, подтвердить независимую сборку без него. Если нужен — блокер остаётся.

## U1-HB — контракт режима (HB-INT-02/03)
- [ ] Согласовать Core-owned версию политики и типизированные capture completeness/reasons; HB только сообщает факты. Legacy exact evaluation сохраняет строгий профиль, включая sdkClosureComplete=false пока цепочка неполна.
- [ ] Отдельный P-профиль использует те же capture/transport модели там, где они представимы; новые поля — отдельный версионированный envelope после ADR. Сначала paired reader tests.
- [ ] Автоматический список реально использованных байтов и локальных версий; не требовать заранее утверждённый список в P; E фиксирует snapshot; Q использует независимые pins.
- Выход: синтетические positive/negative, известные/unknown версии, byte mismatch, missing source, false closure не повышает admission. Core согласовал вход.

## U2-HB — M0-P, фактический проект 8080
- [ ] На рабочей копии без изменения Golden выбрать .csproj/.sln, TFM, конфигурацию, глобальные свойства. Fresh restore: сравнить PackageReference и project.assets.json, разрешённые compile/analyzer assets, framework refs, выбранные версии; отдельно Logging.Abstractions 11.0.0. Не переиспользовать устаревшие assets.
- [ ] Изучить существующие project capture и ExactEvaluationV1.cs; P может использовать штатную контролируемую оценку MSBuild и наблюдение фактического Csc invocation (если design-time данные недостаточны). Не писать второй интерпретатор MSBuild, не считать evaluation выполнением Csc. Зафиксировать упорядоченные imports, входы SDK и явно отсутствующие сведения. Standard SDK/conditional imports не разрешать через слепое снятие preflight; новый ограниченный безопасный маршрут.
- [ ] Для каждого узла фактические Compile bytes, assembly, languageVersion/outputType, defines/options, references и metadata (aliases/EmbedInteropTypes при применимости), child globals, edge metadata, Update effects и зависимости. Если нельзя установить необходимые значения — отказ конкретного root. Поддержка неизвестных полей требует контракта, не их отбрасывания.
- [ ] Различить диагностические анализаторы и генераторы. Сохранить реально созданный код либо наблюдавшийся zero-output для данного набора входов. Выполнение только в согласованной изолированной среде. Не выдумывать пустой вывод, не выполнять произвольный код автоматически.
- [ ] Сформировать read-only снимок/внешний SHA автоматически, передать Core. Q-specific owner approval и pin mismatch не препятствуют локальному P; CWHLS3001 Companion не переносить на прямой 8080.
- Выход: свежий 8080 receipt и фактический вход Core, список пробелов, выбранный root и согласованный граф. Тесты: изменение исходника после capture, отсутствующая сборка, stale assets, условный импорт, child globals/Update, generator output/zero/NotRun, ambiguous references, unsafe path. Не считать отказ успешным M0-P.

## U3-HB — доставка кандидата
- [ ] Вместе с Core и Studio прогнать свежий 8080 выбранного поддерживаемого метода; передать артефакты и диагностику через согласованный путь, не через подмену producer facts.
- Выход: same-run request/capture связь, HWIR/RTL candidate в Studio либо честный отказ с причиной. Старый retained replay — лишь regression fixture.

## U4–U6-HB — расширение фактов для семантических срезов
- [ ] По запросам Core фиксировать замкнутые call graph, точные символы/metadata, source spans, typed facts, исходные наблюдения для ALU, state/memory/CSR/retire. Не определять аппаратный reset, arbitration, schedule за Core; неизвестное отмечать.
- [ ] HB-INT-03/04/05, #40: независимый Golden oracle остаётся отдельной задачей; не использовать HB projection как независимый эталон самого себя.
- Выход по срезу: факты поддерживают выбранный scope, negative missing/ambiguous/changed inputs; никаких заявлений о целом CPU.

## U7-HB — Engineering
- [ ] Freeze actual capture inputs и lock, ordered file/chunk manifests, external pins текущего запуска. Различать source input/snapshot/closure/index/PE/PDB digests. Проверить paired v1/v2/v3/v4 transport и capture/request совместимость без silent downgrade.
- [ ] Cold/warm replay, rename checkout, 1000+ файлов, missing/duplicate/reordered chunks, limits, no-write. Раздельные отчёты capture, executed-csc provenance и semantic proof; E не доказывает отсутствующие факты.
- Выход: exact-scope repeatable snapshot и paired tests, версия режима и границы, не Qualified.

## U8-HB — M0-Q, полная цепочка
- [ ] Владелец утверждает версию [точного контракта](https://github.com/yuriyyak23/HybridCPU-Compilers/blob/c0c790b0e35c8f17a4c54abc553f94db71ddba06/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/roadmap/capture/HB_Exact_CSharp_HLS_Capture_V1.md), профиль, полную implicit SDK/import closure, порядок и эффекты Update, child globals/package assets, файл/размер/hash; независимый источник pins и проверяемое решение.
- [ ] Реально реализовать полную оценку, а не исправить флаг; approved signed generator evidence и исполнение Csc там, где требует контракт. HB-INT-06 protected read-only pairing и настоящие производственные сборки. Core подтверждает независимый reader.
- Выход: свежий точный 8080 capture + Core exact binding, external digest и согласованный request; если не хватает данных, исходный refusal. P/E не закрывают #38/#40 или Q-gates.

## Миграция и откат

Сначала versioned consumer, затем writer и feature opt-in; старые strict команды и receipts неизменны. Откатить новый маршрут можно отключением профиля; не менять старые schemas, Golden, branch protection или pins ради зелёной отметки. Все пункты — план работ, не выполненные тесты.

## Уточнение U2: маршрут реальных данных, а не ослабление exact evaluator

См. [U2-HB1/HB2](07_EXECUTION_PACKAGES.md). Первым PR исследовать существующие bounded capture/project evaluation и Csc observation, записать реальные команды/данные и выбрать минимальный safe route. ADR-0022 остаётся proposed для exact imports: новая P оценка требует отдельно утверждённого ограничения исполнения, не правки allowlist. MSBuild evaluation и выполнение targets/Csc — разные действия, последнее только с явным разрешением и изоляцией. Actual Compile/Reference/Update/conditions/order/child globals могут быть получены из штатной оценки; если необходимые compile inputs возникают лишь при targets, либо наблюдать фактический Csc в контролируемой копии, либо Refused/NotRun. Не обещать, что обычный restore сам создаёт полную цепочку. Сохранить package/SDK versions, selected compile assets, generator dependency load closure and outputs; различать analyzer diagnostic-only и generator по фактическому совместимому наблюдению, не имени DLL. При неизвестной генерации нужного кода — отказ.

P snapshot обязателен для фактически используемых байтов; неполнота внешней provenance только warning. E lock не выдаётся за owner approval; Q pins не перезаписывать. Для ROM/alias/stateful профиля полный требуемый source/effect closure — условие семантики [08](08_SEMANTIC_SLICES.md). HB не утверждает её выполненной только по неполному P capture. Граница HB-CW: paired v1/segmented indices and witnesses, source/closure/capture/request digest domains, actual Csc link отдельно; stage/re-hash не OS isolation. Никаких новых wire schemas в этом PR.
