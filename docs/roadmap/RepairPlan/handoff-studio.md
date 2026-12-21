# RepairPlan handoff · Studio

Владелец записи — направление Studio. Ответы поставщика ищи в [handoff-core-hb.md](handoff-core-hb.md). Область production — UIv2, Integration, ToolProviders и необходимые публичные компоненты Studio.

Исходный HEAD этой передачи: Studio `c5bc7a64193b84dd53604c013c5b27826b771450`. До настройки handoff в проверенных областях Studio локальных изменений не было. Утверждённый protected набор ревизий и pins остаётся отдельным входом.

| ID / версия | Статус передачи | Готовый потребитель и следующий шаг |
|---|---|---|
| H3/X1/X2, U2 · resumed stage | Blocked | ToolProviders проверяет pinned runtime и staged inputs, обычная доставка подключена. От Core/HB нужны approved G1–G3, R1, bounded IPC и точный typed resumed result. После получения подключить штатный вызов U2 и согласовать R2. |
| P2 · applied-run/v1 | Blocked для явных режимов | Bounded reader подготовлен, штатны `LegacyStrict` и отказ при отсутствии authority. Ждёт P1 atomic writer, isolation receipt, применимый lock и independent verdict. |
| U1/G4 · Graph v2 | ReaderReady статически; G4 Partial | `StudioWorkspaceLoader.OpenCoreAsync` и `StudioRoot.TryAccept` проверяют pinned HWIR, workspace identity и last-good. Для следующего шага нужны утверждённая конфигурация и доказательства по cancellation, stale, конфликтам и restart/GC. |
| U3 · pipe-v3 / v7 / receipt v9 | ReaderReady по статической сверке; protected Blocked | `BoundedProcessRunner` и `CSharpHlsProducerHost` сверяют разрешённый claim ID, attempt MAC, exit 2, пустой stdout, manifest/inventory и live session. UIv2 принимает профиль v7; RAM catalog читает v9 и v5–v8. Доставленный receipt без полномочия не допускается, last-good сохраняется, CAS не повторяется. ToolProviders и UIv2 собраны локально без bridge flags; защищённая цепочка ждёт approved pins и G4. |
| SEM2/A3 · BIR и hierarchy export | ReaderReady для текущих схем; Proposed для расширения | `InspectRamBir` проверяет snapshot binding. `StudioHierarchyValidator` сверяет Graph v2 с pinned HWIR. Для новых схем ждёт Core contract с exact instance path, mapping, protocol, provenance и лимитами; WriterReady проверять после reader. |
| V1–V3, COST1 · comparison и evidence | ReaderReady статически для bounded prefix; verdict Blocked | Studio читает прерванный prefix, сверяет BIR/architecture/HWIR и сохраняет `CandidateOnly`. Для квалификации нужны защищённый U3, применимая P2, утверждённая V2 и G5. COST1 ждёт R1/R2 и повторяемый production-вызов с общими pins и applied policy. |

Сверяй версию, limits, полномочия, совместимый комплект и правила отказа перед подтверждением передачи. QA-запросы ведутся в [TEST_TODO.md](../../TEST_TODO.md). Native execution, race acceptance и воспроизведение архивных fixtures остаются `NotRun`.
