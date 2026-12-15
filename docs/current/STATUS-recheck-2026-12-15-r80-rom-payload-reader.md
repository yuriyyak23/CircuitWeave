# R80 · strict immutable ROM payload reader · 2026-12-15

## Scope

Added `RomLookupPayloadV1` as a typed, versioned HWIR payload contract for the accepted ADR-0021 profile `hwp-rom-lookup-u8x256-u1-v1`. It validates version/profile, unsigned u8 address, unsigned two-state u1 result, exact depth/length 256, `0/1` entries, and the domain-separated lowercase SHA-256 from the v0.2 specification. Accepted entries are copied into `ImmutableArray<byte>`; a later caller-buffer mutation does not alter the accepted payload.

Integrated the reader into the retained ROM feasibility prototype. The pinned `Utils.cs` table still matches all 256 outputs of the independent even-popcount oracle. Twelve refusal mutations cover unsupported version/profile, wrong/signed address and result, four-state result, wrong depth/length, out-of-range entry, stale digest, and uppercase digest. Existing one-bit table mutation and one-byte source mutation checks still refuse.

This is the payload-value contract only. No canonical `hwir/v0.2` node/codec, request intent, source evidence/closure, source lowering, backend, publisher or loader was added. `GetParity` remains `NotEligible` because its source field is mutable and the approved captured graph/intent gates are unmet. `HWR0407`, the complete v0.1 codec/readers/canonical bytes, and production admission remain unchanged.

## Verification

SDK `11.0.101`:

```powershell
dotnet build tests/CircuitWeave.CWINT06.RomFeasibilityPrototype/RomFeasibilityPrototype.csproj -c Release --no-restore -t:Rebuild -v:q
dotnet run --no-build --project tests/CircuitWeave.CWINT06.RomFeasibilityPrototype/RomFeasibilityPrototype.csproj -c Release
dotnet build tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj -c Release -v:q
dotnet run --no-build --project tests/CircuitWeave.P03.HwirCanonical/CircuitWeave.P03.HwirCanonical.csproj -c Release
```

All commands exited `0`. The ROM project rebuilt with 594 `CS1591` warnings from public HWIR APIs and 0 errors; none of those warnings referenced the new `RomLookupPayloadV1` type. Its runner passed 256/256 oracle entries and all 12 payload refusals. The v0.1 P03 canonical smoke built with 0 warnings/errors and passed its canonical/semantic mutation checks.

The existing `rom-feasibility` CI job now checks the new reader-positive marker, caller-buffer isolation, all 12 refusal cases, and the unchanged `GetParity=NotEligible` / `hwirV02Codec=NotImplemented` boundary. The hosted workflow was not run; CI acceptance remains `NotEstablished`.

## Pins

| File | Bytes | SHA-256 |
|---|---:|---|
| `src/CircuitWeave.HWIR/RomLookupPayloadV1.cs` | 4,223 | `5ad09aa6ba2b093cf3504d492efb68f7180f6e03f9925f42acb7cf2acdd75315` |
| `tests/CircuitWeave.CWINT06.RomFeasibilityPrototype/Program.cs` | 11,672 | `ec9d764e23bae801aec1dd3850ea23c59e439097d5e34e00d1bad359899f3665` |
| `tests/CircuitWeave.CWINT06.RomFeasibilityPrototype/RomFeasibilityPrototype.csproj` | 480 | `41f131ed4fef939425eee4267b225fbe627c118b17af37602e5285049b8e2b20` |
| `tests/CircuitWeave.P03.HwirCanonical/Program.cs` | 20,363 | `6a4383ba190d268deeed5002d3c2ae2322b49386fe88d84098ed83cfd69d253f` |
| `.github/workflows/cw-int-06-bounded-roslyn.yml` | 12,585 | `f977f24a9c16b2fcbef8822bd29b9282cfcf53b05ce67ab181ed69520901c8ec` |
| `TempEnv/rom-payload-r80-rebuild-final.log` | 438,812 | `82cc9cd2fcfcfd30a1fc23a5c5c27fe0a48a88394cac692c2bd03162187bcbb2` |
| `TempEnv/rom-payload-r80-run.log` | 1,884 | `b6dd1e34b1344c51097f29e4bc710b12d972fe3fc93f52978ca1a81d26532f28` |
| `TempEnv/rom-payload-r80-p03-run.log` | 232 | `2b4b80415f45965843691bb84a62146f9e6344af7003cf48ec9299bbed0c7a05` |

Disposition: payload contract `Implemented/DiagnosticOnly`; GetParity lowering `NotEligible`; source closure and immutable intent `NotEstablished`; v0.2 codec `NotImplemented`; RTL `NotRun`; Source→RTL `Unmapped`.
