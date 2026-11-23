# CW-INT-03: Core-owned staged Bridge v2 import (R2-01 consumer boundary)

**Status: implemented code, managed execution and producer→reader CI pending.** This is an additive Core-only import path, not binding admission. Base: CircuitWeave `master@18caf04768df6abf31f5517dbb489e7fea2e1c7e` (2026-11-20); observed HardwareBridge `master@797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. No Bridge repository or Golden checkout is edited by this PR.

## Existing wire contract — unchanged

`BridgeV2StagedSourceImporter.Import(BridgeV2StagedImportRequest)` opens the caller-approved **absolute staging directory** and caller-approved relative `index.json` or `bridge-index.json`. The legacy `BridgeSegmentIndexImporterV2.Import` still accepts in-memory raw index bytes. Both use existing `circuitweave.bridge-source-closure-index/v2`: compact canonical `Schema,Roots,Chunks,ClosureSha256` and ordinal JSONL `Path,Role,Sha256,Bytes`. No project reference to HardwareBridge was added; v1 sidecar and Core CLI are untouched.

The caller must obtain these **before reading any untrusted producer index/crosswalk**, from an independent current capture/reviewed source identity:

- `ExpectedIndexSha256` — raw index byte SHA (pins exact selected roots and chunk manifest).
- `ExpectedLiveClosureSha256` — ordered concatenated raw JSONL chunk SHA, independently expected for current source/input closure.
- `ExpectedRoots` — exact, ordered `TypeName/MethodName/MetadataToken/TypeArguments/MethodArguments` selectors from a separately approved source root specification.

`BridgeV2ReviewedPins` is a typed caller boundary, **not cryptographic attestation**. A caller copying the expected values from `index.json`, a Bridge `capture-map.json`, a crosswalk or self-hashed Bridge output **does not** establish independent source qualification, even when the API returns `Candidate`. The Core reader cannot infer the true Golden worktree, executed Csc command, PE/PDB provenance, source ownership or reviewed source roots from this wire alone. A trusted composition root must enforce independent pin custody; otherwise the flow must remain Blocked for qualification.

`BridgeV2StagedSourceImporter` bounds the index to 1 MiB, verifies explicit rooted paths and rejects a staged index aliased by any chunk/input, symlinks/reparse ancestors, missing/modified index, wrong reviewed roots or missing pins. The existing reader rejects unexpected/duplicate/reordered fields, unknown schema/role, path traversal/case collisions, source UTF-8 invalidity, chunk collisions, manifest/source size overages and changed raw chunks/source/reference/PE/PDB bytes. Before returning a receipt, it now **reopens and rehashes every chunk and indexed physical file**. The staged entrypoint also rehashes the index file at the end. These checks reduce but do not remove TOCTOU risk; they are **not** a filesystem snapshot or signed provenance.

Output is an `BridgeV2IndexResult` with `Candidate/CWINT03_V2_UNQUALIFIED_CLOSURE` only on a strictly passing byte inventory; `Rejected` and `Blocked` remain typed. `source`, `owned-body`, `metadata-only`, `unselected`, `compiler-pe`, `compiler-pdb` roles are preserved **as claims**; owned-body requires separate CW-INT-04 independent Roslyn re-emission and symbol/PE/PDB checks. No admitted HWIR, Verified, AcceptedRTL, P02, P06, P08 or EDA execution is granted. A changed declared role with an independently reviewed *old* full index pin is rejected, but the importer cannot validate claims if a caller dishonestly re-pins a manipulated manifest.

## Exact consumer tests

```sh
dotnet --version  # must resolve SDK 11.0.100-rc.2.26504.105
dotnet restore tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj
dotnet build tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-restore -c Release
dotnet run --project tests/CircuitWeave.CWINT03.BridgeImport/CircuitWeave.CWINT03.BridgeImport.csproj --no-build -c Release
```

The test code exercises 1,200 physically staged synthetic sources, exact reviewed roots, index pin/closure pin absence, changed index/source, missing index, traversal and symlink refusal alongside existing v1/v2 positive/negative cases (including v1 PE/PDB mutation). These **source-code assertions are not reported as Passed until executed**.

## Locked actual producer writer smoke (synthetic Csc observations)

The separate CI workflow `.github/workflows/cw-int-03-bridge-import.yml (separate producer-reader job)` always attempts the gate, but refuses it with **exit 42/Blocked** unless the repository has `CW_INT_03_BRIDGE_READ_TOKEN` with *contents:read* access to `yuriyyak23/HybridCPU-Compilers`. The default GitHub token is not treated as cross-repo permission. Checkout uses `persist-credentials: false` and exact Bridge commit `797b6dd4fc1c7a44f958ebb22d43e745d0e6938c`. This is a separate gate from the local synthetic Core fixtures.

On a functioning runner and with that secret the workflow:

1. Confirms the exact producer blob SHA in `Fixtures/bridge-v2-producer.lock.json` and pristine Bridge checkout.
2. Invokes the actual upstream `Tests/CscCoreV2Parity/emit_fixture.py`, which runs the existing **production** `project_csc_to_core_v2.py` converter on temporary *synthetic* observations (no Golden Csc run or Golden checkout). Raw stage files/index/chunks are generated in a new OS-TEMP location.
3. Requires Core-owned lock's **previously published**, independently reviewed synthetic fixture index SHA `8F4B195CE064F06DC24C67383BD57A3497A5FBCCE959BB64360605AF18F50E7E` and closure SHA `8107F7A9B676F2A39558A3FF333FABE9E547E63A45F1E57EF4104AC679A83520`, recorded by [HB producer parity run 44570684887](https://github.com/yuriyyak23/HybridCPU-Compilers/actions/runs/44570684887). Any current fixture drift is a failure requiring re-review, not a reason to read new pins from index.
4. Restores/builds Core-owned tests under exact pinned .NET 11, runs `--stage <temp> <reviewed-index-sha> <reviewed-closure-sha>`, checks raw inputs/roles/roots and mutates every present supported source/image role. Logs real commands/exits/SHA-256 and attempts to upload raw logs even on failure. It does not silently pass absent PE/PDB cases: it prints `NOTRUN` if fixture lacks those roles.
5. Asserts Bridge tracked/untracked workspace is unchanged. This is not an original Golden no-write check.

**No current execution receipt is claimed in advance.** The 2026-11-19 upstream success shows only **synthetic production codec byte parity** in the Bridge repository; independent Core importer pairing remained untested there. If this workflow has zero steps, lacks a token, lacks the pinned SDK or cannot retrieve the private repository, the actual producer-reader gate is Blocked/NotRun, never Passed.

## Dependencies / excluded gates

- **HardwareBridge owner:** HB-INT-02/03 R2-01 contract review if its new root/crosswalk semantics differ from this existing wire; upstream PRs [#14](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/14), [#18](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/18) and [#20](https://github.com/yuriyyak23/HybridCPU-Compilers/pull/20). No producer/schema edits in this Core PR.
- **R0-03 / repository maintainer:** install explicitly scoped read-only token and allow full step/log execution in GitHub Actions, then capture actual run/job URL and raw command exit/log SHA.
- **HB-INT-01/02 and Golden capture owner:** independently attested executed Csc task inputs, current source/dirty worktree, real PE/PDB images, source digest and no-write receipts. Absent current approved Golden workspace: **NotRun**.
- **CW-INT-04 owner:** independently reconstruct source-owned method graph and PE/PDB/Csc identity in supported Roslyn profile; this importer does not authorize body claims.
- **P02/P06/P08 and ToolBridge owners:** independently qualified bindings, verification and accepted RTL gates. **Blocked/NotRun**, outside this PR.

No symlink/reparse or TOCTOU mitigation here constitutes an OS-level atomic openat-style tree pin. Future accepted-binding transport needs immutable file descriptor/snapshot semantics plus independent live provenance, not a self-consistent Bridge index.

## Local recheck, 2026-11-21

The exact RC2 SDK ran the production Bridge encoder byte parity on Windows and WSL. The independent Core staged reader consumed the resulting five-input synthetic package, matched the frozen index and closure digests above, and refused modified bytes. The expanded producer matrix checks 1, 64, 65 and 1,001 rows with 23 paired Python/.NET refusals. The separate CW-R3 fixture checks a pinned Csc profile, MethodDef and independently reproduced PE/PDB through scalar HWIR validation. Its native RTL stage refuses the unavailable approved backend.

### 2026-11-22 follow-up: Csc closure sidecar

The Bridge stage producer now emits the candidate Csc closure profile alongside the V2 index. The disposable independent Core host invokes `CscClosureProfileV1.Audit` using explicit index, closure and profile SHA pins after the raw V2 importer returns Candidate. Local synthetic fixture result: `CandidateOnly`, 1 command, 5 files, 1 generated file; appending a byte to the sidecar while keeping the reviewed SHA is rejected. Exact run pins and source hashes: `artifacts/processor-20261114/csc-profile-sidecar-fixture-20261122/receipt.json`.

This closes only local synthetic transport parsing/crosswalk coverage. At this checkpoint the sidecar reader had **not yet** been connected to CW-R3 composition; that changed in the follow-up below. This fixture itself remains synthetic, and it provides no hosted trusted handoff or Golden execution evidence. Hosted clean-pin CI and rehashed semantic sidecar mutations remain open.

### CW-R3 composition follow-up — 2026-11-22

The preceding status records the earlier local checkpoint. `QualifiedBridgeCandidatePipeline` now requires `--csc-closure-profile` plus an external SHA-256, invokes the independent sidecar reader against the imported V2 index/live workspace, and repeats that audit inside the live drift guard before stage publication. The CLI result reports the sidecar SHA/index/closure pins and preserves `CandidateOnly`, `NotEstablished`, `NotEstablished`, `NotAdmitted` claims. CWR3's synthetic composition fixture confirms missing sidecar rejection and rejects a false `Execution=Observed` claim even when its outer SHA is recomputed. Exact local pins/results: `artifacts/processor-20261114/cwr3-closure-sidecar-20261122/receipt.json`.

The separate `RoslynCscProfileV2` still drives the bounded independent source re-emit; closure sidecar audit is an additional crosswalk gate and does not replace or broaden that profile's supported input scope. This is not Golden/hosted evidence, and native RTL, independent equivalence, trust, and Processor acceptance remain open.

### 2026-11-22 local fixture refresh

The current working bytes of `CircuitWeave.CWINT03.BridgeImport` pass 61 assertions on SDK `11.0.100`, including canonical V1 bytes, staged V2 pins/order/role/alteration negatives and a read-only 1,200-file temporary source tree. Receipt: `artifacts/processor-20261114/core-cwint03-fixture-regression-20261122/receipt.json`, SHA-256 `3d3e134af0b15b25b033d56a574626a66a794d27d7211a8bdce1a0643409dd95`. The Windows symlink case is skipped; inputs are synthetic/temp and no hosted trust or semantic admission is established.

The synthetic producer pin and current trusted cross-repository pin serve different gates. The trusted dispatch requires protected Bridge master, clean approved Core and Bridge SHA, scoped read access and a positive paired receipt. [Local results and hosted run summaries](../../artifacts/processor-20261114/integration-20261121/README.md).

Body audit дополнительно указывает `captureLinkage=NotEstablished` и `sourceMapIrMapping=NotEstablished`: SHA capture не доказывает связи с PE/PDB, а проверка PDB-координат не реконструирует IR-index mapping. [Контрольные случаи](../../artifacts/processor-20261114/body-linkage-audit-20261122/receipt.json). Нужен независимый versioned verifier; candidate не повышается до admission.

Core byte-preflight versioned inventory локально проверил 1 352 staging-копии captured Golden bytes и десять отказов ([receipt](../../artifacts/processor-20261114/full-csc-inventory-20261122/receipt.json)). Manifest получен из capture, не извне одобрен; response не разобран, completeness, execution, ownership и независимый re-emit остаются NotEstablished.

Отдельный SDK Roslyn harness сопоставил сохранённый Golden RSP (1 323 args) и упорядоченные группы captured paths; девять отрицательных проверок в [receipt](../../artifacts/processor-20261114/rsp-inventory-20261122/receipt.json). Штатный Core использует иные Roslyn binaries и отклоняет C# 15 с CS1617. Mapping не утверждён извне; исполнение, полная семантика argv, ownership и независимый re-emit не доказаны.

Изолированный Core-owned SDK response tool локально прошёл Golden и десять отказов ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json)); он не подключён к основному CLI. Регистрозависимое сравнение отклоняет подмену mapping; одобрение pins, execution и re-emit остаются открыты.

Локальный Core CLI candidate-only response preflight вызвал отдельный SDK tool на Golden capture; [receipt](../../artifacts/processor-20261114/csc-response-cli-integration-20261122/receipt.json). В тесте CLI runtimeconfig временно переключён на RC2; stable runtime, output paths, input completeness, ownership и trusted handoff не квалифицированы.

Обновление response audit: пути PE/PDB и generated directory сопоставлены с локальным capture-derived mapping; 50 индексированных generated paths находятся внутри каталога. `/refout`, полнота/фактическая эмиссия и происхождение generated bytes не установлены. [Receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/receipt.json). Предыдущее OutputPaths=NotCompared относится к старой версии.

Локальный V2 inventory проверил связь parsed `/refout` с capture-derived path и SHA staged reference assembly ([receipt](../../artifacts/processor-20261114/csc-response-tool-20261122/v2-refout-receipt.json)); execution и provenance не установлены. Текущая проверка generated каталога нашла 50 matching файлов без лишних ([evidence](../../artifacts/processor-20261114/integration-20261121/generated-availability-20261122.json)), не атомарный snapshot.

Свежий изолированный Csc replay: 1 299 captured inputs проверены в клоне, refout и 50 generated outputs совпали, PE/PDB имеют другие SHA; причина не изолирована. [Receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-replay-20261122.json). Первоначальные file reads и generator side effects не трассированы; trusted handoff остаётся открытым.

Повторный изолированный helper replay проверил 1 296 уникальных inputs, в том числе 191 внешний; refout и 50 generated совпали, PE/PDB отличаются. [Qualification](../../artifacts/processor-20261114/integration-20261121/golden-release/isolated-helper-replay-qualification-20261122.json), [структурное сравнение](../../artifacts/processor-20261114/integration-20261121/golden-release/PE_PDB_STRUCTURAL_DIFF_20261122.md). Все 30 561 IL hashes совпали, но metadata/MVID/PDB и пути различаются; причинный эксперимент не выполнен.

Локальный generated snapshot checker проверил 50 файлов против pinned inventory без утверждения execution/provenance ([результат](../../artifacts/processor-20261114/generated-output-set-20261122d/final-check.json)). Контроль при одинаковом cwd и изменении трёх output paths дал различия PE/PDB при совпадающих refout/generated ([receipt](../../artifacts/processor-20261114/integration-20261121/golden-release/output-path-control-20261122/receipt.json)); отдельное влияние cwd не установлено.

При фиксированном cwd отдельное изменение `/out` изменило PE, `/refout` не изменило измеренные outputs, `/generatedfilesout` изменило PE/PDB; 50 generated outputs совпали. [Контроль](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json). Причина полного расхождения captured PE/PDB остаётся открытой.

Core candidate composition сопоставил response/inventory и 50 generated файлов по ordinal, hash и origin-relative path ([evidence](../../artifacts/processor-20261114/generated-output-preflight-golden-v1/positive.log)); pins локальные, execution/ownership/admission не установлены. Controlled replay изолировал эффекты трёх output switches ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/output-switch-isolation-20261122/output-switch-isolation.json)); captured PE/PDB parity остаётся открытой.

Контроль только `/pathmap` изменил PE/PDB при совпадающих refout и generated outputs; captured PE/PDB parity не достигнута ([report](../../artifacts/processor-20261114/integration-20261121/golden-release/PATHMAP_ONLY_CONTROL_20261122.md)). Это ограниченный локальный replay, не trusted handoff.

Локальный machine-bound Core replay verifier перепроверил доступные declared bytes и output set ([результат](../../artifacts/processor-20261114/csc-replay-verifier-20261122/positive.json)); исходные file reads, provenance и атомарность не установлены, production portability не заявлена.

Локальный candidate join связывает claims preflight и replay по 50 generated rows ([result](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/positive.json)), не перечитывая underlying bytes и не устанавливая execution, completeness или admission.

Коррекция byte-level join: старая версия перечисляла sealed generated paths без rehash их contents; исправленная версия проверяет bytes в трёх деревьях, altered sealed copy отвергнута ([tests](../../artifacts/processor-20261114/csc-full-closure-candidate-20261122/negative-cases.json)). Это не доказывает execution/provenance.

### 2026-11-22 — capture root separation and repeat replay

The candidate full-closure join previously accepted the same directory for capture and replay and counted its bytes twice. It now rejects equal or lexically nested sealed, raw and replay roots, including a drive root; linked path components are rejected separately. The final targeted build and positive/14 negative cases are in Core `artifacts/processor-20261114/csc-full-closure-roots-20261122-final/negative-cases.json`. Root separation does not establish physical independence, execution, provenance, atomicity or admission.

An isolated replay followed by the same Csc invocation at the same cwd, response and output paths produced matching PE, PDB, refout and all 50 generated files; `artifacts/processor-20261114/replay-cause-20261122/repeat-comparison.json` records the comparison. This does not identify the cause of the captured PE/PDB mismatch. The V2 Csc profile is passed through composition in the current sources and accepts up to 2048 source paths and 2048 reference paths; the captured closure's 1191 Csc sources and 887 references are within those count limits. The profile still rejects analyzer paths, generator paths and generated-source paths, so the captured compiler invocation cannot yet be independently re-emitted through this profile. Full independent handoff remains open.

### Pinned Golden task observation, 2026-11-22

A clean TEMP clone at the fixed Golden commit built successfully with the pinned RC2 SDK. Five live MSBuild Csc task events were captured; the main project event carried 1,104 source arguments, 180 reference switches and 10 analyzer switches. [Receipt](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/receipt.json). The task-level command is useful inventory evidence but is not an OS process witness, compile-time byte closure, generator-completeness proof, independent Core import or trusted admission. R1-01 has not been qualified for Golden use.

### Windows task-command projection, 2026-11-22

Bridge added a Windows-only, pinned task-event projector using CommandLineToArgvW. It preserves ordered command tokens, refuses response files, and records cwd as unknown. On the fixed Golden event set, the main project projects 1,104 source arguments, 180 references, 10 analyzers, 2 analyzer configs and 3 embedded inputs. [Projection receipt](../../artifacts/processor-20261114/golden-pinned-csc-task-capture-20261122/projection-receipt.json). Stale-pin and @rsp refusal checks passed. This is task-command inventory, not OS argv or file-read evidence; input hashing/staging and independent Core import remain open.

### 2026-11-22 — pinned Golden response-file capture

A separate clean TEMP clone of Golden commit `6946ccab9d888f7dae0a4d8e18480f436138acd9` was rebuilt on Ubuntu WSL with SDK `11.0.100-rc.2.26504.105` (Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`; Bridge HEAD `e0fdfdebd537ecfbd67b5fd853940f061a5c41ae`; neither identifier claims these dirty working bytes are committed). The separate Windows PowerShell VMX lineage verifier succeeded, then only that Windows-shell MSBuild target was disabled in the Linux invocation. Exit 0, five successful task events, five captured response files, and clean tracked status before/after.

