# PQ-02 · Role and pin schema v1

Статус этого документа: `Proposed` и `Blocked`. Он фиксирует wire/schema и отказы для будущей независимой authority; не выдаёт полномочия, не содержит credentials и не активирует StrictIndependent.

## Контекст и границы

| Поле | Значение |
|---|---|
| ID | `PQ-02` |
| Owner | Deployment (issuer/controller), Core (consumer/refusal), Studio (reader/verifier handoff) |
| Schema | `cw.qualification.role-pin/v1` |
| Core revision | `fb14dc894e8575fa357df9a5c48bbfc1c842d126` |
| HardwareBridge revision | `add92ff373951a41771e220d9dcc04cf1c284b41` |
| Studio handoff revision | `5f5e585` (последний названный в handoff; точный live provider не подтверждён) |
| Status | `Proposed` / `Blocked` |
| Required inputs | approved deployment/controller manifest, issuer key reference, verifier identity, CA/mTLS references, independently obtained expected pins, trusted clock/revocation result |
| Limits | one invocation per nonce; one audience; bounded expiry; no key material in payload/logs; exact byte length and SHA-256 for every pin source |
| Validation | документный review only; build, runtime, tests, smoke и restore — `NotRun` |

Текущие handoff-журналы подтверждают, что Host-owned live `ExpectedContext`, независимые raw receipt/observation pins и same-attempt transport ещё не предоставлены. Поэтому эта схема не меняет existing Standard/ExtendedLocal и не разрешает writer activation.

## Роли и разделение обязанностей

Роли независимы по ключам и журналам. Один субъект может совмещать роли только в Standard/ExtendedLocal; для PQ issuer, producer, verifier и decision publisher должны быть различимы и явно указаны.

| Role | Выдаёт/делает | Не может доказывать своим заявлением |
|---|---|---|
| `deployment-controller` | утверждает deployment tuple, audience и policy version | независимость pins, если они получены из producer output |
| `issuer` | проверяет approved policy/scope, выдаёт challenge и подписанный grant | корректность producer/verifier результата |
| `producer` | выполняет compile/capture и предоставляет producer documents | независимый expected pin или verdict о себе |
| `verifier` | получает expected pins по отдельному каналу и проверяет exact attempt | pin, вычисленный из receipt producer |
| `studio-reader` | удерживает одноразовый admission и отображает результат | authority или qualification verdict |
| `decision-publisher` | публикует immutable verdict после verifier evidence | замену отсутствующего verifier evidence |
| `ca/endpoint-owner` | подтверждает credential chain, endpoint и revocation | pin из текущего handshake без заранее утверждённого reference |

Issuer и verifier должны иметь разные `roleId` и независимые key references для одного PQ attempt. Core и Studio только fail-closed потребляют grant/receipt; они не синтезируют issuer, verifier, nonce, pins или verdict.

### Reader-first ownership matrix

| Artifact / decision | Владелец записи | Reader обязан проверить | Custody boundary |
|---|---|---|---|
| approved deployment tuple | `deployment-controller` | policy/version, audience, scope и exact manifest digest | controller → issuer; producer не может переписать tuple |
| launch selection | `launcher` | выбранный tuple, invocation/attempt и expiry до запуска | launcher → Host `ExpectedContext`; не является pin issuer |
| grant/challenge | `issuer` | signature, issuer chain, nonce state и one-shot consume | issuer → addressed audience; ключи остаются вне payload |
| expected-pin set | `pin-issuer` + `independent-verifier` | sourceRole, exact length/SHA, independent source reference и correlation | pin source → verifier → bounded receipt; producer получает только the grant-bound digest |
| endpoint credential references | `ca/endpoint-owner` | chain, EKU/SAN, revocation и independently pinned DER reference | protected store → Host/Studio endpoint; handshake не создаёт expected pin |
| applied/readiness projection | `studio-reader` | same-attempt context, refusal code, expiry and one-consume state | Studio сохраняет reference/metadata, не secret bytes |
| final qualification decision | `decision-publisher` | verifier evidence, required rows, scope and signer | verifier receipt → immutable verdict; Core/Studio не могут заменить missing evidence |

