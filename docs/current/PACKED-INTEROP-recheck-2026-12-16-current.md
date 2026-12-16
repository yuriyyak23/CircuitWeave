# Packed interop replay on historical refs · 2026-12-16

> Historical evidence only. This receipt used Core `e19a92c582bb3f406f323e920b53cbeb375134b0`, HardwareBridge `539766ff5d37e1dfe6291208fc929c2013f5d01a`, and Studio `f15dce22471e79fb0408439d752353adfdc7f87e`. The observed local refs are Core `cd4fddb27b4dcd428c7d2f4845745ba8e0ba6a97`, HardwareBridge `19ab9e5714a5130299c04f2dfb5144085bb3f9c0`, and Studio `253f4aeca67edbc10d5f5252f9665fb6b8e9fba9`. These historical build/runner results do not establish current-ref behavior.
Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0`, HardwareBridge HEAD `539766ff5d37e1dfe6291208fc929c2013f5d01a`, Studio HEAD `f15dce22471e79fb0408439d752353adfdc7f87e`; all SDKs `11.0.101`, with dirty worktrees preserved. `HardwareBridgeRoot` and `StudioRoot` pointed at those sibling checkouts. Release build command `dotnet build tests/CircuitWeave.PackedInterop/CircuitWeave.PackedInterop.csproj -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false` and execution `dotnet tests/CircuitWeave.PackedInterop/bin/Release/net11.0/CircuitWeave.PackedInterop.dll` both exited `0`.

The fixture serialized one packed v3 request through the Core/HB request writer, HB production reader, Studio request reader and Core CLI producer. It compiled the selected `Pair.Step` source independently and compared 50 state/output vectors against generated HWIR. v1/v2/v3 positive fixtures and wrong reset, missing/null reset, alias, arity/timing, return-type and semantic-identity refusals passed. `CWHLS1017`, `CWHLS2010`, and `CWHLS2018` remained enforced.

CW-AUD-48/50 source audit: PackedStateLocation.Storage(IOperation) is an internal method in the Core frontend assembly, and both RoslynPackedStateProjection and PackedInstanceHelperBinder call it within that assembly; the current Release compilation proves the intended accessibility. The location-keyed SSA uses PackedStateFieldBindingV1 binding.Location, not Dictionary<IFieldSymbol, ...>. Pair.Step maps Left.Word and Right.Word separately despite their shared Cell.Word declaration; the independent source oracle checks reads, writes, helper composition, separate CFG versions/joins and returned state for both locations. Potential class aliasing remains refused.

| Evidence | Bytes | SHA-256 |
|---|---:|---|
| Request | 25,270,199 | `a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb` |
| Producer response | 690 | `15767fcb1e06d23d1e598840c93ea06a5a5e885efb2bbc4f530c5489e64d1a98` |
| Snapshot | — | `27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05` |
| Producer image | — | `7e0f54c0c60caa95342fbd0122c17332d2f7ed2091eaf34946912bb687e873ce` |
| Producer source manifest | 44,298 | `28b548411b9478c24b7c044bea949ad6225294440c08d8bd091eba7ad66f368e` |
| Selected `Pair.Step` source | — | `7a2e988adbbc0cee7f882374ae03386735568b56f2681636df6c2fcdd835f047` |
| v1 descriptor | 685 | `1f37759ee169373090c1f10e9693a29b75f7d14529f1d9efe38dccee872529de` |
| v2 descriptor | 835 | `b2742e6592fcd163fff81f316ae3cc1f40e25694c19d43d3f372798b07771aa2` |
| v3 descriptor | 897 | `623cafa1bfbbf665d391595bd206bfe1c1d3bddb712e3b3beb5fd743ca02829e` |
| Build log (`%TEMP%/cw-packed-current-20261216/build.log`) | 3,247 | `EE9A03A05CDAC36C192FE4A9F97591EF4CF2909BFAC5992AA0D2A6DB586DC0B5` |
| Runner log (`%TEMP%/cw-packed-current-20261216/run.log`) | 1,824 | `EFB1F0305C5C76D644863F96060C852856AC2E7C394F047EE8E0B3A38DDB46CB` |

Producer returned `CandidateOnly`, `publicationStatus=Blocked`, RTL `NotRun`, admission `NotAdmitted`; this replay does not establish real Csc consumption or production publication acceptance. The local `%TEMP%` logs are diagnostic receipts, not custody artifacts.
## `CWHLS2010` prior-state preservation mutation · current fixture

`tests/CircuitWeave.PackedInterop/Program.cs` now creates a candidate publication first, snapshots every file as sorted relative path/length/SHA-256, writes an existing sentinel session, invokes the policy-bearing route, then asserts `CWHLS2010`, exact prior workspace inventory, byte-identical session, and no new result file. The check requires a nonempty prior publication containing `studio.project.json`, so preservation is not vacuous. The runner prints `PASS CWHLS2010 leaves the pre-existing publication and session bytes unchanged`.

At Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`, with the same HardwareBridge and Studio HEADs recorded above, PackedInterop Release build and complete runner both exited `0`. Existing strict refusals and all 50 independent Pair.Step vectors also passed. Producer publication remains `CandidateOnly`/`Blocked`; this test proves no-write refusal only and does not create positive policy authorization.

| Evidence | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.PackedInterop/Program.cs` | 20,836 | `0f17b21fc96677c2b76ccd9448ef7925a6715120677df12a49a56fc373482bcd` |
| Build log (`%TEMP%/cw-packed-policy-retention-20261216/build.log`) | 3,247 | `1AAB3D41BA578FB1372CB3E2778C162BBF6D85412A93F516AFCBD4E0993941AB` |
| Runner log (`%TEMP%/cw-packed-policy-retention-20261216/run.log`) | 1,904 | `D633BC8EE7843256BBCC151E69A1B13F688962E06BF888AA0439E65B66A61F02` |

These are local diagnostic pins, not custody artifacts.
### Final policy refusal replay with prior-result sentinel

The refusal fixture was extended to preserve an existing policy result as well as an existing session and candidate workspace, then to separately prove that a new result path remains absent. Both Producer invocations returned `CWHLS2010`; prior workspace inventory (including a nonempty `studio.project.json` publication), session bytes and existing result bytes were unchanged. The new-result case created no output. Complete packed interop build and runner again exited `0`; the visible runner line is `PASS CWHLS2010 preserves existing workspace/session/result bytes and does not create a new result`.

| Evidence | Bytes | SHA-256 |
|---|---:|---|
| `tests/CircuitWeave.PackedInterop/Program.cs` | 21,630 | `f5bd6c3baf06caf37bd182838ce2b170fbe6ef5a62b4a490fce73f3327a0fcba` |
| Build log (`%TEMP%/cw-packed-policy-retention-20261216/build.log`) | 3,247 | `B87BD42A4DB0E24E9907A5FAEDD638A4C8C9005EF9610E283156E6175AFC5CDF` |
| Runner log (`%TEMP%/cw-packed-policy-retention-20261216/run.log`) | 1,923 | `CE2810183982BE66BFA5E8364862B92162D85950BE88E9E24BC5614EC277A7DC` |

This confirms fail-closed no-write behavior only. Positive policy publication remains blocked pending the authenticated same-run isolation host described in the [policy route audit](POLICY-ROUTE-recheck-2026-12-16.md).