The main `HybridCPU_ISE.csproj` Csc task is cross-linked to Csc PID 676 by the exact response path in task interval/OS exec. Its response bytes are 124,246 bytes, SHA-256 `0c4cae5ac1aca2cdb6b6df1c7e7ab55fe98a773927760b568c563db3d0d17b74`; compiler exited 0. [Immutable task events, all five response files, main process trace, and hashes](../../artifacts/processor-20261114/golden-linux-csc-rsp-observation-20261122/receipt.json).

This remains an unqualified Linux observation: it does not prove Windows production execution, source/reference/analyzer bytes read by Csc, generator output closure, provenance admission, or hardware equivalence. The full 1,104-source Golden task remains outside RoslynCscProfileV2's supported subset.

### 2026-11-22 — Core compiler-source inventory vs binding roots

CW-R3 now permits a profile-bound `source` row to be a compiler-required source that is not itself an approved binding root. The main selected root remains checked against the approved manifest; `owned-body` rows still require independent call-graph ownership; `unselected` remains refused. The synthetic fixture includes `src/AdditionalCompilerInput.cs` as a compiler source outside the binding roots and passes the freshly rehashed `unselected`-role refusal plus existing fail-closed cases. [Build/run receipt](../../artifacts/processor-20261114/cwr3-additional-source-20261122-final/receipt.json), Core local HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`.

This fixes composition semantics for multi-file compiler closures only. It does not lift production scale bounds or implement analyzer/source-generator replay; V2 still refuses the Golden analyzer/generator profile and independent closure remains unadmitted.

### 2026-11-22 — Csc source bytes reconstructed from process reads

The exact main response file names 1,104 distinct `.cs` inputs. A bounded audit of the Csc process/thread tree (`PID 676`, 67 trace files) reconstructed complete `read`/`pread64` buffers for all 1,104 paths: 8,978,960 bytes total. Each reconstructed digest matches the corresponding post-build byte in the clean pinned clone. The normalized response-file source path set equals the captured manifest set (1,104/1,104); the source archive and 67-thread trace archive were independently rechecked. [Receipt, source manifest, raw traces, reconstructed source archive, and validation](../../artifacts/processor-20261114/golden-linux-csc-source-read-observation-20261122/receipt.json).

This is still unqualified Linux evidence. It does not capture/reference-hash the 180 references, analyzers/configs, embedded inputs, or in-memory analyzer/generator outputs, and it is not a Core independent admission or trusted handoff. Windows production execution and all hardware/Processor gates remain open.

### 2026-11-22 — Windows task observation and cross-runtime source/IL comparison

On a clean isolated clone at pinned Golden `6946ccab9d888f7dae0a4d8e18480f436138acd9`, Windows Release build succeeded under SDK `11.0.100-rc.2.26504.105`; five MSBuild Csc task events succeeded and tracked tree `243a67c8ef462c1da2d1f06df9bee2c31508cb40` remained unchanged. The main task projection enumerates 1,104 source, 180 reference, 10 analyzer, 2 analyzer-config and 3 embedded arguments; it contains no `@response` token. The Windows task source tokens were resolved against the build invocation project directory for a post-build current-file snapshot; the logger does not record Csc cwd or read buffers. That source path set equals the Linux main-response manifest. Across 1,104 archived C# inputs, 1,102 byte hashes match; two generated files differ only in CRLF/LF and all normalized source text matches. A Linux rebuild of the same pinned clone then passed. [Windows task/source/PE receipt](../../artifacts/processor-20261114/golden-windows-csc-task-observation-20261122/attempt-03/receipt.json).

An independent `PEReader` comparison found all 30,561 method definitions present on both sides with zero differences in method keys, raw signature blobs, IL byte streams, or `MethodAttributes`/`MethodImplAttributes` flags between the Linux and Windows PE outputs. PE/PDB hashes differ, and the two SDK installations' `csc.dll` bytes also differ despite the same version label. This is bounded software parity only: Windows OS process/read buffers and Csc cwd were not observed; references/analyzers/config/embedded bytes were not archived in this package; full PE/PDB/source-map, analyzer side effects, independent Core admission, trust and hardware equivalence remain open.

### Pinned-SDK Core recheck — 2026-11-23

The current Core tree was built and its CW-INT-04 (187 checks), CW-INT-03 (61 assertions) and CW-R3 qualified-candidate fixtures were executed with the exact pinned SDK `11.0.100-rc.2.26504.105`. All commands returned 0. The CWR3 composition output remains CandidateOnly/NotEstablished/NotAdmitted; it does not run native CIRCT or Golden admission. [Receipt and logs](../../artifacts/processor-20261114/core-handoff-recheck-20261123/rc2/receipt.json), receipt SHA-256 `5550d2b144851db236d96e2a75492f66ba5ec732a490b44fb89fb6c89517c6fe`. This confirms fixture connectivity only; producer-backed Golden staging, external selector approval and trusted receipt remain open.

### Golden Csc closure inventory recheck — 2026-11-23

A separate read-only Core-side auditor rehashed the retained capture index, canonical closure payload, all 2,241 chunks and 2,218 file entries against the supplied retained pins (exit 0); a deliberately wrong index SHA was refused (exit 2). It classifies 1,191 Csc source operands, 887 references, 50 analyzers (42,682,720 bytes), 10 analyzer configs, 15 embedded inputs and 50 generated-source snapshots (583,941 bytes). The primary project command has 1,323 argv tokens, including 10 analyzer operands, 2 analyzer-config operands and 3 embedded inputs; its 1,104 source and 180 reference operands are within the profile's count ceilings. The current profile still refuses analyzers, generators, generated-source paths and other observed switches, so these facts do not enable re-emission. [Audit receipt/report/script](../../artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/receipt.json); receipt SHA-256 `6cad8b8f60279680a3c4d1b866df0968d93c07fc54e71d8a20bebcde9589c03a`. The index and closure pins came from retained producer validation, not an owner trust gate; execution truth, consumed buffers, approved roots, Core import and hardware remain unestablished/NotRun. A separate Roslyn API replay probe was attempted against captured source/reference bytes and generated-source snapshots; it stopped before producing PE/PDB because the captured SourceText lacked an embeddable encoding. No replay equivalence is claimed; the detailed diagnostic is recorded in the current matrix as `UnqualifiedDiagnosticFailure`.

### Roslyn captured-byte SourceText API subcheck — 2026-11-23

Using SDK `11.0.100-rc.2.26504.105`, direct `SourceText.From(byte[], length, UTF8, Sha256, throwIfBinaryDetected:true, canBeEmbedded:true)` preserved the indexed SHA-256 and allowed `EmbeddedText.FromSource` for all 15 actual embedded rows (7,733 bytes; zero mismatches). The API log is `CircuitWeave-main/artifacts/processor-20261114/golden-csc-inputs-recheck-20261123/sourcetext-embedded-api-probe.log`, SHA-256 `d6a536a372825c3f0aa8bb147478b30b842649502a30b4581998e75df5bee78a`. This corrects the earlier probe failure mode; it does not qualify a full replay. The next required evidence is an isolated Roslyn replay from captured byte operands with the actual generator-output ordering independently established, exact PE/PDB comparison, and no use of the Golden PDB as an ordering oracle. Integration remains INCOMPLETE.

### Full Golden Roslyn replay differential — 2026-11-23

An isolated Core-side Roslyn API replay consumed the pinned capture rows: 1,104 source operands, 180 reference byte images and 50 generated-source snapshots. Direct byte `SourceText` construction reproduced all 1,154 PDB document paths and SHA-256 values; adding captured generator snapshots as embedded text reproduced all 53 decompressed EmbeddedSource payloads. The captured logical generator-row order does not match PDB document order. A diagnostic variant used actual Golden PDB ordering, and a second diagnostic injected VERSIONINFO `.res` extracted from the actual PE. Neither variant matched full PE/PDB hashes. With the output-derived resource the `.rsrc` section matched exactly, while `.text` still differed; method IL bodies matched, but the native PDB id/hash still differed. These two oracle-guided inputs make the runs diagnostic only. [Receipt/report/harness and logs](../../../artifacts/processor-20261114/golden-full-replay-diagnostic-v4-20261123/receipt.json), receipt SHA-256 `2ddd023fa84f47adc6b8174f70f92faa900da545c71ace8adca190d22ad79290`. Resolved local substep: an independent generator-driver witness now derives and byte/order-checks all 50 outputs and their order. Remaining: bind MSBuild-generated VERSIONINFO/native-resource bytes to the actual Csc task or postprocessor and close the full PDB serialization comparison. No profile widening or PE/PDB equivalence is claimed; integration remains INCOMPLETE.


### Independent Roslyn generator-driver witness — 2026-11-23

Executed all 10 generators from the captured primary Csc analyzer binaries using the pinned RC2 Roslyn APIs, 1,104 captured source operands, 180 metadata images and two analyzer configs. The driver emitted 50 sources without load or generator diagnostics; each captured text matched exactly after stripping only the captured UTF-8 BOM, and the independently produced order matched the 50 Golden PDB document paths. The PDB was read only as a comparison oracle; no PDB ordering was fed into the driver. [Harness, log and receipt](../../artifacts/processor-20261114/golden-generator-driver-witness-20261123/receipt.json), receipt SHA-256 `ed855b014a1b964fd50a4215e389af1180d780edda672e78b2ec8fa8ffb47703`. This closes the local generator-output/order witness only. It does not prove production Csc execution, capture completeness/ownership, trusted Core admission, or full PE/PDB equivalence. Next: bind the actual VERSIONINFO/native resource bytes to the observed Csc task/postprocessor, then continue the PE/PDB differential and independent handoff. Integration remains INCOMPLETE.


### Historical generator-derived-order differential (superseded below) — 2026-11-23

The full replay was rerun with all 50 generated-source rows ordered from the independent pinned-analyzer GeneratorDriver manifest, without feeding PDB order into that mode. The emitted PDB document order matched all 1,154 Golden document paths, and PE/PDB hashes matched the separate PDB-guided diagnostic output (`861292cb…` / `1319ba65…`) byte-for-byte. Against Golden PE/PDB, hashes still differ (`1ed30367…` / `164f6a91…`). This run supplied no Win32 VERSIONINFO resource and remains diagnostic. [Harness, manifest, log and receipt](../../artifacts/processor-20261114/golden-generator-order-replay-20261123/receipt.json), receipt SHA-256 `21bb9bf5f1a5fa9f5d67eb6a487fe6e6f0726dfb8b3bc2d5094ab5db3adcb95d`. Next: capture and bind the exact resource bytes to observed MSBuild/Csc execution, then continue PE/PDB differential and independent Core admission. Integration remains INCOMPLETE.


### Historical captured-metadata VERSIONINFO differential (superseded below) — 2026-11-23

Historical replay-delta analysis (superseded 2026-11-23): the pinned Roslyn resource API synthesized VERSIONINFO from captured compilation metadata; the earlier replay had PE/PDB deltas. Its details and semantic comparison remain available in the linked receipt/log. The exact replay below resolved the generated document-checksum cause. No resource bytes extracted from Golden PE were used as replay input.

### Exact captured Roslyn replay — 2026-11-23

The pinned Roslyn `GeneratorDriver` independently produced 50 generated files and order from the captured analyzers. Reconstructing generated `SourceText` with the primary Csc `/checksumalgorithm:SHA256` setting aligned generated document checksums and EmbeddedSource bytes. Captured compilation inputs and the Roslyn-synthesized VERSIONINFO then yielded byte-identical pinned Golden PE and PDB. [Receipt/report/harness/log](../../artifacts/processor-20261114/golden-generator-direct-source-checksum-replay-20261123/receipt.json). This is local deterministic replay, not original Csc execution attestation, trusted Core receipt, hosted gate, or hardware proof. CW-INT-03 admission and all R0-R3 remain open; integration remains INCOMPLETE.
# 2026-11-23 adjacent replay finding

The exact local Roslyn replay receipt at `artifacts/processor-20261114/golden-generator-direct-source-checksum-replay-20261123/receipt.json` now reproduces the pinned Golden PE/PDB from captured bytes, including generator outputs and ordering. This is adjacent CW-INT-04 evidence only; it does not alter CW-INT-03's independent Core reader/trusted admission requirements or prove Bridge production facts. Integration remains INCOMPLETE.

### Adjacent Processor evidence — SignExtendWord — 2026-11-23

The pinned Golden PE method `ScalarAluOps.SignExtendWord(UInt32):UInt64` matched the candidate's sign-extension expression on the full `2^32` input domain; the candidate was emitted at Core HEAD `b5c44685197a40df99a4d48891120b12475c6ca5`. At `0x80000000`, the zero-extension alternative differs; the earlier finite native receipt records the RTL mutant mismatch. Receipt: `artifacts/processor-20261114/integration-20261121/sign-extend-full-domain-20261123/receipt.json`, SHA-256 `96356ace545662e1816b2fd72d25909ea091e7d1d302bc47a12a420408055280`. This does not establish Bridge/Core source admission; native RTL remains finite at 196,608 vectors, and full Processor acceptance remains open.

Current Core HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435` re-admitted the bounded method projection and emitted byte-identical HWIR/MLIR/vector outputs. Receipt: `artifacts/processor-20261114/integration-20261121/sign-extend-generic-current-core-20261123/receipt.json`, SHA-256 `2a303689fe98b25e4657f099b3bc5c0e44b74bb2e90a663f886ad13928cc6d2f`. This remains projection-only; full Bridge/Core capture admission and CIRCT re-elaboration remain open.


