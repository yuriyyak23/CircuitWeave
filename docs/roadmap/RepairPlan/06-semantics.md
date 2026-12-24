# 06 · Семантика и BIR

## SEM1/SEM2 · приёмка после ADR-0031

Изменения профиля не должны менять BIR. Сравнить путь формирования snapshot и ключей до lowering с [матрицей инвалидации](../../adr/ADR-0031-optional-qualification.md). В MemoryBoundaryCheckpointCodec и MemoryBirPersistence проверять version, symbol, source и ordered metadata до materialization. Производственный архив должен включать исходную попытку, ожидаемый canonical graph и пределы. Повторить для alias/effects и разных ветвей CFG. Синтетические v2/v3 относятся к указанным в QA ревизиям. Независимая аттестация исполнения вынесена, функциональная матрица ниже сохраняется.

<a id="sem1"></a>
<a id="sem2"></a>
Вход, архив и replay связывают snapshot, ordered source/metadata bytes, точный symbol, semantic profile и версию BIR. Проверка обязательна до materialization в MemoryBoundaryCheckpointCodec и MemoryBirPersistence, далее в scheduler, verifier и export. Покрыть alias/effects, memory dependencies, типы/ширины, mixed use, folded и controlled overlap, limits. Приёмка требует production snapshot-bound архива с ожидаемым canonical graph. Исторический synthetic archive не закрывает production replay. Смена evidence identity меняет assessment, изменения inputs/SDK/backend/constraints инвалидируют зависимые стадии по ADR.

### 2026-12-23 — SEM1 · paired Local scalar profile evidence

Compared the existing Standard attempt `aa003772-9e60-4dc1-8542-d4c79753088e` and ExtendedLocal attempt `4f8a94b4-ddc7-4dbe-827d-a689ae63dd89` (Core `1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb`, net11.0 Release SDK 11.0.101). Policy SHAs differ (`790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4` and `ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b`). The ordered SHA vectors for 9 sources, 176 metadata references and 0 generated files match. Both report `hwp-scalar-v1`, semantic snapshot `840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478`, symbol `a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab` and validator `45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b`.

`Get-FileHash -Algorithm SHA256` confirmed exact companion `54b4d6bb79145b7aa92107e4c37f8235f978c16236df384b61223a5d88f66c75`, scalar HWIR `03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191` and design index `c90dda2756a2ccc2d4fe96d73c3581365000f9ac9be4a8eaefa1263a9606bac5` bytes across both attempts. The scalar receipt marks SourceAdmission and HardwareIrValidation Completed, and IndependentVerification and RtlEmission NotRun. Studio caller currently constructs mandatory Passed rows as literals. The earlier acceptance therefore proves transport, pinning and admission, while mandatory check provenance and a production snapshot-bound BIR archive/replay remain open. No new build or execution was required for this comparison.

### 2026-12-23 — current gate · mandatory check provenance

Status `Blocked` for capability publication. The historical Standard and ExtendedLocal runs prove same-attempt transport, CAS and reader acceptance. The caller populated mandatory Passed rows without a producer/Host assessment, so those receipts do not establish the verification gate. The two capability files were moved to `.historical` after matching their recorded SHA-256 values. The published paths are absent.

`tools/LiveLocalPublicationCaller/Program.cs` now reads the mandatory check IDs from the pinned policy. It marks identity, integrity and freshness from the live store admission and returns `CWHLS2010 / AppliedRunAuthorityUnavailable` before authorization and CAS if any remaining mandatory execution assessment is unavailable. The Standard live run reached a real CandidateOnly compilation and store admission, then exited 2 with `verification=NotRun`, `publication=NotRun`. Release net11.0 / SDK 11.0.101 caller build with `--no-restore` had 2 CA1416 warnings and 0 errors. ExtendedLocal uses the same gate, with a separate run still pending. Restoring WriterReady and Integrated requires actual mandatory assessment results bound to the same live Host attempt, followed by CAS and reader acceptance.

```jsonl
{"schema":"circuitweave.csharp-hls-local-publication-refusal/v1","status":"Refused","code":"CWHLS2010","requestedMode":"Engineering","requestedProfile":"Standard","requirementsVersion":"1","appliedMode":null,"appliedProfile":null,"authority":"None","reasonCode":"AppliedRunAuthorityUnavailable","compilation":"CandidateOnly","verification":"NotRun","publication":"NotRun"}
{"invocation":"5b249340-1a4b-4f15-a771-a0c721965410","attempt":"6e996e39-8769-4988-a0df-d4984242d75e","claim":"e49dea76-d73a-48dd-913e-aa18da6b49cb","MissingChecks":["csharp-semantics","cfg-ssa-bir","types-widths","effect-order","alias","scheduling","allocation","interfaces","reuse","cancellation","isolation"]}
```

