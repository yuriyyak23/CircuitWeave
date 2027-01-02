# QualificationTrustPlan · текущая очередь

Независимая квалификация идёт параллельно с функциональной модернизацией. Текущие реализации ведут [CWFunctionalGapPlan](../CWFunctionalGapPlan/README.md) и [RepairPlan CURRENT](../RepairPlan/CURRENT.md). Ревизии, владельцев и доступные артефакты сверяй по ID и версии в [Core/HB](../RepairPlan/handoff-core-hb.md) и [Studio](../RepairPlan/handoff-studio.md). Профили определяет [ADR-0031](../../adr/ADR-0031-optional-qualification.md).

| Продвижение | Значение для PQ |
|---|---|
| F00/C2 · Core export и readers HB и Studio Contracts для cw.nop-reader-ready/v1 | Handoffs фиксируют готовность в исходниках. Studio сохраняет CandidateOnly и выключенную capability. Следующий вход — независимый Host ExpectedContext и один и тот же артефакт для обоих читателей. Совместное исполнение в записи C2 не подтверждено. |
| CW‑S2 · LocalHost package | Handoff фиксирует проверенные joins пакета и отказ LOCAL_AUTHORITY_NOT_PRODUCTION до CAS. Для допуска требуется production Host bundle исходной попытки с approved pins, custody и принимающим контрактом. |
| Whole CPU, guarded RAM, elastic и Native/CIRCT | Функциональные readers и отдельные source/build результаты дают точки для сверки subject и raw evidence. Независимые SEM-векторы, календари, Host captures и physical collateral принимаются по соответствующему пакету. |
| P2, retention/recovery и COST | Live ExpectedContext, durable CAS/ACK, custody и сопоставимая pinned cohort остаются отдельными результатами приёмки. |

## Следующий открытый пул

| ID и владелец | Зависимость и ближайший проверяемый результат |
|---|---|
| [PQ‑01/02/05/06](02-authority.md) · Governance, Deployment, CA, Core и Studio | [Матрица угроз](PQ-01-threat-control-evidence-matrix-v2.md) готова к owner review. Нужны подписанные решения о ролях, custody и quorum, независимые expected pins и approved credentials. Сверить точные байты и tuple по [форме PQ‑02](PQ-02-role-binding-owner-response.md). |
| [PQ‑18](02-authority.md#pq-18-ротация-и-отзыв) · Governance, Host и CA | Нужны источник live authority, подписанный required set и revocation semantics. Сверить scope, freshness и обязательные строки по [форме resolver](PQ-18-status-resolver-owner-response.md). |
| [PQ‑03/04/09–11](03-deployment-capture.md) · Deployment, HB, независимый observer и Core | G1 ждёт утверждённые manifest/controller и pins. G2 ждёт утверждённый профиль наблюдения, полноту интервала и same-attempt trace. Сверить [capture checklist](PQ-09-capture-checklist.md) и [owner packet](PQ-10-reader-contract-owner-decisions.md) с доступными readers. |
| [PQ‑07/08/12/19](04-protected-host.md) · Host, Studio и Deployment | Свести approved pins обеих сторон, issuer provenance, lease и receipt одной сессии по [D1–D6](PQ-07-08-v3-closure-crosswalk.md). Protected и remote требуют отдельных подтверждений. |
| [PQ‑13–16](05-physical.md) · Publishing, Architecture/IP/EDA и verifier | Нужны утверждённые inventory grammar, independent custody и исходные physical/supplier artifacts. Проверить нециклическую привязку root, подписи и custody по [форме](PQ-13-16-version-approval-form.md). |
| [PQ‑17/20](06-verdict.md) · независимый verifier и Publishing | Нужны подписанные receipts для применимых G1–G5 и исходный subject. Ближайший результат — проверка входного пакета по [scoped verdict schema](PQ-17-20-scoped-verdict-schema.md). |
| [UI readiness](01-ui-v2.md) · Studio Integration/UIv2 | Сверить projection с Host ExpectedContext и applied receipt. Показывать requested/applied, capability, CandidateOnly и недостающие свидетельства раздельно. |
| [COST1/2](PQ-COST-intake.md) · Core/HB, Deployment и verifier | Нужны pinned workload, original-attempt receipt и D1–D7. Сверить [intake](PQ-COST1-owner-input-intake-v1.md) до измерения или сравнения. |

Gate outcomes ведутся по конкретным revision/configuration, scope и attempt. BuildConfirmed, ReaderReady, WriterReady, Integrated, обычный Local и синтетические проверки сохраняют исходную область применимости. Для независимого verdict нужны independent authority, expected pins, корреляция одной попытки и signed receipts. При нехватке входов указывай Blocked или EvidenceUnavailable и отдельно отмечай фактическое исполнение как NotRun. G1–G5, protected, remote, physical и COST оцениваются отдельно.

[Рабочий порядок](WORK_PROMPT.md) · [Очередь проверок](../../TEST_TODO.md) · [Заявки PQ](PQ-six-chat-test-intake.md) · [Результаты проверок](PQ-six-chat-test-results.md) · [История разработки](../archive/QualificationTrustPlan/README.md)
