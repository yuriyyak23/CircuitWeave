# EXT06 — EQY RTL-to-RTL raw equivalence adapter

**Status:** implemented scope: immutable request admission, fixed EQY job generation, bounded report parsing and fail-closed observations. **Native EQY execution NOT QUALIFIED / NOT RUN.** C#-to-RTL proof, accepted binding and independent evidence authority are explicitly OUT OF SCOPE.

## Contract and authority boundary

The existing IExternalRtlEquivalenceProvider interface remains source compatible. EqyRtlEquivalenceProvider binds immutable RTL UTF-8 strings, separately supplied port signatures, a fixed generated EQY configuration, and out-of-band EQY/Yosys version/SHA-256 pins. Every CompareAsync call recomputes actual reference/candidate/config SHA-256 and requires the canonical empty assumptions SHA. The job digest includes all four hashes and both tool pins. A changed reference SHA, mismatch config, unsupported assumptions, mismatched ports/widths, clock/reset profile, invalid digest, absent trusted runner, timeout or cancellation is refused. There is no proof cache.

IIsolatedEqyRunner is an explicit boundary for a future externally reviewed sandbox: no default process launcher or any Process.Start, PATH lookup, shell, downloaded executable, user-controlled .eqy scripts, plugins or auto-execution of opened projects exists here. EQY is itself Python orchestration invoking Yosys, make and strategies; the existing ToolBridge's pinned Process.Start does NOT guarantee containment of grandchildren, no-network behavior or complete child executable pins. Until a reviewed isolated runner with immutable workspace, process-tree accounting, CPU/RAM/time/file bounds and TOCTOU controls is available, live execution must remain **BLOCKED**. Integration outside this allowlist must be scheduled separately; it is not silently implemented here.

Raw reports are examined independently of exit status. The report parser admits only up to 256 relative, non-traversing artifacts, each <= 1,048,576 chars. It fingerprints sorted path+UTF-8 SHA-256 content, parses matched.ids, partition.list, strategy status files and optional VCD witnesses. Exact expected output bits from independently supplied port metadata must all be matched; missing match/partition, unexpected status, missing witness on FAIL, conflicting PASS/FAIL, incomplete partitions or nonzero exit with PASS => INCONCLUSIVE (never proof). Timeout, truncation, malformed status and path traversal => REFUSED. The possible raw verdict strings are EQUIVALENT, INEQUIVALENT, INCONCLUSIVE and REFUSED; Qualified is hardcoded false. CounterexampleDigest identifies only a *candidate* EQY witness, not a replayed independent counterexample. No RTL parser, C# Golden verifier, independent verification ladder, binding gate, HWIR, IP, ToolBridge or Studio code is replaced or modified.

## Scope and caveats

One simple module with a safe ASCII top identifier; fixed [options] splitnets on, [gold] read_verilog -sv gold.v / prep -top, matching [gate] commands and [strategy simple] use sat / depth 5. At most 64 named ports, 1–128 bits per port, at least one input and output, reference/gate signatures must agree. No user-supplied EQY match rules or Yosys scripts, no arbitrary assumptions, no sequential/clock/reset/CDC qualification, memory, custom cells, retiming or multiple domains. Source text is not fully parsed or semantically admitted by this adapter; claimed port metadata cannot authenticate RTL structure. A future independent checker must validate the elaborated ports and partition output coverage. Nothing here proves C# source semantics.

