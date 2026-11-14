# EXT10 — pinned offline PULP source snapshots (candidate-only)

**Status:** source-integrity/scoped metadata adapter implemented; real PULP RTL elaboration,
protocol/CDC proof, target timing and IP acceptance **BLOCKED / NOT RUN**. This does not
extend HWIR, modify verification authority, or register a new `IHardwareIpProvider`.

## Upstream identities and concrete examples

| Example | Exact immutable commit | Tagged version | Entry | Declared source closure |
|---|---|---|---|---|
| PULP Common Cells FIFO | [9ca8a7655f741e7dd5736669a20a301325194c28](https://github.com/pulp-platform/common_cells/commit/9ca8a7655f741e7dd5736669a20a301325194c28) | `v1.39.0` | `fifo_v3` | `src/fifo_v3.sv`, `include/common_cells/assertions.svh`, `LICENSE` |
| PULP Common Cells CDC | same commit | `v1.39.0` | `cdc_2phase` | `src/cdc_2phase.sv`, `LICENSE` |
| PULP AXI cut | [42ca270ebd8bbbc1c64ddc0ca712e722eb9e3f06](https://github.com/pulp-platform/axi/commit/42ca270ebd8bbbc1c64ddc0ca712e722eb9e3f06) | `v0.39.11` | `axi_cut` | `src/axi_cut.sv`, `src/axi_intf.sv`, `src/axi_pkg.sv`, `include/axi/{assign,typedef}.svh`, AXI `LICENSE`, plus Common Cells v1.39.0 `src/spill_register.sv`, `src/spill_register_flushable.sv`, `include/common_cells/assertions.svh`, `LICENSE` |

Source files are **not vendored**. `PulpReusableIpProfiles` carries explicit
path→Git blob SHA-1 **and independent SHA-256** pins read from each upstream release file.
`PulpOfflineSnapshotCatalog.Import` receives bytes *in memory*, accepts
only one of these three hardcoded profiles, checks the exact file set, limits
single files to 8 MiB / total to 32 MiB, **requires** a lowercase 64-character
SHA-256 pin and 40-character Git SHA-1 pin for every file (no null/fallback),
rejects duplicate pinned file paths and verifies each independent SHA-256 pin and canonical Git blob ID
(`SHA1("blob " + decimal byte count + NUL + bytes)`), then recomputes SHA-256
for each actual file and deterministic length-delimited source/dependency bundles.
Unknown/extra/missing/stale files are rejected. Git SHA-1 is **legacy upstream
object identity, not a modern independent security hash**; no independent signed
commit-tree verification was performed. SHA-256 is checked against a pre-reviewed file digest, and bundled SHA-256 identifies
the frozen *local snapshot*, not evidence that source is safe or semantically correct.

AXI `ips_list.yml` at this tag names `common_cells: v1.39.0` (source revision above).
The AXI Common Cells subtree is an explicitly pinned dependency, not an implicit
PATH/filesystem/package-manager lookup. These declared closures describe files
needed for *the selected examples*; complete macro/technology/EDA elaboration
closure is **UNVERIFIED**. There is no claim of target-ready IP.

## Ports, parameters and temporal refusal

### `fifo_v3` example

Pins: `clk_i`, `rst_ni`, `flush_i`, `testmode_i`,
`full_o`, `empty_o`, `usage_o`, `data_i`, `push_i`,
`data_o`, `pop_i`. Frozen specialization:
`DATA_WIDTH=32`, `DEPTH=8`, `ADDR_DEPTH=3`,
`dtype=logic[31:0]`, `FALL_THROUGH=0`.
The module source uses positive clock edges and active-low asynchronous
reset; `flush_i` resets queue pointers on the next positive edge.
`data_o` selects the current stored head combinationally, while push/pop
change pointer/count state after a clock edge. At the selected `DEPTH=8`, `usage_o` is only three bits, so its slice of the internal four-bit occupancy counter wraps to zero when full: **do not use `usage_o==0` as empty proof**. Illegal pop-empty and
push-full are asserted against by upstream RTL when assertions are enabled;
concurrent accepted pop/push preserves occupancy only if both were
eligible. Read/write collision ordering, boundary cases and any RAM mapping
are **not proved**: `ReadDuringWrite` and collision priority cannot be
represented by the present local admission contract.

### `cdc_2phase`

Ports: `src_rst_ni`, `src_clk_i`, `src_data_i`,
`src_valid_i`, `src_ready_o`, `dst_rst_ni`,
`dst_clk_i`, `dst_data_o`, `dst_valid_o`,
`dst_ready_i`. The module is a two-phase request/ack crossing with
variable latency; type `T` requires an independently elaborated width.
Upstream expressly disallows casual warm reset: both resets must be
asserted together for power-on reset and independently deasserted
synchronously. Physical `async_req`/`async_ack`/`async_data` max-delay
constraints (at most the shorter domain period) and RDC/CDC signoff
are **mandatory**, **NOT RUN**. No CDC safety approval is inferred.

### `axi_cut`

Ports: `clk_i`, `rst_ni`, `slv_req_i`, `slv_resp_o`,
`mst_req_o`, `mst_resp_i`; request/response are *struct type
parameters*, not a scalar bit width inferred by this adapter.
AW, W, B, AR and R are separate ready-valid channels, each connecting
to a Common Cells `spill_register`/two-entry flushable register.
`BypassAw/W/B/Ar/R=0` is the example. Backpressure makes
transaction latency variable; bypass affects path timing.
AXI widths, full channel and ordering protocol checks, RTL parser
elaboration, reset tests and injection-based verification are
**UNVERIFIED**. The current `HwHardwareContract` cannot faithfully
encode this channel/clock behavior, thus neither the IP nor any
ASIC/FPGA target may be accepted from these descriptions.

`RequireExactExpectation` compares the exact reviewed ports, type/width
parameter declarations, reset/clock, latency, handshake, collision,
target restrictions, tag, commit and SPDX identity. It rejects changes
rather than projecting an unrepresentable protocol onto a generic combinational
contract. This is a metadata check, **not RTL behavioral proof**. The post-merge
audit now classifies a modified read/write collision as
`IP1117 UnrepresentableCollision`, and a modified target restriction as
`IP1105 UnsupportedTarget`, rather than misreporting both as latency errors.

## Existing `cwip.local/v1` boundary

`PulpOfflineSnapshot.DraftLocalManifest` creates a **draft only** containing
the source bundle SHA-256, cross-repository dependency SHA-256 and exact version
as a `local-manifest` provider identity. The independent path
`AttemptLocalQualification` verifies this identity against the imported
snapshot and calls **existing**
`IpLocalManifestCodec.CanonicalJson` →
`LocalManifestIpProvider` strict parsing and
`IpLocalManifestCodec.VerifyArtifacts` with a real local artifact bundle
and a supplied independent `IHardwareIpEvidenceAuthority`. **Post-merge
hardening:** the attempted qualification now validates the exact manifest through
`IpLocalManifestCodec.CanonicalJson`, constructs the existing
`LocalManifestIpProvider` (for strict local-manifest replay), verifies the
actual local source/dependency bytes and target identity, and **unconditionally
refuses** qualification with `IP1116 UnrepresentableClockEdge` for any
otherwise allowable license. It deliberately does *not* call `Query/Qualify`
or the evidence authority for FIFO/CDC/AXI, because this schema cannot
represent their semantics. An even permissive or forged evidence authority
cannot override the refusal. No alternate registry, parser, permission broker,
waiver or lock issuer exists.

Currently it MUST fail first at the existing SPDX allowlist because genuine
PULP examples use **`SHL-0.51`**. **Do not replace this value with
`Apache-2.0` to make the gate pass**. Even after an independently
reviewed license decision, existing `IpCompatibilityEngine` rejects
clocked, reset, RAM collision, CDC and ready-valid semantics without
expressive contracts and independent evidence. `Resolve` is not used.
No `HardwareResolvedIp`, accepted RTL or verified evidence is produced.

## SPDX / NOTICE / SBOM / distribution decision

- Both pinned upstream repositories contain the **Solderpad Hardware
  License v0.51** `LICENSE`; they also include copyright notices in
  individual RTL headers. PULP Common Cells `assertions.svh` declares
  **`Apache-2.0`** for that file. Preserve per-file notices and attribution.
- Solderpad 0.51 includes an option relating to Apache-2.0 treatment; this
  needs explicit legal review in the context of the specific rights holder,
  version, derivative RTL, macros, synthesis output, redistribution and
  commercial hardware. The source adapter does **not** exercise that option
  or approve sublicensing automatically.
- Internal/offline evaluation using user-supplied local bytes differs from
  distributing source files, macro/header copies, compiled HDL/netlists,
  gate-level bitstreams or a commercial product. Each distribution mode must
  have a recorded decision and license/NOTICE delivery plan.
- The exact per-file pin table and computed SHA-256 digests form a *bounded
  inventory*, not a comprehensive third-party SPDX SBOM. Check for
  repository and per-file NOTICE files, transitive IP/header dependencies
  and third-party notices at distribution time. No `NOTICE` is fabricated.
- IP revisions are fixed; **no native EDA executable or OS-specific binary**
  is included or executed. When a real tool is later used, its version,
  binary/dependency hashes, provenance, permissions and target must be
  independently pinned in ToolBridge; a source commit does not pin a tool.

## Threat model and permissions

Threats: malicious/opened project triggering execution, path traversal,
stale/changeable sources, silent extra dependency, provider-version substitution,
SPDX relabeling, width/reset/latency drift, forged proof and SHA-1 collision
limitations. This adapter accepts caller-owned memory buffers only;
no filesystem traversal, no network fetch, no package scripts,
no executable resolution via PATH, no auto-execution from project open and
no verification attestation. Imports copy payload bytes and check expected
Git blob identities before creating immutable digest metadata. A privileged
caller obtaining its own upstream bytes and checking release provenance
remains outside this adapter's trust boundary. Explicit permissions to read
and redistribute those bytes are **not** conferred by import success.

## Test / OS / tool matrix and exact commands

| Environment | Command | Result |
|---|---|---|
| This execution container (Linux) | `which dotnet` | **NOT INSTALLED** (no path); cannot run `dotnet build/test` locally |
| This execution container (Linux) | `git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD` | **BLOCKED**: hostname DNS resolution unavailable; source obtained through authenticated GitHub connector |
| CI proposed, Ubuntu 24.04 / .NET SDK from `global.json` | `dotnet restore tests/CircuitWeave.EXT10.ReusableIp/CircuitWeave.EXT10.ReusableIp.csproj` | **NOT RUN locally**; initial PR #59 [Actions run 42910561575](https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910561575) concluded **FAILURE**, full job logs inaccessible (404); no executed assertions established |
| CI proposed, Ubuntu 24.04 | `dotnet build tests/CircuitWeave.EXT10.ReusableIp/CircuitWeave.EXT10.ReusableIp.csproj --no-restore -c Release` | **NOT RUN locally** |
| CI proposed, Ubuntu 24.04 | `dotnet run --project tests/CircuitWeave.EXT10.ReusableIp/CircuitWeave.EXT10.ReusableIp.csproj --no-build -c Release` | **NOT RUN locally**; this command actually executes standalone positive/negative checks |
| CI proposed, Ubuntu 24.04 | `dotnet test tests/CircuitWeave.EXT10.ReusableIp/CircuitWeave.EXT10.ReusableIp.csproj --no-restore -c Release` | **NOT RUN locally**; project is a console test harness, so `dotnet test` alone is **not** assertion evidence |
| Native EDA on any OS (Verilator/Yosys/CDC/AXI VIP) | no binary pinned; no invocation | **NOT RUN; BLOCKED** |
| Windows / macOS | no execution, no binary provenance | **NOT RUN** |

The post-merge correction explicitly checks unpinned/uppercase SHA-256,
duplicated pin keys, malformed commits/tag versions, duplicate ports/parameters,
unknown port direction and empty clock policy, exact diagnostic families, a
synthetic MIT fixture
with a forged permissive independent evidence authority, incorrect target
selection and copy-on-import isolation. The mandatory CI assertion step
requires the `dotnet run` process to exit successfully and emit the exact
`EXT10 source/policy checks PASS: N; EDA NOT RUN; provider lock BLOCKED`
marker; a successful `dotnet test` invocation of a console project never
substitutes for these executable checks.

The standalone test harness uses synthetic small in-memory blobs, *not
fabricated actual PULP RTL*. It exercises successful exact-closure local
import and negative cases: wrong Git blob/source bytes, absent/extra
dependencies, duplicate or unsafe paths, unrecognized profile, wrong
port/width, version, SPDX, clock/reset, latency, collision and target,
plus refusal of `cwip.local/v1` bypass, stale digest and wrong dependency
version. Positive source-metadata matching is **not a behavioral PASS**.

## Follow-up blockers (outside this allowlist)

1. Legal distribution review and explicit `SHL-0.51` policy decision
   (do not silently change `IpLicensePolicy`).
2. Shared typed clock/edge/handshake/collision semantic contracts and
   independently verified sequential/AXI/CDC evidence (outside EXT10 ownership).
3. Verified upstream immutable release tree, complete elaborated RTL filelist,
   target-specific STA/CDC constraints, native EDA version + SHA-256 pins,
   and real injected-wrong-behavior tests.
4. Independent target gate and source→HWIR→RTL→tool→target immutable evidence.

References: [Common Cells](https://github.com/pulp-platform/common_cells),
[AXI](https://github.com/pulp-platform/axi), [External Tools Roadmap](../roadmap/circuitweave/09_External_Tool_Adoption_2026-11-10.md),
[local IP qualification](P11_IP_Provider_Qualification.md).

## Post-merge audit correction (2026-11-11)

Reviewed merged [PR #59](https://github.com/yuriyyak23/CircuitWeave/pull/59)
and its source, test and CI contract relative to the then-current `main`.
Identified and corrected four safety/completeness gaps inside the original
EXT10 ownership allowlist:

1. `ReusableIpFilePin.Sha256` previously accepted null; the loader then
   silently downgraded to Git SHA-1. Strong pin and lower-case digest validation
   are now mandatory for **all** local import paths, including test fixtures.
2. A *future* license allowlist change could allow a fabricated combinational
   contract to be passed into the local qualification provider for clocked FIFO
   or AXI RTL. The adapter now always refuses those sequential protocols
   **after existing local manifest, exact bytes and target gates**. This protects
   against license-policy drift or independently injected forged proof.
3. Clock/reset, latency/handshake, read/write collision and target mismatch
   now have distinct stable diagnostic families, with matching negative tests.
4. CI now treats console assertions as mandatory and never presents `dotnet
   test` over a non-test console project as unit-test discovery.

**Verification boundary:** This correction does not install tools, change
`IpCompatibilityEngine`, expand `IpLicensePolicy`, implement RTL simulator
or qualify target implementation. The original source files and hashes are
unchanged. No new EDA invocation is claimed. GitHub Actions' prior EXT10 runs
for merged #59 ended in failure; runner logs/steps could not be obtained through
the connected API and cannot be reclassified as PASS. Until a successful
.NET 11 build and actual console assertion run are observed, the correction
remains **CI UNVERIFIED**, even if code review indicates a safer fail-closed path.
