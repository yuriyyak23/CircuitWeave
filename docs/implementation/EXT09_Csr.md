# EXT09 — scoped CSR/SystemRDL and PeakRDL candidate adapter

**State:** typed preflight, canonical SystemRDL data serializer, deterministic PeakRDL invocation plans, receipt/artifact hash checks, software reference traces and negative fixture tests implemented. **Native PeakRDL generation, independent HDL simulation and RTL equivalence: NOT RUN / BLOCKED.** No accepted RTL or qualified IP is produced.

## Provenance and trust boundaries

Reviewed CircuitWeave main **4457b4f7222b3325154365e43ca30092d0bd51d3**, PR #48/#49 merged. Existing EXT09 entry point is RegisterGenerationContracts.cs. IP qualification, ToolBridge, Roslyn admission, Hardware Bindings, HWIR, HwComponent, provenance, independent verification authority and CircuitWeave-Studio remain untouched.

The SystemRDL serializer only writes bounded, fixed-template data from a typed map. It is **not a new RTL or CSR implementation**. PeakRDL alone is designated to produce candidate SystemVerilog, C headers and HTML documentation in a separately approved tool host.

## Explicit subset and refusals

- Flat map: 1–256 uniquely named, 32-bit whole-word registers, byte offsets 0..0xfffc aligned to four bytes, case-insensitive name uniqueness and no overlap. SystemRDL 2.0 Table 2 keyword and Annex D reserved-word sets plus selected built-in property names fail closed as identifiers (intentionally conservative).
- Software access r, w, rw only. Reset fits 32 bits. Reference model implements reads, writes, reset, four little-endian byte strobes, RO-write and WO-read denial, unmapped denial. Hardware-driven status, side effects, interrupts, aliases, arrays and non-whole-word fields are not supported.
- Bus protocol APB4 with PSTRB or AXI4-Lite with WSTRB, both flattened, little endian, register width 32 bits and byte enables required. APB3, big endian, disabled strobes, unknown bus, invalid access/width/reset and overlap fail closed.
- Three exact requested output formats: sv, c-header, html. The request binds the SHA-256 digest of canonical RDL input, target digest and exact bus protocol. Mutating a valid reset or access policy invalidates the original source digest.
- Commands are fixed argv vectors, not shell strings: 
  1. peakrdl regblock input.rdl -o rtl --cpuif apb4-flat (or axi4-lite-flat)
  2. peakrdl c-header input.rdl -o include/csr.h
  3. peakrdl html input.rdl -o docs
- Inputs/outputs use only relative paths under a fresh isolated approved host directory, never under an opened project. Expected files: rtl/NAME.sv, rtl/NAME_pkg.sv, include/csr.h, docs/index.html. Missing, duplicate, oversized, malformed or stale files are refused.
- Tool receipts must match all three command IDs, exact pinned executable SHA-256, pinned dependency closure SHA-256 and version. Each receipt also requires a domain-separated CommandSha256 that binds canonical input SHA-256, target SHA-256, executable and dependency closure, actual argv, tool ID and expected outputs. Duplicate invocation fingerprints, wrong command digests, nonzero exits, truncated capture and malformed invocation hashes reject. This detects replay/splicing but does NOT authenticate a dishonest host or verify RTL. The adapter independently re-hashes all reported file payloads. Deterministic digests identify a **candidate**, not a verified design.

## Production native host blocker

IApprovedCsrToolHost is a transport boundary requiring an explicitly approved host backed by the **existing** IHardwareToolBridge/PinnedProcessToolBridge; it is not a second executor, registry or a permission to run scripts. The IP csproj does **not** reference the ToolBridge project, and modifying its project references or shared orchestration lies outside the allowlist. No real production host is connected. With missing host/pin, status is **EXT09_TOOL_UNAVAILABLE**, not synthetic RTL. Host refusals give **EXT09_HOST_REFUSED**.