### CW-INT-14 local Linux isolation mechanism — 2026-11-23

Ubuntu 26.04 WSL2 probe with bubblewrap 0.11.1 passed a Python adversarial fixture in user/PID/network/IPC/UTS/mount namespaces, UID 65534, zero effective capabilities, closed host mounts, read-only input, and declared output-only persistence. cgroup v2 CPU (20%), memory (128 MiB), and PID (12) limits were observed; a 512 MiB allocation was killed and a fork probe stopped at nine children. Evidence: `../../artifacts/processor-20261114/cw-int14-bwrap-probe-20261123/receipt.json` (SHA-256 `e422608eef895b861fd011c6326ae6c3dc771fae6bcefbb54421abe291eaf30c`). This is mechanism-only evidence: no Core ToolBridge integration, Roslyn generator, Windows isolation, or hosted run. CW-INT-14 remains Open.


### CW-INT-14 Roslyn generator sandbox fixture — 2026-11-23

The Core-owned fixed-purpose Linux host now has a root-WSL containment fixture, including byte-identical normal runs, namespace/mount/network checks, CPU/memory/PID limits, cancellation/timeout cleanup and pin/controller refusal. Its adversarial fixture also proves a hostile generator can forge a single valid output frame and exit before GeneratorDriver completes; the current host and structural verifier accept that frame. Therefore these results prove mechanism behavior only, not GeneratorDriver execution. Exact pins and source hashes: `../../artifacts/processor-20261114/roslyn-sandbox-linux-host-20261123/receipt.json`. The run remains root-only WSL2; it does not qualify unprivileged/hosted delegation, Windows, production Csc inputs, authenticated receipts, Core source admission or Bridge execution. The host remains separate from EXT01 and production composition. CW-INT-14 and overall integration remain INCOMPLETE.

