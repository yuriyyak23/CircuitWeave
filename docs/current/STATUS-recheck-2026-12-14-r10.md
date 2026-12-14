# CW-INT-06 · local recheck r10 · 2026-12-14

[Previous r9](STATUS-recheck-2026-12-14-r9.md) retains its original evidence. SDK 11.0.101, rollForward disabled. Initial Core a5be0fd3f397fd400ab302c80effcedaf3c6432c clean. HB dbf77b90ede7f6d749946865d7abf314cc2bc9aa already had r9 edits in Docs/current/STATUS.md and Tests/CoreHlsSdkProjectCaptureAdapterV1Tests.cs. Studio b782acda82c23d69aee692152b20397c485bd2cb clean in the inspected paths. Results below include local changes. No approval or hosted CI result is inferred.

## 70% · U4/S1 → U5/S3 · one shared continuation

The [validator and evaluator](../../tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/Experimental/BehavioralEffectTransitionPrototype.cs) reuse the scalar CFG BehavioralBlockArgument for one typed incoming value. Every target has a separate state argument, keyed by predecessor. Branch outputs are checked before convergence. The merge names a fresh version one greater than the largest input label for that target. Only the chosen path executes. A merged version does not imply a write or elapsed cycle. The tail may use prelude definitions and the block argument, never a branch-local definition directly. Tail result type and final state versions are checked independently.

The [counter and sample latch](../../tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype/BehavioralEffectJoinChecks.cs) use a u16 value argument and return a u8 count. Clear captures the previous count, increment captures the updated count and hold captures zero. The oracle checks 8 boundary values × 4 input combinations × 2 predecessor orders. Eleven structural mutations refuse, including a missing argument, stale state, swapped value edges, branch-local escape and stale final write. Valid predicate inversion changes path, result and both target values. The inherited r9 helper/fault tests also passed. This is a bounded model-level diagnostic. General CFG loops, source-bound effects, aliasing of packed targets, exceptional partial writes, scheduling and HWIR lowering remain open.

~~~powershell
$p = 'tests/CircuitWeave.CWINT06.BehavioralMultiResultPrototype'
$a = 'TempEnv/effect-r10/artifacts'
dotnet restore $p --artifacts-path $a
dotnet build $p -c Release --no-restore --artifacts-path $a
dotnet run --project $p -c Release --no-build --no-restore --artifacts-path $a
~~~

Exit 0/0/0. Dependency build reported 561 warnings, zero errors. Local SHA-256 pins below refer to working bytes at test time.

~~~text
build.log 01DEC716D29125E54D034D90ED1D0BAE29A439952FCFD8E614BE31BAE9DD8AA4
restore.log 933578F877651FF9DBFC6257A7A9EC70F6D123E685985FC1E11D232A693D9991
run.log 49B5B34E67DBB6F696ABB8147330C79B2E89C4FAAEA75735B261079D4CD30FA9
BehavioralEffectTransitionPrototype.cs 51CC14AA397ABA806FE44375371095261FD726C21974B1885B6E307F7B5EBF0F
BehavioralEffectJoinChecks.cs 6FFE5F126C15A1331DCB5599F051182D73F80C2AB4CEBFF9FDB2ED89C08B2C27
BehavioralEffectTransitionPrototypeChecks.cs 78E234391A05BF2ABAAD9C3A5A16A66078635A765D316D54BD77402CD4EB152C
~~~

### U0-D / U2-HB1 · SIMP-02 and SIMP-10

From HardwareBridge, the evaluated graph contains six compile items, zero ProjectReference and zero PackageReference items with legacy fixtures disabled. It includes the existing request writer and SDK capture adapter directly. The test-only binding is outside the Companion compile glob. MSBuild inspection and final restore/build/run exited 0/0/0/0. Build had zero warnings. A prior temporary-drive retry failed MSB3021/MSB3191. The final run used an independent absolute output directory. No transitive lock closure is claimed.

~~~powershell
$p = 'Tests/CoreHlsRequestV2.ContractTests.csproj'
$a = 'C:/Users/Yuriy/Desktop/CircuitWeave-main/TempEnv/hbr10/a'
dotnet msbuild $p -nologo -getItem:ProjectReference,PackageReference,Compile -getProperty:TargetFramework,EnableBridgeHwirLegacyFixtures -p:EnableBridgeHwirLegacyFixtures=false
dotnet restore $p --locked-mode --artifacts-path $a -p:EnableBridgeHwirLegacyFixtures=false
dotnet build $p -c Release --no-restore --artifacts-path $a -p:EnableBridgeHwirLegacyFixtures=false
dotnet "$a/bin/CoreHlsRequestV2.ContractTests/CoreHlsRequestV2.ContractTests.dll"
~~~

The synthetic fixture computes its own capture pin. The session copies and rehashes the bytes and adapts each context with AdaptAndWrite. The four r9 request digests remain distinct. A fifth issuance repeats Add with identical request bytes and a different run ID. The session checks the exact issued object as well as both hashes. Stale IDs, relabeling to the valid fifth ID, cross-request bytes, mutation and duplicate issuance refuse. This check is local to one process and session. No durable replay protection, authenticated receipt, independent pin authority or fresh compiler observation is established.

