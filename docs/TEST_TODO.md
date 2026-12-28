# TEST TODO · active verification queue

Last cleanup: 2026-12-29. Historical queue and superseded entries are archived under `docs/archive/`.

## Rules

- Test chat may edit and run focused tests. Do not modify production code for a test.
- `CircuitWeave.Studio.WinUI` is excluded completely.
- Restore is prohibited. Use existing assets and `--no-restore`.
- Record exact revision, input hashes, command, result, and evidence boundary here.

## Current verified baseline

- Repository HEAD `ef42f6d81635301e411a8a00da7bec7e38c02070`
- SDK `11.0.101`
- CWINT06 graph uses existing assets, no WinUI edge, RID unset
- Latest CWINT06 DLL `DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265`
- Latest HWIR smoke DLL `C9E69E6FCB4A235E8AD0DCC32D79388601991CA81BBEB6C2D2519DBC7D967555`

## Completed current checks

| ID | Status | Evidence boundary |
|---|---|---|
| FG01 multi-root alias and refusal | Pass | Formal identity and typed refusal only |
| CWID025 receiver/memory | Pass | Isolated local checks |
| FG02 ProcessOp canonical SHA | Pass | Local 1,254,114-byte checkpoint, SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511`, no independent approval |
| FG03 StepSourceBinding edge/mutation | Pass | Actual8080 source binding and fail-closed mutation |
| FG03 wrap/self-overwrite | Pass | Local sample and pre-cancel, no mid-operation cancellation seam |
| FG03 oracle bridge refusal | Pass | Local typed bridge, no independent expected-value provenance |
| FG03 snapshot capability | Pass | Local bridge and refusal behavior, no snapshot provider |
| FG04 null pins | Pass | Typed `FG04-ADMISSION-PIN` refusal |
| FG04 prepared identity stage | Pass | Four local effects, canonical SHA `d94d15592ef76f456d93837c6146c0c0ba71fe563362fb2f053b4f1955e96511` |
| FG04 source syntax and SourceEffectId collision | Pass | Per-path syntax evidence, consumer admission not exercised |
| FG05 scheduler diagnostic | Pass | Unknown `step.next-pc` refused, no candidate |
| FG05/06 SEM1/SEM2 | Pass | Local candidate behavior only |
| FG06 HWIR codec/refusal smoke | Pass | Syntax, digest/refusal, image and structural smoke |
| NOP reader guards | Pass | Typed input/source/body refusals, no Success |
| NOP ProcessOp call edge | Pass | Current bounded NOP fixture, positive and negative binding vectors |

## Open blockers and next inputs

1. Validator owner must provide the accepted v0.2 banked-RAM transition, read-enable, collision, initialization and NoChange contract, plus digest/serializer-consumer semantics.
2. Scheduler owner or caller must provide approved `step.next-pc` resource ID and capacity rows.
3. NOP reader owner must provide an accepted semantic admission path beyond current typed refusals.
4. Host must provide independently held same-AttemptId CPU/image expected pins and custody evidence.
5. Runtime BIR, RTL, independent oracle approval and qualification remain NotRun.
6. `ImmediateReadSourceEvidence` multi-declaration `BackingMismatch` remains NotRun because no identity-preserving Roslyn field-symbol seam is available.

Do not mark an open item complete from synthetic or source-only evidence.
## Latest baseline rerun

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, CWINT06 Release --no-restore build passed with 0 warnings and 0 errors. --fg05-06-sem-current exited 0. DLL SHA DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265. Local SEM1/SEM2 candidate behavior passed. Independent approval, runtime BIR, Host custody and qualification remain NotRun.

## FG06 HWIR smoke latest rerun

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, HWIR Smoke Release `--no-restore` build passed with 38 warnings and 0 errors. Runner exited 0. `BankedRamDesignCodecV2.cs` SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`; DLL SHA `E6AB2D9FB36C6781538D08A6BCC8D415174B74A03475EBEDE2D26AD6BEC5447F`. Image reader, v0.2 digest/refusal, codec syntax and structural smoke passed. Semantic admission, synthesis, equivalence and qualification remain NotRun.

## NOP production caller source review

At source-linked Core revision `a1f17d62c2f26227b9a79a20341f02dbf953eef2`, source search found `TryReadAndAdmitNopFetchOnly` and `NopStepReaderRequestV1` only in `PinnedStep.cs` and focused test fixtures. No Core, Frontend or CLI production caller supplies NOP source pins, canonical bytes and one AttemptId. Caller integration, runtime, retirement and scheduling remain NotRun.

#### FG-03/04 ReaderReady caller audit · `fg03-readerready-caller-audit-current` · NotRun

No production caller was found for `TryCreateNopReaderReadyFacadeV1` with approved OwnerId, CustodyId and the same AttemptId. Future verification requires that Core/CLI input set and must preserve the fetch-only capability boundary. Runtime, retirement and Host custody remain NotRun.

### fg06-banked-preflight-hardening-20261229-02 · NotRun

Source SHA 855D3A145EB56745508F9C0418750845B2696129A541CC9B32AE6CF26E106F56 at Core HEAD ef42f6d81635301e411a8a00da7bec7e38c02070. Review only. Build, tests and runtime remain NotRun. Acceptance still requires strict semantic profile and accepted-design digest binding.

FG-03 ReaderReady facade review g03-reader-ready-facade-review-current — NotRun. SourceReviewed at Core HEAD ef42f6d81635301e411a8a00da7bec7e38c02070, PinnedStep SHA 018A6819ED2C94711548FE5E1DF2AA9F2E82F434B24F466DAACB83D616BDE0AC. Next input is a real Core reader consumer caller and execution AttemptId.

#### FG-03/04 ReaderReady facade re-audit · `fg03-readerready-facade-reaudit-current` · NotRun

Only `PinnedStep.cs` creates `NopReaderReadyFacadeV1`. No Core, Frontend or CLI caller supplies approved OwnerId, CustodyId, one Compilation and the same AttemptId. Future verification requires that caller and preserves typed refusals and the fetch-only capability flags. Runtime, retirement and Host custody remain NotRun.