Required trusted-host security controls before enabling native invocation: explicit user consent (never project-open auto-run), isolated workspace-independent temporary directory, no network, restricted unprivileged identity, bounded memory/CPU/time/files/process tree, bounded output streams, root-owned trusted executable chain on supported Linux hosts, and exact interpreter + wheel + plugin + transitive library closure hashes. No inherited PATH/HOME/PYTHONPATH/PYTHONHOME/LD environment, no untrusted config files or external includes, no arbitrary Python/Ruby, workspace scripts or implicit plugin discovery. ToolBridge itself is not a Python sandbox and the documented path-execution TOCTOU limit remains.

A candidate cannot be promoted until independent SystemRDL elaboration, genuine PeakRDL output, and a separate approved APB4/AXI4-Lite RTL simulation check correct reset, RO/WO, address decode, byte strobes, illegal access response semantics, target clock/reset and independently trusted Golden observations. PeakRDL default illegal-access error response policy is not assumed. A successful vendor exit or synthetic test does **not** prove equivalence.

## Tool and OS matrix

| Tool | Exact native pin | Linux | Windows | macOS | Actual status |
|---|---|---|---|---|---|
| .NET 11 SDK | global.json: 11.0.100-rc.2.26504.105 | not installed locally | not checked | not checked | NOT RUN |
| PeakRDL CLI, regblock, c-header, html | No approved release/digest/closure | unavailable | unavailable | unavailable | NOT RUN |
| systemrdl-compiler | No approved version/hash | unavailable | unavailable | unavailable | NOT RUN |
| RgGen Ruby optional comparison | No pinned Ruby/gem closure | unavailable | unavailable | unavailable | NOT RUN |
| Verilator independent RTL simulation | No pinned executable | unavailable | unavailable | unavailable | NOT RUN |
| Synthetic test transport | fake 1.2.3 and fake digest | managed fixture | managed fixture | managed fixture | not a native test |

SDK pin is not a native EDA pin. No vendor binary was downloaded or installed.

## SPDX / NOTICE / SBOM / licensing

No vendor code, native artifacts, Python interpreter, generated RTL or headers are redistributed by this PR. PeakRDL CLI licensing guidance identifies LGPL v3 for its CLI, and plugins have their own licensing requirements. PeakRDL-cheader is LGPL v3; selected regblock/html/systemrdl-compiler and all transitive wheels must have exact version-specific licenses reviewed before distribution. The CLI documentation exempts generated core-command output from its own LGPL; verify plugin-specific output rights separately. A version-specific NOTICE and SPDX SBOM cannot honestly be produced without a selected native release/dependency closure. This **blocks bundling and commercial-distribution signoff**.

Upstream documentation:
- https://github.com/SystemRDL/PeakRDL
- https://peakrdl.readthedocs.io/en/latest/licensing.html
- https://github.com/SystemRDL/PeakRDL-regblock
- https://peakrdl-regblock.readthedocs.io/en/latest/cpuif/apb.html
- https://peakrdl-regblock.readthedocs.io/en/latest/cpuif/axi4lite.html
- https://github.com/SystemRDL/PeakRDL-cheader
- https://github.com/SystemRDL/systemrdl-compiler
- https://github.com/rggen/rggen (comparison only, NOT IMPLEMENTED)

## Commands and actual observed results

