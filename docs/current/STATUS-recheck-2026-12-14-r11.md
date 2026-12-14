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

Core HEAD `52a09992593531843cecb8921f11f1c2e171e0fc`; SDK `11.0.101`. Added the partial `BehavioralScalarOperationRules` helper for the initial Add and Convert rows. Scalar BIR and diagnostic HWIR materialization now use the same typed shape/conversion calculation; the multi-result validator inherits scalar rules, and the synthetic effect interpreter remains separate. The static property rows say only what this scalar model establishes: Add is binary and Convert unary, each returns one value with no explicit state/memory effects; overflow/fault semantics and production profile admission are not encoded.

The diagnostic matrix contains nine canonical numeric Add rows and 81 numeric Convert source/destination pairs, each validated through scalar BIR, a two-output multi-result graph, and a one-block CFG. It checks refusal for mixed Add operand types, wrong arity/result type, Boolean Add, wrong/missing Convert kind, extra Convert operand, Boolean conversion in scalar BIR, and malformed multi-result operations. The existing diagnostic materializer retains its prior Boolean-bit conversion behavior for the selected-carry CFG (`bool → int` zero-extend); scalar BIR still refuses Boolean conversions. This profile difference is explicit and is not an admission change. Checked overflow, source fault behavior and general profile applicability remain `NotEstablished`.

At the time this receipt was drafted, the focused runner printed `DiagnosticOnly Add/Convert compatibility matrix PASS; addRows=9; convertRows=81; scalarBIR=Passed; multiResult=Passed; cfg=Passed; boolToInt=materializer-only; effectOverflowFaultProfile=NotEstablished`; the subsequent full-run completion and independent replay were still pending. Exact final exits, clean-run warning count, source/DLL pins, and any replay variation will be appended after those runs complete.

The scoped commands are:

~~~powershell
dotnet restore tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj --artifacts-path TempEnv/r20-op-matrix/artifacts -v:q
dotnet build tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-restore --artifacts-path TempEnv/r20-op-matrix/artifacts -v:q -clp:ErrorsOnly
dotnet run --project tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/CircuitWeave.CWINT06.BehavioralMultiResultPrototype.csproj -c Release --no-build --no-restore --artifacts-path TempEnv/r20-op-matrix/artifacts
~~~

This remains a diagnostic compatibility experiment. It does not declare checked/unchecked source operation semantics, add effect-model Add/Convert support, alter canonical HWIR, or authorize production admission.
