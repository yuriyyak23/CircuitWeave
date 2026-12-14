# Recovery Row 4 — no-RID locked restore refresh

Date: 2026-12-14 (Europe/Moscow)

This is append-only stabilization evidence. Recovery Row 4 remains `Partial`; this refresh does not supply or infer an approved RID set and does not close the nine-lockfile acceptance criterion.

## Exact b6040c replay

The main Core checkout moved from requested HEAD `b6040c78300279ca1a3e96d56e6e572499612f63` to `f491318ae4e653c4f4caa2180cb46db071fab8c0` before the replay. The requested exact Core revision was therefore checked in a separate detached worktree `TempEnv/r52-row4-20261214T171410Z-f491/core-b6040c-worktree`. That worktree was clean before and after (porcelain count 0), SDK `11.0.101`, `rollForward=disable`. All 20 tracked lockfiles retained identical state, length and SHA-256; before/after inventories are each 4,726 B and both have SHA-256 `CCC00B0E672CE0323120C20365AC8FF4BEE092E1B7F74A3BE21ECA0FCCAFFBB8`.

| Exact command (no RID) | Exit | Log bytes / SHA-256 |
|---|---:|---|
| `dotnet restore tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj --locked-mode` | 0 | 1,578 / `10D31827392A3BD1B01001DADBD6665027FA5299D5018506B4C5C91BF10F2F47` |
| `dotnet restore tests/CircuitWeave.ProcessIsolationReceipt.Smoke/CircuitWeave.ProcessIsolationReceipt.Smoke.csproj --locked-mode` | 0 | 3,169 / `9E73A56C993C7482B7FCBAD95C46FDA1F98352244343D2C1FA343B7A2355944A` |
| `dotnet restore tests/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke.csproj --locked-mode` | 0 | 423 / `84B4C24D5B040F776CA643A049FBBE59EAD67CB0382EF478C56C318D237094BA` |

## Current f491318 replay

The same three exact commands were rerun on main Core HEAD `f491318ae4e653c4f4caa2180cb46db071fab8c0`, each exit `0`; logs and inventories are under `TempEnv/r52-row4-20261214T171410Z-f491/`.

| Exact command (no RID) | Exit | Log bytes / SHA-256 |
|---|---:|---|
| `dotnet restore tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj --locked-mode` | 0 | 1,058 / `3C8D2C92F3A22F218409389E3C82D6DDA636F1369EAE4EAC52D9FFDB5EEC0717` |
| `dotnet restore tests/CircuitWeave.ProcessIsolationReceipt.Smoke/CircuitWeave.ProcessIsolationReceipt.Smoke.csproj --locked-mode` | 0 | 2,141 / `A9B784960D33ED468CEA318C4269A98CD534A13933E26ECC02D8042754559B40` |
| `dotnet restore tests/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke.csproj --locked-mode` | 0 | 163 / `661ADE438B6FA49617BBFC7234920E24E01CC439051C292BC4C4F27E1E32D4D2` |

All 20 tracked lock pins also remained unchanged on `f491318`; before/after inventory files are each 4,521 B, both SHA-256 `718BF87FA3B1F799FCE4595E376389BB099DD285229D20FC3CBFAFEFF0C7CEB0`. Across the target projects, only `tests/CircuitWeave.CscFileIoObservation.Smoke/packages.lock.json` exists (8,594 B / SHA-256 `852966AB92BE69573C12AA33BF92BEA72130DCC617C835DDA29BD4D2E4203031`). `tests/CircuitWeave.ProcessIsolationReceipt.Smoke/packages.lock.json` and `tests/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke/packages.lock.json` are absent both before and after; no lock was generated or edited.

The first scripted attempt, retained separately under `TempEnv/r52-row4-20261214T171240Z/`, was malformed by PowerShell argument splitting and exited 1 with MSB1008 before restore. It is excluded from successful replay evidence. No source or lockfile was modified.

## Gate and retry condition

The no-RID path for three smoke graphs passed on both exact Core revisions. Row 4 remains `Partial`: the Core dependency/CI owner must approve the supported RID set, after which all nine declared lockfiles must pass clean locked restores for every approved RID with before/after pin equality. Do not infer the missing lockfiles or add a guessed RID.
