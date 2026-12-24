# 07 · Ресурсы, расписание и mapping

## A1–A3 · приёмка после ADR-0031

CW-RP-14. На production channel-bearing HWIR получить исходный BIR, snapshot и явную ожидаемую спецификацию от проекта. До генерации закрепить digest спецификации в host request. [ReadPinned](../../../src/CircuitWeave.HWIR/HwSequentialIntentReader.cs) и [preflight](../../../src/CircuitWeave.HWIR/SequentialIntentPreflight.cs) проверяют соответствие дизайну. Запретить вывод intent из проверяемого результата. При отсутствии intent оставить protocol unavailable, при противоречии отклонить соответствующий экспорт.

В [PublicationContracts](../../../src/CircuitWeave.Visualization.Publishing/PublicationContracts.cs) проверить семантику WithPinnedChannelIntent. Если она требует независимого источника, выделить typed local binding и общий валидатор без повышения статуса. Сохранить Graph v2 и отдельный bounded sidecar. Передать Studio artifact IDs, SHA исходных байтов, domain-separated HWIR SHA, provenance и scope. Reader проверяет обе привязки и disclosure до отображения protocol. Неизвестный scope скрывает утверждение. Mapping, порты и handshake проверяются функционально. Независимый intent и внешнее IP → [PQ-13](../QualificationTrustPlan/05-physical.md). A1/A2 сохраняют обязательные ограничения корректности.

<a id="a1"></a>
<a id="a2"></a>
<a id="a3"></a>
Приёмка A1/A2 охватывает общий ресурсный календарь scheduler/verifier/materializer, ResourceId, backing pools, alias/effect order, memory dependencies, mixed use, положительные folded/controlled overlap и пределы. Привязать ожидаемый результат к production BIR/snapshot и semantic version.

Для A3 взять production channel-bearing HWIR с BIR/snapshot и project intent. Закрепить raw SHA intent до генерации. ReadPinned и SequentialIntentPreflight сверяют clock/reset, channel mapping и protocol. Сохранить Graph v2 и отдельный bounded sidecar, raw artifact SHA и domain-separated HWIR SHA. Передать Studio IDs, pins и provenance. Отсутствующий intent оставляет protocol unavailable; конфликт отклоняет export. Независимый intent/IP approval относится к PQ-13.

### 2026-12-23 — structural revalidation of the retained Actual8080 HWIR

`csharp-hls verify-local-hwir <absolute-hwir-json> <artifact-sha256> <canonical-sha256>` reads at most 8 MiB, checks the raw artifact pin, deserializes canonical HWIR, reruns the same `FailClosedHardwareIrValidator` used by `HardwareCompiler`, and checks the expected domain digest and canonical byte equality. Legacy BridgeHwir `hwir inspect` and `hwir validate` remain on their pinned compatibility route and returned `CWINT0201` without the harness. A combinational-only validator on the first implementation refused the real candidate, so the final path uses the compiler's validator. Core Release net11.0 / SDK 11.0.101 build with `--no-restore` had 897 warnings and zero errors. The final CLI invocation against live attempt `7ab64802-9eea-4bcf-b184-6323b2207491` exited 0 with CandidateOnly and structural validation Passed. The two pins came from the retained scalar stage. Independent verification, publication, production BIR replay and channel-intent acceptance remain open.

```json
{"schema":"circuitweave.local-scalar-hwir-validation/v1","status":"CandidateOnly","artifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","canonicalSha256":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","structuralValidation":"Passed","independentVerification":"NotRun","publication":"NotRun"}
```

### 2026-12-23 — A3 · align Studio channel disclosure with Core canonical bounds

