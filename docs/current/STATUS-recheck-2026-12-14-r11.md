# CW-HLS/EDA · local recheck r11–r13 · 2026-12-14

[r10](STATUS-recheck-2026-12-14-r10.md) records the preceding convergence and capture diagnostic. R11/R12 ran on Core `5b3d0bbed86a848fc89255b23d2dd2c2332f589e`; R13 ran on Core `7625ca084984ce6994398da4736949217fba56b8` plus two uncommitted code changes at test time. Three documentation-only updates were made afterward. HardwareBridge HEAD is `ba528927d97096fc4146be41cdca0dab5d6954dd`; Studio HEAD is `b782acda82c23d69aee692152b20397c485bd2cb`. SDK 11.0.101 is pinned with rollForward disabled. The emulator checkout has no Git revision. Golden and WinUI were not accessed. The Core review-matrix document's indexed byte pin remains stale.

## 70% · typed state transitions, bit fields and alias boundaries

The diagnostic model adds typed ReadBits and WriteBits for a byte state target. Width 1 returns bool and widths 2–8 use bounded byte values. Each access checks exact offset, width, target, type and state version. WriteBits is one ordered read-modify-write event that uses the current byte and preserves all residual bits. It does not consume ReadBits SSA and it makes no claim about hardware-level atomicity or concurrency.

Adversarial review found and the implementation now refuses `int.MaxValue` input versions before WriteBits/WriteState increments, and refuses a join whose incoming maximum version cannot be incremented. This closes unchecked integer wraparound at the version boundary; ordinary fixtures cannot reach this boundary through a practical number of sequential writes.

An independent non-8080 oracle passed 44,032 cases across widths 1–4, every legal offset, all 256 initial bytes and all field values. It caught reuse of the stale field value. Refusal and no-partial-mutation checks cover invalid field values, stale versions, type mismatch, negative/extreme offsets, cross-byte ranges, invalid width, and aliased target declarations.

At r11 the evaluator stored state under TargetId and refused shared StorageRegionId projections. R12 below adds the bounded shared region path. Distinct-region ProvenDisjoint claims remain fixture premises. No source-derived alias proof or dynamic memory model is implemented.

## R12 · shared finite backing regions · 2026-12-14

The next diagnostic slice after versioned state adds one shared 64-bit backing value for typed region projections. Exact `MustAlias` views share read/write visibility and one version. `ProvenDisjoint` projections preserve each other's bits while sharing the region version. Same-region partial/overlapping ranges only admit exact identical projections as MustAlias; overlap falsely labelled disjoint, unknown alias, stale version and inconsistent initial values refuse. Distinct regions still require explicit fixture ProvenDisjoint facts. The enumerated independent oracle passed 4 exact-alias combinations and 8 disjoint-view combinations. Additional regressions cover storage/target key namespace collision, wrong alias proof, stale view version, and conflicting initialization. This is a finite model interpreter: region identity, intervals and alias facts are supplied by the fixture, not derived from Roslyn/source provenance. Arrays, address arithmetic, bounds/fault behavior, loops, source-derived alias analysis and production lowering remain open.

Version successor arithmetic is centralized in `TryNextVersion`; boundary checks accept `int.MaxValue - 1 → int.MaxValue` and refuse `int.MaxValue` or negative inputs. This tests the otherwise impractical terminal boundary without constructing billions of state writes.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype --artifacts-path TempEnv/effect-r12/artifacts
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore --artifacts-path TempEnv/effect-r12/artifacts -v:q
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore --artifacts-path TempEnv/effect-r12/artifacts
~~~

Exits 0/0/0 under SDK 11.0.101. The incremental targeted build emitted zero warnings and zero errors. `git diff --check` passed.

~~~text
verified restore log SHA-256 661ade438b6fa49617bbfc7234920e24e01cc439051c292bc4c4f27e1e32d4d2
verified build log SHA-256 440303288312d77394c94ba3f8444700ad737e7b2495acddf032ae024b1702e9
verified run log SHA-256 5f6fca90470bec572982726e06c6ec3bed68c22a4471bf24d88bebbb3df36b541
Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 c766c2e38ebcb6bd2c172e01aaee466e00746d0cd5f79d3913be9a706059d66b
BehavioralEffectBackingRegionChecks.cs SHA-256 9f92fa735f95ea46585649857e2795e3ac3e47e3bb04b988c6dddfabe27d47e2
BehavioralEffectBitSliceChecks.cs SHA-256 cf2411239499163aaa7cd0fb373f7dc9b5b86f0d016bc26ec105befbc931f34
~~~

## R13 · finite indexed byte memory · 2026-12-14

This continues the ordered diagnostic effect model with a fixed byte memory target (extent 1–16), signed int32 element indices, typed SSA read results, ordered versioned stores, and mandatory exact initial image. The interpreter copies the image and returns `BehavioralEffectFault(System.IndexOutOfRangeException, target, index)` for negative/past-end reads and writes. No modulo address conversion occurs. Memory effects at joins refuse until explicit memory phis exist. The independent compiled-C# `byte[]` oracle passed all 4×4 read-index/write-index combinations for every byte value: 4,096 cases. It compares read-before-write SSA, post-write reads, same-address forwarding, different-address preservation, final bytes and caller-image immutability. Out-of-bounds read/write tests compare the fault type with actual C# array access. Refusals cover stale read version, reordered write-before-read, wrong index type, bad extent/image, null memory maps/images/descriptors/operation identities, absent or stale returned memory version and memory CFG join.

This profile is a sequential clockless diagnostic interpreter only. It has one independently identified memory target, byte elements, no aliases between target views, no uninitialized memory, no ports/collision concurrency/latency/timing, and no source-derived provenance. ADR-0020 still refuses `HwMemoryNode` with `HWI0306`; no admission, HWIR or RTL change is claimed.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype --artifacts-path TempEnv/effect-r13/artifacts
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore --artifacts-path TempEnv/effect-r13/artifacts -v:q
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore --artifacts-path TempEnv/effect-r13/artifacts
~~~

SDK 11.0.101; exits 0/0/0; targeted incremental build has zero warnings/errors; `git diff --check` passes.

~~~text
restore SHA-256 661ade438b6fa49617bbfc7234920e24e01cc439051c292bc4c4f27e1e32d4d2
build SHA-256 7c49697652e60c44865dd7a612494fb1035f0d63c5d4c958340da937dc1cfc94
run SHA-256 4877ae85068b9a3d893b91374cd059600fa8725453810a863c817fabf0d22841
Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 1c01023eb6590272f5cc78775dd71fd8016f4b31a296dedb0c6af93f252cf66b
BehavioralEffectFiniteMemoryChecks.cs SHA-256 f23a119a7012e8abe8b1d361e4cb215e603c8e4b694374f3a27e4b2100775314
~~~

## R14 · aliased finite memory views · 2026-12-14

R14 extends the diagnostic byte-memory target with a bounded `StorageRegionId` and `ElementOffset`. Views in one named backing region share a single byte store and version chain; indices are checked against the selected view's `ElementCount` before adding the view offset. Each initial view image must have its exact local extent, and overlapping bytes must agree. Returned memory is materialized as each view's local slice. Alias facts are required for every pair: exact windows are `MustAlias`, overlapping non-identical windows are `MayAlias`, and disjoint windows are `ProvenDisjoint`; inconsistent, missing, or unknown facts refuse. The shared ordered effect stream can therefore read through one view after a write through another at the common next version.

The focused checks exercised 256 byte values through overlapping views, checked initial-image immutability and returned slices, rejected conflicting initial overlaps and incorrect/missing relation facts, and confirmed a view-relative bounds fault even where a wider view exposes that backing address. SDK 11.0.101. `dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore` exited 0 (561 dependency CS1591 warnings, zero errors); `dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-build` exited 0. Output included `finite memory PASS comparisons=4096` and `aliasComparisons=256`. `git diff --check` exited 0 (Git reported its LF-to-CRLF working-copy notice). Shared backing, alias geometry, and version semantics remain synthetic, bounded and diagnostic only. This does not admit memory into production BIR/HWIR; ADR-0020 still leaves memory outside admission (`HwMemoryNode` remains `HWI0306`), and canonical RTL is `NotRun`.

~~~text
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 07b37136581fcfc593e67832d2b5543d6a725f664a33ed80840a151032a68a90
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectFiniteMemoryChecks.cs SHA-256 b99b74cec303dcfc0290b418b777ee1bfaedf427e169157989175c28f4ebfc05
Debug runner DLL SHA-256 72230f48c26dbf13ce60ebebc935052b070e39001fc2588527fc783cc2f6f8d4
~~~

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype --artifacts-path TempEnv/effect-r11-final/artifacts
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore --artifacts-path TempEnv/effect-r11-final/artifacts
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore --artifacts-path TempEnv/effect-r11-final/artifacts
~~~

Final exits were 0/0/0. The dependency build emitted 561 CS1591 warnings and zero errors. An earlier isolated build caught CS0136 in a fixture local; the name was corrected before this final run. Tested file and log pins follow.

~~~text
The overflow-guard rerun used the same target project after restore; build/run exits were 0/0 with 561 CS1591 dependency warnings and zero errors. Full output is in `TempEnv/effect-r11-overflow/artifacts`.
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 bd5dfb84cb5adc0be590ba56b422926363316dd0517690962139a729a8ec0f7e
~~~

