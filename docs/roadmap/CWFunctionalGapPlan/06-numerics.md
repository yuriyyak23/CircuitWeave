# Фаза 06 · числовая семантика и специализированные FU


## FG-10 · GAP-10 · fixed/floating/custom types и специализированные FU

- **Владелец:** Core Semantic Core owns types, conversion, overflow/fault semantics and BIR. Core scheduler/bindings owns FU choice and latency model. Studio owns format/FU configuration view and diagnostics. HWBridge captures actual SDK, refs, flags and compiler inputs under current contract.
- **Приоритет:** P1, не блокирует P0 8080. Specialized multi-cycle FU следует после contracts FG-05 allocation и FG-06 scheduling.
- **Текущая → целевая поддержка:** scalar integer lowering существует в поддерживаемых формах. Для `uint` и `ulong` деление на константу 2^k даёт логический сдвиг на k, остаток даёт побитовое И с 2^k − 1. В BIR и прямом HWIR допустимы 1 ≤ k < ширины типа, включая checked. Отдельно проверяются преобразования. Знаковые, nullable и перегруженные операции в этот профиль не входят. Структурные numeric/FU blocks и selected scalar profiles не доказывают автоматическое C# lowering. General IEEE float/double не подтверждены. Сначала type-level fixed-point и bounded custom operators, затем FP32/64 только после определения exception/rounding model, затем dedicated multi-cycle FU.
- **FG-02/10 · C159.** Для инициализированных локальных переменных `uint` и `ulong` допустимы `/=` и `%=` на константу 2^k при 1 ≤ k < ширины типа. В CFG и при встраивании помощников обновляется текущее SSA-значение. Требуются тождественные входное и выходное преобразования. Проверки checked-преобразований сохраняются. Анализ маски индекса FG-04 ограничен `uint`.
- **Входы:** Roslyn-bound source type/operator, widths/signedness, scale/rounding, overflow/checked fault policy, target FU set, operation latency/occupancy/throughput, pipeline acceptance, resource sharing policy, clock constraints и точные backend capabilities.
- **Семантические инварианты:** ширина и signedness сохраняются через BIR, optimizer, interpreter, scheduling и HWIR. Fixed-point определяет scale, rounding, saturation/wrap/fault. Floating-point profile задаёт NaN, infinities, signed zero, subnormals, rounding и exception semantics. Operator overload сохраняет выбранную Roslyn-bound method semantics. Resource binding не меняет observable result/fault order.
- **Рабочие подмножества:** (1) typed fixed-point and bounded custom types with canonical BIR ops; (2) specialized integer/DSP multi-cycle FU with exact latency/resource reservation; (3) optional binary32; (4) optional binary64 и vector/SIMD с target/resource policy. Делегаты/dispatch допустимы только конечным статически известным набором уже admitted operators после FG-15. Обычный C# dynamic/virtual dispatch не считается покрытым.
- **FIR/FFT/stencil и rate:** специализированный DSP primitive не означает автоматическое распознавание алгоритма из C#. FIR/FFT planner требует собственных доказуемых dataflow/loop subset. Stencil line buffer относится к memory banking FG-11. Rate-driven scheduling реализуется отдельным финальным milestone FG-09-rate после FG-09-channel и этой базовой фазы FG-10-base, с минимум FG-07. FG-10-base не зависит от FG-09-rate.
- **Межрепозиторный переход:** Core producer выдаёт versioned semantic profile, operation set, type metadata и FU/resource plan с BIR identity. Core владеет контрактом. Studio Integration reader подтверждает descriptor/exact pins до capability writer. Нет capability — Unsupported/NotRun; Core отказывает или применяет документированный совместимый профиль. HB не выводит поддержку арифметики из SDK capture. Общий reader-first переход — [Реестр переходов](00-capture-studio.md#contracts).
- **Приёмка:** differential exact bit-pattern/value/fault oracle по операциям, ширинам, target и corner cases; BIR evaluator ↔ emitted HWIR/RTL equivalence; FU latency/occupancy соответствуют scheduler calendar. Никакого скрытого combinational fallback или потери precision. Внешний synthesis/PPA — отдельный результат.
- **Диагностика:** указать type/operator/conversion, semantic profile и отвергнутый FU. Не менять checked behavior, precision или fault ordering молча. Имя внешнего IP само по себе не подтверждает эквивалентную арифметику.
- **Evidence:** [Compiler Domain](../../current/COMPILER_DOMAIN.md), [Hybrid CPU state contracts](../../../src/CircuitWeave.HybridCPU/HybridCpuStateContracts.cs), [ModuloScheduling.cs](../../../src/CircuitWeave.Orchestration/ModuloScheduling.cs), [FunctionalUnitReservation.cs](../../../src/CircuitWeave.Contracts/FunctionalUnitReservation.cs), [HWIR](../../../src/CircuitWeave.HWIR). [Core/HB F24](../RepairPlan/handoff-core-hb.md) фиксирует source-reviewed calendar и открытый вопрос cross-kind backing contention. [Studio F37](../RepairPlan/handoff-studio.md) описывает S03 lineage blocker.
- **Репозиторные границы:** Core — semantic support/synthesis/export contract; HB — actual inputs и context; Studio Integration/UIv2 — settings, diagnostics, visualization/export для S01–S08. Versioned reader первым; при отсутствии capability — explicit refusal и NotRun, без подмены Standard/ExtendedLocal либо qualification.
- **P0 CPU и отсрочка:** Intel 8080 начинает с fixed-width integer semantics, необходимых Cpu.Step. FP, SIMD и DSP не блокируют. После CPU определить HybridCPU-v2 entry criteria по BIR coverage, state/memory effects, scheduler/resource limits и подтверждаемым target inputs. Внешняя программная модель не объявляет автоматическую поддержку, пока её constructs не проходят тот же admission и evidence.
- **RepairPlan/QualificationTrustPlan:** Standard/ExtendedLocal остаётся самостоятельным маршрутом. StrictIndependent требует применимых G1–G5, независимо полученных expected pins, корреляции исходной попытки, подписанных receipts и scoped verdict. Protected/remote требует authority/runtime evidence. Physical FPU/DSP/PPA — pinned tools, constraints, reports и independent receipts. COST — paired workload/cohort. Runtime, qualification и physical checks без факта исполнения имеют NotRun.
- **Блокер/ближайший результат:** Core semantic profile и exact oracle; Core scheduler calendar; Studio reader; Host same-attempt pins; target-specific FU latency owner. Ближайший результат — fixed-point operation profile с typed BIR, exact semantic oracle и одним timing-aware multi-cycle FU schedule.
- **Проверки:** сценарий приёмки добавить в `docs/TEST_TODO.md` со статусом NotRun. В этом плановом проходе сборки и runtime не выполнялись.

### C237 · FG-10/02 · T11 · signed constant powers of two

Signed Int32/Int64 division and remainder by positive constant powers of two use sign bias to preserve truncation toward zero. Initialized by-value local updates and owned helper paths retain identity conversions. Checked and unchecked contexts agree for these divisors. General division and MinValue/-1 remain outside this extension. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C237 vectors](../../TEST_TODO.md#c237--fg-020410--t11m01--syntheticnotrun).

### C243 · FG-10/02/04 · T11/M01 · negative powers of two

Signed Int32/Int64 division and remainder by a negative constant `-2^k` for `k>=1` use the positive-magnitude bias proof. The quotient changes sign and the remainder retains the dividend sign. The minimum signed divisor is included. Zero and -1 require existing separate handling. BIR, transaction and bounded HWIR paths share the admission rule. Nonnegative masked Int32 indices receive the low-bit bound for remainder only. Status `SourceReviewed`, QA `Synthetic/NotRun`. [C243 vectors](../../TEST_TODO.md#c243--fg-100204--t11m01--syntheticnotrun).


### C344 · FG-10/02 · T13 · checked identity conversion

`BehavioralScalarExpressionLowerer` now routes built-in identity conversions through the existing `Copy` BIR path regardless of the surrounding checked context. The conversion must remain non-user-defined, non-lifted at the Roslyn operation level and preserve exact operand/result type identity, so no value, width, signedness or fault behavior changes. Other checked conversions retain their existing conversion rules. Status SourceReviewed, QA Synthetic/NotRun.


### C345 · FG-10/02 · T13 · checked integral bitwise operations

The scalar lowerer and `RoslynMemoryIndexDataflow.PureIndexValue` admit checked built-in integral `&`, `|` and `^` through the existing binary opcode and finite-cell paths. These operations have no arithmetic overflow effect, so width, signedness, operand order and fault behavior remain unchanged. Checked add, subtract, multiply, division, remainder and unsupported lifted or overloaded forms retain their existing specialized gates or refusal. Status SourceReviewed, QA Synthetic/NotRun.


### C346 · FG-04/10 · M01/T13 · checked compound bitwise updates

Checked built-in local `&=`, `|=` and `^=` now pass the existing pure-index update gate and reuse the finite-cell transfer. These operators do not introduce arithmetic overflow. Checked `+=`, `-=`, `*=` and division updates retain their previous bounded or refusal paths. Status SourceReviewed, QA Synthetic/NotRun.


### C347 · FG-02/04/10 · M01/T13 · checked compound bitwise lowering

Checked integral local `&=`, `|=` and `^=` now use the same validated scalar binary lowering as unchecked forms when Roslyn reports exact target/value/result types and identity in/out conversions. No arithmetic fault or storage update ordering is introduced. Status SourceReviewed, QA Synthetic/NotRun.


### C348 · FG-03/04/10 · M01/T13 · checked bitwise transaction locals

The transaction boundary now consumes validated checked integral local bitwise assignments through the existing `LocalUpdate` opcode mapping. No new fault, port or commit behavior is introduced. Status SourceReviewed, QA Synthetic/NotRun.


### C349 · FG-04/10 · M01/T13 · checked constant byte-bank bitwise update

Checked byte-bank bitwise compound updates now use the existing zero-extend, binary opcode and truncate path when a constant promoted RHS is bounded to `0..255`. This proof does not alter storage identity, visibility or commit order. Status SourceReviewed, QA Synthetic/NotRun.


### C350 · FG-04/10 · M01/T13 · checked byte-bank identity arithmetic

Checked byte-bank identity arithmetic with constant `+= 0`, `-= 0` or `*= 0/1` now uses the existing zero-extend, operation and truncate path because the result remains in byte range. Status SourceReviewed, QA Synthetic/NotRun.


### C353 · FG-02/10 · T01/T13 · checked scalar admission

Shared Roslyn predicates admit exact built-in scalar identity conversions and checked integral bitwise operations. Preflight, helper ownership, memory analysis, scalar lowering and the direct BoundedRoslynHardwareFrontend path use the predicates. Compound forms require identity in/out conversions. Checked value-changing arithmetic and overloaded operators retain their existing restrictions. SourceReviewed, Synthetic/NotRun.


### C364 · FG-02/04/10 · T01/T13/M01

IsSafeCheckedNarrowUpdate proves checked 8/16-bit storage updates before scalar truncation or byte-bank commit. Arithmetic right shift is safe for any count. Unsigned right shift and AND admit dynamic Int32 RHS for unsigned storage. For signed logical right shift the masked constant must be zero or at least 25 for sbyte and 17 for short. Left shift permits only a zero masked count. Other accepted constants must preserve the storage range. SourceReviewed, Synthetic/NotRun.


### C365 · FG-02/03/10 · T01/T13

PackedStateExecutableGraph.LocalUpdateTarget admits standalone checked narrow updates through C364 and exact checked integral or Boolean bitwise updates. PackedStateSsaBuilder.LowerAssignedValue handles exact checked bitwise operations with identity conversions. Checked overflow, lifted and unsupported forms retain refusal. Packed storage identity and evaluation order remain unchanged. SourceReviewed, Synthetic/NotRun.