`StudioChannelIntentReader` and `StudioChannelIntentPublication` now use the same canonical HWIR byte bound, 8 MiB, and the reader uses Core canonical depth 48. Intent and sidecar remain bounded at 256 KiB. Independent intent SHA and raw and domain-separated HWIR SHA checks remain required before disclosure. Core `verify-local-hwir` reports the explicit count of typed channel nodes and reports protocol `Unavailable` for channel-bearing HWIR without independently pinned intent. For retained Actual8080 attempt `7ab64802-9eea-4bcf-b184-6323b2207491`, the CLI returned `channelCount=0` and `NotApplicable`. No channel-bearing artifact with independent project intent was found in the inspected production artifacts. A3 sidecar delivery and protocol acceptance remain NotRun. Release net11.0 production builds with `--no-restore`: Core CLI 897 warnings and 0 errors, Studio Integration 0 warnings and 0 errors.

```json
{"schema":"circuitweave.local-scalar-hwir-validation/v1","status":"CandidateOnly","artifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","canonicalSha256":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","channelCount":0,"channelProtocol":"NotApplicable","structuralValidation":"Passed","independentVerification":"NotRun","publication":"NotRun"}
```

### 2026-12-23 — live `interfaces` assessment for the pinned scalar root

Core now compares the validated top module with the pinned companion intent and resolved signature. It checks module and semantic identity, combinational timing, exact port list agreement with the HWIR contract, ordered input scalar types, and result width and signedness. The optional `interfaces` result rides the same pinned `circuitweave.local-hwir-assessment/v1` as `types-widths`. HB validates its closed value set and retains the two HWIR pins. Older assessments without `interfaces` keep the check unavailable. This scope covers the scalar module interface and grants no behavioral-equivalence or channel-protocol verdict.

The live Standard Actual8080 attempt completed CandidateOnly compilation and Local admission. The pinned assessment reported `interfaces=Passed`, and the caller had nine mandatory checks left. It exited 2 with `AppliedRunAuthorityUnavailable` before authorization and CAS. Core CLI and HB plus Studio caller Release net11.0 / SDK 11.0.101 builds used `--no-restore` and passed with 897 and 7 warnings respectively, zero errors. Capability stays withdrawn.

