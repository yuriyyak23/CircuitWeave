# Фаза 09 · Допустимые подмножества вызовов и динамической памяти

**ID фазы:** Ф09 · **пакеты аудита:** GAP-15 и GAP-16 · **приоритет:** P1–P3 · **статус:** Proposed; новые формы lowering/runtime NotRun.

## Условия входа и зависимости

План зависит от FG-01 идентичности/alias и FG-02 межпроцедурных вызовов (Ф01), а также FG-03 управления и FG-04 массивов/памяти (Ф02). Он использует Semantic Core и AD-03. CPU P0 не зависит от delegate, динамической диспетчеризации, рекурсии или кучи. Эти формы добавляются отдельными ограниченными подмножествами.

## Задачи

### FG-15 · specialization, конечные вызовы, delegates и recursion

- **Источник/ревизия:** `CW_FunctionalGAP.md` §2 O13–O20, §4 C14; §9 GAP-15. База аудита Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`, текущий HEAD при планировании совпадает с ней. Сопоставлять GAP-15 только с собственным audit ID, не с одноименными RepairPlan направлениями.
- **Владелец:** Core Semantic Core/Roslyn/BIR — semantic admission, специализацию и call graph; Studio Integration/UIv2 — настройки подмножества и объяснимые diagnostics. Core owns межпроцедурный контракт. HB только передает фактические source/compiler inputs и контекст по действующему contract.
- **Текущая поддержка:** `RoslynOwnedBodyClosureAnalyzer` проверяет ограниченное замыкание тел методов и отказывает на рекурсивных вызовах, внешних телах и dynamic dispatch. `RoslynExactMethodIdentity` разрешает точную идентичность выбранного метода. Это анализ входа и symbol, а не генерация аппаратуры из делегатов или интерфейсных вызовов. Конкретный скалярный профиль с ограничениями задаётся отдельными правилами `RoslynScalarOperationFacts`. Например, поддерживается только статический `for` с константной границей не более 16 итераций. Это не означает поддержку произвольных циклов, вызовов или делегатов. Структурный API не подтверждает автоматическую генерацию из C#.
- **Цель и допустимые подмножества:** (а) статическая специализация для конечного множества конкретных типов и вызовов с замкнутым графом; (б) диспетчеризация delegate/interface — только при конечном полном списке целей, доказанной identity receiver и отсутствии escape, с явными селектором и ветвями BIR; (в) `Func<>`/`Action<>` — сначала только без closure, позднее — с полностью известными захватами и доказанным сроком жизни; (г) recursion — только со статически доказанной глубиной, явным ограниченным стеком и определённым поведением переполнения/завершения. Произвольные reflection, неизвестная цель, escape и неограниченная recursion отсрочены.
- **Приоритет:** статическая специализация конечных вызовов — P1 после FG-01/02; конечный dispatch и делегаты — P1/P2 после идентичности и графа вызовов; ограниченная рекурсия — P2; неограниченные вызовы и рекурсия отсрочены.
- **Точные входы:** Roslyn semantic model и закреплённый граф исходников, receiver/object identities, точные идентичность и тела методов, инстанцирования generic, call graph и recursion bound, захваты closure и доказательства срока жизни/escape, типы аргументов/результата, политику fault/exception, число циклов цели и бюджет стека и BIR contract.
- **Результаты:** BIR call graph и записи специализации, конечный селектор вызова, CFG/effects с происхождением метода в исходнике, контракт границы/переполнения и диагностику неподдержанной конструкции. Сохранять идентичность исходника и объекта.
- **Инварианты:** Каждая ветвь селектора связана ровно с одним закреплённым методом. Неразрешённая цель не исполняется. Эффекты сохраняют исходный порядок и alias. Специализация не объединяет различимое состояние объектов. Замыкание не живёт дольше захваченных данных. Предел рекурсии соблюдается, переполнение возвращает явный типизированный результат или fault.
- **Отказ:** Неизвестный список методов, изменение или escape delegate, неразрешённая interface target, рекурсивный SCC без доказанной границы, неподдержанное exception, неоднозначный alias или отсутствующая identity прекращают admission до HWIR с указанием причины. Можно выбрать ранее поддержанное более узкое подмножество.
- **Приёмка:** Полнота списка методов, изменение входов и порядок вызовов сравниваются с независимым эталоном исходной семантики; проверяются alias receiver, срок жизни closure и отказ для динамической цели, границы рекурсии max-1/max/max+1 и размер стека. Сценарии занести в `../../TEST_TODO.md` со статусом `NotRun` до будущего исполнения.
- **Evidence:** [Roslyn exact method identity](../../../src/CircuitWeave.Frontend.Roslyn/RoslynExactMethodIdentity.cs), [owned body closure analyzer](../../../src/CircuitWeave.Frontend.Roslyn/RoslynOwnedBodyClosureAnalyzer.cs), [scalar operation facts](../../../src/CircuitWeave.Frontend.Roslyn/RoslynScalarOperationFacts.cs), [current semantic handoff](../../current/CORE_BOUNDED_HANDOFF_20261218.md). Эти исходники подтверждают точное разрешение метода и ограниченный анализ owned-body closure/scalar paths, но не общее lowering delegate. Очередь RepairPlan указывает зависимости SEM1/SEM2 и H1–H3. Перед реализацией сверить свежие записи Core/HB и Studio по точному ID и attempt. **Статус:** Proposed; общая диспетчеризация и рекурсия NotRun, имеющееся свидетельство относится только к названным узким анализаторам.

### FG-16 · экспериментальная динамическая память

- **Источник/ревизия:** audit §2 O11, §3 M17, §9 GAP-16; Core audit baseline/current HEAD `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`.
- **Владелец:** Core AD-03/04 — семантика и модель памяти. Studio Integration показывает экспериментальный профиль, бюджет и отказ. HWBridge захватывает фактический запрос и входы компилятора, но не выполняет allocation и не подтверждает семантику памяти.
- **Текущее:** Общее lowering динамической кучи не найдено. Bounded RAM, Memory SSA и структурные storage сами по себе не подтверждают семантику кучи.
- **Цель:** изолированный экспериментальный профиль, явная ограниченная ёмкость arena/heap, правила выделения/освобождения, object identity, free-list/state model и lifetime. Начинать после FG-01/02 (Ф01) и FG-04 (Ф02), при принятой семантике alias и memory effects. Требуется статическая верхняя граница числа/размера объектов или заданная аппаратная ёмкость, а также детерминированный отказ при исчерпании. Общие CLR GC, finalizers, weak refs, произвольный escape объектов и неограниченное выделение откладываются.
- **Точные входы:** разрешённые места вызова allocation, layout/size/alignment объекта, доказательства lifetime/escape, предельную ёмкость, детерминированную политику allocator, тактовую операцию и fault contract, порты/задержку/банки RAM, aliases, reset и начальную настройку.
- **Результаты:** явные BIR operations выделения/освобождения памяти с упорядоченными эффектами, идентичность memory-region и storage, HWIR allocator с учётом ёмкости, наблюдаемый ответ на исчерпание и профиль/диагностику Studio. Не вводить скрытый GC runtime.
- **Инварианты:** Выделения одновременно живых объектов не пересекаются. Ссылки сохраняют identity объекта. Живая ссылка не может обратиться к освобождённой или повторно выделенной памяти. Ёмкость не превышается, исчерпание детерминировано и наблюдаемо, reset задан явно. Эффекты выделения упорядочены относительно чтения и записи памяти.
- **Ограничения и отказ:** Неизвестный размер объекта, alias или lifetime, неограниченная ёмкость, неподдержанный escape указателя или отсутствие примитива allocator дают отказ экспериментального admission. Не делать неявный переход к статической RAM, меняющий семантику.
- **Приёмка:** Независимый эталон allocator сравнивает идентичность выделений, чтение/запись, повторное использование и исчерпание. Изменения размера, lifetime, alias или лимитов должны приводить к отказу. План сценариев записать в `../../TEST_TODO.md` со статусом `NotRun`.
- **Evidence:** [Memory SSA frontend](../../../src/CircuitWeave.Frontend.Roslyn/PersistentMemoryBirFrontend.cs), [memory BIR abstraction](../../../src/CircuitWeave.Frontend.Abstractions/HardwareMemoryBir.cs), [persistent memory stages](../../../src/CircuitWeave.Orchestration/PersistentHardwareMemoryStages.cs), [RepairPlan CURRENT](../RepairPlan/CURRENT.md). Наличие этих структур памяти не свидетельствует о поддержке динамической кучи. **Статус:** Proposed, P3; runtime и qualification NotRun.

## Репозитории и передача

Core реализует admission ограниченного семантического подмножества и специализацию, CFG/BIR/Memory SSA и экспорт. HWBridge фиксирует реальные входы исходника/компилятора и same-attempt correlation по существующему capture contract. Переданный контекст сам по себе capability не подтверждает. Integration/UIv2 показывает поддерживаемое подмножество, граф вызовов, объект/receiver identity, причины отказа, границы стека и бюджет памяти по capability от Core. Core владеет контрактом. По порядку Ф00 Core публикует версионный DTO, Studio Integration принимает reader, затем Core активирует producer. Без capability Studio сообщает о недоступности, а Core возвращает типизированную диагностику.

S01 показывает вызовы, объекты, identity и source binding; S02 задаёт список методов, границы и storage; S03 отображает BIR/CFG/state/allocator; S04 — schedule, selector, ограниченный стек и затраты памяти; S06 моделирует последовательность вызовов; S07 показывает semantic oracle и отказ; S08 применим только к закреплённой физической реализации.

## RepairPlan и QualificationTrustPlan

Standard/ExtendedLocal остаётся самостоятельным инженерным маршрутом. Для StrictIndependent применимы G1 deployment/selection, G2 полнота наблюдаемых входов, G3 protected Host, G4 publication и G5 независимый verdict — по таблице в [README плана](README.md) и [критериям PQ-17/20](../QualificationTrustPlan/06-verdict.md). G5 для этого направления требует независимый semantic oracle, проверку отказных случаев и verdict для точной реализации. Physical evidence входит только в соответствующий scope. Signed receipts связывают evidence с исходной попыткой и независимо ожидаемыми pins. `BuildConfirmed`, `Integrated` и `CandidateOnly` сохраняют свой отдельный исходный смысл. Protected и remote требуют собственного evidence; COST требует парных измерений одной нагрузки и исходных счётчиков.

QualificationTrustPlan PQ-02 определяет независимые роли и pins, PQ-09/10 — capture и observer, PQ-17/20 — schema и приёмку verdict. Их готовность определяется только собственными входами и статусами, она не активирует функциональные возможности. Receipt и verdict привязываются к заявленному scope и исходному attempt.

**Выход:** конечные вызовы входят в BIR только при полной семантической проверке. Рекурсия и куча остаются ограниченными opt-in capabilities. В этом плановом проходе все новые runtime результаты приёмки имеют статус NotRun.





FG-15 bounded snapshot refusal · `fg15-empty-memory-snapshot-20261229-01` · SourceReviewed / NotRun

Editor Codex /root. Core HEAD `198c85197cdff866c204d2b894fb54ea04edba0e`. [BehavioralStateSnapshotTransitionInterpreter.cs](C:\Users\Yuriy\Desktop\CircuitWeave-main\src\CircuitWeave.Frontend.Roslyn\Behavioral\BehavioralStateSnapshotTransitionInterpreter.cs) now rejects any supplied memory snapshot whose entry count differs from the declared memory target count or omits a declared target. An empty supplied dictionary therefore refuses a boundary with memory targets. A null snapshot continues to use the boundary initial image. This closes the fallback path that could silently replace an explicitly supplied empty snapshot.

Build, tests, restore and runtime qualification remain NotRun. Pair remains outside this scope. Next open pool: FG-15 bounded runtime acceptance for null, empty, incomplete and complete memory snapshots.