### 2026-12-23 — live admission carries Core stage observations

HB `ReadCompilationTrace` now carries the seven actual ordered rows from the pinned Core scalar result in `LocalCompilationTrace.Stages`, alongside the existing domain invocation and exact raw stages SHA. Old results without the optional trace are still readable. The live Standard caller reported the rows with its bounded refusal. `SourceAdmission` and `HardwareIrValidation` completed, `IndependentVerification` and `RtlEmission` were NotRun. Recomputed SHA-256 over the raw array matched the trace digest. These stage observations do not fill the missing policy check results. Release net11.0 build of HB plus Studio caller with `--no-restore` had seven CA1416 warnings and zero errors. The caller exited 2 with `AppliedRunAuthorityUnavailable`, before authorization and CAS.

```json
{"invocation":"5ebce6ba-8210-4897-9cae-9edb381ca323","attempt":"63562d4e-7bdf-4187-8bf9-80216603ba5b","claim":"5800d883-1022-4b74-8c52-f38c191d34ba","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["csharp-semantics","cfg-ssa-bir","types-widths","effect-order","alias","scheduling","allocation","interfaces","reuse","cancellation","isolation"],"CompilationTrace":{"DomainInvocationId":"93d378ea-72cf-4a26-8c44-fc8273979d67","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — structural revalidation of the retained Actual8080 HWIR

`csharp-hls verify-local-hwir <absolute-hwir-json> <artifact-sha256> <canonical-sha256>` reads at most 8 MiB, checks the raw artifact pin, deserializes canonical HWIR, reruns the same `FailClosedHardwareIrValidator` used by `HardwareCompiler`, and checks the expected domain digest and canonical byte equality. Legacy BridgeHwir `hwir inspect` and `hwir validate` remain on their pinned compatibility route and returned `CWINT0201` without the harness. A combinational-only validator on the first implementation refused the real candidate, so the final path uses the compiler's validator. Core Release net11.0 / SDK 11.0.101 build with `--no-restore` had 897 warnings and zero errors. The final CLI invocation against live attempt `7ab64802-9eea-4bcf-b184-6323b2207491` exited 0 with CandidateOnly and structural validation Passed. The two pins came from the retained scalar stage. Independent verification, publication, production BIR replay and channel-intent acceptance remain open.

```json
{"schema":"circuitweave.local-scalar-hwir-validation/v1","status":"CandidateOnly","artifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","canonicalSha256":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","structuralValidation":"Passed","independentVerification":"NotRun","publication":"NotRun"}
```

### 2026-12-23 — SEM2 · primary source check before bound BIR decoding

`BoundedRoslynHardwareFrontend.ReadMemoryBirEnvelope` now resolves the unique pinned Roslyn owner and rereads the primary source digest before decoding every snapshot-bound memory BIR boundary. Previously, primary source checking was tied to the memory-origin callback, so the bound reader depended on an origin row being present. Cyclic symbol resolution and straight-line symbol/source envelope comparisons remain in the path. Subsequent memory origins reuse the verified source cache and still check their range against the source length. Unbound legacy checkpoints retain their existing lazy source validation.

`dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release -p:TargetFramework=net11.0 --no-restore` passed with 1024 warnings and 0 errors. A live production memory BIR archive/replay with matching ordered metadata and canonical output remains NotRun. The available Actual8080 scalar artifact does not exercise this reader.
Core base HEAD: 1fa3e56020e19b7c8d2b9aea68a075b9a1f3f4eb. Changed MemoryBirPersistence.cs; earlier Local CLI changes remain in the working tree.

### 2026-12-23 — live `types-widths` assessment from the pinned Core validator

Core emits the optional `circuitweave.local-hwir-assessment/v1` object only after its bounded HWIR validator accepts. HB requires that the assessment pins match the actual retained HWIR bytes and the validated canonical digest. Studio caller uses this evidence for structural `types-widths`. Older scalar results without the assessment leave the check unassessed. This check covers the HWIR type, signedness and bit-width rules of the validator. It does not assert C# equivalence or validate alias/effect order, scheduling or allocation.

The Standard Actual8080 attempt completed CandidateOnly compilation and Local admission. `types-widths` was satisfied and ten mandatory checks remained unavailable. The caller exited 2 with `AppliedRunAuthorityUnavailable` before authorization and CAS. Release net11.0 / SDK 11.0.101 builds with `--no-restore`: Core CLI 897 warnings and 0 errors, HB plus Studio caller 7 warnings and 0 errors. Core source provenance pins the base `src` tree and the SHA-256 of its tracked working-tree patch in a source manifest, distinct from the Core CLI image SHA.

```jsonl
{"producerImageSha256":"dbd6ed77cc39c4934864219646754f6ab36bb3be251f949b490ef0e00751c5bf","schema":"hardwarebridge/local-producer-provenance/v1","producerSourceSnapshotSha256":"0901762e5aeb00e05c14a6aa7668be6152653c90555f85086984ae1f127853fe"}
{"schema":"circuitweave.local-hwir-assessment/v1","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","validatorDigest":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","typesAndWidths":"Passed"}
{"invocation":"26a389ea-17ce-4c35-99c0-92fadb62f4f0","attempt":"62ea2924-a170-4de8-b1b3-28ded6039955","claim":"a08aad6f-ed8b-42b6-865b-91d39c4a698e","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["csharp-semantics","cfg-ssa-bir","effect-order","alias","scheduling","allocation","interfaces","reuse","cancellation","isolation"],"CompilationTrace":{"DomainInvocationId":"bea924c9-ccb6-4810-b0a3-df29c8752632","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — live bounded C# semantic admission for the pinned root

Core now transports the actual Roslyn frontend admission verdict in `circuitweave.local-semantic-admission/v1` after confirming the admitted source SHA, symbol digest and profile agree with the resolved binding. HB verifies those pins against the retained compiler input and result before the Studio caller counts `csharp-semantics` for the Local bounded source-admission scope. Prior scalar results without the optional record keep this check unavailable. This scope does not establish independent semantic equivalence, CFG/SSA/BIR replay or effect order.

The Standard Actual8080 attempt completed CandidateOnly compilation and Local admission. Eight mandatory checks remain unavailable. The caller exited 2 with `AppliedRunAuthorityUnavailable` before authorization and CAS. Core CLI and HB plus Studio caller Release net11.0 / SDK 11.0.101 builds used `--no-restore` and passed with 897 and 7 warnings respectively, zero errors. Capability stays withdrawn.

```jsonl
{"producerImageSha256":"9835cc54c26db9ebd2e752477f9439688a36487e6713a43d6fe16e6e42710641","schema":"hardwarebridge/local-producer-provenance/v1","producerSourceSnapshotSha256":"8abc3fbecacd94c468d32c82e38776059b3c176687dea51d7ecb3d30ca07858d"}
{"schema":"circuitweave.local-semantic-admission/v1","verdict":"Admitted","sourceSha256":"df218b2810b32c4cab40dbf7811dd88bf82522b94be50a9355e75afb4847143b","symbolDigest":"a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab","semanticProfile":"hwp-scalar-v1"}
{"invocation":"34c6816e-2228-40ca-a792-7545fbe64b1c","attempt":"4d0b67f8-8e20-4610-94f5-0944e08ed242","claim":"ab30f078-f7b8-4947-8730-fbe42d38ddbc","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["cfg-ssa-bir","effect-order","alias","scheduling","allocation","reuse","cancellation","isolation"],"CompilationTrace":{"DomainInvocationId":"7eda6ad0-21de-4c25-bb6b-4bf33cae2d50","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — live `effect-order` assessment for the pure scalar path

The bounded Roslyn frontend reports `MaterializedPureScalarBir` only after successful BIR materialization of a `ProvenPure` function with no state targets/commits or memory targets/operations. Core includes the result in the symbol- and source-pinned semantic admission record. HB validates the optional effect verdict on that record and Studio uses it for the absence of ordered effects in this pure scalar candidate. Direct lowering, stateful effects and memory order do not receive this verdict.

The Standard Actual8080 attempt completed CandidateOnly compilation and Local admission. Six mandatory checks remain: cfg-ssa-bir, alias, scheduling, allocation, reuse and cancellation. The caller exited 2 with AppliedRunAuthorityUnavailable before authorization and CAS. Release net11.0 / SDK 11.0.101 builds used `--no-restore`: Core CLI 3497 warnings and 0 errors, HB plus Studio caller 7 warnings and 0 errors. Capability stays withdrawn.

```jsonl
{"schema":"hardwarebridge/local-producer-provenance/v1","producerImageSha256":"2650d174b7b033315abd324a88d40e1707992123ce1466a9c7a7c47cf0a04956","producerSourceSnapshotSha256":"37d2c26aa21b5e56f949fb980e6d43181c6a54593f72f12fb9725f3b3f44ba09"}
{"schema":"circuitweave.local-semantic-admission/v1","verdict":"Admitted","sourceSha256":"df218b2810b32c4cab40dbf7811dd88bf82522b94be50a9355e75afb4847143b","symbolDigest":"a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab","semanticProfile":"hwp-scalar-v1","effectOrder":"ProvenPure"}
{"invocation":"c9b1d818-60bd-48db-a510-7cf65deb5f8f","attempt":"b1bc5bce-b99a-4258-af13-fb1a43a77211","claim":"f3141920-cbda-445e-912d-daa96b807005","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["cfg-ssa-bir","alias","scheduling","allocation","reuse","cancellation"],"CompilationTrace":{"DomainInvocationId":"50e762a5-5172-464e-bc02-80a4cbc75048","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — live `cfg-ssa-bir` from the exact materialized scalar boundary

The Local Core caller requests BIR retention only with a pinned policy. The bounded Roslyn CFG/SSA builder and scalar IR validator feed the same proven-pure boundary to the HWIR materializer and to the existing versioned BIR codec. Core saves the exact checkpoint bytes and SHA. HB pins the artifact before admission and includes it in the authenticated capture. The first attempt exposed the existing 22-document limit. HB now allows exactly one additional, named BIR artifact when the verified BIR pin is present. The 16 MiB per-BIR limit and the existing overall capture byte ceiling remain enforced. The retry completed CandidateOnly compilation and Local admission. The retained BIR SHA matched the captured file. Five mandatory checks remain: alias, scheduling, allocation, reuse and cancellation. The caller exited 2 before authorization and CAS. Capability stays withdrawn. Release net11.0 / SDK 11.0.101 builds used `--no-restore`: Core CLI 3499 warnings and 0 errors, HB plus Studio caller 7 warnings and 0 errors. Independent BIR replay and the memory BIR acceptance matrix remain open.
Retained BIR bytes: 3173.

```jsonl
{"status":"RetainedCompilationStageRead","AttemptId":"d63322de-b0db-4c7d-900f-b654dd67bb69","LeaseId":"81d1fe38-161a-4bab-8f5e-5fa964dc6d15","Sha256":"e0036429623ffdc9f237f95b99d069c25994148be0a9355ea65a4abb86ebaaa8","byteLength":3069,"isolationReceiptSha256":"9f1193143380a22c1ce852b4dabf1d3f795aa61b92dc27558a04624294c45fc8","BehavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
{"invocation":"42d5e62d-28df-4015-90e7-dd93dd2391b4","attempt":"d63322de-b0db-4c7d-900f-b654dd67bb69","claim":"02d576bb-e868-43d7-8580-3e1c0468f39d","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["alias","scheduling","allocation","reuse","cancellation"],"CompilationTrace":{"DomainInvocationId":"5e3a4aa8-0d79-4392-ad65-35500677f617","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — live `alias` assessment for the pure value-scalar boundary

HB reads the pinned BIR v1 artifact from its verified file handle before admission. A bounded, duplicate-free JSON reader checks that the already admitted pure scalar BIR has no state commits/targets, memory targets/operations, alias proofs, memory phis or memory versions. The Studio caller counts `alias` only for this absence of an alias domain. Stateful and memory-backed BIR still need their own alias and dependency proofs.

The Standard Actual8080 attempt completed CandidateOnly compilation and Local admission. Only scheduling, allocation, reuse and cancellation remained unavailable. The raw retained BIR digest matched the file. HB plus Studio caller Release net11.0 / SDK 11.0.101 build with `--no-restore` passed with seven CA1416 warnings and zero errors. Runtime exited 2 with AppliedRunAuthorityUnavailable before authorization and CAS. Capability stays withdrawn.

```jsonl
{"status":"RetainedCompilationStageRead","AttemptId":"e2fe7039-4bd3-4420-b76a-486201d52add","LeaseId":"81beabac-9843-4d97-af57-0d93d6bf9633","Sha256":"05c42a7b60b999a92e468a53d2af72fac208aad8ce059632851a41bd90adcae8","byteLength":3069,"isolationReceiptSha256":"863d495a3e4773585a5557b19b26ef7c69e16a5a098efdbbf1606671fcff4c8c","BehavioralBoundarySha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20"}
{"invocation":"097487e8-1e86-4381-9039-99ce8802dc4e","attempt":"e2fe7039-4bd3-4420-b76a-486201d52add","claim":"fdb226d0-1a7d-4270-bce5-604071078e1f","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["scheduling","allocation","reuse","cancellation"],"CompilationTrace":{"DomainInvocationId":"8fb0c65d-22d5-458c-89f9-083c284e0d51","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — SEM2 · same-attempt scalar BIR replay

For the policy-pinned Local route, Core encoded the exact materialized scalar boundary, decoded it against the same symbol and source-text digest, then rematerialized and validated HWIR with the original options. It compared canonical bytes before returning the candidate. HB matched the replay SHA to the retained HWIR and required the retained BIR pin. Release net11.0 / SDK 11.0.101 builds used `--no-restore`, with 1921 Core CLI and 7 HB/caller warnings, zero errors. The Standard caller exited 0 after Local admission, CAS and Studio draft 1 acceptance. Recomputed hashes matched the retained BIR, HWIR and published Standard capability. Replay here runs inside the original compile invocation. Cross-attempt resume and memory BIR replay remain open.

```jsonl
{"bir":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","replayHwir":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","stage":"adf886fe8d5d1fcabf22bdef4aafde00b8f5c25be1816ebc6ecb1be2fe82a1a7"}
{"status":"CrossProjectIntegrated","writerReady":true,"integrated":true,"capabilitySha":"faca2caeb066de448fcdcb75622ea8d88c2fe75dfbaa1570566bd74ac6bd4195","invocation":"afb966d7-6605-4111-9fee-1ab4896e47b7","attempt":"4ce055d8-88a9-4ecc-a405-595092e8cb5a","claim":"2e301d24-8064-4e43-bda4-7ff3dee507fe","commitSha":"6c53bd4d831686dd6444652dbe8cdaef343654b82ac853094a8b93e4ac8eaa9e","ledgerSha":"d2c004da28f0d98d71d94b70a285542314fd50d8629ae63190e3b18dcb3dcf76","generation":1,"workspaceSha":"7a3d4cf50934f1870c323dec0448454de46dfc51da2efb79488c54e8999a8152","appliedManifestSha":"1b8fc4a298739673e323daa50e7212b93b4d6f48cc0fce60e5aec9964b8ccd58","commitDocumentSha":"6c53bd4d831686dd6444652dbe8cdaef343654b82ac853094a8b93e4ac8eaa9e","commitLength":364,"accepted":true,"authority":"Local","publication":"Committed","reader":"applied-run/v2 draft 1"}
```

### 2026-12-23 — R2 · exact BIR bytes in the durable Local capture

A read-only audit of the generation 11 ExtendedLocal authority located the capture by the accepted attempt ID after the Host process exited. The raw `.capture` SHA-256 matched its content address. The archive contained one scalar BIR row. Its decoded bytes matched both the row digest and the compilation checkpoint pin. The staged BIR and canonical HWIR independently matched the archived checkpoint and replay expectations. The audit used PowerShell `Get-FileHash`, base64 decode and SHA-256 over owned bytes. No new build, lease, CAS or Studio delivery occurred in this audit. This identifies the input for a future store-backed resume. Authorization under a new Host lease, current-head verification during read and resumed execution remain open.

```json
{"attemptId":"2751833f-d0ee-4425-b31d-1e3b13337d8d","captureSha256":"62f350515d5c0b2d7a3307974a1d33e46b86472e2d289b7dbbfeaebb1a0063f7","captureBytes":44966968,"checkpointSha256":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20","checkpointBytes":3173,"semanticSnapshotSha256":"840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478","symbolDigest":"a11bb1e74d167797b293019d95713c14e11f0b98397926f11881defe6cc59fab","expectedHwirSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","publicationGeneration":11}
```

### 2026-12-23 — SEM1 · compare fresh Standard and ExtendedLocal against the accepted UIv2 resume

A read-only audit compared generation 23 fresh Standard, generation 27 fresh ExtendedLocal after a policy mismatch, and generation 40 ExtendedLocal BIR resume accepted by Hardware Import. PowerShell decoded the snapshot rows and verified raw byte lengths and SHA-256 values before comparing ordered input vectors. The generated MSBuild editorconfig raw hash differed across attempts. Replacing only the exact attempt directory made its text identical. All other ordered input hashes matched. Semantic snapshot, symbol, profile, companion and validator pins matched. Canonical scalar BIR, HWIR, companion and design-index files matched byte for byte while the Standard and ExtendedLocal policy hashes differed. This evidence covers scalar lowering for the existing emu8080.Core cohort. Production memory/alias/CFG coverage remains open.

```json
{"attempts":["2bb15864-4b30-4f83-ad28-60c9be62150f","f193d5c1-4c10-4306-847c-b763e0710698","9096a4af-85c3-473a-8a03-ac023e293a96"],"policyPins":["790fe82673414413de560b56eff5026a3437d366b866a930b9cdb991a17da7a4","ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b","ff5c67848dd9174526b49b58ea089f4d13de231bd6a256079f49322a1a0b8b8b"],"orderedInputs":{"sources":9,"metadataReferences":176,"analyzers":10,"additionalFiles":0,"analyzerConfigs":2,"embeddedFiles":0,"generatedFiles":0},"semanticSnapshot":"840c1a391060e5892428bcc8a76bb55cedb206a34c5cb88bce7910abaa65a478","artifacts":{".scalar-bir.json":"dbe7ef9be7f28191107e0011bcc667636282c186f77c108e89109b6557d6bf20",".hwir.json":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191",".companion.json":"54b4d6bb79145b7aa92107e4c37f8235f978c16236df384b61223a5d88f66c75",".design-index.json":"c90dda2756a2ccc2d4fe96d73c3581365000f9ac9be4a8eaefa1263a9606bac5"}}
```

### 2026-12-23 — SEM2 · bind new memory BIR envelopes to ordered frontend inputs

New snapshot-bound memory BIR envelopes use `circuitweave.memory-bir-snapshot/v2`. Before boundary decoding the reader compares the admitted semantic snapshot and the required frontend input digest against the current pinned Roslyn inputs and toolchain. The frontend digest uses the established ordered source/metadata and project configuration identity. V1 and unbound checkpoints keep their existing read rules. This change covers the frontend persistence contract, with Release build `--no-restore` succeeded. Production memory archive/replay with the new envelope remains NotRun.

### 2026-12-23 — SEM2 · negotiate memory BIR snapshot v2 explicitly

Core CLI now selects the required frontend input pin only for `--memory-bir-format snapshot-bound-v2`. That selection binds a new semantic stage key and rejects reuse of a prepared v1 checkpoint. Existing Studio probes and snapshot-bound-v1 clients continue to get the original v1 envelope and key. The v2 capability probe reports the new format and envelope independently. Release Core CLI `dotnet build --no-restore` succeeded in a separate output directory. Both capability queries exited 0 and returned their matching schemas. Studio ToolProviders now probes v2 first and falls back to v1 when the pinned Core lacks v2. A v2 production archive/replay still requires live evidence.

Core base HEAD 079091004f375b80b7d15a2d4b3c190b6eadd8a7
CLI DLL SHA-256 97a38d91f9803a6c1e503c396bef007c2daf51a879e933ef31d0d37bef75af8b

### 2026-12-23 — SEM2 · Studio reads bounded memory snapshot v2 envelopes

ToolProviders now uses one envelope reader for retained RAM checkpoints, writeback mapping and port provenance. It checks the v2 frontend input SHA-256 field and exact envelope shape before unwrapping. The retained stage reader still compares the semantic snapshot with the independent expected pin. Core owns the semantic comparison against the live frontend inputs during replay. Studio Release ToolProviders build with `--no-restore` succeeded with zero warnings and errors. The Studio producer still negotiates v1, and live v2 delivery and replay remain open.

Studio base HEAD 20809bc076316031a2e62d33b45d60d09edd3718

### 2026-12-23 — SEM2 · ToolProviders negotiates memory BIR v2 with v1 fallback

Studio now probes `memory-bir-snapshot-v2` first when a retained RAM snapshot is requested, validates the advertised schema, format and envelope, and selects `snapshot-bound-v2`. If the pinned Core only advertises v1, it falls back to the existing v1 contract. ToolProviders Release build with `--no-restore` succeeded with one warning and zero errors. The capability negotiation is implemented, but a producer-backed memory BIR v2 archive/replay and live Studio delivery remain NotRun.

Studio base HEAD 20809bc076316031a2e62d33b45d60d09edd3718

### SEM2 — current gate audit

Current source audit confirms Core CLI v2 capability, Core persistence v2 envelope/input-pin validation, and Studio ToolProviders v1/v2 envelope parsing plus v2-first negotiation. git diff --check passes for Core/HB, Studio and RepairPlan paths. No production memory BIR capture, v2 archive, replay, CAS or Studio delivery exists in the current evidence set. Status remains NotRun for that gate. No capability or Integrated claim is made for memory BIR v2.

### SEM2 · negotiate replay by retained memory BIR envelope version

ToolProviders now uses the verified memory snapshot envelope version to select its Core capability query and replay format. A v1 checkpoint retains its original preview identity and requests v1 even when Core also supports v2. A v2 checkpoint pins v2 in the preview and requires the v2 capability. Studio rejects a returned retained checkpoint whose version differs from the selected version. This supersedes the earlier v2-first negotiation notes for replay.

ToolProviders Release built with --no-restore with zero warnings and zero errors. Memory BIR v2 production archive, replay and Studio delivery remain NotRun.

### SEM2 · explicit fresh v2 checkpoint capture in Studio

Studio ToolProviders accepts CaptureFrontendPinnedCheckpoint on a fresh BIR-only RAM request. Preview identity binds the explicit v2 selection. Studio requires the matching Core capability and checks the retained envelope version and snapshot against the stage receipt before exposing checkpoint bytes. Replay accepts a matching independently kept SavedRamOrigin for snapshot approval and still requires the checkpoint's own format. Default requests retain their existing format.

ToolProviders Release built with --no-restore with zero warnings and zero errors. The option is available through the ToolProviders request API. Live RAM capture and replay remain NotRun.

### SEM2 · UIv2 entry point for fresh RAM BIR snapshot v2

The existing RAM architecture dialog exposes the frontend input pin option when the target is BIR checkpoint and resume is off. This passes CaptureFrontendPinnedCheckpoint to the ordinary ToolProviders request and shows the chosen snapshot version in the run approval. The checkbox defaults to off. Existing capture and replay selections keep their defaults.

UIv2 Release build with --no-restore -p:Platform=x64 -r win-x64 completed with 163 warnings and zero errors. Log: CW-S2/sem2-ui-build.log. No live RAM capture or replay was run.

### SEM2 · replay the last admitted BIR checkpoint from UIv2

The RAM BIR checkpoint dialog can replay its last admitted BIR-only result. ToolProviders carries the request and semantic snapshot pins from the original stage observation into the next preview alongside the checkpoint digest. The existing approval rechecks the request and runtime tuple. Core still validates the v2 frontend input pin during replay.

UIv2 Release x64 win-x64 with --no-restore completed with 161 warnings and zero errors. Log: CW-S2/sem2-ui-replay-build.log. The checked HybridCPU producer profile points to a missing runtime directory and missing runtime lock. No live v2 capture or replay is claimed.

### SEM2 · archived RAM BIR checkpoint replay input

UIv2 now accepts the independently retained semantic snapshot SHA-256 when the user opens a RAM checkpoint file. ToolProviders checks the pin against the archive envelope and any approved plan or saved origin. An explicit snapshot pin requires a bound envelope. Core is still responsible for checking the v2 frontend input pin against the current request inputs. Existing unbound checkpoint replay works with the field empty.

UIv2 Release x64 win-x64 with --no-restore completed with 161 warnings and zero errors. Log: CW-S2/sem2-archive-replay-build.log. Live archive replay remains NotRun.

### SEM2 · producer deployment evidence for the live RAM route

The actual Ubuntu-24.04 runtime under /var/tmp/cw-g3-7b6afcd/core-production-format/runtime was queried through its existing SDK using csharp-hls ram-capabilities --result-format memory-bir-snapshot-v2. It exited 1 with CWINT0201 / MissingBridge and did not advertise v2. The Windows Release Core CLI at src/CircuitWeave.Cli/bin/Release/net11.0 returned circuitweave.memory-bir-snapshot-capabilities/v2 with exit 0. Its local project.assets.json lists net11.0 only and does not provide the linux-x64 target required by the existing no-restore Linux publisher. The HybridCPU Studio profile paths still point at an absent runtime and lock. No profile pins were substituted. Production RAM capture and replay remain NotRun.

### SEM2 · Windows snapshot-bound-v2 BIR replay

Core/HB owner. Core HEAD fea836413c44692ebb0d5ea956b495ca75549eb2. The pinned Windows Core CLI from the V1 archive run used the same ExplicitFilesOnly RAM request and a fresh private stage store with --stop-after bir --memory-bir-format snapshot-bound-v2. Invocation 9c4c5628-cf59-478b-acba-631b0120b7a4 exited 0 with CandidateOnly and checkpoint 0c5509aab252eab4d05eb55075d6fef20a3b252d12ba2e6077ac01c08b23dc80. A separate process used --resume-stage with that checkpoint. Invocation a5795a00-e4ea-4df6-abdf-05a4e6f93971 exited 0 with the identical checkpoint and semantic snapshot pins. Commands and logs are under Desktop/CW-S2/v1-ram-candidate/sem2-bound. Publication and independent verification NotRun. This confirms Core CLI capture and replay on Windows. Studio and Linux producer deployment remain separate.

### SEM2 · changed RAM image refuses checkpoint reuse

Core/HB owner. Same Windows Release CLI and snapshot-bound-v2 stage store as the preceding live replay. Changed one initial RAM byte and recomputed the image, companion and request SHA pins. The new request ec7592ea92c123beb8703b36d39a38cbbbfb6cb5207ac38a78b7f4ef36ab2b76 retained the original resume address. Core exited 2 with typed CWHLS2003 / incompatibleMemoryCheckpoint. The output workspace stayed empty and all stage file SHA pins matched before and after the refusal. Exact request, arguments and log in Desktop/CW-S2/v1-ram-candidate/sem2-bound. This covers the incompatible-input refusal for the Windows CLI. Studio and Linux execution remain unverified.

### SEM2 · fresh compilation establishes replacement checkpoint

Core/HB owner. The changed-image request from the preceding refusal compiled fresh with snapshot-bound-v2 in a separate private stage store. Invocation 571bd722-fc56-473e-850b-238af1afb456 exited 0 with CandidateOnly and new BIR checkpoint f23be44c2b8e391dbeb54644b2709dfc1c6f3de119efca758810904f92dbbfae. The semantic snapshot SHA matched the original source snapshot. Invocation b8756298-807b-4214-a150-1aa24f05b577 replayed the replacement checkpoint with exit 0 and the same address. Exact commands and outputs are in Desktop/CW-S2/v1-ram-candidate/sem2-bound under changed-fresh*. This distinguishes incompatible checkpoint reuse from a refusal to compile the changed request. Studio and Linux execution remain unverified.

### SEM2 · Ubuntu producer replay with the same managed image

Core/HB owner. Ubuntu-24.04 WSL used the installed /var/tmp/cw-g3-7b6afcd/sdk/dotnet with .NET 11.0.1 and the same framework-dependent managed CLI and request pins from the Windows run. The capability query returned memory-bir-snapshot-capabilities/v2. Production capture 8393950b-5b4f-4fc4-a8ef-c51d831a0089 and separate process replay 4be8b0d4-dc8f-44cc-852a-c2d7672536d0 each exited 0 from the private Linux workspace /var/tmp/cw-sem2-IBDXnBeM. Both matched Windows checkpoint 0c5509aab252eab4d05eb55075d6fef20a3b252d12ba2e6077ac01c08b23dc80. Commands and logs are in Desktop/CW-S2/v1-ram-candidate/sem2-bound under linux-*. Evidence covers the framework-dependent Core CLI on Linux. Pinned Studio deployment and UI replay remain unverified. Publication and verification NotRun.

### SEM2 · Windows reopens the Linux-produced checkpoint bytes

Core/HB owner. Transferred the exact .cw-stage file from the prior Ubuntu-24.04 private store via its WSL filesystem share into a separate Windows stage store. The first launch returned CWHLS2003 file-not-found after the initial copy had left the destination empty. After the corrected literal-path transfer, the Windows Core CLI reopened the Linux file with the same pinned request and --resume-stage. Invocation 11371952-0be0-4903-9c86-96118f624cc7 exited 0 with CandidateOnly. The raw SHA-256 matched the address 0c5509aab252eab4d05eb55075d6fef20a3b252d12ba2e6077ac01c08b23dc80 before and after the replay. Commands and outputs are in Desktop/CW-S2/v1-ram-candidate/sem2-bound under linux-import*. Studio deployment and UI replay remain unverified.

### SEM2 · Studio ToolProviders validates the Linux checkpoint envelope

Studio verification. Studio HEAD cb2ae2c55ac3fb64166be6d6c173477f79b41962. Release ToolProviders build with --no-restore passed with zero warnings and errors, DLL SHA aa56e5f6139ddf22ebf27775da55713f76454f09e7106037220212e7bfc02f53. Standalone diagnostic invoked the actual InspectRamBir production reader with requireBoundSnapshot=true on the imported Linux checkpoint 0c5509aab252eab4d05eb55075d6fef20a3b252d12ba2e6077ac01c08b23dc80. It reported v2, bound snapshot 0e5eac30d9d5ae8dffd1e89cad7b9ffaab758aeda9f97246a600f5530cf3937f and boundary 3e42e84fa2d9d31c202b4d6d11a54f2a9db179bab13c22354e65c59a4e63cc12. The same bytes with a different independent snapshot pin were refused. Build log and diagnostic source in Desktop/CW-S2/v1-ram-candidate/sem2-bound. This confirms Studio reader interoperability. UI-initiated producer replay remains NotRun.

### SEM2 · Windows continues the Linux BIR checkpoint through HWIR

Core/HB owner. The pinned Windows Core CLI used the imported Linux BIR checkpoint 0c5509aab252eab4d05eb55075d6fef20a3b252d12ba2e6077ac01c08b23dc80, the original request and --stop-after hwir. Invocation f2835b3f-d08e-4027-b3d9-3de19333b5b1 exited 0 with CandidateOnly and circuitweave.memory-stage-result/v1. The result retained the Linux BIR pin, created architecture checkpoint df8ffdbbddf2284ad2f1920f4007b1f6cf5695bcb45d6e65348199b4abafd22e and HWIR checkpoint b027f00ff9f5fe2b203a7cd079bfaa55d8a9ef2a007c724a7d788ae349aa314d. The canonical HWIR digest 0049bf029b71035511907822fe8155d07c46d9803d6e97f6370fe8bebd3c3d08 matches the V1 dedicated RTL provenance. Commands and raw output under Desktop/CW-S2/v1-ram-candidate/sem2-bound/linux-import-hwir*. Publication, independent verification and Studio UI producer replay remain NotRun.

### SEM2/V1 · Linux checkpoint replay through managed RTL

Core/HB owner. Windows Release Core CLI used the exact prior Linux-produced BIR address with --memory-bir-format snapshot-bound-v2, --resume-stage and the V1 ram-variants production options including add1,mul1. Invocation d94ed0f2-a449-4aaa-b639-9140957284d9 exited 0 and wrote a v5 CandidateOnly manifest. All four ordered rows retained the imported BIR checkpoint and matched the original V1 selection and BIR/HWIR/RTL SHA pins. Independently computed manifest SHA-256 5764a3af1fbd8199ce1c2e721d089310463ad6056beb766527c4528bd6bc5d28 matched the reported pin. compare-ram-variants exited 0. Commands, manifest and outputs are in Desktop/CW-S2/v1-ram-candidate/sem2-bound under import-rtl*. This is end-to-end CLI replay of the RAM specimen. Studio UI replay and independent RTL verification remain NotRun.
