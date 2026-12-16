# Packed state and cross-project replay · 2026-12-16

## Scope and reproducibility

SDK 11.0.101, rollForward disabled. Initial HEADs were Core 820f5cba7324725b97ed233616324e2275d9dec0, HB 5759c9d403a616928d1af35d9fd9c66915316e10 and Studio bfb7406e1827b9292addd4f4c1ae2af1a148d0e7. Core and Studio started clean in scope. HB already had 17 staged SDK cache deletions and an ignore edit. Concurrent commits changed all three checkouts. Final replay used Core f67478d44491bcbbc650ab4ba320587339a09750 with additional test and documentation edits, HB ead7cb5fd3e186a28435a6de8de1777ab1a6a78b and Studio 40fed7c8476861df704d0e3430db673135601e38. No production edits pending at replay. A prior run correctly stopped on stale producer when another build replaced the CLI. Rebuilding and verifying the copied and original DLL pins resolved it.

Set HardwareBridgeRoot and StudioRoot to the corresponding absolute project/repository roots. Build the production dependencies in their respective roots. Run the last two commands from Core. All four commands exited 0 on replay. The inherited Windows PATH was near the OS limit, so these runs used a process-local PATH containing the SDK, Windows, PowerShell and tool directories.

~~~powershell
dotnet build Tests/CoreHlsRequestV2.ContractTests.csproj --no-restore -c Release
dotnet build src/CircuitWeave.Studio.Integration -c Release -m:1 -nr:false --no-restore
dotnet build tests/CircuitWeave.PackedInterop -c Release -m:1 -nr:false
dotnet tests/CircuitWeave.PackedInterop/bin/Release/net11.0/CircuitWeave.PackedInterop.dll
~~~

## Findings