`pin-issuer` — отдельная обязанность от grant `issuer`; пока deployment не назвал и не одобрил этот источник, expected pins имеют `EvidenceUnavailable`. Reader не принимает producer receipt, текущий TLS handshake, локальный hash или UI state как custody proof.

## Канонический envelope

Payload кодируется как canonical UTF-8 JSON без BOM. Подпись считается по exact UTF-8 bytes поля `signedPayload`; поля вне payload не имеют полномочий. Все UUID — lowercase RFC 4122, все timestamps — UTC RFC 3339 с `Z`, digest — lowercase `sha256:<64 hex>`, если не указано иное. Неизвестные поля и повторяющиеся ключи отвергаются до проверки подписи.

```json
{
  "schema": "cw.qualification.role-pin/v1",
  "issuer": {"roleId": "deployment-controller", "keyRef": "<opaque-reference>"},
  "verifier": {"roleId": "independent-verifier", "keyRef": "<opaque-reference>"},
  "audience": "<approved-host-or-studio-audience>",
  "policy": {"id": "<policy-id>", "version": "<version>"},
  "invocation": "<uuid>",
  "attempt": "<uuid>",
  "correlation": "<uuid>",
  "issuedAt": "<utc-rfc3339>",
  "expiresAt": "<utc-rfc3339>",
  "nonce": "<single-use-opaque-value>",
  "scope": {"operation": "compile-and-qualify", "subject": "<subject-digest>"},
  "expectedPins": [
    {"name": "deployment.manifest", "sourceRole": "deployment-controller", "digest": "sha256:<64-hex>", "length": 0},
    {"name": "runtime.toolchain", "sourceRole": "pin-issuer", "digest": "sha256:<64-hex>", "length": 0},
    {"name": "source.input-set", "sourceRole": "pin-issuer", "digest": "sha256:<64-hex>", "length": 0},
    {"name": "producer.output", "sourceRole": "independent-verifier", "digest": "sha256:<64-hex>", "length": 0}
  ],
  "signedPayload": "<canonical-payload-bytes-reference>",
  "signature": {"alg": "<approved-signature-algorithm>", "value": "<opaque-signature>"}
}
```

`issuer`, `verifier`, `audience`, `invocation`, `attempt`, `correlation`, `issuedAt`, `expiresAt`, `nonce`, `policy`, `scope` и ordered `expectedPins` обязательны. `length` — число байтов именно того exact source, чей digest указан; нулевое значение в примере — placeholder и не является допустимым live pin. Реальная schema registry должна заменить placeholder на утверждённые bounds и algorithm/key references до `WriterReady`.

## Независимые expected pins

Expected pins выдаются и доставляются отдельно от producer receipt/documents. Для каждого pin хранится `name`, `sourceRole`, exact byte `length`, `digest`, acquisition time, source reference и correlation. Expected pin и его provenance должны поступать по утверждённому независимому каналу, отдельно от представленных producer доказательств. При проверке независимо закреплённые subject bytes могут совпадать с представленными producer bytes; само совпадение не доказывает независимость источника pin. Если независимый канал недоступен, pin имеет статус `EvidenceUnavailable`, а операция отказывается.

Минимальный v1 pin set:

1. `deployment.manifest` — утверждённый controller/deployment tuple: image, binary, SDK, RID, paths, flags и isolation boundary.
2. `runtime.toolchain` — независимо измеренные runtime/compiler/tool identities и версии.
3. `source.input-set` — source, references, generated inputs и ordered compiler input closure.
4. `producer.output` — ожидаемый output/receipt digest, полученный verifier или утверждённым witness после фиксации attempt.

Для protected/physical профилей дополнительные pins (RTL, ROM, constraints, supplier package, observer trace и verdict evidence) добавляются только новой schema version или утверждённым extension registry; молчаливый downgrade запрещён.

## Freshness, one-shot и correlation