The current retained capture/replay recheck records 2,218 rows / 86,594,404 bytes and five Csc commands. `HardwareBridgeCscCaptureImporterV2` has since independently re-read the raw capture index `6cb4dc2e4fb15cebb8a3a629ec6521c5535423c9970ea88fe34f7fccdfda6f4e` (capture root `0046f8dde1a242beb95e2c587c4f7d96e54ee20b17d2b33ae9d9415bddc271dc`) as an unqualified Core byte inventory. Owner-approved roots remain missing; raw-to-staged Core V2 transport and candidate staged-reader import now pass; owner-approved source admission remains not admitted. The GeneratorDriver witness reproduced 50 generated texts after removing the captured UTF-8 BOM but leaves original production execution, trusted admission and full PE/PDB replay unproven. See `CW_INT_14_Approved_Isolation_Audit.md` for current artifact SHA-256 values and the exact next gate. Do not treat byte import or replay as Core source admission.

The follow-up source audit found no safe direct path from this fixture into Core:
EXT01 substitutes absolute workspace paths and refuses launch after preflight;
`IHardwareToolBridge` has no sandbox contract, and its observation DTO carries
no isolation attestation. Preserve that refusal. The implementation seam is a
separate Core-owned Roslyn replay request over frozen bytes and exact
analyzer/generator/reference/SDK/runtime/driver pins, paired with an
OS-specific isolated host that returns bounded generated bytes plus a validated
receipt. Required controls and tests are specified in
[the CW-INT-14 audit](CW_INT_14_Approved_Isolation_Audit.md). Until that host is
implemented and qualified, this fixture does not count as Core generator
admission.