- CW-AUD-55/49 and reset contract. Core SerializeCanonical → HB Write → Core ReadForProduction and Studio request reader. All three versions passed. Each reader refused missing resetBits, null v1 or non-null v2/v3 shared reset, and incorrect width. v1 shared length equals each field width. v2/v3 require explicit null plus per-field controls. The v3 companion uses returnPort and zero generic arity. Core verifies the exact CLR return type against the pinned source.
- CW-AUD-48/50. PackedStateLocation.Storage was already accessible. The public SSA effect, phi and exit-version API now identifies a complete binding. Consumers of ExitVersions must use location keys. Nested helpers preserve the caller location when the relative path changes. Two independent Cell structs share Word's declaration. PairStep exercised a helper write, direct increment, two guarded joins, dependent XOR write and typed return. Fifty independent HWIR comparisons across both paths and wrap boundaries passed. Duplicate and undeclared locations and potential class aliasing refused. General alias analysis remains open.
- CW-AUD-51. An ExplicitFilesOnly fixture passed the actual Core CLI produce command and Studio transition reader with matching request, source, companion, image, HWIR, provenance and manifest artifact lengths/hashes. Top PairStep. The source pin covers the test-generated ordered src/*.cs manifest excluding bin/obj. This is local identity evidence only. Bad request and producer pins refused. Missing generator attestation refused with CWHLS1017. Incorrect CLR type refused with CWHLS2018, exit 2. Prototype transport refused with CWHLS2010, exit 2, without publishing. The ordinary candidate has no requested/effective mode pair. [Separate policy checks](QUALIFICATION-recheck-2026-12-16-ext03-ext10.md) do not bind such a pair to this run.
- CandidateOnly, publicationStatus Blocked, admission NotAdmitted, RTL NotRun, Source→RTL Unmapped. Core/Studio policy and host owners need same-run authenticated isolation, mode binding and a versioned publication receipt before admission. HB capture owners still need independent compiler input consumption evidence.

## Replay pins

Temporary local output at C:/Users/Yuriy/AppData/Local/Temp/cw-packed-bkhzldkp.iot. Core semantic digest 27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05. Studio snapshot d5b9c2bd5c6c4670d5a5c0679caa1abbe2df7bd1b29200075403acfb088aca61. The stable manifest records all artifact lengths and digests. These bytes have no independent custody claim.

| File | Bytes | SHA-256 |
|---|---:|---|
| producer.sources | 44298 | 0880b467f8c65bd34a4bd00b31155716ccde322e2282d4833fe241ad486c4800 |
| request.json | 25270199 | a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb |
| response.json | 690 | 06ad173139aab1b18f61eb89cb57590a7bccbead71898e699d032de61222ce55 |
| v1.json | 685 | 1f37759ee169373090c1f10e9693a29b75f7d14529f1d9efe38dccee872529de |
| v2.json | 835 | b2742e6592fcd163fff81f316ae3cc1f40e25694c19d43d3f372798b07771aa2 |
| v3.json | 897 | 623cafa1bfbbf665d391595bd206bfe1c1d3bddb712e3b3beb5fd743ca02829e |
| studio.project.json | 3443 | 0eb1112ba57a8a16d06516ad9d5f1613f264778395e98f3e73b5b1dab014c3ab |
| transition-provenance.json | 2859 | 7c4dbc0017bb308bee0f34e13358cf67776fc6c51efd243c37b00fec5dd182ea |
| transition.hwir.json | 10966 | 48d9e08a324ac0b8f79d2e5da274ad974a75508df5e280c3da5202a7b1210288 |
| CircuitWeave.Cli.dll | 2267136 | 6ae912d63ddd46a68c50fcab2a37826c698a2965e25c4d9870cdd7f223aaa62a |
| HardwareBridge.CSharpCapture.dll | 397824 | ded6d69ddd6e6ac33043e848a820b4e089b51ae4f901572fbd7ab00c97c1497f |
| CircuitWeave.Studio.Integration.dll | 1400320 | 8720c699c872aac4de5a0428f1915e879b514b2e0ef5ec5a0678cbeecb6212a7 |

## 2026-12-16 · malformed packed inputs and build references

Core rejects a null semantic ID before dereferencing it. Cross-project replay exited 0 with null semantic ID, selection, output ports and register controls refused. HardwareBridge V2 contract project now references the production capture project and includes the real Csc and graph test helpers. Release build passed with zero warnings and errors. The full V2 runner reached the owned-workspace symlink test and failed because Windows denied symlink creation. A privileged Windows or Linux runner is required for that test.

Core packed decoding now enforces zero generic arity, at most 16 parameters, wrap overflow and 1/1 timing. The replay refused mutations for each setting. Build and replay exited 0.

Latest replay after capture-store replay and Studio lifetime changes exited 0. Per-store replay protection is bounded and does not establish durable cross-process protection.

Final replay with the updated HB capture and identity validation passed (exit 0).

Core and HB now agree on the packed semantic identifier format. The final replay rejected whitespace, slash and overlong identifiers and passed all 50 HWIR vectors.

The semantic identifier refusal was additionally checked for CWHLS1004. The final build and replay exited 0.

## Compiled source oracle recheck at e19a92c582bb3f406f323e920b53cbeb375134b0

The PackedInterop fixture now compiles the exact pinned Pair.Step source independently with the SDK Roslyn compiler and executes it through reflection for all 50 packed vectors. Each result and both mutated Cell.Word locations match the production-generated HWIR next-state and return ports. Source SHA-256 is 7a2e988adbbc0cee7f882374ae03386735568b56f2681636df6c2fcdd835f047. This strengthens semantic parity evidence for the two receiver paths; it does not establish that a real project Csc consumed the same compiler inputs.

With HardwareBridgeRoot and StudioRoot set to the sibling repository roots, dotnet build tests/CircuitWeave.PackedInterop -c Release -m:1 -nr:false --no-restore -p:RunAnalyzers=false exited 0 and the runner exited 0. v1/v2/v3 canonical fixtures, reset absence/null/length refusals, CWHLS1017/2010/2018, request mutation refusals, and 50 source/HWIR comparisons passed. Producer image SHA-256 was 7e0f54c0c60caa95342fbd0122c17332d2f7ed2091eaf34946912bb687e873ce, source snapshot SHA-256 was 28b548411b9478c24b7c044bea949ad6225294440c08d8bd091eba7ad66f368e, and request SHA-256 was a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb. The local diagnostic log SHA-256 is eb900bfb4d8cb567b2d62b0f89d86f313691503700e3dd2cce5fcd3b4d8708b8.

The test source SHA-256 is 17a41a24203be6ef07fbb05167559aad6a1416220151b0b8716861810e869ebf; its project file SHA-256 is c216d485aed165136e5fbdd6e8811418857db9444690a563f7cf9a7489fb3c1a.

## Current-tree focused rerun · SDK 11.0.101

On the current Core, HardwareBridge, and Studio UIv2 trees, the HardwareBridge V2 contract Release build exited 0 with zero warnings and errors, and `--capture-contracts` exited 0. Packed v1/v2/v3 tests accepted the canonical positive fixtures and refused missing `resetBits`, invalid shared reset/null representations, wrong reset lengths, return-port mutations, and generic-arity mutations. The capture checks retained cancellation, replay, and substitution refusals. The production Csc fixture ran twice, but consumption remains `NotEstablished` and admission remains `NotAdmitted`.

The Core `CircuitWeave.PackedInterop` Release build and runner also exited 0 after setting the sibling `HardwareBridgeRoot` and `StudioRoot` MSBuild properties. One v3 request traversed the Core/HB serializer, HB reader, Studio reader, and Core CLI producer. V1/v2/v3 fixtures, reset absence/null/length refusals, `CWHLS1017`/`CWHLS2010`/`CWHLS2018`, and 50 independently compiled source-versus-HWIR vectors passed. Request SHA-256 remained `a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb`. Result stays `CandidateOnly`; publication is blocked and RTL is not emitted.