~~~text
TempEnv/effect-r11-final/restore.log 730 B SHA-256 63ab19b8f089700e854f5989177e5242281bc687bc124975d0c1f55cfaed38f7
TempEnv/effect-r11-final/build2.log 925 B SHA-256 8ff681e2d0e3aa3c0ba33a99b6298c1c2a4f0003fb0a99a6869ec6628aecb5cf
TempEnv/effect-r11-final/run.log 8099 B SHA-256 344ed8bb46021d16955ed042c9e8b8b0fb5c6fdb4d4d26ac7845eede4be377de
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectBitSliceChecks.cs 7724 B SHA-256 64cc724b30031bb021e00db954bb4dd62a04d6040d9c45783f4a27981048c7e2
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectJoinChecks.cs 7777 B SHA-256 6ffe5f126c15a1331dcb5599f051182d73f80c2ab4cebff9fdb2ed89c08b2c27
TempEnv/effect-r11-final/artifacts/bin/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/release/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll 567808 B SHA-256 13db9271364141ba2d69e60a4afc62bf2a5dac9fb249163a52cdc2cd3eed5d2c
~~~

The existing operation sample covers byte+byte→int32 promoted Add, unchecked int32→ushort and ushort→byte Convert, a pinned helper-only ushort increment, and typed current-version ReadState/WriteState. It does not generalize signedness, checked-context combinations, or effect extraction.

## 15% · capture and run binding

HardwareBridge ba52892 independently builds the SDK capture adapter/request writer diagnostic graph with legacy fixtures disabled. MSBuild reports six Compile items and zero ProjectReference or PackageReference items. Existing tests adapt one pinned synthetic capture for multiple roots, intent and targets, and bind multiple request hashes to distinct process-local run IDs. Same-request issuance with a fresh ID passes. Stale, relabeled, duplicate, cross-request and changed-byte cases refuse. This is session-local fixture behavior. Independent pin custody, production host isolation, graph closure and actual Csc consumption remain NotEstablished under Proposed ADR-0028. The HB run evidence is indexed in its [current STATUS](../../HybridCPU%20Compilers/Compilers/HybridCPU_Compiler/HardwareBridge/Docs/current/STATUS.md).

## 10% · temporal, memory and actual source

Byte slice semantics are limited to the sequential diagnostic interpreter. Reset, clock, commit, common backing-store semantics across targets, source-derived no-alias proof, arrays and actual memory effects remain open. No timing is inferred.

Actual ADC remains NotEstablished. Canonical HWIR and RTL remain NotRun, ordinary Design Set publication and loader acceptance remain NotRun, and Source→RTL remains Unmapped. ADR-0028 and ADR-0030 are Proposed/Pending. The mutable parity table remains gated by ADR-0021. Retry after owner decisions, exact Csc consumption, full helper/ROM closure and an independent transition oracle.

## 5% · pinned CIRCT SSP feasibility

Added retained pipe-only fixtures and an independent Python verifier in [CW-INT-06 SspFeasibility](../../tests/CircuitWeave.CWINT06.SspFeasibility/README.md). Run from Ubuntu/WSL:

~~~powershell
wsl.exe -d Ubuntu --exec python3 /mnt/c/Users/Yuriy/Desktop/CircuitWeave-main/tests/CircuitWeave.CWINT06.SspFeasibility/verify_ssp.py
~~~

Exit 0. The verifier checks the pinned CIRCT firtool-1.160.0 version, circt-opt SHA-256 187c0c0f0f1464a58997a3e99ca96560cc002b97276cc38c12c28addf0112c4e, and libCIRCTScheduling.so SHA-256 8da574733d73dbf553a92e979ea878feb19af8f7ba0cd57fb82ff4cec6028eb8. An acyclic dependency schedules at 0,1; SharedOperatorsProblem with limit<1> schedules distinct operations at 0,1; ModuloProblem raises II from 1 to 2 with starts 0,1. Python independently checks latency, resource overlap and both recurrence inequalities. Run log SHA-256 10c7f44e40a0c103214921919d842f54bf638ade303198a6b22f072666503734. Verifier source SHA-256 56e53927546ebf3f4564fd62abe35d6d5c14413620259a07b09296eaa260b553. This establishes small local CLI feasibility only. The verifier does not independently verify CIRCT's scheduler implementation. No Core C++ adapter or production scheduler decision exists. Broader memory timing, physical constraints and integration remain open.

## 20% · compatibility, lifecycle and CI

The scalar/CFG replay, Core publisher retention and non-WinUI UIv2 workspace retention results remain those in r10, bound to those exact runs. On Core 5b3d0bb, Bash syntax validation passed for four non-Golden CW-INT-06 jobs after CRLF normalization. Hosted CI was not run. The separate effect and SSP diagnostics passed as described above.

## 10% · Qualification and recovery

The r7 pin verifier currently exits 1 because the indexed generic-effect-transition-owner-review-matrix changed. The immutable index expects 8,222 B / SHA-256 7f919e272e29c9f3ab9514af5c6a900752b4288afc52a19eff9e58f4a76b08fe; the current file is 8,874 B / SHA-256 18935798d23837c912967689a68ba0f9a89af55ffc1db303632961c30a67aa7e. Do not edit the historical index. Its self-test exits 0 with eight checks, with two symlink cases skipped.

Three CSR artifacts, 749,220 bytes total, remain RecoveryCandidateOnly. The fourth remains excluded for a SHA mismatch. TempEnv recovery custody includes zero accepted bytes. M0-Q is Blocked, M6-Q/M8-Q are NotRun and overall Qualification is NotEstablished. Missing BoundedRoslyn fixtures and historical HB logs remain unresolved. Owners and exact verifier commands are in [recovery backlog](REGRESSION_RECOVERY_2026-12-14.md). Retry after an owner-reviewed index is built from accepted bytes and clean-host evidence.

