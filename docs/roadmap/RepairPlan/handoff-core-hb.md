# Core/HB test handoff · active state

Historical and superseded handoff entries are archived at `docs/archive/handoff-core-hb-legacy-20261229-cleanup.md`.

## Current test baseline

- Editor: test chat
- Core HEAD: `a1f17d62c2f26227b9a79a20341f02dbf953eef2`
- SDK: `11.0.101`
- Restore: not run
- WinUI: excluded
- CWINT06 latest DLL: `9EB6E1FE1E969FB5263E2CC7A38A85D4C6134AE0C814DE180377CD0042B0E089`
- HWIR smoke latest DLL: `C9E69E6FCB4A235E8AD0DCC32D79388601991CA81BBEB6C2D2519DBC7D967555`

## Latest evidence

Focused CWINT06 builds and runners pass for FG01, CWID025, FG02, FG03, FG04, FG05/06 SEM1/SEM2 and NOP source/refusal checks. The scheduler diagnostic rejects unmapped `step.next-pc` and returns no candidate. HWIR smoke passes codec syntax, digest/refusal, image and structural vectors. These results are local source, syntax, refusal or candidate evidence only.

## Open inputs

- Validator-owned v0.2 banked-RAM transition/read-enable/collision/NoChange and digest/serializer contract
- Approved scheduler resource and capacity rows for `step.next-pc`
- Accepted NOP semantic reader/admission contract
- Host-held independent CPU/image pins with same-AttemptId custody
- Runtime BIR, RTL and qualification evidence

No current entry claims Host custody, independent oracle approval, runtime admission or qualification.
## Latest baseline rerun
Core HEAD a1f17d62c2f26227b9a79a20341f02dbf953eef2. CWINT06 build --no-restore passed with 0 warnings/0 errors. fg05-06-sem-current exited 0. DLL DFA7F2EDA24A06F2122127D446BFA6170758C3CC473A24F25FDD846A9D83A265. Evidence remains local candidate behavior only.

## FG06 HWIR smoke latest rerun
Core HEAD `a1f17d62c2f26227b9a79a20341f02dbf953eef2`. HWIR Smoke no-restore build passed with 38 warnings/0 errors and runner exited 0. Codec SHA `F0CCC5A9A79550D8EFCC498E8BD510172A180DCC7561D95C1969A4C7252EF159`; DLL `E6AB2D9FB36C6781538D08A6BCC8D415174B74A03475EBEDE2D26AD6BEC5447F`. Local refusal/syntax/structural evidence only.