### 2026-11-24 — Raw capture to Core staged V2 transport

Core now has `HardwareBridgeRawCaptureStagerV2`, an explicit adapter between the raw `hybridcpu.hardwarebridge.csc-closure-index/v2` byte importer and the distinct `circuitweave.bridge-source-closure-index/v2` reader. It first reimports raw pins, then copies and rehashes every row/chunk into a fresh sibling workspace, emits a deterministic Core V2 index and a separate raw-path crosswalk, independently verifies the staged closure through both Core reader layers, and atomically publishes only to an absent destination. The exact capture passed ten positive/negative fixture checks on Windows and Ubuntu 26.04.1 WSL2 with identical staged index, closure and map hashes. Receipt: `../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt.json` (SHA-256 `8d7fa612fc1ce0e88b86c152c964f1c7686719828713696295535c1dbb4f10ad`).

The output remains `CandidateOnly` / `NotAdmitted`: test roots are mechanics inputs, not owner approval, and the stage receipt itself does not establish PE/PDB identity; subsequent PEReader candidate review v2 now binds AddWord to the full-replay pair, but does not establish owner approval or complete Processor scope. It does not create the unsupported Roslyn Csc profile or run CWR3 composition; analyzers/generators/generated-source execution still needs a separate isolated profile. It also does not establish an atomic snapshot of mutable raw inputs, production Csc read/execution, trusted handoff, HWIR/RTL, simulation, or Processor equivalence. Integration remains INCOMPLETE.


