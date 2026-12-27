# Фаза 07 · Внешние интерфейсы, протоколы и DMA

**ID фазы:** Ф07 · **пакет аудита:** GAP-12 · **приоритет:** P1→P2 · **статус:** Proposed; реализация, симуляция и физическая квалификация NotRun.

## Условия входа и зависимости

Входы по задачам — массивы и простой CPU memory port из FG-04 (Ф02), банковка/reshaping из FG-11 (Ф04), иерархия из FG-08 и каналы/backpressure/CDC из FG-09 (обе Ф05). FG-07 loop pipeline (Ф04) требуется только при составном циклическом потоке. Core владеет семантикой C#, BIR, планом памяти, HWIR и экспортным контрактом. Расширение идет по Architecture 4.0 AD-03/04/05, поверх Semantic Core, CFG/SSA/BIR и Memory SSA.

## Задачи

### FG-12 · внешняя память, интерфейсные адаптеры и DMA

- **Источник и ревизия:** внешний аудит `CW_FunctionalGAP.md`, базовая Core `64eca38a541f6b1f2e9ea0c30eacc3da583309a4`; текущий Core HEAD на плановом проходе совпадает с базой. Аудит §3 M06/M15 и §6 P12–P16, §7 аппаратные объекты и §8 backend. Детализация: M06 автоматическое размещение в DRAM; M15 интерфейс внешней памяти; P12 AXI4/AXI4-Stream, P13 Wishbone, P14 адаптеры, P15 burst DMA, P16 IP-XACT.
- **Владелец:** Core — контракт доступа, адресация, согласованность, HWIR и экспорт; владелец целевого IP/платы — pinout и ограничения; Studio Integration/UIv2 — ввод binding и диагностика; HWBridge — захват фактических входов и forwarding в рамках существующей схемы.
- **Текущая поддержка:** нет подтвержденного общего C#-to-DRAM lowering или AXI/DMA маршрута. Есть отдельные IP и protocol metadata/CSR кандидаты. Они не доказывают автоматическую генерацию, корректность протокола или подключение к поведенческому BIR.
- **Целевая поддержка:** CPU memory port для `Cpu.Step` и простого 8080 адресного пространства относится к FG-04 (Ф02). В этой задаче FG-12 задаётся следующий переход к полному адаптеру внешней памяти. Для него определить burst, размер, выравнивание, число незавершённых запросов, byte enables, latency и backpressure; выводить AXI/Wishbone через явные версии адаптеров. DMA как отдельный master с сохранением порядка и арбитража. IP-XACT вводить только как транспорт проверяемого компонентного описания.
- **Зависимости:** FG-02 сохраняет эффекты вызова (Ф01), FG-04 задаёт массивы, memory regions и CPU memory port (Ф02), FG-11 закрепляет banking/reshaping (Ф04), FG-08 задаёт multi-root topology и FG-09 — channels/backpressure/CDC (Ф05). FG-05 разделяет dedicated/shared FU (Ф03), а FG-06 формирует schedule с учётом memory latency (Ф03). После них требуются согласованные HWIR/interface bindings. Произвольный AXI full/DMA не блокирует CPU P0: обычный 8080 может быть принят на bounded memory contract.
- **Точные входы:** BIR операции памяти и доказательства alias и порядка; карта памяти 8080, адрес/ширина данных, latency и правила записи; target clocks/reset; binding manifest, target/backend/pins инструментов; протокол/ревизия IP, CSR map, ограничения burst и outstanding; независимые тест-векторы протокола от владельца IP; источник и compiler inputs одного attempt.
- **Результаты:** версионный интерфейсный контракт, проверяемые инварианты, адаптер HWIR, RTL export с явным отказом при неизвестном binding, UI-поля и карта трафика. HB передает точные входы и контекст по существующему capture; новый wire contract требует handoff owner-first и reader до writer.
- **Инварианты:** все принятые запросы получают ровно один ответ или явный cancellation; write visibility следует Memory SSA; byte enables не меняют соседние байты; reset и backpressure не теряют и не дублируют операцию; burst сохраняет byte order и границы; неустановленный clock crossing не маскируется как синхронный.
- **Ограничения и отказ:** неизвестный protocol revision, размеры/латентность, target clock, alias или binding возвращают typed diagnostic до эмиссии. Отсутствие capabilities сохраняет bounded in-core memory route либо явный отказ данного target. Наличие внешнего инструмента (Yosys, vendor tool) отмечается как зависимость от инструмента, не как поддержку Core.
- **Приёмка:** для bounded 8080 memory map связь BIR → HWIR → экспорт сопоставлена по операции и адресам, согласуется с независимым эталоном протокола на остановках, reset и граничных случаях. Затем отдельные сценарии проверки протокола для AXI/Wishbone/DMA. Планы сценариев занести в `../../TEST_TODO.md` со статусом `NotRun`; в этой фазе проверок не запускали.
- **Evidence и блокер:** [Reusable IP external README](../../../src/CircuitWeave.IP/External/README.md), [register generation contracts](../../../src/CircuitWeave.IP/External/RegisterGenerationContracts.cs), [PULP reusable IP profiles](../../../src/CircuitWeave.IP/External/ReusableIp/PulpReusableIpProfiles.cs). Это метаданные и candidate evidence IP, не подтверждение C# lowering. [RepairPlan CURRENT](../RepairPlan/CURRENT.md) указывает владельческие блокеры AUD-N15–18 и ST07, в том числе raw artifact pins и независимые receipts. Внешний блокер: target/IP owner должен передать закреплённую спецификацию протокола, ограничения целевой платформы и независимый эталон. **Статус:** Proposed; Blocked для конкретного qualified target до этих входов; protocol runtime и physical NotRun.