```jsonl
{"producerSourceSnapshotSha256":"2e4c37256d00c268fafc1ec8696256e158d8d79380d0e637db2e364c72fcacd0","producerImageSha256":"b952bc5935b92ba4c06c708410df79d16cde54bfee1cb4661b34e7e4d9f64beb","schema":"hardwarebridge/local-producer-provenance/v1"}
{"schema":"circuitweave.local-hwir-assessment/v1","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","validatorDigest":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","typesAndWidths":"Passed","interfaces":"Passed"}
{"invocation":"eba761b4-fd39-4e7f-b45c-83097133d16e","attempt":"9c565e76-65cd-4646-9c5d-da903f118bd7","claim":"616a02a8-5b3b-4d9f-92b9-0fd5696e92e9","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["csharp-semantics","cfg-ssa-bir","effect-order","alias","scheduling","allocation","reuse","cancellation","isolation"],"CompilationTrace":{"DomainInvocationId":"3be0eadc-339e-42a6-a831-ff43a1f52021","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### 2026-12-23 — live `scheduling` and `allocation` for flat combinational Actual8080

The Core Local scalar route now saves `circuitweave.local-static-schedule/v1` in its pinned scalar stage for a successfully materialized pure BIR with a flat, zero-latency, II=1 HWIR. The bounded schedule topologically orders constants, operators and output drives in one combinational step, and records each operation/mux node ID as its dedicated logical operator. HB checks the schedule's HWIR SHA and validator digest, bounded unique rows and ordered dedicated subset. Studio uses the result for this combinational scheduling and logical allocation scope. It establishes no shared-resource scheduling, physical area or timing.

The live Standard Actual8080 run completed CandidateOnly compilation and Local admission. The schedule was independently traversed against the pinned HWIR inputs and node dependencies. The order covered all 12 nodes and named 10 dedicated logical operators. Reuse and cancellation remain unavailable. Runtime exited 2 with AppliedRunAuthorityUnavailable before authorization and CAS. Release net11.0 / SDK 11.0.101 builds used `--no-restore`: Core CLI 897 warnings and 0 errors, HB plus Studio caller 7 warnings and 0 errors. Capability stays withdrawn.

```jsonl
{"schema":"circuitweave.local-static-schedule/v1","model":"SingleCombinationalStep","hwirArtifactSha256":"03ac609f5ff37a750c54375ad12191c2148da64af9d57803d74bcc044f171191","validatorDigest":"45971e0e2b451fd41cf5ea7dfa20a879f195a3f57be9594211c92f5c99965f1b","dependencyOrder":["v2_converted","v2","v3","v4_lhs_bits","v4_rhs_bits","v4_shifted_bits","v4","v5_converted","v5","v6","v7","out_driver"],"dedicatedOperators":["v2_converted","v2","v4_lhs_bits","v4_rhs_bits","v4_shifted_bits","v4","v5_converted","v5","v6","v7"]}
{"invocation":"5d23afc1-d177-4094-82d4-230261cccfa0","attempt":"3e2b6426-2fc5-4bad-8720-34032c104922","claim":"dcd63fb8-0b96-40b8-bbcb-297758945923","VerifiedAdmissionChecks":["identity","integrity","freshness"],"MissingChecks":["reuse","cancellation"],"CompilationTrace":{"DomainInvocationId":"ea72941c-30ea-46da-8f9a-c15489398e30","StagesSha256":"6fb8b7a80b279934af45c08ebee824abb95b46a9f3bf83b8817409b994e69962","Stages":[{"Stage":"BindingAuthorization","Status":"NotRun"},{"Stage":"SymbolResolution","Status":"NotRun"},{"Stage":"SourceAdmission","Status":"Completed"},{"Stage":"HardwareIrValidation","Status":"Completed"},{"Stage":"RtlEmission","Status":"NotRun"},{"Stage":"IndependentVerification","Status":"NotRun"},{"Stage":"EvidencePromotion","Status":"NotRun"}]}}
```

### Actual8080 whole-CPU RTL acceptance

The active sample containers are Studio samples/Actual8080/Actual8080.cwsolution and Actual8080.cwproject. The target is a single CPU RTL design built from the sample-owned C# project with instruction fetch/decode, per-instruction state transitions, memory and I/O transactions, interrupt and halt behavior, clock/reset and a defined cycle contract. The Local Standard applied-run/v2 evidence uses the GetValue scalar entry. The current bounded Roslyn admission in RoslynAdmission.cs requires an ordinary static source-owned method, combinational hwp-scalar-v1 with zero latency and no clock/reset. The existing Cpu.Step(Memory) instance entry includes mutable register/flag state, memory access, interrupt queue and delegate dispatch. It does not fit that admission.

A successful managed build establishes C# availability. Whole-CPU RTL acceptance requires an explicit synthesizable entry and state/bus model, supported lowering of all reachable effects and control flow, a single canonical HWIR top with CPU interfaces, RTL emission from that top, and evidence for the selected instruction and timing contract. Scalar CandidateOnly evidence stays scoped to its exact symbol. Integrated whole-CPU RTL remains NotRun until a production run covers that combined design.

### Actual8080 · branch candidate CIRCT admission

Core lower-local-hwir uses the existing raw/canonical Local verification and then calls ScalarCirctMlirLowerer. Lowering refusal is surfaced as bounded JSON. Core CLI Release --no-restore with BridgeProjectPinV1 and pinned HB passed with 907 warnings and zero errors. Core DLL SHA-256 0a1c9c5c463fc77bce453835abe5fdce7e97202da5e648a094c9f25404dd6ece. The branch candidate of attempt a1cf3160-a429-4d6d-81cd-c0e6bcf8edd5 passed verify-local-hwir with raw 090f3447b0fdc2d322b821863cc6a455e42f9551deacd8d3e689099bae4749a3 and canonical 5249be4331a9b62fef809cbf15f68c02d679e055b10fbfdb72568eab910c6935. lower-local-hwir with those pins exited 2 with HWC0701 at the scalar backend revalidation and wrote no MLIR. The configured WSL firtool 1.160.0 executable matched bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2. Export was not invoked because no MLIR passed admission. RTL and publication remain NotRun. Log Desktop/CW-S2/bs-14cbdcb8/branch-lowering.log.

### Actual8080 · branch candidate SystemVerilog

Core lower-local-hwir checks the original Local raw and canonical pins and now obtains a separate ScalarCombinationalHardwareIrValidator admission for the unchanged graph before CIRCT lowering. The previous HWC0701 came from passing the Local canonical digest where the lowerer expects the scalar admission digest. The backend still revalidates the scalar admission. Core Release --no-restore with BridgeProjectPinV1 and pinned HB passed with 5949 warnings and zero errors. Core DLL SHA-256 96e81fa207551d540422e697321420f6f0c3de41e38d42c75e6b208ff1475ef6.

Exact HWIR from attempt a1cf3160-a429-4d6d-81cd-c0e6bcf8edd5 lowered to MLIR with scalar admission dcc7150b06a900af5221a2f7a7cdf8ca4d3d9d8eafb509522a62f16827910649 and MLIR SHA-256 a9c2c5353bedcace76231015e20abc8700bf33420599942ee2f373dff54a6b77. WSL firtool 1.160.0, executable SHA-256 bf8e606a0bae8d059a369f4dd3047e490143f0803deb0baf55af08368e6ee8b2, ran with --format=mlir --verilog and exited 0. Output Desktop/CW-S2/bs-14cbdcb8/branch-admitted.sv SHA-256 bf369b3e5ff9f0114a3030f84714809e30884c5bc7daa1726d0a9b0cf934c1e7. The module has byte opcode and PSW inputs and one condition result bit. This is diagnostic CandidateOnly RTL for the decoder. Independent simulation, Studio publication and whole-CPU RTL remain NotRun.

### Actual8080 · branch export replay and structural synthesis

Replayed lower-local-hwir on attempt a1cf3160-a429-4d6d-81cd-c0e6bcf8edd5 using the pinned Core image from the prior record. The replay MLIR matched raw SHA-256 a9c2c5353bedcace76231015e20abc8700bf33420599942ee2f373dff54a6b77. Replayed the pinned firtool 1.160.0 export with the same absolute MLIR input path and a new output file. SystemVerilog matched raw SHA-256 bf369b3e5ff9f0114a3030f84714809e30884c5bc7daa1726d0a9b0cf934c1e7.

WSL Yosys 0.52, commit fee39a3284c90249e1d9684cf6944ffbbcbb8f90 and executable SHA-256 30aa795bec7533dac08bad56309edb6ac70dd33f017c28082d3c1dae1012112f, ran read_verilog -sv, hierarchy -check -top actual8080_branch_condition, synth -top actual8080_branch_condition and stat on the original RTL. Exit 0, CHECK reported zero problems, 3 ports / 17 port bits, 19 combinational cells, no memories. Log Desktop/CW-S2/bs-14cbdcb8/branch-synth.log SHA-256 3cc7da14ab6f1f5fcdfb62d3a026f1bd17cf6557afcdf48c2abf26fdff76f845. Decoder structural synthesis only. Independent semantics, mapped measurements, Studio acceptance and whole-CPU RTL remain NotRun.

### Actual8080 · active-container synthesis boundary

Studio verification. Studio HEAD cb2ae2c55ac3fb64166be6d6c173477f79b41962. Both active containers name the sample-owned source/emu8080.Core/emu8080.Core.csproj and open candidate-projects/GetLowPostB107/studio.project.json. The managed Release build succeeded with one NU1510 warning. Cpu.Step(Memory) still dispatches through the opcode delegate dictionary and consumes a ConcurrentQueue interrupt. Bus invokes managed delegates for I/O. The scalar frontend admits only the combinational zero-latency profile, and the admitted RAM specimen uses a separate bounded transaction root. Whole-CPU continuation requires a source-owned clocked CPU entry with explicit bus transactions and state, followed by compiler admission for that entry. Whole-CPU RTL remains NotRun. Existing scalar publication stays scoped to GetLow.

### Actual8080 · existing Core clocked admission contract

Core/HB owner. The earlier combinational restriction describes the currently selected scalar route. Core also ships hwp-packed-transition-v1, with exact source and method selection, explicit clock/reset/enable, and one output per state field. CSharpHlsPackedTransitionV1.Decode admits at most 16 state fields and 16 explicit parameters, widths of 1–64 bits per field, a 1-cycle transition and per-register resets in the corresponding contract versions. A hardware-shaped CPU entry can target this path by grouping architectural state into fixed-width fields and expressing memory and I/O as external bus transactions. The current Cpu.Step(Memory) method does not match that contract. No whole-CPU admission or RTL was observed in this pass.

### Actual8080 · explicit opcode fetch state

Studio worktree adds source/emu8080.Core/OpcodeFetch.cs. OpcodeFetch.Tick has explicit ref state for address, opcode, pending bus read and decoder-valid handshake. It retains the requested address through bus wait and holds accepted data until decoder acknowledgement. It takes the architectural program counter as an input. Managed sample Release build with --no-restore passed with one NU1510 warning and zero errors. Clocked profile binding and RTL emission for this entry are pending. It is not yet wired to execution or interrupt acknowledgement; the active sample still opens the existing scalar publication.

### Actual8080 · managed clocked RTL for opcode fetch

Studio/Core evidence. The pinned Windows Core CLI accepted explicit-files OpcodeFetch.Tick with hwp-packed-transition-v1, a 26-bit state, synchronous reset, enable and four named outputs. The production command used --clocked-rtl CandidateOnly --result-format compilation-v1 and exited 0. Request SHA af4e53bbfbb8e745a5322146da506877f96d9fbf21f849a3e27ce6c9de04bf4a, snapshot f2ffb0097042d68ba7afba6cf23c32db8fb5e44708e3b3d127ce0728b7b0bdb6, companion 5d275a100f46a3ed1298d33d43692eeed6595a1c02b03ef25dfe0673aa0acc56, Studio manifest f84f75b91b49ffb6b30a91d15f6237f6c83485bc2d17804d55af1ddcdcfd2f07. Emitted actual8080_opcode_fetch SystemVerilog SHA c6e3bb1a0b6f1aa985ae4d4809fd86e87c52058956ee5c9a74bb74128034c213 and canonical HWIR a6a97b2ac28ac84fe50cd8ee751d5bc78d8fb3a21ea2a6c24a1d4348c55ede93. Exact command and outputs in Desktop/CW-S2/v1-ram-candidate/opcode-fetch. This is the fetch handshake only. CPU integration, independent verification and whole-CPU RTL remain NotRun.

### Actual8080 · opcode fetch structural synthesis

Studio/Core evidence. The exact actual8080_opcode_fetch SystemVerilog image SHA c6e3bb1a0b6f1aa985ae4d4809fd86e87c52058956ee5c9a74bb74128034c213 passed WSL Ubuntu Yosys hierarchy -check, synth and check -assert, exit 0. The emitted structural JSON has 26 synchronous-reset enabled flip-flops and 24 combinational cells. The script, JSON and log are under Desktop/CW-S2/v1-ram-candidate/opcode-fetch. Log SHA 56b8d607ecbc4187caf781f4cb88212fd3b4bfeee29eb41b36e0b72fc48cd146. CandidateOnly structural evidence for the fetch handshake. Whole-CPU integration and independent semantics remain NotRun.

### Actual8080 · reproducible opcode-fetch RTL

Core CLI repeated the exact pinned packed request in a separate workspace. Both the raw Studio manifest SHA f84f75b91b49ffb6b30a91d15f6237f6c83485bc2d17804d55af1ddcdcfd2f07 and SystemVerilog SHA c6e3bb1a0b6f1aa985ae4d4809fd86e87c52058956ee5c9a74bb74128034c213 matched the first invocation. Exit 0. See Desktop/CW-S2/v1-ram-candidate/opcode-fetch/replay-argv.json and replay.log. CandidateOnly fetch block evidence.

### Actual8080 · architectural PC and fetch redirect admission

Studio sample adds CpuFetchTick.cs with a 43-bit explicit state. Decoder acceptance advances PC by one. Architectural PC load invalidates the old opcode and drains an outstanding read without publishing stale data; the bus address stays held until the response. The managed Release build passed with --no-restore, one NU1510 warning and zero errors. Core packed admission of the original nested ref helper returned HWI0304 requiring one exact ref parameter. Explicit branch-based updates then returned Ambiguous packed-state field effect. The final explicit next-state form, request c3bc639615310318426e9c682b96f250b53d9e9369714046373eece5b1e295, returned HWI0304 Only explicit state updates are permitted as packed statements, exit 2. Logs and raw requests in Desktop/CW-S2/v1-ram-candidate/cpu-fetch-tick. The next compiler boundary is admission of scalar next-state locals with one final assignment per field. Integrated fetch/PC RTL, CPU execution and independent verification remain NotRun. Existing OpcodeFetch.Tick RTL evidence stays valid for its original bytes.

### Actual8080 · architectural PC and opcode fetch RTL

Studio/Core evidence. CpuFetchTick.Tick uses pure bitwise boolean expressions, explicit branches for scalar local updates and one final write per architectural field. This avoids Roslyn flow captures in the previous source while preserving the wait and redirect semantics. The existing pinned Windows packed CLI exited 0 with CandidateOnly and emitted actual8080_cpu_fetch, 43 state bits. Request 4f65139e98c3019035399e49ae9e3aa2ffec49ac7f35a0a7d5168a846d4cd140, manifest bb53261597bf3786481cea733bc6f984cd089b710135cca785e15be79cc33446, raw SystemVerilog b243871fced4c95d6ccb30321a8af34f96de8acdd2fdfe0e07c6983635e426d8. Exact command and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-fetch-tick/explicit-cfg*. No Core source changes. Execution datapath, interrupt handling, full CPU RTL and independent verification remain NotRun.

### Actual8080 · architectural fetch structural synthesis

The exact actual8080_cpu_fetch RTL SHA b243871fced4c95d6ccb30321a8af34f96de8acdd2fdfe0e07c6983635e426d8 passed Yosys hierarchy -check, synth and check -assert, exit 0. The output has 121 cells, including all 43 state bits. Exact script, structural JSON and log under Desktop/CW-S2/v1-ram-candidate/cpu-fetch-tick. Log SHA 0f9722161923a1ff76b00ad2bd0a086ccba0fa07d35991ce21f6af967b6f93dd, JSON SHA b99fadbeeddeef1dacd5d80ce4585971a4f5abea1e39865128ed945258e50e1a. This confirms structural synthesis for the PC and opcode fetch. Instruction execution and full CPU RTL remain open.

### Actual8080 · fetch publication inventory and initial execute handshake

Independently checked the PC/fetch Studio manifest bb53261597bf3786481cea733bc6f984cd089b710135cca785e15be79cc33446 and all 11 reported artifact lengths and SHA-256 values against disk. The resulting verified-artifact-pins.json under Desktop/CW-S2/v1-ram-candidate/cpu-fetch-tick has SHA 40ccb04ceb5afb4e3d6f7acf8dd36134b17f9b5937b783bf0286f74bb8ebb4c8.

Studio sample ClockedCpuExecute adds explicit execution state for NOP, HLT and MOV. A data-bus acknowledgment applies to a request active at the start of the edge. Opcode consumption follows immediate execution or acknowledged memory MOV. Redirect requests are accepted only while execution is idle. No packed execution RTL has been verified. The current composed state needs a layout within the compiler limit of 16 state slices, plus admission of the fetch/execute call boundary.