## R15 · alias version and disjoint-window checks · 2026-12-14

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`, worktree was clean before this R15 test addition; SDK `11.0.101`. The existing R14 shared memory model now has four more independent cases: a stale read through the other alias after a version increment refuses; WAW through overlapping views advances `0→1→2` and is checked over all 256 byte values; disjoint views on one backing region retain one version chain while preserving the untouched window (256 byte values); and separate backing-region identities remain isolated (values `0, 1, 128, 255`).

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype --artifacts-path TempEnv/effect-r15/artifacts -v minimal
# exit 0
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore --artifacts-path TempEnv/effect-r15/artifacts -v minimal
# exit 0; 561 dependency CS1591 warnings, zero errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore --artifacts-path TempEnv/effect-r15/artifacts
# exit 0; finite memory PASS: 4096 single-view, 256 alias, 256 WAW, 256 disjoint, 4 separate-region cases
git diff --check
# exit 0; working-copy line-ending notice only
~~~

~~~text
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectFiniteMemoryChecks.cs SHA-256 426af237af915b20d01c7018a1c31ff2f6802fe5b586f1627e4d94b9725ecd83
TempEnv/effect-r15/artifacts/bin/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/release/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll SHA-256 151c259fef9c6ef6f7275b1884ed4c92008084a32ec8bc5392e9ac42b6d30d7f
~~~

The fixture is still DiagnosticOnly: no production memory schema/admission, source-derived alias proof, initialized-region policy, ports, scheduling, canonical HWIR or RTL. ADR-0020 remains unchanged and `HwMemoryNode` continues to refuse with `HWI0306`.

## R16 · Core schedule-certificate feasibility checker · 2026-12-14

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK pin `11.0.101`. Added the immutable bounded `ScheduleProblemInput`, exact problem digest, assignment certificate and independent verifier in `src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs`. The checker verifies complete one-to-one assignments, explicit known latency/delay/resource profile, value-dependence latency, explicit effect/control separation, `start(v)-start(u) >= separation - distance*II`, positive II for loop-carried edges, fixed per-instance occupancy in absolute or modulo cycles, zero-distance graph acyclicity, and same-physical-cycle path delay against the declared period. It refuses unknown latency/delay/resource models, non-unit issue intervals (only interval 1 is supported), malformed/stale certificates, resource-instance/precedence mutations, unsupported zero-distance cycles, and delay overflow. The certificate is feasibility-only: no scheduler, SSP/native adapter, source-derived problem builder or persisted format was added.

Focused C# fixtures cover a parallel dependency diamond, capacity-one/two-instance sharing, nonpipelined occupancy, modulo resource overlap, a distance-one recurrence, same-cycle period boundary/overflow, a positive-distance edge with zero effective cycle delta and modulo delay boundary/over-period refusal, explicit effect order, stale digest, missing/duplicate assignments and refusal mutations. On SDK 11.0.101, the first isolated build exited 1 because restore assets did not exist; restore exited 0, root build exited 0, and runner exited 0. The independent agent then performed its own isolated restore/build/run, all exit 0; its clean build reported 1,525 warnings and zero errors. The runner printed `resourceCases=11 recurrence=2 timing=5 moduloTiming=2 effectOrder=2 refusalCases=21`. The root incremental build reported zero warnings/errors; an earlier initial compile had two constructor-arity errors, fixed before successful builds. The current C# verifier was not wired to the existing pinned Python SSP CLI fixture. It fixes one interchangeable unit per resource-bound assignment; it refuses issue intervals other than 1 and does not model alternative assignments, ports/banks, storage lifetimes, proven guard exclusivity, memory port conflicts, source behavior, or physical timing. This is `FeasibilityOnly/DiagnosticOnly`, not S5 completion.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj --artifacts-path TempEnv/schedule-r1-agent2/artifacts -v minimal
dotnet build tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj -c Release --no-restore --artifacts-path TempEnv/schedule-r1-agent2/artifacts -v minimal
dotnet run --project tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/schedule-r1-agent2/artifacts
~~~

~~~text
src/CircuitWeave.Verification/Scheduling/ScheduleCertificateVerifier.cs SHA-256 23b6d411e47ead26bd4fe0b805a7f7c5a4d6082288832ef2e38cafe71595cca8
tests/CircuitWeave.CWINT06.ScheduleCertificate/Program.cs SHA-256 d241e7b8851e31dfbe1ede7eab82bf5b64bceb38ecf4170b289b4d58f88b9719
tests/CircuitWeave.CWINT06.ScheduleCertificate/CircuitWeave.CWINT06.ScheduleCertificate.csproj SHA-256 07f2d40fb098bfed8a72f22764f5e90e87c77a2aa4ca348a6957f5ecd2584fed
focused runner DLL SHA-256 2f6d8211409d53d4baf6f8603e4d23f9218e50b5762dc6a276b947b3960d7dca
R15 distinct-value WAW fixture SHA-256 d56532d660a2e928cfe2e7ff6a4c88e0d947966c943eb7ea7c2f31bd2cedaa4a
R15 runner DLL SHA-256 74978936fc00aff74235284bb365cd340c03cb4cd0b382fc17e3e1447a2770a8
~~~

S5 remains incomplete and proposed. The pinned CIRCT 1.160.0 SSP CLI feasibility receipt remains separate; no claim is made that this C# checker validates the actual CIRCT output or that CIRCT is selected for production.

## R17 · partial fault snapshots in the diagnostic effect model · 2026-12-14

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK `11.0.101`. The test-only `BehavioralEffectTransitionPrototype` now returns an explicit incomplete evaluation snapshot when an execution-time bounds fault occurs. The snapshot contains state and memory values, per-target state/memory versions, SSA values and ordered trace with a fault marker; successful evaluations remain marked completed. Structural refusal remains distinct and does not produce a partial execution snapshot.

The focused transition check compares C# `byte[]` behavior with ordered effects in both directions. `WriteState → WriteMemory → bounds fault` preserves the already-applied state and memory updates at version 1; `bounds fault → WriteState → WriteMemory` retains the initial values at version 0. Both leave the caller-owned memory image unchanged. Existing out-of-bounds read/write and view-relative fault checks now assert the partial snapshot and exact fault marker. A prior runner attempt exposed an incorrect expectation in the existing view-relative case; that assertion was corrected, then the full runner passed. Restore exited 0; the first build attempt exited 1 because the isolated assets file was absent; after restore, Release build exited 0 with zero errors. An independent tester also completed isolated restore/build/run with exit codes 0/0/0; its clean build had 561 dependency warnings and zero errors. After a whitespace-only cleanup, the root rebuilt with zero warnings/errors and reran the full suite with exit 0. This remains `DiagnosticOnly`: it does not define a production exception/partial-write contract, add exceptional CFG successors, or authorize BIR/HWIR admission.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/effect-partial-fault-r1/artifacts -v:q
# exit 0
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/effect-partial-fault-r1/artifacts -v:q -clp:ErrorsOnly
# exit 0; zero errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/effect-partial-fault-r1/artifacts
# exit 0; finite memory: 4,096 single-view + alias/WAW/disjoint/separate-region matrices, plus full synthetic CFG suite
~~~

~~~text
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 C2C062123A2945E52FAC1361F6188CE3F36169E433F8C8B3D340817692B41B91
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectFiniteMemoryChecks.cs SHA-256 BAC26427488CB15173E02410C9F8734B5A7DE7957324A818BA009DD35AD38757
focused runner DLL SHA-256 8F834F8C7E8F2C95D01B2BC127B5573763249C923299D510A9BAD53FDC3AC9B7
compatibility-matrix payload SHA-256 2F8506685D9E1219AB4A2718D6905C18F5A0E016D32F2DA83681BA97707F1ADF
~~~

## R18 · shared typed scalar shape rules · 2026-12-14

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK `11.0.101`. Extracted the exact CLR-name→width/signedness/Boolean-shape table into internal `BehavioralScalarTypeRules` and reused it from the scalar BIR validator, multi-result validator, HWIR materializer and synthetic test bridge. The accepted ten CLR types and their `global::System.*` aliases remain unchanged; `char` still materializes as unsigned 16-bit. A direct matrix accepts all 20 names and refuses 60 malformed width/sign/Boolean combinations plus null and unsupported `System.Int32`. The effect-transition model retains its narrower local policy and was not broadened.

On SDK `11.0.101`, `dotnet restore src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj` exited 0; Release build exited 0 with 1,848 warnings and zero errors. The isolated `BehavioralMultiResultPrototype` restore/build/full runner exited 0/0/0; clean build had 561 dependency warnings and zero errors; root Release build also reported 561 warnings and zero errors. The runner printed `canonicalNames=20 malformedShapes=60 char=unsigned16` and passed the full CFG/effect suite. The Core NodeBuildEvidence V2 reader fixture also restored/built/ran 0/0/0; the new consistent duplicate `/analyzerconfig` response operand was refused. Its initial clean build had 4,606 warnings and zero errors; after adding an exact-refusal-text assertion, the final Release build had 1,803 warnings and zero errors, and the runner exited 0. Marker: `shared refusal matrix=38; additional duplicate response operand refused`. This remains diagnostic/readers-only: no producer capture, same-run Csc consumption, source admission, serialization or HWIR contract changed.

~~~text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarTypeRules.cs SHA-256 0C55FE20D695786E8C90D0B2E43C6428A0269E6B0F0B5B6E2F870351B46A78F3
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarIrValidator.cs SHA-256 451124430C0CB554BF3575C95D9EC9C51349E8ABAA36E34CE5E52DE913BF2FEF
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralMultiResultIr.cs SHA-256 4C9EDAC103C286E6B248111B492E940908D70751D282040D1D07B1F97E2DFF6C
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs SHA-256 C7CC1203AB522FC714C85133365C9BCF80B83EF7FB2F612691F2D0CC7960F546
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Program.cs SHA-256 8E4DC5C121A7071D59C43B61D52D883D4B6C038E3A3513B3BB49EE5DB722D7F5
BehavioralMultiResultPrototype runner DLL SHA-256 79D92893CF0F2904E5FC45857D86E869A7BC0C44AC357E84D37BEDAEA1E86C34
tests/CircuitWeave.NodeBuildEvidenceV2.Tests/Program.cs SHA-256 A61B3DDB15C8675EA6FDF1126ABE708B1BBE67A9D571CE2BE8CCD0A4BA978FF3
NodeBuildEvidenceV2 reader runner DLL SHA-256 3BFA0226D9F2C17289234A9BF8E03E82C2A90813A680B2AC431CCFFEE822A5D6
~~~

## R19 · Boolean NOT and non-8080 toggle FSM · 2026-12-14

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK `11.0.101`. Extended the test-only ordered effect model with a typed unary Boolean NOT operation and a small toggle/hold FSM. The model reads one Boolean state target at version 0; the `step=true` path computes `!state` and writes version 1, while `step=false` returns the unchanged state at version 0. An independent next-state check covers all four initial-state/step combinations and checks the chosen path, return/state values, and version. A result-type mutation is refused.

This is `DiagnosticOnly`: it adds no source extraction, general production BIR route, temporal reset/enable/clock/commit contract, HWIR wire change, or RTL claim. On SDK `11.0.101`, both root and independent isolated restore/build/run exited `0/0/0`. The root Release build reported 561 warnings and zero errors. Both runners printed the R19 toggle marker and final effect-transition PASS marker. The compatibility-matrix payload was 10,197 bytes in both runs, but its `compiledPe.sha256` differs (`405d8797…` root, `c2d8bd75…` independent), consistent with emitted PE/MVID nondeterminism; it is not pinned as a replay-stable artifact.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r19-toggle-fsm/artifacts -v:q
# exit 0
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r19-toggle-fsm/artifacts -v:q -clp:ErrorsOnly
# exit 0; 561 warnings, zero errors
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r19-toggle-fsm/artifacts
# root and independent runs exit 0; toggle marker: vectors=4; versionedWrite=true; holdVersion=0; wrong-result-type refusal passed
~~~

The independent tester used the same restore/build/run sequence with `--artifacts-path TempEnv/r19-independent/artifacts`; each command exited 0. Its clean Release build reported 561 warnings and zero errors.

~~~text
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs SHA-256 4BAC8A9EED6E2ED2E2A6700E68B0A10738AF1F3336076328390ED7A84FA0ABC9
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectTransitionPrototypeChecks.cs SHA-256 89AC3336E39AE298C952B2C0F0B5538175EA60AC949534C6EEC35D4B033337FB
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Program.cs SHA-256 8E4DC5C121A7071D59C43B61D52D883D4B6C038E3A3513B3BB49EE5DB722D7F5
independent runner DLL SHA-256 BC987384066570BEC9904A611E2EC7EF4EEF54F3F4CCF0CEFDBA76F4A05C2B01
~~~

## R20 · shared Add/Convert typed rules and compatibility matrix · 2026-12-14

The initial implementation/evidence run used Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK `11.0.101`. The implementation and tests are committed at current HEAD `382efc8b50260febffb60c2268a5a707753dfc19`; the exact implementation/test source pins below match that commit. Added the partial `BehavioralScalarOperationRules` helper for the initial Add and Convert rows. Scalar BIR and diagnostic HWIR materialization now use the same typed shape/conversion calculation; the multi-result validator inherits scalar rules, and the synthetic effect interpreter remains separate. The static property rows say only what this scalar model establishes: Add is binary and Convert unary, each returns one value with no explicit state/memory effects; overflow/fault semantics and production profile admission are not encoded.

The diagnostic matrix contains nine canonical numeric Add rows and 81 numeric Convert source/destination pairs, each validated through scalar BIR, a two-output multi-result graph, and a one-block CFG. The Convert rule is checked against an independently written width/signedness formula: widen → sign-extend for signed source or zero-extend for unsigned source; narrow → truncate; equal width → reinterpret. CFG and scalar refusals cover mixed Add operand types, Boolean Add, wrong Add arity/result type, wrong or missing Convert kind, extra Convert operand, and Boolean conversion. Multi-result checks refuse malformed Add/Convert rows. The existing diagnostic materializer retains its prior Boolean-bit conversion behavior for the selected-carry CFG (`bool → int` zero-extend); scalar BIR still refuses Boolean conversions. This profile difference is explicit and is not an admission change. Checked overflow, source fault behavior and general profile applicability remain `NotEstablished`.

Both root and independent isolated restore/build/full-run sequences passed (`0/0/0`) on SDK `11.0.101`. The root incremental Release build reported zero warnings/errors; the independent clean Release build reported 561 warnings and zero errors. The runner printed `DiagnosticOnly Add/Convert compatibility matrix PASS; addRows=9; convertRows=81; scalarBIR=Passed; multiResult=Passed; cfg=Passed; boolToInt=materializer-only; effectOverflowFaultProfile=NotEstablished`. A first integration attempt exposed the existing materializer-only Boolean-to-integer row; the shared rule now has an explicit caller policy preserving that route while scalar BIR continues to refuse it.

The independent Core `Frontend.Roslyn` restore and Release build also exited `0/0` (1,848 warnings, zero errors); the root restore/build exited `0/0` with the same clean-build warning count. The precommit independently isolated production assembly SHA-256 is `772570ACEEF0622D6BA6CB37364416667985BE989C291E72C141CB1FD1F9EE20`.

After the source/test commit, a clean isolated replay on Core HEAD `382efc8b50260febffb60c2268a5a707753dfc19` again passed prototype restore/build/full-run `0/0/0` on SDK `11.0.101`; the clean build reported 561 warnings and zero errors, and the full effect/CFG runner confirmed the same `9/81` matrix marker. Current-HEAD runner DLL SHA-256: `92B760A5DC40C43401BE0D31B3021E8973AC6C9C0A295E548E10BE82BF14F6A5`. A current-HEAD `Frontend.Roslyn` restore/build passed `0/0` with 1,848 warnings and zero errors; DLL SHA-256: `7EB76903AEEAF8F4F10F061F97A483BC8A2B84A9E33B4A1B28800ADF4C233C83`.

The scoped commands are:

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r20-op-matrix/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r20-op-matrix/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r20-op-matrix/artifacts
# Independent final prototype replay used --artifacts-path TempEnv/r20-independent-final/artifacts; restore/build/run also exited 0/0/0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r20-independent-final/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r20-independent-final/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r20-independent-final/artifacts
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r20-head-commit/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r20-head-commit/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r20-head-commit/artifacts
dotnet restore src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj --artifacts-path TempEnv/r20-frontend/artifacts -v:q
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore --artifacts-path TempEnv/r20-frontend/artifacts -v:q -clp:ErrorsOnly
# Independent Frontend.Roslyn restore/build used --artifacts-path TempEnv/r20-frontend-independent/artifacts; both exited 0.
dotnet restore src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj --artifacts-path TempEnv/r20-frontend-independent/artifacts -v:q
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore --artifacts-path TempEnv/r20-frontend-independent/artifacts -v:q -clp:ErrorsOnly
dotnet restore src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj --artifacts-path TempEnv/r20-head-frontend/artifacts -v:q
dotnet build src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj -c Release --no-restore --artifacts-path TempEnv/r20-head-frontend/artifacts -v:q -clp:ErrorsOnly
~~~

The compatibility-matrix payload is deliberately not pinned: its `compiledPe.sha256` changes across replay despite its fixed length, so it is not replay-stable. Source and final independent runner pins:

~~~text
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarOperationRules.cs SHA-256 3F9D0004EE8F4222E030DEE8457328C1E42D71680FFB4F03C6F9315206345915
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralScalarIrValidator.cs SHA-256 B7D511893798911D02BFF7915D042209A23CBAF3F988ADDBAD9431F888AF34AC
src/CircuitWeave.Frontend.Roslyn/Behavioral/BehavioralFunctionHwirMaterializer.cs SHA-256 3DFD60C6F4156A6E2FD55C7ACA86DCB375CD6CAA1403D318F71B568DE34F32D8
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralScalarOperationCompatibilityChecks.cs SHA-256 E5773513CCDEFE6F399531B37A80BB00F0BFEDF0E731327119B2BB71E10C75F4
tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Program.cs SHA-256 F7D6920AFAA8805A6075037672BA8ADBA837476FA3BE3A1E35DFEC4A4F6A5C72
independent runner DLL SHA-256 CC7C7B13C6443ADECC3390669E0BF4CCC0F0BE784140DAD20C7EAF85A27EF449
Frontend.Roslyn independent build assembly SHA-256 772570ACEEF0622D6BA6CB37364416667985BE989C291E72C141CB1FD1F9EE20
current-HEAD runner DLL SHA-256 92B760A5DC40C43401BE0D31B3021E8973AC6C9C0A295E548E10BE82BF14F6A5
current-HEAD Frontend.Roslyn DLL SHA-256 7EB76903AEEAF8F4F10F061F97A483BC8A2B84A9E33B4A1B28800ADF4C233C83
~~~

This remains a diagnostic compatibility experiment. It does not declare checked/unchecked source operation semantics, add effect-model Add/Convert support, alter canonical HWIR, or authorize production admission.

## R21 · source-pinned CFG to diagnostic state projection · 2026-12-14

On SDK `11.0.101`, the non-8080 `Toggle(bool current, bool step)` fixture is compiled from source and lowered through `RoslynBehavioralScalarControlFlowBuilder.BuildPureAssignmentCfg`. A test-only projection binds parameter ordinal 0 to the explicit Boolean state target and ordinal 1 to the path guard, derives the true/false effect paths from CFG successors, and maps the merged return's predecessor SSA values to the effect return and versioned write. The source semantic-text pin is required to equal `011d365be9872c1cb5a480ce4a397eb57c070c819fe7ec11a305b369f3f6b61b`. A changed `!`→identity fixture changes the pin. The projection mapping refuses branch-condition and return-merge input mutations. The existing diagnostic effect oracle passed all four initial-state/step combinations; the hold path retains version 0 and the toggle path writes version 1. This is a source-derived diagnostic projection with fixture-supplied state association; it does not infer a clock, reset, physical register, production effect contract or admission. `BehavioralFunctionBoundary` purity status, wire schemas, `CWHLS1017` and canonical HWIR are unchanged. Actual ADC remains `NotEstablished`/`NotLowered`; RTL, publisher and UIv2 remain `NotRun`; Source→RTL remains `Unmapped`.

The focused `BehavioralMultiResultPrototype` restore, Release build and complete runner passed `0/0/0`; the build had zero warnings and errors. The full runner retained existing suites and printed the source-derived Toggle projection marker. Runner DLL SHA-256 `E1051CEF9A345F8C5540CA6D7564D6619597273C1363659E7CEBB7C56F6A8521`; `Program.cs` SHA-256 `E256FEC54C8AE6DCD29B0D0F3505F05C9B88F0E83A81869A83D7969B14C94D10`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `A0E9ED17921DA9134C3DC549BB793DACA461296BC9B07155E7BD1D292DEED73B`.

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
~~~

## R22 · fixture-scoped typed CFG state projection API · 2026-12-14

Factored the R21 Toggle projection into a test-only API with a typed binding descriptor carrying the exact symbol, semantic-text hash, state/guard parameter ordinals, and state-target ID. The projector validates its bounded three-block merge topology, distinct branch targets, unique SSA identities, Boolean argument/operation/return types, and predecessor-specific merge values before constructing ordered `ReadState → BooleanNot → WriteState` / hold paths. Refusal checks cover swapped or dropped bindings, wrong symbol and hash, invalid parameter ordinal, malformed branch condition/merge input, result type, and stale state version. The four R21 state/step oracle vectors and all prior runner fixtures pass.

SDK `11.0.101`; targeted Release build and complete runner both exited 0; build reported zero warnings and errors. The test-only projector remains topology-specific and requires an explicit state binding. This is not a production source-effect API and adds no admission, clock/reset semantics, wire/schema, or canonical HWIR changes. Actual ADC remains `NotEstablished`/`NotLowered`; RTL, publication, and UIv2 remain `NotRun`; Source→RTL remains `Unmapped`.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build
~~~

Runner DLL SHA-256 `B27787424D77DE224AE83EE94C848FBDB8E972BC741963BC1E8AEFD616F5CF3D`; `Program.cs` SHA-256 `E256FEC54C8AE6DCD29B0D0F3505F05C9B88F0E83A81869A83D7969B14C94D10`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `3916C75FC4819E94DCD5F79045BEBF1CBA0479048EFCEEDE0E4003397DB1CD6F`; `Experimental/BehavioralEffectToggleCfgProjection.cs` SHA-256 `A641AD0A68B581C803DFBD11859D8A604540AF2AE9C15710484D114AFD343CAA`.

## R23 · direct-return CFG state projection · 2026-12-14

Extended the fixture-scoped projector to a second exact Roslyn CFG topology: `ToggleEarly(bool current, bool step)` returns directly from both branch successors, so no return merge phi is present. The same explicit state/guard binding maps `NOT(current)` from the true return to a version 0→1 state write and the direct current-state false return to a hold at version 0. Both the original merged-return Toggle and direct-return Toggle are pinned to syntax-tree SHA-256 `017b604c894fc558d27b324262071ed5ff4181d49109135ca9ff2c988d1bfdc6`, with exact symbols `Toggle` and `ToggleEarly`. Each form passed four independent state/step oracle vectors. Direct-return refusal mutations cover wrong true return SSA, wrong false return SSA, swapped successors, and swapped state/guard binding; merged-return refusals from R22 remain.

On SDK `11.0.101`, the targeted Release build and complete runner exited `0/0`; build reported zero warnings and zero errors. An independent isolated restore/build/full-run exited `0/0/0`; its clean build reported 561 dependency warnings and zero errors. Root runner DLL SHA-256 `8838C0A585B810ED940C7575C4E9A6C2699FCD1FF90A52F39A9D40108850B0E9`; independent runner DLL SHA-256 `ED3787487CF5CF7C9B5C2C09FB680B091BDC843B1BFF3DD4247105A7A9DD9229`. `Program.cs` SHA-256 `A9C82481CD46B175738279E67C3AF2711F3464BAD111934294970EF664E207D5`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `335FBEF2A6FEACE7F862EF2683A229D75DF23D65F103BB5F11D551F904BCFAC1`; `Experimental/BehavioralEffectToggleCfgProjection.cs` SHA-256 `BDE784B5327E59DCAA104438BC68E994C40FA117E797C5C50C388C41915F1C5F`.

This remains a test-only projector for two pinned three-block CFG forms with fixture-supplied state association. It does not infer a register, clock, reset or physical timing; production effect admission, canonical HWIR, RTL and actual ADC lowering remain unchanged (`NotRun`/`NotEstablished` as scoped above).

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build


# Independent isolated replay; each command exited 0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r23-independent/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r23-independent/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r23-independent/artifacts
~~~

## R24 · short-circuit path-predicate state projection · 2026-12-14

Added a third source-derived, fixture-bound CFG topology for the non-8080 `ToggleWhenReady(bool current, bool step, bool armed)` example. Its pinned four-block BIR checks `step` in `entry`, then checks `armed` in `b2`; the `step=false` edge and `step=true/armed=false` edge converge on the `current` hold return in `b4`, while only `step=true/armed=true` reaches `!current` in `b3`. The syntax-tree semantic SHA-256 is `a0bdb85aa86dc49a40149fdf04961b10b761bcb9dff834c2c25bc4bd9a0a50b3`, with exact symbol `ToggleWhenReady`. Explicit state, step and armed parameter ordinals bind the source SSA values; the effect projector builds the two-predicate active path, the two disjoint hold paths, and an ordered Boolean NOT then versioned state write (`0→1`). All eight current/step/armed combinations passed an independent next-state formula oracle. Refusals cover wrong symbol/hash/bindings, branch-sense/successor mutations, wrong nested predicate and return SSA associations, missing CFG block, unexpected nested instructions, and stale state version.

On SDK `11.0.101`, final-source root Release build/full runner exited `0/0`; build reported zero warnings/errors and the runner ended with the final synthetic HWIR PASS. Independent isolated restore/build/full-run exited `0/0/0`; the clean build reported 561 dependency warnings and zero errors, and its log is `TempEnv/r24-final2-independent/replay.log`. Its runner DLL SHA-256 is `EABBE4C418BB3FB2C913F4D22DA1A3F67C9C9E0DDB5CEC722CD02FA803437AED`. The model remains `DiagnosticOnly`: topology and state association are fixture supplied, and there is no production state/effect admission, clock/reset/timing inference, wire/schema or HWIR/RTL change. Root runner DLL SHA-256 `5652951A504CD2875885E6A2E8D1E91196EFCBD215C9DD3A89B626A45BAE0868`; `Program.cs` SHA-256 `2885FB3C9DBAA29C4A251389A03BECACC08C519D1A55E24EF03A2BB221D0BEF8`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `86F2C87BEC86DA90A47BCC4A4DF857139E33530448525D1392522B6ACF9FD8A5`; `Experimental/BehavioralEffectConjunctionCfgProjection.cs` SHA-256 `1F2AB190B49A6F3A1A89110F0D381ED91EDF290DDE9DF78098204707D7A30812`.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build

# Independent isolated restore/build/full-run; all commands exited 0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r24-final2-independent/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r24-final2-independent/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r24-final2-independent/artifacts
~~~

## R25 · ordered repeated state writes · 2026-12-14

Added the fixture-bound non-8080 `ToggleTwice(bool current, bool step)` CFG. Its three-block BIR branches on `step`; the active block contains two ordered `LogicalNot` SSA operations (`v2 = !v0`, `v3 = !v2`) and branches to a return merge that selects `v3` on the active edge or `v0` on hold. Exact symbol `ToggleTwice` is pinned to syntax-tree semantic SHA-256 `d22a5928ef64fdb6f0bfce13437a7bf8e6c27e567a0def47d6abf86eb653701d`. Fixture-supplied state/step parameter ordinals and target ID map the active path to `Compute NOT → WriteState 0→1(v2) → Compute NOT → WriteState 1→2(v3)`; hold keeps version 0. All four current/step combinations match the independent formula `step ? !(!current) : current`, and active execution matches the exact ordered operation trace.

Refusals cover wrong symbol/hash/binding, swapped successors, wrong branch-condition SSA, mismatched state/step argument types, block-argument/result SSA collision, wrong first/second NOT operands or order, extra/missing operation/block, incorrect active/hold merge values, stale second-write input version, and reordered effect operations. A wrong second-write value is caught by the independent state oracle. This verifies only a sequential diagnostic interpreter program with an explicit fixture state association. It does not interpret local assignments as hardware state, define physical register/clock/commit semantics, or change production admission, exceptions, schema, canonical HWIR or RTL.

On SDK `11.0.101`, final-source root Release build/full runner exited `0/0` (zero warnings/errors); the full runner ended with the final synthetic HWIR PASS. Independent isolated restore/build/full-run exited `0/0/0`; the clean build reported 561 dependency warnings and zero errors. The isolated log is `TempEnv/r25-final-independent/replay.log`. Root runner DLL SHA-256 `20F12D60025A5864319DCE6AA1D2ADE19750ADBE6CB333CFBD6E7348852C9737`; independent runner DLL SHA-256 `1E3E762995F6758FDB4474F3960BC4780D9576DC15BA3962C1E264D3700B659A`. `Program.cs` SHA-256 `8822AD4FDA0AD03D49F5EAA3802E48CDAA5772933C47ABB67A05A392E99545CE`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `E10EFDDFC5A9708ABFC833F5817418FD15C93F5520E728B9CAFB369FF6511E54`; `Experimental/BehavioralEffectRepeatedToggleCfgProjection.cs` SHA-256 `53B8E7D2A12F5FBB8FE25F41EC5C9D1C887E1E914D7DF9646D0B30077E713C41`.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --no-restore -c Release -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build

# Independent isolated restore/build/full-run; all commands exited 0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r25-final-independent/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r25-final-independent/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r25-final-independent/artifacts
~~~

## R26 · repeated typed helper/state composition · 2026-12-14

Extended the existing fixture-bound counter effect path to invoke the exact symbol/body-pinned total-nonthrowing `ushort → ushort` increment helper twice. The second call consumes the first call's typed result; their results feed ordered writes to `fixture.counter` at versions `0→1→2`, followed by a read at version 2. Twelve boundary/control combinations use pre-state values `0`, `7`, and `65535`, with clear and enable booleans. The independent formula applies unchecked `+2` only on enabled/non-clear; wraparound at `65535` is included. Active trace is read/helper/compute/write/helper/compute/write/readback. Helper refusals include absent or foreign binding, stale body hash, wrong operand type for each call and `MayThrow` on each call; the state path also refuses a stale second write version. The global validation preflight prevents a `MayThrow` helper from executing even on a different selected path. The shared counter CFG join now merges count versions `1/2/0` into version 3 and passed 64 independent state/value comparisons; predicate permutation remains semantically detected.

R26 remains fixture-bound `DiagnosticOnly`: it does not source-extract the helper call sites, establish arbitrary helper purity, general exception/partial-write semantics, timing/clock/commit behavior, production BIR admission, or HWIR/RTL. It does not change schema, policy, reader or admission. The independent Core audit recommends treating broader helper effects and fault boundaries as open.

SDK and pins: `11.0.101`; Core HEAD `382efc8b50260febffb60c2268a5a707753dfc19`; root Release runner SHA-256 `A28E70E2BAB546FF3EFEF795F8BC3F21040D422F41D7DCA7A7A7726A3B2AE3F0`; independent isolated runner SHA-256 `AE18FE0E30A80838BE8E1186B73F0748165404C5CE6DC869ED7A8178ABD4E881`; `Program.cs` SHA-256 `8822AD4FDA0AD03D49F5EAA3802E48CDAA5772933C47ABB67A05A392E99545CE`; `BehavioralEffectTransitionPrototypeChecks.cs` SHA-256 `09F40571A41C4208ABECDDBE76C107F53F2D4754216BD1A15A1F2E646E11F0E8`; `BehavioralEffectJoinChecks.cs` SHA-256 `126D6BBC3264527B330B73CA97E21097A98FE42EC75D612F3D07504CB338A116`; repeated-toggle projector SHA-256 `53B8E7D2A12F5FBB8FE25F41EC5C9D1C887E1E914D7DF9646D0B30077E713C41`.

Root Release build and complete runner passed exit `0/0`; build had zero warnings/errors and the runner ended with the final synthetic HWIR PASS. Captured root log `TempEnv/r26-root-final.log` is 9,861 B / SHA-256 `0920B3A8267C6A29A6287E4B1818F58BE662C2F62C278FF80ECFBF19EA5E5CA3`. Independent isolated restore/build/full-run passed exit `0/0/0`; the initial clean build emitted 561 dependency warnings and zero errors. The final source replay after adding the second-helper preflight assertion used isolated artifact path `TempEnv/r26-independent/artifacts`, rebuilt successfully, and exited `0`; completed `TempEnv/r26-independent/replay.log` is 9,881 B / SHA-256 `E9B961EE39B7FA7B124E18FCC671C88AB76DC732D685693AC2C312D76A52B94B`.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore

# Independent isolated restore/build/full-run; all commands exited 0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r26-independent/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r26-independent/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r26-independent/artifacts
~~~

## R27 · source-derived helper-call/state projection · 2026-12-14

Added a test-only source callsite projector for a non-8080 fixture with `Fixture.Next(ushort)` and `Fixture.Tick(ushort current, bool enable)`. The caller's five-block Roslyn CFG branches directly on `enable`; the active return invokes `Next(current)`, and the other edge returns `current`. The projector derives the invocation from Roslyn `IInvocationOperation`, checks exact caller/helper documentation-comment IDs and fixture syntax-tree SHA-256 `6c84e4c713dfab3cba50e35d1d04e2df60f4fff867061655b84673a528ffad3f`, the helper's closed `TotalNonThrowing` binding/source pin, exact current-state argument and return types, direct hold edge, empty condition operation list, and one-call CFG shape. An explicit fixture descriptor maps `current` to `fixture.helper-counter`; the active call becomes a helper compute followed by `WriteState 0→1`, while hold returns the state read at version 0.

All 131,072 combinations of the complete `ushort` domain and `enable` match both the compiled C# `Tick` method and the independent formula `enable ? unchecked((ushort)(current + 1)) : current`; the exact active/hold operation traces are checked. Refusals cover stale caller/helper hashes and symbols, missing/swapped parameters or state target, nested/repeated helper calls, a caller invoking the potentially throwing helper, inverted branch association, and converted operands. The bound `MayThrow` effect mutation fails global preflight even on the hold path and preserves initial state. This is still one fixture-specific CFG, manually bound state association, and a test-only adapter around the existing effect model. It does not add a `Call` opcode to the shared scalar CFG builder, analyze general helper closures, define production exception/partial-write semantics, infer hardware registers/timing or alter BIR admission/HWIR/RTL.

SDK and pins: `11.0.101`; Core HEAD `382efc8b50260febffb60c2268a5a707753dfc19`; root Release runner SHA-256 `C88C696F054DA19A682D32798A8439A723A2E9858B3640EDF95C866851767427`; independent isolated runner SHA-256 `B69F0C84070C9BC1BDA2C759ECDCCBECA5BCB064135E46BB4F59EF4F50D60E82`; source `Program.cs` SHA-256 `093F7DD5FD648DEF1FA5C209BE2A10238A0B02E20C36EE7D356AED39B51BC8DF`; `BehavioralEffectHelperCallCfgChecks.cs` SHA-256 `875A4FB3978921870B0A33F8D91B34E40DA51F94C82149C49A287CD2F4446D64`; `Experimental/BehavioralEffectHelperCallCfgProjection.cs` SHA-256 `B01EB71F3D513783ABD3DD80378D529468CD70AA62D7C23DCDBD470F83591344`.

Root Release build and complete runner passed exit `0/0`; build reported zero warnings/errors and the runner ended with the final synthetic HWIR PASS. Captured root log `TempEnv/r27-root-final.log` is 10,289 B / SHA-256 `578F0AAF26134F82EBB42C49579A2BA4E35AE08496A18C546265AC9821357988`. Independent isolated restore/build/full-run passed exit `0/0/0`; initial clean build reported 561 dependency warnings and zero errors. The isolated `TempEnv/r27-independent/artifacts` runner DLL is 712,704 B / SHA-256 `B69F0C84070C9BC1BDA2C759ECDCCBECA5BCB064135E46BB4F59EF4F50D60E82`; its completed replay log is 10,309 B / SHA-256 `E2E7E659CF8273A10D416A90B2EA4CCFE4647D0EFE9C7C268340E00397C74B7C`. Independent reviewer separately reran the same target and confirmed its fixture marker and failure cases.

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore

# Independent isolated restore/build/full-run; all commands exited 0.
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r27-independent/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r27-independent/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r27-independent/artifacts
~~~

## Regression recovery Row 4 · no-RID locked restore recheck · 2026-12-14

On Core HEAD `382efc8b50260febffb60c2268a5a707753dfc19`, SDK `11.0.101`, the following commands ran without any `-r` RID argument and each exited `0`:

~~~powershell
dotnet restore tests/CircuitWeave.CscFileIoObservation.Smoke/CircuitWeave.CscFileIoObservation.Smoke.csproj --locked-mode
dotnet restore tests/CircuitWeave.ProcessIsolationReceipt.Smoke/CircuitWeave.ProcessIsolationReceipt.Smoke.csproj --locked-mode
dotnet restore tests/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke/CircuitWeave.HWIR.PrototypeLinuxReceiptV2.Smoke.csproj --locked-mode
~~~

`CscFileIoObservation.Smoke/packages.lock.json` remained 8,594 B / SHA-256 `852966AB92BE69573C12AA33BF92BEA72130DCC617C835DDA29BD4D2E4203031`. The ProcessIsolationReceipt and PrototypeLinuxReceiptV2 `packages.lock.json` files were absent before and after the locked restores. No tracked/untracked project changes were introduced. Recovery Row 4 remains `Partial` until the Core dependency/CI owner approves the supported RID set and the complete nine-lock matrix is verified.

## R28 · source-derived sequential helper-call composition · 2026-12-14

Added a test-only source callsite projector for one pinned non-8080 fixture `Fixture.TickTwice(ushort current, bool enable)`. The exact five-block Roslyn CFG has a direct enable guard, two ordered local assignment operations, a direct hold return of `current`, and an active return of the second helper result. The first call binds `Next(current)`; the second binds `Next(firstResult)`. The whole syntax-tree pin is `ee74e12407411771db3b8cdf8bd6d82bd5dc1f97c8ed7fb699a72cc495a63701`. The exact `Next(ushort)` helper binding is total/nonthrowing, the state target is explicitly fixture supplied, and each call result is lowered to a typed compute followed by `WriteState`, versions `0→1→2`.

All 131,072 `ushort × enable` vectors matched the compiled C# delegate and an independent unchecked `+2` oracle, including wraparound. Refusals cover stale caller/helper pins, foreign symbols, missing/swapped parameters or state target, nested/missing/extra calls, bypassing the first call result, returning the wrong local, converted operand, potentially throwing helper, and inverted enable/active branch. A `MayThrow` model mutation is rejected by global preflight while preserving the original state even for the hold input. Independent review found no remaining unsound acceptance within this exact fixture scope and requested the inverted-branch mutation, which now passes.

Root SDK `11.0.101` commands:

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore
~~~

Both root commands exited `0`; the build had zero warnings/errors and the complete runner emitted the R28 marker and final synthetic HWIR PASS. The captured build log `TempEnv/r28-root-build-final.log` is 835 B / SHA-256 `719E00D6E34ADB305723D2AF5E33B7D57532F86E630C36D1D6320352CDC00E31`; the full runner log `TempEnv/r28-root-final.log` is 10,730 B / SHA-256 `30E77F469E2332AB703F356A96DC6C53B29FE088A852A52D5DD5A39A16574BC7`. Root runner DLL `CircuitWeave.CWINT06.BehavioralMultiResultPrototype.dll` is 734,208 B / SHA-256 `83B24A61FCD69C5A6D79F697E9C20189B7F230446602772B914057F0F692FDA0`.

Source pins: `Program.cs` 225,511 B / SHA-256 `5CEE72D1F93AEA4A86354F30364ED586BE71D7928B19B4BD233037600CAF4FFA`; `BehavioralEffectRepeatedHelperCallCfgChecks.cs` 9,367 B / SHA-256 `1C83DD61CFCDBCBE2F68186283905666D15B9BA234C2DA5F62B9BA2BC0E8C40A`; `Experimental/BehavioralEffectRepeatedHelperCallCfgProjection.cs` 12,666 B / SHA-256 `3F29A992522018689CD5D7B883ABFBE39852FD08D36C71138E1BF056C72CF734`.

Independent isolated restore/build/full-run used `TempEnv/r28-independent-rfinal/artifacts` and all commands exited `0/0/0` on SDK `11.0.101`; the clean build reported 561 CS1591 warnings and zero errors. Its runner DLL is 734,208 B / SHA-256 `81DE81DFB9F871374305805FD7ADE4700BCF6B9ECA6B265F215E0043C18B4AE2`. The independent marker reports the same `ee74...` source pin, full vector count, ordered state versions, and refusal checks.

This remains fixture-bound `DiagnosticOnly`; it adds no shared builder call opcode, general helper/fault analysis, production state association/admission, temporal mapping, HWIR or RTL change. Actual ADC remains `NotLowered`; actual RTL/publication/UIv2 remain `NotRun`; Source→RTL remains `Unmapped` absent an applicable signed v3 binding.

## R29 · source-derived guarded repeated helper calls · 2026-12-14

Added a test-only source callsite projector for `Fixture.TickTwiceWhenReady(ushort current, bool step, bool armed)`. It accepts an exact six-block Roslyn CFG: entry to direct `step` test; the true edge reaches direct `armed` test; both false routes share one direct hold return; only true/true reaches the active block, which has exactly two local assignments and returns the second result. The guarded call dataflow is `Next(current)` then `Next(firstResult)`. The fixture syntax-tree SHA-256 is `fd364d5e3cd4f469e9eef8e18985fe890aeba657d5a0a5aa024cce53cd59ee5e`. The pinned helper is the existing total/nonthrowing `ushort` increment binding; the state target remains explicitly fixture supplied. The active path maps to two typed helper computes and state writes `0→1→2`; both hold paths keep version 0.

All 262,144 `ushort × step × armed` inputs matched the compiled C# delegate and an independent formula `(step && armed) ? unchecked((ushort)(current + 2)) : current`, including wraparound. Operation traces and path IDs are checked for the active and each hold path. Refusals cover foreign/stale caller and helper bindings, swapped parameter binding, nested/missing/extra calls, bypassed first result, wrong return, converted operand, potentially throwing helper, inverted step/armed condition, swapped guard order and missing guard. A global `MayThrow` model mutation is rejected before execution even on a hold input and preserves original state. Independent review found no unsound acceptance within the fixture scope.

Root SDK `11.0.101` commands:

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype -c Release --no-build --no-restore
~~~

Both root commands exited `0`; build reported zero warnings/errors and the complete runner emitted the R29 marker and final synthetic HWIR PASS. `TempEnv/r29-root-build-final.log` is 835 B / SHA-256 `D1AE7A972B82113785E452C3E7EC2D7D411EE28F81C905B0CB6291CAD7096943`; full runner log `TempEnv/r29-root-final.log` is 11,213 B / `A54F82D3996FC84C0F4FFE47D72DE9DDB8C383FBE76EF03B7E542FBE448D1A5F`. Root runner DLL is 760,832 B / SHA-256 `8305613D8E0D4CA9528A65F0E65D0084B4D026D8198DA743D7DA7BF23CE8B9C3`.

Source pins: `Program.cs` 229,236 B / SHA-256 `A3FA4F322303008E1B3E785F43381523A07346A8B10FEE9F0D4275EB44C3EEDA`; `BehavioralEffectGuardedRepeatedHelperCfgChecks.cs` 10,144 B / `DF2A4DAB492959CA5EE671CBB27589F4E63600A370DF6F75465453DABB54D3CF`; `Experimental/BehavioralEffectGuardedRepeatedHelperCfgProjection.cs` 14,955 B / `7DBBC8C5E3DC02332AE33EDA6A139EFA6DF61DADAB5A04BE672C1C11D304FD4C`.

Independent isolated restore/build/full-run used `TempEnv/r29-independent/artifacts`; all commands exited `0/0/0` on SDK `11.0.101`. The clean build had 561 CS1591 warnings and zero errors. Its runner DLL is 760,832 B / SHA-256 `03C9192BB9361372B3FD90E2A1F4D0CB39AB530ACB8B96AA98631ABC6F7EA513`. The independent marker reports the same source pin, full vector count, three paths and refusal coverage.

R29 remains fixture-bound `DiagnosticOnly`, with no shared builder call opcode, general effect/fault semantics, production admission, temporal mapping, HWIR or RTL change. Actual ADC remains `NotLowered`; actual RTL/publication/UIv2 remain `NotRun`; Source→RTL remains `Unmapped` absent an applicable signed v3 binding.

## R30 · source-derived caught helper fault and partial state · 2026-12-14

Added a test-only Roslyn source/CFG projector and fixture-scoped typed transition descriptor/evaluator for non-8080 `Tick(ushort current, bool step)` and pinned `MaybeFail(ushort value)`. The helper is accepted only in exact syntax/operation shape `if (value == 0) throw new InvalidOperationException(); return unchecked((ushort)(value + 1));`; the caller has one exact `InvalidOperationException` catch around its sole helper assignment, with a state increment before the call and another increment after normal return. The descriptor uses a typed `ushort` state target and ordered `ReadState`, `Increment`, `WriteState`, `HelperCall`, `CatchFault` and `ReturnState` operations across hold, caught-fault and helper-success paths. The evaluator checks operation/result types, SSA identities, contiguous order, state target/version progression, pending exception/catch binding and final return selector. The enabled path writes versions `0→1` (pre-call), `1→2` (helper result), `2→3` (post-call); a caught fault returns version 1 without either later write. This descriptor is fixture-scoped, not shared/general BIR and does not change the production interpreter.

The whole fixture syntax-tree SHA-256, used for both caller and helper binding, is `f591803cb43cc4364516f31640fc59288260688e82e9af1505421acd0654633d`. Compiled C# matched an independent transition/fault oracle over all 131,072 `ushort × step` inputs: one caught fault (`current=65535`, where the pre-call increment wraps to zero), 65,535 successful helper calls, and all disabled hold inputs. Refusals cover stale caller/helper hashes, foreign helper identity, missing state-target binding, wrong catch type, changed helper fault predicate, reordered/mutated state writes, and missing catch.

Roslyn 5.12 records the exact try/catch region and exception type but does not expose an invocation-specific exceptional successor from helper call to catch. This mapping is explicitly fixture-closed using exact pinned helper/caller source and expected regions; it does not infer a general call exception edge or provide a reusable exception contract. Filters, finally, extra calls, other catch types, broader helper bodies and static/inherited initialization effects refuse. The source and typed-transition refusal matrix includes stale/foreign bindings, changed catch/fault semantics, pre-call/write order or unary mutations, malformed target/value/version/return transitions, effects after a pending fault and effects after return. These checks address the earlier review gaps in closure around static initialization, exact CFG shape and typed evaluator validation. Production exception/partial-write/state semantics remain unapproved under ADR-0020/ADR-0030; no schema, admission, HWIR or RTL change follows.

Root SDK `11.0.101` commands:

~~~powershell
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --no-build --configuration Release --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
~~~

Both root commands exited `0`; the build reported zero warnings/errors and the full runner emitted the R30 marker and final synthetic HWIR PASS. `TempEnv/r30-root-build.log` is 835 B / SHA-256 `134B32651292D34B5A63004B8CC74CFD151C09DA7E9BEC805BC99A0F33A70E9C`; `TempEnv/r30-root-run.log` is 11,725 B / SHA-256 `E1B6373D7F99C64B935557C1FED60A9857F7921E01F826204506CE5F3E1EBE72`. The marker reports `vectors=131072`, `caughtFaults=1`, `successCalls=65535`, `orderedWrites=0→1→2→3`, `refusedMutations=passed`, `disposition=DiagnosticOnly`; closed-field opcode validation and the malformed source/typed-transition refusal matrix also passed.

R30 test source pins: `Program.cs` 230,195 B / SHA-256 `A8C747824DDEBF21954734A74C70C4C5049DB785592342161A7550005B71361B`; `BehavioralEffectCaughtHelperFaultCfgChecks.cs` 31,039 B / `752E880EBEB343A1219FD63A053D5CB874E7E616C92C85B963511E170D2E0EDA`; `Experimental/BehavioralEffectCaughtHelperFaultCfgProjection.cs` 24,002 B / `46FA73834D0BBD8B54F0F5BD1B53C60DC6157DBE75FD574D4851FC7C03828832`. The Release runner DLL is 844,288 B / SHA-256 `C11819725D7BAE0191D13EE1FC4D699EFE513F4D8029074A6AFEA6A75C1AF34E`.

An independent isolated copy was verified under `TempEnv/r30-independent-final-20261214/core`; its `global.json` pins SDK `11.0.101`, and the three R30 source hashes above match the root sources. The copy used its own `bin/obj`, separate from root outputs. Restore-generation log: 902 B / SHA-256 `21561B08168AFF44A0E37B813B2721AA3DCF5E5E55D1E6D7A07610FF890F1893`, exit `0`; locked restore log: 902 B / `1519533BBA70D73EAE04EE20D08247C907AE15A4D5A37DC06FB27047FDEEC0B8`, exit `0`; clean log: 17,178 B / `0A54C167FCC32CC00510F09E0EDAEC92AF29AC994E1B389D05F1EE275DE5CD5E`, exit `0`; Release build log: 516,277 B / `DE5BB20A342B3B04CDBB6160C31FD95614BFB132F5B765071ABDDF075CCAE7C2`, exit `0` with 561 CS1591 warnings and zero errors; full runner log: 11,769 B / `ED1B39BAAB34AE9932BE960EB13CD967A6F886EA557F86910FA06F624060203B`, exit `0`, with the same R30 marker and 131,072-vector result. The isolated runner DLL is 844,288 B / SHA-256 `AFB5301B7DA0D6727AAF733F123A7BB215863E5B099A38296D9EB2C9847D7AA1`.

This remains a fixture-bound `DiagnosticOnly` semantic probe. It does not change the production interpreter, shared builder, generic helper binding or fault model, temporal/clock/commit semantics, production BIR admission, canonical HWIR, RTL, Actual ADC (`NotLowered`), publication/UIv2 (`NotRun`) or Source→RTL (`Unmapped`).

## R33 · typed `ReadState` / `WriteState` operation rows · 2026-12-14

Added a diagnostic operation-compatibility check beside the existing scalar `Add` / `Convert` matrix. Its fixture-local static descriptors state that `ReadState` has zero ordinary value operands, one typed SSA result, and a read effect; `WriteState` has one typed input, no result, and a write effect. They carry no clock/timing semantics and explicitly do not claim production admission. The bounded `ushort` row reads target version 0, writes a typed input at version `0→1`, returns the read SSA value, and verifies the exact read-then-write trace. Stale read version, mismatched write type, and read-after-version-advance mutations refuse. Independent review found no unsound acceptance within this exact diagnostic check; the local descriptors are not a shared production catalog.

SDK `11.0.101`; commands and exits:

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-build --no-restore
~~~

Restore/build/run exited `0/0/0`; the Release build had zero warnings/errors and the complete runner exited 0 with the new `ReadState,WriteState` marker and the existing diagnostic fixture markers. Logs in `TempEnv/r33-state-operation-catalog-20261214/`: restore 163 B / SHA-256 `661ADE438B6FA49617BBFC7234920E24E01CC439051C292BC4C4F27E1E32D4D2`; build 835 B / `D5E74EE1A26FE345D2EF9D4E5C24D3201F5D9C4F2C5097447D7706D2FE82BC04`; run 11,933 B / `C67AA5F553182A3D55C5F9C117FCF885D9E15BF7A6C3AF705CC277D35E0117E9`. The check source is 5,045 B / SHA-256 `EA780527A72BB2358C9557F086D662F8D2C826651153FDD29EEC6C8C4E241CA2`; the runner `Program.cs` is 230,300 B / `55A3034C6BE6D01AF09D3A285E3EC117B1FD8E360EF1812A35E0C2875896EBEA`; the Release DLL is 850,432 B / `6EC8EABD64D6F2A62E9F734A56210E25FFB8C7EEADC45282CB5BEDAFE07D1259`.

This adds a diagnostic row only. Production operation catalog and production state/effect admission remain unimplemented; no source extraction, temporal/clock behavior, HWIR, RTL or route admission follows.

## R34 · source-derived dual-state CFG→SSA join · 2026-12-14

Added a bounded non-8080 `TickStates(ushort count, ushort sample, ushort resetValue, bool clear, bool enable)` fixture. The existing common pure multi-result CFG builder supplies ordered tuple selectors and path predicates; a diagnostic adapter projects clear/enable/hold paths into two typed state writes and a joined tuple return. The join has two state phis plus the return block argument (three phis total), two target versions `0→1`, and compares the compiled source delegate against an independent transition formula for 1,152 vectors. Mutation/refusal checks cover source binding, return selector/ordinal, branch binding and order, predecessor sets, SSA edges, state versions, missing phis, and malformed terminator fields. The explicit `ProvenDisjoint` fixture binding supplies the target alias fact; disjointness is not derived from source. This remains `DiagnosticOnly`, with no clock, commit, physical write, production BIR admission, HWIR or RTL claim.

Independent review passed after hardening the alias and terminator checks. SDK `11.0.101`; exact command sequence:

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-build --no-restore
~~~

Restore/build/run exited `0/0/0`; Release build reported zero warnings/errors and the full runner passed. The R34 line in the full runner reports `comparisons=1152`, `paths=clear/enable/hold`, `targets=2`, `valueAndStatePhis=3`, and all listed mutation/refusal checks passed. Logs under `TempEnv/r34-multitarget-final-20261214/`: restore 163 B / SHA-256 `661ADE438B6FA49617BBFC7234920E24E01CC439051C292BC4C4F27E1E32D4D2`; build 835 B / `E9720AC937231396DC83F727E8E785A7D0B33A430A6F556C2FB9F7E6FBC16142`; run 12,286 B / `FD457200BE7C274257BD83C30E389A4FDD6A1638CB7FF99CE584215AF14F41F3`.

R34 source pins: `Experimental/BehavioralEffectMultiTargetJoinCfgProjection.cs` 17,535 B / SHA-256 `8C65B874377AE26F4C477BADF4044BF7FFCBCE9758F6BEB56DB863BE872E4E24`; `BehavioralEffectMultiTargetJoinCfgChecks.cs` 15,324 B / `9AD41F30BCD72C3B9154FEB7DEB709BB7B3FA626E2FBC671268EA2192D85471A`; runner `Program.cs` 231,500 B / `775DD2B545BD5D89D0CE7DECBE122FC4888C9167803AA777815C8D26E3297E2B`. Whole fixture syntax-tree SHA-256 is `e721298d3fabb838674b25c9600ee965d7d8350e6f0caa21ad777a93ee09f923`.

The probe does not establish source-derived alias safety, clock/reset/enable/commit semantics, production admission, canonical HWIR, RTL or Actual ADC. Actual ADC remains `NotLowered`; Source→RTL `Unmapped`; publication and UIv2 loader `NotRun`.

## R35 · explicit `ref` state read/write projection · 2026-12-14

Added an exact non-8080 `ToggleRef(ref bool state, bool step)` fixture to exercise a source-to-ordered-effect projection beyond R34's pure tuple return. The fixture binds the first `ref bool` parameter to one explicit abstract target, uses a fixed whole-syntax-tree SHA-256 (`cbddef31009f7f76aa2a655290403f562ad2f536754da0b5cd1f85c8350ac665`), and validates the Roslyn CFG topology: five nodes total (entry, three blocks, exit), with a conditional branch to the assignment/return join, `BranchValue` return and exit edge. It checks exact Roslyn symbols/types and refuses other syntax shapes. The enabled trace is `ReadState@0 → BooleanNot → WriteState 0→1 → ReadState@1`; the hold path reads and returns version 0 without a write. Compiled C# and the typed evaluator agree with the independent Boolean transition oracle on all four initial-state/step combinations. Refusals cover stale source pin, wrong target parameter, empty target, missing read, skipped write version and stale post-write read version; a type-compatible wrong-write-value mutation is detected by the independent oracle.

Independent review passed. **Scope limitation:** this is a fixture-specific syntax recognizer that validates the actual Roslyn CFG topology but constructs two diagnostic effect-path records directly; it does not use or extend the shared CFG builder and is not general effect extraction. The target is an explicit test binding, not inferred hardware state. No clock, commit, physical write, production BIR admission, HWIR or RTL meaning is claimed; status remains `DiagnosticOnly`.

SDK `11.0.101`; commands and exits:

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-restore
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --configuration Release --no-build --no-restore
~~~

Restore/build/full runner exited `0/0/0`; Release build had zero warnings/errors. `TempEnv/r35-cfg2-final-20261214/` logs: restore 163 B / SHA-256 `661ADE438B6FA49617BBFC7234920E24E01CC439051C292BC4C4F27E1E32D4D2`; build 835 B / `A9A375E9440D321CEE86D5C566BD4F943652FD6A8CCE0975B28B8276A29CD4C4`; run 12,657 B / `0A781381745DC3DA6007C5643AFD0B4E8FA5FC0446CC6FC9CA39ABF0B3A4FCF1`. Runner marker reports four comparisons and `orderedReadComputeWrite=true`.

R35 source pins: `BehavioralEffectRefStateWriteChecks.cs` 17,405 B / SHA-256 `9C42CB4C5871421153326465DC0B1D4887A47DECB0801A06FAA0A67B09607D1D`; `Program.cs` 231,912 B / `F296D9BE11E56A5B2431F7DB92CB0D9F770682DB6386C7C5EB0751E9287CE0AE`; Release runner DLL 896,512 B / `C8A9FA42F7CBF7F8E497C49CFD445FE9AD7BE08DE2130A8970B2496E8AC3EF31`.

This does not change the production effect model or admit state transitions. Actual ADC remains `NotLowered`; Source→RTL `Unmapped`; RTL, publication and UIv2 loader remain `NotRun`.