~~~text
Capture reuse PASS capture=d7bad25d8da1519f3f975cb6f98382a1fd7a957cbab7f66b154a0730419d920f snapshotWire=80380aab7139b6029604c33bffb6a9be60f45c7ddc4902fd59931b95d8c841ed companionSnapshot=95dbfea02c5667f2681985ce42d2dda8ed58b0789875a9d04635cd908d130f7b requests=565e01219c53bb2b6f3d253914f8b35c1963391bc74201ca4aad8c0ea25a359a,c5cb18c37eb8bbc8863a6e77f54cded141769dc861175d96cd65ef0f72057de3,eef28b68ee4d972934120fbf325efe5a598daa7ef7bc13b25421f38d96aeffd5,d4965c48d39dcab0c20d03cbd93c3f174fc03fc9730286179d97a61f2645eb3a; freshRunRequest=565e01219c53bb2b6f3d253914f8b35c1963391bc74201ca4aad8c0ea25a359a distinctRunIds=true DiagnosticOnly/NotAdmitted
CoreHlsRequestV2.ContractTests.csproj 815 B b8541a0a371a8adcfc3d3085535ad49e72efad03c2d63a0871181e0b686aecc1
CoreHlsSdkProjectCaptureAdapterV1Tests.cs 100411 B 53027f029afc5eae605852e95a6c3530108e1fad9ec833a07f9c3eebf7e371d4
CaptureRunBindingV1.cs 3821 B b234bc5e2ab1823db85d6ca939dbf8dd108c18f2818edb780e6c30fd4a2266ea
hb-graph.json 6794 B 6d38eeed080d5685715013e8e72ffd60b5106406766d8e3a7c8ecd5825f5d4bb
CoreHlsRequestV2.ContractTests.dll 311296 B f28b2109e43715f23725f869a3efd0a4fa9de386b9a1c49e0c3be6fd70d3cc77
build.log 316 B b9065e36ee4f51eaaa05160ba2ebc3f2afbf0917907b81915e8d28700a1186fe
restore.log 257 B 3271e9288a3162f8694f4c341f1174036236ac5d7964def5c09abac0eca4b08b
run.log 1207 B 11308e778d6fbfed99c8a91ecaa567cd7cf1e2ac492a56495a53376e9bf694e5
~~~

HB Capture, Windows Host and Core Contracts/Trust must agree ADR-0028 and bind actual consumed Csc input bytes, including analyzer configs, to a controlled run. Actual ADC remains NotEstablished. Core Semantic and Verification still require ADR-0030 disposition, exact helper closure and ADR-0021 parity evidence. ADR-0020 still bounds state and timing. CWHLS1017 and CWHLS2010 remain unchanged. Actual HWIR, pinned ToolBridge RTL and ordinary publication remain NotRun. Source→RTL stays Unmapped.

## 20% · compatibility and managed publication

The same restore/build/run sequence with project path tests/CircuitWeave.CWINT06.BehavioralPrototype and TempEnv/r10-behavioral-prototype/artifacts exited 0/0/0. [Scalar and CFG details](../roadmap/unified-refactoring/08_SEMANTIC_SLICES.md). Run SHA-256 2d20180c73b197d8776a118173a3b7b3a64313438f72a50fa450156727b7bd0d.

~~~powershell
dotnet run --project tests/CircuitWeave.CWINT09.Publishing/CircuitWeave.CWINT09.Publishing.csproj --artifacts-path TempEnv/r10-publisher-retention/artifacts -c Release
~~~

Exit 0. The first isolated no-restore attempt exited 1 with missing assets. A default-output pass was repeated with the SDK artifacts option before the application separator. Final log SHA-256 325c011a5a55a4fb5d8fe5a5a6426574ccfd5b64ed463d0f4d68997ea5861c23. Managed fixture verified the prior pointer after refusal and cancellation, stale CAS and crash handling. Snapshot 59e4bdf3fc570879639f13d623700e2b8e9bbd881d3f0762716f2b72bb4d9d33. Symlink negative and native/independent checks NotRun. No Actual ADC publication.

From Studio, the managed receipt-bound gateway and UIv2 workspace coordinator control ran with SDK 11.0.101.

~~~powershell
dotnet run --project tests/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke/CircuitWeave.Studio.CandidatePublicationBoundary.Smoke.csproj --artifacts-path C:\Users\Yuriy\Desktop\CircuitWeave-main\TempEnv\uiv2-retention-smoke-artifacts -c Release
~~~

Exit 0. Core TempEnv/uiv2-retention-smoke.log SHA-256 a7e2f011d69a62e141b55dfa0ab785e6e23c4e80c3754f6c584672cd118feded. All nine checks passed. Raw handoff refused before observation. Failure and cancellation retained the last accepted sample workspace. The sample is a control only. Native GUI and new Actual ADC publication/import remain NotRun. The [r9 audit](STATUS-recheck-2026-12-14-r9.md) remains the last runtime check. No runtime bytes changed.

## 10% · U8

[Recovery recheck with exact commands and pins](REGRESSION_RECOVERY_2026-12-14.md) confirms three CSR blobs totaling 749220 bytes. Fourth blob excluded for mismatched SHA. TempEnv recovery candidate includes zero bytes. The r7 index passes 4/4 pins. No change to custody approval or trust. M0-Q Blocked, M6-Q/M8-Q NotRun, overall NotEstablished. Historical ProcessIsolation and Prototype raw logs remain EvidenceUnavailable. Artifact custodians and Verification/Trust must reconcile exact bytes and independent pins before clean-host acceptance. Target-specific constraints and physical FPGA/ASIC evidence remain separate.