### 2026-11-24 — Full-replay AddWord selector identity

A pinned metadata-only PEReader probe verifies `YAKSys_Hybrid_CPU.Core.ScalarAluOps.AddWord` as MethodDef `0x06001834` in the byte-identical full-replay PE/PDB pair (`1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859` / `164f6a911f94715ead588e843c6fcb2a6c77ebc5ae920fbedafa32fb80af718a`; MVID `ff458091-35ad-4db1-8458-a00fa367ffce`). See candidate review v2 at `../../artifacts/processor-20261114/processor-root-candidate-review-20261124/candidate-review.json` (SHA-256 `7701ac986c0f2d4613befa3d11c02667592d1fe8a9ac86f88d8bcf0dbf073b1e`) and its reproducible metadata probe. This corrects the prior note that this replay token had not been inspected.

Only this individual method identity is now bound to the exact replay output. It is still not owner-approved and does not define the complete Processor scope. The candidate root used for transport mechanics is not a source-admission receipt. Owner approval, full roots, CWR3 profile compatibility, trusted handoff, and Processor verification remain open; integration remains INCOMPLETE.


### 2026-11-24 — Raw Csc closure-profile sidecar

The raw-to-staged Core adapter now emits and independently audits `CscClosureProfileV1` alongside Core V2. The candidate sidecar binds five commands, all 2,218 file rows, 2,153 file-valued argv operands, per-command compiler/project/assets hashes, and all 50 captured generated-source rows to the raw capture and staged Core index/closure. The exact same staged index, transport map and profile hashes were produced on Windows and Ubuntu 26.04.1 WSL2. Eleven checks passed, including wrong raw pins, altered schema/chunk, argv mismatch, wrong external root and wrong profile pin. [Receipt](../../artifacts/processor-20261114/csc-capture-core-stage-20261124/receipt-profile-v2.json), SHA-256 `507902222f749b250e651cad7c01b0be7cecd0d829693768a8d067a5d9bc1da1`.

