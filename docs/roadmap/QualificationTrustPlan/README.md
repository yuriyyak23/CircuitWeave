# QualificationTrustPlan · текущий статус

Этот план ведёт независимую квалификацию поверх функционального [RepairPlan](../RepairPlan/README.md). Локальная сборка, `CandidateOnly`, синтетический артефакт или обычный Local не дают статусов `WriterReady`, `Integrated`, StrictIndependent, G1–G5 или PQ verdict.

## Текущая граница доказательств

- Core: semantic reader и `cw.nop-reader-ready/v1` export имеют source/build/refusal evidence на ревизии `917faf5e3c1f62ad3e3ad536e1898cc04d2197a2`.
- Studio Integration: boundary/caller остаются `CandidateOnly`; актуальная ревизия `0376e142a9f7635104bd4014ded0eb942082192e`.
- HardwareBridge: raw-byte reader и typed refusals есть на `c603dabee94d6968bdd13f5d2a788d882c6e8bcf`; same-attempt Host bundle с OwnerId, CustodyId, source/canonical artifacts и approved pins отсутствует.
- CW-S2: capture содержит AttemptId/LeaseId/deadline, но не полный custody/export bundle. Production admission, runtime, CAS/ACK, Pair и qualification — `NotRun` или `Blocked` по конкретному ID.

Старые hashes и статусы в PQ-отчётах являются attempt-scoped historical inputs. Они не заменяют этот baseline и не повышают текущие статусы.

## Открытые пулы

1. **PQ-01 threat model** — Core/governance: versioned control/evidence matrix, без активации authority.
2. **PQ-02 role/pin schema** — Deployment/Core/Studio: issuer, verifier, audience, expiry, nonce, correlation и независимые expected pins.
3. **PQ-07/08 transport reader** — Host/Studio: TLS/mTLS, DER pins, challenge, ExpectedContext и one-consume contract; writer только после approved credentials.
4. **PQ-09/10 capture и observer** — HB/Core: one-attempt inventory, ordered digest, unavailable-event semantics.
5. **PQ-13–16 physical evidence** и **PQ-17/20 verdict schema** — готовить шаблоны, не выдавая verdict.
6. **UI-RP readiness projection** — Studio Integration/UIv2: показывать readiness и missing evidence отдельно от qualification.
7. **COST intake** — Core/HB/Deployment: workload и paired cohort после pinned production inputs.

External CA/mTLS, independent expected pins, observer, protected Host custody, signed receipts и independent verdict отсутствуют. Standard/ExtendedLocal и StrictIndependent ведутся раздельно; отсутствие capability даёт typed refusal.

См. [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md), [Core/HB handoff](../RepairPlan/handoff-core-hb.md), [Studio handoff](../RepairPlan/handoff-studio.md) и [ADR-0031](../../adr/ADR-0031-optional-qualification.md).
