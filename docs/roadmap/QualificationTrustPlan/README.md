# QualificationTrustPlan · актуальная очередь

QualificationTrustPlan ведёт независимую квалификацию поверх функционального [RepairPlan](../RepairPlan/README.md). Наличие Local Integrated, CandidateOnly или build evidence не выдаёт StrictIndependent, G1–G5 или PQ verdict.

## Быстрый разблокированный пул

1. **PQ-01 threat model draft** — Core + governance. Сверить текущие policy readers с угрозами и оформить versioned control/evidence matrix. Выход — draft с владельцами, без активации authority.
2. **[PQ-02 role and pin schema](PQ-02-role-pin-schema.md)** — Deployment + Core + Studio. Зафиксировать issuer, verifier, audience, expiry, nonce, correlation и независимые expected pins. См. [schema freeze checklist](PQ-02-schema-freeze-checklist.md), [schema-decision handoff package](PQ-02-schema-decision-handoff.md), [approval package checklist](PQ-02-approval-package-checklist.md), [final approval readiness](PQ-02-final-approval-readiness.md), [external-input register](PQ-02-external-input-register.md), [closure summary](PQ-02-external-input-closure-summary.md) и [PQ-02 ↔ PQ-07/08 ↔ PQ-18 reader cross-reference](PQ-02-pq07-pq18-reader-cross-reference.md). Выход — schema и refusal rules.
3. **PQ-18 rotation/refocation design** — CA + Host + Studio. Описать двухпоколенческое окно, lease shutdown, session revoke и recovery. Выход — versioned runbook.
4. **PQ-10 observer contract** — HB governance + independent observer. Зарегистрировать coverage, unavailable events, limits, ordered digest и loss semantics. Live trace ждёт G1 tuple и observer adapter.
5. **PQ-09 capture checklist** — HB observer + Core. Подготовить inventory process keys, resolver, environment, reads, analyzers, generated output, gaps и closure для одной attempt. См. [PQ-09 checklist](PQ-09-capture-checklist.md).
6. **PQ-07/08 transport reader** — Host + Studio. Сверить TLS/mTLS contract, DER pins, challenge, ExpectedContext и one-consume semantics. Подготовленный reader contract: [PQ-07/08 reader contract](PQ-07-08-reader-contract.md). Подключение writer возможно после approved credentials.
7. **PQ-13–16 physical evidence intake** — Architecture, IP, EDA, Release. Подготовить шаблон subject digest, intent, supplier package, runtime lock, constraints, reports и independent observer receipt. См. [PQ-13–16 evidence template](PQ-13-16-evidence-template.md).
8. **PQ-17/20 verdict schema** — Independent verifier + Publishing + Studio. [Schema v1](PQ-17-20-scoped-verdict-schema.md) определяет immutable fields, evidence IDs, G1–G5/COST rows, scope, expiry, signer и refusal semantics. Статус `Proposed`/`Blocked`; verdict не выдан.
9. **UI-RP-01…24 readiness projection** — Studio Integration/UIv2 owner. Отображать requested/applied policy, readiness, missing evidence и CandidateOnly отдельно от qualification. См. [readiness projection matrix](PQ-UI-RP-readiness-matrix.md) и [external input register](PQ-UI-RP-external-input-register.md). Не включать capability без provider.
10. **COST qualification intake** — Core/HB + Deployment. Зафиксировать workload, paired baseline/follow-up, machine/cache, warmup, repeats, correlation UUID и raw counters. Измерение начинается после pinned cohort.

Пункты 1–5 и 7–8 можно вести параллельно при одном редакторе каждого файла. Пункты 6 и 9 зависят от schema/pins. PQ-20 зависит от G1–G5 evidence.

## Внешние блокеры

Нет утверждённых deployment/controller manifests, independent expected pins, CA/mTLS credentials, observer adapter и same-attempt trace. Нет protected Host containment evidence, signed receipts, supplier/physical collateral и independent verdict. Native/Race, remote execution и runtime qualification остаются NotRun. Эти статусы нельзя закрывать локальными hashes, обычной Local authority или повторным запуском.

## Правила доказательств

Статусы `Proposed`, `ReaderReady`, `WriterReady`, `Integrated`, `BuildConfirmed`, `Blocked`, `EvidenceUnavailable` и `NotRun` относятся к конкретному ID, revision, policy, attempt и scope. Храни exact bytes/length/SHA, owner, role, correlation, pins, limits и refusal. Отсутствие обязательного evidence даёт Incomplete или Blocked. Standard/ExtendedLocal и PQ ведутся раздельно.

См. [01 UIv2](01-ui-v2.md), [02 Authority](02-authority.md), [03 Deployment/Capture](03-deployment-capture.md), [04 Protected Host](04-protected-host.md), [05 Physical](05-physical.md), [06 Verdict](06-verdict.md), [RepairPlanErrorsTask](../RepairPlanErrorsTask/README.md) и [ADR-0031](../../adr/ADR-0031-optional-qualification.md).
