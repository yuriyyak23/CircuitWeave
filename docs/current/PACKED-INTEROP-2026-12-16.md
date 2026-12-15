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

Temporary local output at C:/Users/Yuriy/AppData/Local/Temp/cw-packed-felfvv02.bt4. Core semantic digest 27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05. Studio snapshot e5a566ed9ed5dec8867200a2978becf617f650e134eaec7a24e8a93408e05093. The stable manifest records all artifact lengths and digests. These bytes have no independent custody claim.

| File | Bytes | SHA-256 |
|---|---:|---|
| producer.sources | 44298 | 10ae5df6d24b5c0d852e7b13c4f7dbba1d20ac3a85af4ff54dcb818199e22c88 |
| request.json | 25270199 | a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb |
| response.json | 690 | d13e0ac721af8a59c05424eb978efcb63f27b195261140ed5693a7529e075d6e |
| v1.json | 685 | 1f37759ee169373090c1f10e9693a29b75f7d14529f1d9efe38dccee872529de |
| v2.json | 835 | b2742e6592fcd163fff81f316ae3cc1f40e25694c19d43d3f372798b07771aa2 |
| v3.json | 897 | 623cafa1bfbbf665d391595bd206bfe1c1d3bddb712e3b3beb5fd743ca02829e |
| studio.project.json | 3443 | 4af290984c24e17ed8fe5d65dfe7ce617d0d3f2c290dfb5eb9e5776b05b6cefb |
| transition-provenance.json | 2859 | f228f56cbeb0fac87ac54575a0034d429183f2cc9e17e476124df20ee3c361f9 |
| transition.hwir.json | 10966 | 48d9e08a324ac0b8f79d2e5da274ad974a75508df5e280c3da5202a7b1210288 |
| CircuitWeave.Cli.dll | 2267136 | 3b0b815dc22b91106183984baf11fa9c5070ae7e92dd8f2d2c854e890a0b9ffb |
| HardwareBridge.CSharpCapture.dll | 397312 | 786ff9c6ede9ea60abfd604b0d63e062a2b9db333c824abe317be48a22526ed7 |
| CircuitWeave.Studio.Integration.dll | 1399296 | aba5517fe27cbe1805ddda73c983777f99d02bfab328f3caa3fd41607a16751d |

## 2026-12-16 · malformed packed inputs and build references

Core rejects a null semantic ID before dereferencing it. Cross-project replay exited 0 with null semantic ID, selection, output ports and register controls refused. HardwareBridge V2 contract project now references the production capture project and includes the real Csc and graph test helpers. Release build passed with zero warnings and errors. The full V2 runner reached the owned-workspace symlink test and failed because Windows denied symlink creation. A privileged Windows or Linux runner is required for that test.