This profile records closure/path/ordinal facts only (`CandidateOnly`, `NotAdmitted`; execution and provenance `NotEstablished`). It is distinct from Roslyn re-emission profile V2, which still refuses the captured analyzer/generator/generated-source pipeline. No CWR3 source composition, owner-approved Processor source admission, trusted handoff, or hardware verification is claimed. Overall integration remains INCOMPLETE.


### 2026-11-23 generated-source role and CWR3 refusal regression

Core V2 staging now preserves 50 `generator-source` rows separately from the 1,191 Csc source operands. `CscGeneratedSourceOrderV1` independently binds captured paths/hints/order/bytes and full actual PDB path inventory (1,154 documents), with four mutation refusals. The CWR3 synthetic fixture now carries a well-formed generated-source row/profile entry and verifies the explicit generated-source gate rejects before stage publication. Windows/WSL staging fixture: 13 checks; CWR3 fixture exited 0. [Receipt and full logs](../../artifacts/processor-20261114/golden-generated-order-audit-20261123/receipt.json), receipt SHA-256 `bdd339ab27240b4383e1a23c078e81b899f8f09c668795516e576112315ee468`.

These checks establish captured byte/order/PDB-path consistency and a synthetic fail-closed CWR3 gate only. GeneratorDriver production execution/provenance, owner-approved roots, independent CWR3 composition for this capture, trusted handoff and all hardware verification remain open; integration remains INCOMPLETE.


### HB-INT-01 current portable/pin recheck — 2026-11-23

Current Bridge bytes preserve portable HWIR as source-snapshot-only with no default ProjectReference. Fresh .NET 11.0.100 Release default build passed with zero warnings/errors; `PortableDependencyBoundary.Tests.py` and `HWIR/Tests/test_parity_guard.py` passed. Empty and mismatched SDK pins refuse with `HBINT0104`; missing Core root/frontend refuses with `HBINT0101`. Positive pinned opt-in is carried by the existing current-Core build receipt: the clean Core clone is HEAD `9d0b4b9f50ab30bba3bea5eb2d59a4509cf0f435`, and the current project/pin-test bytes match the recorded Bridge input inventory. [Recheck receipt/logs](C:/Users/Yuriy/Desktop/CircuitWeave-main/artifacts/processor-20261114/bridge-portable-gate-20261123/receipt.json), SHA-256 `68e080e6938b0ee43d8cf33a6416ff272b24009ab459d0bafe5ca1bf5a7b729a`.

This closes local portable/pinned build mechanics only. Hosted CI, protected branch/trusted handoff, Golden execution, CWR3 complete Processor scope, RTL/simulation, and Processor equivalence remain open.


### Supplemental PE/PDB candidate closure — 2026-11-23

A new Core V2 candidate workspace now appends the exact recorded isolated-capture PE/PDB bytes to the 2,218-row staged input package as `compiler-pe` and `compiler-pdb`, preserving the original raw capture and old immutable stage. Core independently imported and audited the resulting 2,220 rows, output-role/profile joins, 50 generated-source entries, and all 1,154 actual PDB document paths; four malformed order/pin mutations were refused. Index SHA-256 `1c12a236664a283486cfd550c2d82b254e8b69bb9897fad17df8a04faabea4b2`, closure `cdd75ea5d434649976599d85323ada86bfe99899fa6cade5fc8b46ee9581b7c1`, closure profile `3af238e6fa6c9b2ed2d975c8f92cf596d21bf2890aa59aba1b93917be8a5ec02`. [Receipt and retained pair](../../artifacts/processor-20261114/csc-output-pair-stage-20261123/receipt-v1/receipt.json), SHA-256 `368d5538245a540b08a2fed4299149d86274641bba85901c62b3e7cdec639da3`.