## Межрепозиторные переходы

| Переход | Producer → consumer | Контракт и владелец | Внедрение / отсутствие capability |
|---|---|---|---|
| Capture | Host/HWBridge → Core | Существующий capture tuple и pins, schema owner остаётся HB/Core по конкретному полю | Сначала готовность reader, затем producer. Отсутствие captured field — Incomplete/refusal, без вывода по умолчанию |
| Synthesis export | Core → Studio Integration/UIv2 | Versioned BIR/HWIR/interface-binding/export result; Core владеет producer contract | Reader для результатной capability до producer activation; отсутствующая capability видна как unavailable, сохраняется локальная поддерживаемая цель |
| IP intake | External IP owner → Core → Studio | Pinned manifest/CSR/interface descriptor; Core владеет admission, supplier — первичными артефактами | При отсутствии pinned RTL/spec — не квалифицировать IP и не создавать скрытый адаптер |

## Studio и квалификация

S02 конфигурирует target/interface binding, S03 показывает memory/ports/adapters, S04 — arbitration и traffic constraints, S05 экспортирует доступные форматы, S06 наблюдает requests/остановках, S07 проверяет ordering/protocol, S08 связывает физические отчёты с pinned design. Studio потребляет capability и сообщает диагностику, synthesis не переносит к себе.

Standard/ExtendedLocal остаётся самостоятельным инженерным маршрутом. Для StrictIndependent применимы G1 deployment/selection, G2 полнота наблюдаемых входов, G3 protected Host, G4 publication и G5 независимый verdict — по таблице в [README плана](README.md) и [критериям PQ-17/20](../QualificationTrustPlan/06-verdict.md). Решение G5 привязано к точным subject, policy и scope; физические проверки включаются лишь при физическом заявлении. Signed receipts связывают evidence с исходной попыткой и независимо ожидаемыми pins. `BuildConfirmed`, `Integrated` и `CandidateOnly` сохраняют область своего исходного статуса. Protected, remote и physical оцениваются отдельно; COST требует закреплённой paired cohort и raw counters.

**Выход фазы:** простой 8080 memory path имеет проверяемый контракт; расширяемые protocol adapters имеют versioned входы и отказные состояния. DMA и конкретные внешние шины остаются кандидатами до наличия входов владельцев.

**Связь с планами и блокеры:** RepairPlan H1–H3, A1–A3, SEM1/SEM2, AUD-N15–18, ST07 и X2→R1/R2→U3 относятся к capture, lineage и receipts; ни один не доказывает готовность DMA. QualificationTrustPlan PQ-07/08, PQ-09/10 и PQ-13–16 предоставляют отдельные transport, capture/observer и physical входы для соответствующего StrictIndependent scope.



