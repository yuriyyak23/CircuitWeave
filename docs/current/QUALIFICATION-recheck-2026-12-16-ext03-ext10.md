# EXT03 / EXT10 and U8 qualification recheck · 2026-12-16

Core HEAD observed 820f5cba7324725b97ed233616324e2275d9dec0, SDK 11.0.101. Other work is in progress in this checkout.

- EXT03: Release build succeeded with 0 warnings/errors. The --unit runner exited 0 with PASS=3, FAIL=0, SKIP=35. Windows refuses the Linux-only provider before fixture validation. Native simulation NotRun because approved pins were unavailable.
- EXT10: Release build succeeded with 0 warnings/errors. Runner exited 0 with 57 source/policy checks. EDA NotRun and provider lock Blocked.
- U8 custody: py -3 tools/qualification/VerifyEvidenceIndex.py --self-test exited 0 (8 checks, symlink cases skipped). The historical R76 index recheck exited 1 with ARTIFACT_PIN_MISMATCH for CscCaptureHost.cs, expected 22259 bytes / 84e40bca7efa1b455eb9462607debf727417a56b51465c3f11ad4ae5062161c5, observed 23106 bytes / 5d8357ca4ac659413bca5828ec9999f572df1d86448c012312d5022775cebd4a. Historical index remains unchanged.
- M0-Q remains Blocked pending independent trust, closure and capture evidence. M6-Q/M8-Q NotRun, overall NotEstablished. No signing or admission is established. Qualification owner must supply approved independent pins and clean-host evidence before rerunning qualification. Actual ADC remains separate. FPGA/ASIC require target-specific constraints and physical evidence.

Commands used dotnet build tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release then dotnet run --project tests/CircuitWeave.EXT03.Simulation/CircuitWeave.EXT03.Simulation.csproj -c Release --no-build -- --unit. EXT10 used the corresponding tests/CircuitWeave.EXT10.ReusableIp project with build -c Release and run --no-build -c Release. Index command used --index-path artifacts/csharp-hls/qualification-preflight/20261215-post-r75-recheck-r76/evidence-index.json --core-root . --allowed-root .. .
## Separate Core policy and isolation smoke checks

SDK 11.0.101. Release builds and runners for CircuitWeave.RunPolicy.Smoke and CircuitWeave.ProcessIsolationReceipt.Smoke exited 0. RunPolicy requires the fixture argument:
dotnet run --project tests/CircuitWeave.RunPolicy.Smoke/CircuitWeave.RunPolicy.Smoke.csproj -c Release --no-build -- tests/CircuitWeave.RunPolicy.Smoke/Fixtures
The initial invocation without that argument failed before checks (exit -532462766). The corrected run passed shared v1 pair, seven result and five session refusals, six limit boundaries, typed requested/effective resolution and substitution refusal, no-write policy refusals and legacy transport. ProcessIsolationReceipt passed shared positive, seven refusals, external process pin mismatch and canonical digest invariants. These are separate smoke checks. They do not establish packed interoperability or a fresh-run replay of a production receipt.
## P3 qualification recheck · 2026-12-16

Core HEAD e19a92c582bb3f406f323e920b53cbeb375134b0, SDK 11.0.101. R76 evidence-index SHA-256 f71ebbee7c335dc883efcbc5ac21b788d5791af6c063b1ecac1ecd03deb04505. The latest live recheck returned exit 1, ARTIFACT_PIN_MISMATCH on docs/current/STATUS.md (expected 69,223 bytes / 701db4906916dc091bca5a6ab35d4343697a20106ab3fd9958f1c7dfb6f0cb01, observed 7,194 bytes / 33c0d36b48d9ef0e71ccddf36f85410bf28838ce64e33f1228e80e664fe9bcd1). Earlier recheck reported changed HB CscCaptureHost.cs. The verifier stops at the first mismatch. Neither run establishes current byte custody. Self-test exit 0, 8 checks, symlink escape cases skipped.

Commands from Core root
- py -3 tools/qualification/VerifyEvidenceIndex.py --index-path artifacts/csharp-hls/qualification-preflight/20261215-post-r75-recheck-r76/evidence-index.json --core-root . --allowed-root ..
- py -3 tools/qualification/VerifyEvidenceIndex.py --self-test

Qualification owner must supply an immutable package with independent trusted pins, custody and clean-host deployment/acceptance evidence for each scope. ADR-0028 remains Proposed/Pending owner review. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished. Signing false, admission None. Native FPGA/ASIC qualification requires target-specific constraints and physical evidence. Actual ADC remains separate. Historical index unchanged.

## Status pin after later development updates

The Core STATUS file has subsequently changed as additional rechecks were recorded. Its current bytes are 9,163 with SHA-256 888b99ba9c9833a54739097aad9e0fad047aa07afd2dca2f63603d7d81d23eca. R76 still pins 69,223 bytes with SHA-256 701db4906916dc091bca5a6ab35d4343697a20106ab3fd9958f1c7dfb6f0cb01. These values do not match. The historical index is intentionally unchanged because current independent trust and custody pins are unavailable; qualification remains blocked.

## Current HEAD live index recheck · 2026-12-16

Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`. `py -3 tools/qualification/VerifyEvidenceIndex.py --self-test` exited 0 with `PASS_SELF_TEST`, 8 checks; both symlink escape cases were skipped because Windows link creation was unavailable. The live R76 index command exited 1 with `ARTIFACT_PIN_MISMATCH` for `docs/current/STATUS.md`: expected 69,223 bytes / SHA-256 `701db4906916dc091bca5a6ab35d4343697a20106ab3fd9958f1c7dfb6f0cb01`, observed 10,436 bytes / SHA-256 `89e83be1b889f82a07da0bee956d493f8fe798a27e7f18e6374c41ac1f1a6aca`. The index was not changed; local status changes have no independent custody pins. M0-Q remains Blocked, M6-Q/M8-Q NotRun, overall NotEstablished; no signing/admission or physical qualification is established.
### Final live attempt after current status updates

A final R76 live verifier replay exited 1 on `docs/current/STATUS.md` (expected 69,223 bytes / SHA-256 `701db4906916dc091bca5a6ab35d4343697a20106ab3fd9958f1c7dfb6f0cb01`; observed 10,894 bytes / SHA-256 `981076b7deeca6ae234adf508e1313c8dfcab09c6ce3e419d2002ca551d4a073`). This exact byte observation was taken after the current status update. The historical index was not modified and the status file was not edited afterward. Failure remains a custody/pin mismatch, not a qualification pass.