Files written in this package:
- src/CircuitWeave.Verification/External/RtlEquivalenceContracts.cs
- src/CircuitWeave.Verification/External/Eqy/EqyRtlEquivalenceProvider.cs
- src/CircuitWeave.Verification/External/Eqy/EqyReportParser.cs
- tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj and Program.cs
- tests/CircuitWeave.EXT06.Eqy/Fixtures/*.sv
- .github/workflows/ext-cw06-eqy.yml
- docs/implementation/EXT06_Eqy.md

Fixtures: equivalent XOR decomposition, injected AND output mutation, output width mismatch, clock+async reset, and missing matched output. Own executable tests explicitly use SYNTHETIC EQY-shaped report captures to exercise equivalent / inequivalent / inconclusive parsing, missing witness, incomplete match, wrong reference/config/assumption SHA, wrong pins, timeout, truncation, traversal, altered report and cancellation. **They do not stand in for real EQY runs.**

## Tool/OS and verification matrix

| Target | Offline report/parser source | Actual EQY/Yosys invocation | Independent accepted evidence |
|---|---|---|---|
| Linux .NET 11/C# 15 | implemented, CI result pending | BLOCKED: binaries/isolated runner missing | NOT RUN |
| Windows .NET 11/C# 15 | portable source, tests not run | REFUSED: no Windows isolation policy | NOT RUN |
| macOS | portable source, tests not run | REFUSED: not qualified | NOT RUN |

Pinned host SDK: project global.json 11.0.100-rc.2.26504.105, rollForward latestPatch, prerelease allowed.
Native EQY: exact release/revision, version string and binary SHA-256 **UNSET**.
Native Yosys: exact release/revision, version string and binary SHA-256 **UNSET**.
Python/make/ABC/other subprocess dependency versions/hashes **UNSET**.
The hexadecimal hashes and versions in tests are labeled SYNTHETIC, NOT APPROVED. No tool is auto-installed.

## Reproducible commands and real observed record — 2026-11-11

Commands intended for independently installed .NET 11:

    dotnet --info
    dotnet restore tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj
    dotnet build tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj -c Release --no-restore
    dotnet run --project tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj -c Release --no-build -- --unit
    dotnet run --project tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj -c Release --no-build -- --real

The --real command currently exits 42 BLOCKED intentionally because there is no approved native execution runner. The suite is a standalone executable of assertions, not a VSTest project; dotnet test is NOT RUN, nor will a test command that discovers zero tests be described as a pass.

| Actual command / action | Environment | Exit / result |
|---|---|---|
| git ls-remote https://github.com/yuriyyak23/CircuitWeave.git HEAD | execution container | exit 128, DNS could not resolve github.com; GitHub connector used to verify repo main and create objects |
| dotnet --info | execution container | exit 127, dotnet command not found |
| command -v eqy, command -v yosys, command -v sby | execution container | NOT INSTALLED |
| dotnet restore/build/run and dotnet test | execution container | NOT RUN: SDK absent |
| Real EQY equivalent, inequivalent, inconclusive | execution container | NOT RUN: EQY/Yosys absent and native execution unqualified |
| Independent evidence/binding gate | no integration | NOT RUN, OUT OF SCOPE |

The dedicated GitHub Actions workflow uses repository global.json, restores, builds and runs the offline executable on ubuntu-latest. A queued CI run is not a passing build. No changes to common solution, Directory.Build.props, global.json, shared workflows or other owners.

## Threat model / permissions / SPDX / NOTICE / SBOM

Host source and original fixtures carry SPDX-License-Identifier: GPL-3.0-only, following the repository GPL-3.0 license. No additional NuGet packages, third-party binaries, upstream source copies, licenses or binary blobs are added by EXT06. The SBOM delta for this PR is **zero added third-party components**, excluding inherited project references. No license payload is redistributed.

Potential native upstream: EQY https://github.com/YosysHQ/eqy (ISC, https://github.com/YosysHQ/eqy/blob/main/COPYING), Yosys https://github.com/YosysHQ/yosys (ISC, https://github.com/YosysHQ/yosys/blob/main/COPYING). Actual strategies, solvers, Python, make, ABC, native shared libraries and vendor builds have individual transitive license and distribution obligations. **Native SBOM/NOTICE and commercial redistributability are NOT APPROVED** until a pinned dependency closure and counsel/security review. Documentation: https://yosyshq.readthedocs.io/projects/eqy/en/latest/outdir.html ; https://yosyshq.readthedocs.io/projects/eqy/en/latest/config.html ; https://yosyshq.readthedocs.io/projects/eqy/en/latest/strategies.html .

Threats: forged PASS sentinel, stale hash/report reuse, short or unmatched partitions, missing witness, malicious RTL, mismatched ports, hidden sequential behavior, path traversal/symlink and writable working directory, subprocess escape/network, binary replacement/TOCTOU, truncated outputs. Current digest and parser gates address only subsets; neither an executor-supplied version string nor a tool exit code is independent proof. A trusted isolation/execution design plus separately authenticated source/reference provenance, full EQY report archiving and independent witness replay are prerequisites.

**Go/no-go:** offline adapter available for review (host build pending); real EQY and evidence promotion NO-GO. Real tool equivalence/inequivalence/unknown cases must be recorded by separately reviewed owner before any acceptance claim.

## First PR CI observation — 2026-11-10 21:59 UTC

GitHub Actions ext-cw06-eqy run https://github.com/yuriyyak23/CircuitWeave/actions/runs/42910339682 returned conclusion **failure**. The job offline-report-parser was created/completed in about two seconds, but GitHub returned runner_id=0, runner_name empty and steps=[]; job log retrieval returned 404 BlobNotFound. Therefore **not one dotnet step was executed** and this is *not* a compilation failure or test PASS. The exact reason for runner provisioning failure is unverified (possible quota/billing/policy, but not established by accessible metadata). Do not claim CI green; inspect GitHub check annotations/account Actions settings, restore a runnable Linux runner, then rerun. The native EQY gate remains BLOCKED independently of this CI infrastructure issue.


## Independent audit after merging PR #53 — 2026-11-11

Source baseline: CircuitWeave main dc638f025bcaf00ad0f2dfd5dfd0595ab6c0232a. Review covered contracts, provider, report parser, all six RTL fixtures, console regressions, dedicated workflow, security boundary and documentation.

### Confirmed deficiencies in the merged implementation

1. CRITICAL: wrong EQY partition.list format. Upstream EQY writes module, partition name, optional attributes, colon, output bits. The original code read the module (first column) as the partition name, and guessed output coverage from partition names. Fixed to require the second field and cover every expected output bit from the actual primary-output list after the colon.
2. HIGH: only outputs in matched.ids were checked, leaving unmatched inputs unguarded. Fixed to require matching for every port bit, input and output.
3. HIGH: metadata was accepted without EQY gold/gate ID inventories. Added mandatory gold.ids and gate_recoded.ids parsing and exact checking of port directions, widths, extra/missing ports and signal names.
4. HIGH: incomplete partitions/strategies could appear positive. Added summary_targets.list one-to-one validation, exact simple-strategy paths, rejection of missing/extra/cached/malformed statuses, memory and xbits partition flags.
5. HIGH: an unrelated VCD anywhere in the report could be mistaken for a witness of a different failed partition. Now require a VCD for the actual failing partition at strategies/PARTITION/simple/trace.vcd, with minimal VCD delimiters. A witness is still UNQUALIFIED without independent replay.
6. MEDIUM: malformed UTF-16 was silently converted to replacement characters before hashing. Added strict UTF-8 conversion; malformed input/report and control-character-containing version pins are refused. Added aggregate report-size cap and checks against dangerous report filenames.
7. MEDIUM: no independent validation of EQY target list and status consistency. Explicit PASS requires all partitions PASS, top PASS sentinel and exit 0. FAIL with a scoped candidate witness requires EQY exit 2 and a real FAIL marker; UNKNOWN/ERROR/other exit or inconsistent markers remain INCONCLUSIVE.
8. CI supply chain and claims: pinned actions/checkout v4.2.2 to 11bd71901bbe5b1630ceea73d27597364c9af683 and setup-dotnet v4.3.1 to 67a3573c9a986a3f9c594539f4ab511d57bb3ce9. Offline host test matrix Linux/Windows exercises a positive synthetic report, negative captures and the explicit native refusal exit 42. Green offline CI is NEVER evidence that EQY executed.

### Source-verified upstream facts

- EQY partition generator: https://github.com/YosysHQ/eqy/blob/main/src/eqy_partition.cc ; reviewed Git blob e04c0588a18ce053f2f3eb5c42733bbbd36e2b3e, EqyPartitionWorker::write.
- EQY orchestrator: https://github.com/YosysHQ/eqy/blob/main/src/eqy.py ; reviewed Git blob c80ffe8d5f66c95341dd7ca0af293b821f533a28, EqyPartition, make_scripts and EqySatStrategy.
- Reference output format https://yosyshq.readthedocs.io/projects/eqy/en/latest/outdir.html ; configuration https://yosyshq.readthedocs.io/projects/eqy/en/latest/config.html ; upstream example exit statuses https://yosyshq.readthedocs.io/projects/eqy/en/latest/quickstart.html .
- EQY partition generator emits a one-bit output under the form y[0] even for a scalar y; the corrected test fixture models this form. The ID files are generated from Yosys port inventory, but their raw text is not independent elaboration evidence.

### Verification commands and scope

On a machine with the repository-pinned .NET 11 SDK:

    dotnet --info
    dotnet restore tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj
    dotnet build tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj --no-restore -c Release
    dotnet run --project tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj -c Release --no-build -- --unit
    dotnet run --project tests/CircuitWeave.EXT06.Eqy/CircuitWeave.EXT06.Eqy.csproj -c Release --no-build -- --real

The last command intentionally returns 42 BLOCKED, without installing or executing EQY. The standalone console project is not a VSTest project: dotnet test must not be labeled PASS when no tests are discovered. The acceptance lane remains raw and Qualified=false. No C# Golden semantics, accepted RTL, binding promotion, proof reuse or independent verification authority is implied.

Tool and OS status: Linux/Windows offline regression source implemented, CI result pending; local dotnet/eqy/yosys NOT INSTALLED; native Linux/Windows/macOS tool invocations NOT RUN. EQY and Yosys exact release+binary SHA, all nested child executables, SBOM/NOTICE/license clearance, and reviewed isolated process/network/filesystem execution are UNSET and BLOCKED. The prior PR #53 Actions job was not assigned a runner and had zero steps; this audit does not convert that into a compilation failure or success.

Threat boundary: snapshots, pins and copied reports are supplied by a caller/runner and may be forged by an untrusted executor. The new parser is fail-closed for malformed or inconsistent structures but does not authenticate the executable binary, original RTL-to-source binding, tool honesty, simulator replay, or the proof. All output is candidate raw observation only; independent verification remains owned by the existing ladder/gate. No files outside the original EXT06 allowlist were modified.