This closes candidate output-byte availability only. Producer execution/provenance remain unestablished, the recorded independent Roslyn replay remains `UnqualifiedReplayMismatch`, and generated-source CWR3 composition, trusted handoff, owner-approved roots and all hardware/Processor verification remain open.


### Follow-up: staged Core V2 independent GeneratorDriver-order replay — 2026-11-23

The replay was repeated from the output-inclusive staged V2 closure, with 50 generated rows ordered only by the separately captured GeneratorDriver ordinals and generated document paths rooted at the separately observed driver output location. It emitted successfully with 0 parser diagnostics; its 1,154 PDB document paths and order match the captured Golden PDB, and its PDB SHA-256 `1319ba65368953d0d82c248de87dd21f9e1a8fda5d1ba8d069ea785d639475b6` matches the earlier independent-order replay. The PE does **not** match that earlier replay: `72ae3e4d9415e2707fd24707a10a5904642ab5848ed38b87adb0c468357dc7e2` vs `861292cb9d8d61aa977cd9f57cc30f344d979a87484c6ba1b55b083a9721730b`; neither matches captured Golden PE `1ed303674a94b65276ae56e57d877647d7e28400ac8c9b4d7ea6a4371d7b2859`. This inconsistent PE result despite an identical replay PDB is unresolved and supersedes the earlier statement that both PE and PDB matched the separate diagnostic replay. No Win32 resource was supplied. [Receipt, harness and output](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt.json); receipt SHA-256 `1e0833a810686397dce10cbfb67fbd47d5b5b4879aeb7694580b3f6cba0cc39e`.

Follow-up: compare the exact effective staged inputs and emit options between the two independent-order runs, then bind task-time VERSIONINFO/native-resource bytes to observed MSBuild/Csc execution. This remains a diagnostic ordering/path consistency result only; execution, provenance, PE/PDB equivalence, Core admission, trusted handoff and hardware verification remain open. Integration remains INCOMPLETE.


### Replay differential follow-up — 2026-11-23

A row-by-row audit compared the earlier role-separated Core profile (SHA-256 `a8f23695…`) with output-inclusive V2 (`3af238e6…`): all 1,352 non-output file keys, byte counts and SHA-256 values match; all 1,323 primary Csc argv tokens match (`e9efe337…`), as do working directory, generator output directory, compiler (`8b7a5476…`), project and assets pins. The previous replay harness (`d90667ea…`) was rerun against reconstructed indexes over both old and new staged chunks; both emitted PE `72ae3e4d…` and PDB `1319ba65…`. A second run of the new harness produced the same pair. Thus the earlier recorded PE `861292cb…` has not been reproduced from either retained staged closure, even though the PDB hash and document order are stable. Its original exact replay input bundle is not retained alongside the earlier receipt, so this does not prove which historical input varied.

A PEReader comparison of the two replay PEs found 2,725 types and 30,315 method definitions; method keys, signatures, IL bodies and method flags all match. Their MVIDs differ (`58183e89-e93d-4313-80c5-aa2fbfddd015` vs `32f04379-70b1-4da0-9a0f-7f5e4cabe391`), and metadata-level PE bytes remain different. This narrows the discrepancy to PE identity/metadata outside the compared method bodies but does not establish equivalence or explain the prior artifact. [Follow-up receipt and PE diff tool](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v2.json); receipt SHA-256 `57cd30a24d3ac3d045be7a9f5e37e76f0d73a083d77dbb87f185400e39a4e27a`.

Next owner/action condition: retain and hash the exact replay input index/bundle, Roslyn/runtime binaries and harness for every replay; reproduce the `861292cb…` result or supersede it with a fully pinned deterministic replay; then bind task-time resource production and rerun independent Core verification. No `Verified`, admission, execution/provenance or hardware-equivalence claim is made. Integration remains INCOMPLETE.


### PE metadata differential — 2026-11-23

The PE comparison narrowed the replay mismatch: the prior and current replay images have 2,725 types and 30,315 method definitions, with no missing methods, signature differences, IL-body differences or method-flag differences. All 35,147 custom-attribute semantic keys match. Metadata heaps `#Strings`, `#US` and `#Blob` are byte-identical; differences are 38 bytes in `#~`, 16 bytes in `#GUID` (the MVID), plus `.text`/`.reloc` section bytes. Therefore method-body parity is stronger than a smoke result, but it does not explain the PE identity/table delta, reproduce the earlier PE, or satisfy full PE/PDB equivalence. The comparison source and repeatability/input audit are retained in [receipt v2](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v2.json) (SHA-256 `1dac2e8701c21e8c25b4b424827227843bad8ddec64344f83bf9ebcb1912ebee`).

Next: identify the affected `#~` table/rows and map changed metadata tokens to their owning symbols, then reproduce or supersede the older PE using a fully retained input package and pinned runtime. Continue task-time VERSIONINFO binding and independent Core admission afterward. Integration remains INCOMPLETE.


### FieldRVA layout follow-up — 2026-11-23

The 38 changed `#~` bytes were mapped to all 33 `FieldRVA` rows. Every row points to the same FieldDef token in both replay PEs, every RVA moves by exactly `−40`, and all owners are in `<PrivateImplementationDetails>`. Method RVAs remain identical. The corresponding 536-byte static-data window is byte-identical after applying that relocation (SHA-256 `d0c81f92…`). This explains the table and relocation-section differences as an address-layout delta, but not what caused the 40-byte placement shift or the different MVID. [Field map and receipt v3](../../../../../CircuitWeave-main/artifacts/processor-20261114/golden-driver-order-replay-20261123/receipt-v3.json); receipt SHA-256 `dfb4586473a2b7fa3b6e73dc2f6cf1ef6390738c13d371c694d72a2eba89923a`.

Next: identify which emit/layout input or Roslyn writer decision shifts the `<PrivateImplementationDetails>` data base by 40 bytes while source/argv/profile hashes remain fixed; reproduce the prior PE under a retained exact runtime and harness. Full PE/PDB identity and trusted Core admission remain open; integration remains INCOMPLETE.