On the authoring Linux container:
- command -v dotnet => exit 1, no installed executable.
- dotnet --info => exit 127, command not found.
- command -v peakrdl, peakrdl-regblock, verilator, yosys => each exit 1.
- git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD => exit 128, DNS resolution unavailable. Code changes performed via approved GitHub connector.
- dotnet restore tests/CircuitWeave.EXT09.Csr/CircuitWeave.EXT09.Csr.csproj => **NOT RUN**; SDK missing.
- dotnet build tests/CircuitWeave.EXT09.Csr/CircuitWeave.EXT09.Csr.csproj -c Release => **NOT RUN**; SDK missing.
- dotnet run --project tests/CircuitWeave.EXT09.Csr/CircuitWeave.EXT09.Csr.csproj -c Release => **NOT RUN**; SDK missing.
- dotnet test => **NOT RUN**; this dedicated repository-pattern test harness is an assertive console project, not an xUnit project.
- Real PeakRDL/SystemRDL/RTL simulation => **NOT RUN**; no approved native release, safe host, or EDA environment.
- Workflow ext-cw09-csr.yml was triggered by draft PR #57 as GitHub Actions run 42910498553, conclusion **failure**. The run completed in roughly 4 seconds with no job steps returned by the Actions API; the job log endpoint returned 404 BlobNotFound. The available evidence does not identify a build/test failure or a successful test execution. CI status is **FAIL / DIAGNOSTIC BLOCKED**, not PASS. Other existing workflows on the same PR similarly reported failure.

The test fixture deliberately supplies **NON-RTL** bytes and a fake pin. It exercises typed admission, reset values, RO/WO handling, byte-enable traces, stale/invalid source and output hashes, malformed pins, truncated/nonzero receipts and unavailable status; it must not be mistaken for a generated CSR. Missing real native tool remains a blocker to the user's full requested vendor-vs-reference acceptance.

## Remaining proof and integration gates

1. Separate reviewed isolated host wired through the existing pinned ToolBridge (out-of-allowlist project/integration dependency).
2. Approved exact native CLI/interpreter/wheel/plugin pins and licensed SBOM/NOTICE; genuine APB4/AXI4-Lite PeakRDL output.
3. Independent simulation with poisoned reset/access/overlap/byte-enable tests against external Golden behavior and exact target evidence chain.
4. Native/Linux/Windows/macOS capability and licensing review before enabling cross-platform claims.

**No evidence authority, admitted HWIR, bindings, IP provider lock or accepted RTL status is modified by EXT09.**


## Post-merge audit and corrections (2026-11-11)

The source of original merged PR #57 was reviewed on latest main; this independent corrective draft fixes three concrete issues:

1. The Windows test pin had a drive-relative path instead of a fully qualified path; the fake fixture now uses Path.GetFullPath and never executes a binary.
2. The RDL identifier admission admitted reserved tokens including field, addrmap, reg and default, which can generate malformed RDL; conservative preflight admission now refuses them before any tool invocation.
3. Tool receipts previously only checked InvocationSha256 syntax. A valid-looking hex digest could be replayed across different commands without binding to the exact RDL source or planned argv. The adapter now requires a per-command canonical SHA-256 binding source, target, runtime pin, argv and output closure, and refuses repeated invocation hashes. This provides an integrity check only, not independent provenance or trust in a dishonest host.

Regression fixtures cover portable fake path, reserved names, poisoned/replayed receipts, changed source/target, modified argv, expected outputs and native runtime dependency pins. **No real PeakRDL output, HDL compilation, Golden-vs-RTL simulation or proof authority is claimed.**

Local authoring environment has no dotnet SDK or approved PeakRDL; dotnet restore/build/run/test and native tool invocations are **NOT RUN**. Original PR Actions failed without diagnostic steps or logs; inspect new draft Actions separately. Release-specific vendor pins, native isolated ToolBridge host, licensing SBOM/NOTICE and independent behavioral verification remain unresolved blockers.


Normative keyword basis for this post-merge patch: [Accellera SystemRDL 2.0, January 2018](https://accellerasystemsinitiative.org/images/downloads/standards/systemrdl/SystemRDL_2.0_Jan2018.pdf), Section 4.4/Table 2 and Annex D/Table D1. Corresponding negative tests cover each listed keyword/reserved word as map or register name. Property names have a separate namespace in the standard; the additional conservative exclusions are product-specific restrictions, not claims that those names are invalid SystemRDL in general.
