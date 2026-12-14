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