`nonce` уникален в пределах issuer + audience + policy и атомарно переходит `issued → consumed` перед запуском. Повторный consume, recovery с другим attempt или reuse после expiry отказывается. `expiresAt` должен быть позже `issuedAt`, лежать в утверждённом максимальном окне и проверяться по trusted clock; clock unavailable/rollback даёт отказ. `invocation`, `attempt` и `correlation` должны совпадать во всех issuer grant, Host `ExpectedContext`, producer receipt, verifier receipt и Studio admission. Любое несовпадение scope, subject или audience даёт отказ до compile/publication.

Reader сравнивает tuple `(schema, policy.id, policy.version, audience, invocation, attempt, correlation, scope.operation, scope.subject, nonce, expiresAt)` по exact canonical values. Pin records дополнительно связываются с `(name, sourceRole, length, digest, correlation)` и ordered position; отсутствие поля, duplicate или повторное вычисление correlation из другого документа — отказ. `claim`, `snapshot`, `request` и `manifest` digest могут входить в `scope.subject`, но не заменяют `invocation`/`attempt` и не разрешают cross-attempt recovery.

## Refusal rules (fail closed)

| Код | Условие | Результат |
|---|---|---|
| `PQ02_SCHEMA_UNKNOWN` | неизвестный schema/version или algorithm | schema reader: typed refusal; capability остаётся unavailable |
| `PQ02_SIGNATURE_INVALID` | подпись, keyRef, issuer chain или revocation не подтверждены | grant reader: refusal; не логировать ключи |
| `PQ02_ROLE_COLLISION` | issuer/producer/verifier/decision publisher нарушают required separation | refusal; никакого auto-downgrade |
| `PQ02_AUDIENCE_MISMATCH` | grant адресован другому Host/Studio/session | audience reader: refusal |
| `PQ02_SCOPE_MISMATCH` | operation, policy, subject, deployment или isolation не совпадают | scope reader: refusal |
| `PQ02_EXPIRED` | expiry прошёл, issuedAt в будущем или trusted clock недоступен | freshness reader: refusal |
| `PQ02_NONCE_REPLAY` | nonce уже consumed, повторно выдан или recovery использует чужой nonce | consume reader: refusal; сохранить replay evidence ID |
| `PQ02_CORRELATION_MISMATCH` | invocation/attempt/correlation различаются между документами | binding reader: refusal; не публиковать частичный результат |
| `PQ02_PIN_MISSING` | обязательный expected pin отсутствует, duplicate или имеет placeholder/нулевую длину | pin reader: `EvidenceUnavailable` + refusal |
| `PQ02_PIN_SOURCE_NOT_INDEPENDENT` | pin извлечён из producer receipt/handshake/current output вместо отдельного approved source | custody reader: refusal |
| `PQ02_PIN_MISMATCH` | exact length или SHA-256 не совпадает | pin reader: refusal; не пытаться заменить pin локальным hash |
| `PQ02_REVOCATION_UNKNOWN` | issuer, verifier, endpoint или session revocation нельзя проверить | revocation reader: refusal |
| `PQ02_DOWNGRADE` | предлагается продолжить Standard/ExtendedLocal как будто это PQ verdict | refusal of PQ; functional profile может сохраняться отдельно |
| `PQ02_EVIDENCE_INCOMPLETE` | отсутствуют same-attempt receipt, observer tuple или required collateral | evidence reader: `Incomplete`/`Blocked`; writer не активировать |

Ошибки должны возвращать typed code, schema/version, correlation и bounded evidence reference. Не возвращать private key, credential bytes, raw secret, необработанный handshake или произвольный stack dump. Не считать отказ verifier/issuer временным разрешением и не повторять consume автоматически.

## Acceptance and handoff

`ReaderReady` возможен только после read-only проверки canonical parsing, role separation, pin independence и refusal mapping на названных ревизиях. `WriterReady` требует approved manifests, credentials/revocation source, live Host `ExpectedContext`, independent expected pins и same-attempt receipt transport. `Integrated` требует реального прохода одной pinned attempt с verifier evidence и bounded refusal record. На текущем срезе эти входы отсутствуют: PQ-02 остаётся `Proposed`/`Blocked`, а build, runtime, tests, smoke и restore — `NotRun`.
