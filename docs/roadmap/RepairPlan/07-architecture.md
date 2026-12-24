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

### Actual8080 · one clocked RTL module for fetch, PC and first execute slice

Studio sample ClockedCpuExecute.Tick now owns the flat 14-field state and combines fetch, PC and NOP/HLT/MOV including memory handshakes. Architectural redirect clears a latched old opcode, and outstanding fetch data is discarded. Managed Release --no-restore and pinned Core packed CandidateOnly emission both exited 0. Request 085ba61102bd860e1502c16de661710c86c6f725d8b02f3ca597b452cdc4acfc, manifest 46b4545996fdbae063100e769c7239e9814f437bac0e57fd65704bb581b51ead, raw RTL ececb7804fa9a12d1d8029cb495da1e604b72aec205836de996749f4d0463841, canonical HWIR df153054eb29c7bcd99db02b0e3beefeb1225d30519a9147c43830fe71cb02b6. Commands and outputs in Desktop/CW-S2/v1-ram-candidate/cpu-execute/redirect-fixed*. Unhandled opcodes hold. Full CPU RTL, independent semantic verification and Studio activation remain NotRun.

### Actual8080 · combined fetch and MOV structural synthesis

The exact actual8080_clocked_execute RTL SHA ececb7804fa9a12d1d8029cb495da1e604b72aec205836de996749f4d0463841 passed Yosys hierarchy -check, synth and check -assert, exit 0. Output has 693 cells, including 129 retained state bits after optimization. The commands, log and output are in Desktop/CW-S2/v1-ram-candidate/cpu-execute under execute-synth*. Log SHA 68a727f3f77656371df6fcc2bdb65892d93529c07e6ee37c808f66ed7d5bc557, JSON SHA e09d79cac2369b7ca0f37d2f81719d782ce76b9c101b8112879eaae83088c4b0. Structural CandidateOnly evidence for fetch, PC, NOP/HLT and MOV. Independent behavior validation and whole-CPU RTL remain NotRun.

### Actual8080 · exact execute publication replay

The pinned Core CLI reran the original NOP/HLT/MOV packed request in a separate workspace. Exit 0 and byte-identical manifest 46b4545996fdbae063100e769c7239e9814f437bac0e57fd65704bb581b51ead and SystemVerilog ececb7804fa9a12d1d8029cb495da1e604b72aec205836de996749f4d0463841. All 11 original manifest artifacts matched their raw SHA and lengths. Desktop/CW-S2/v1-ram-candidate/cpu-execute/redirect-replay-argv.json, redirect-replay.log and redirect-fixed-artifact-pins.json. Inventory SHA 880b9a4c93ae9269aa0484e8e129bb3e502e621188bc60b6aea9d218a6fa8f0a. This evidence is scoped to the pinned pre-ALU CandidateOnly request.

### Actual8080 · one clocked RTL module with MOV and ALU 80–BF

Studio sample ClockedCpuExecute.Tick includes register and memory-operand ALU, PSW and the existing fetch/PC/MOV flow. The initial candidate was refused by the bounded CFG check. Replaced the parity loop and conditional flow captures with straight-line XOR folding and explicit scalar updates. Carry for CMP, ANA auxiliary carry and subtract auxiliary carry follow the sample Ops semantics. Release C# build with --no-restore and pinned packed Core emission exited 0. Request 354e221901934df51a5f7b8160830bc5be3607501688a3020def8c6f99e6b3e1, manifest b88948212e2fb3f19991902e18d2dd30e2e31f85778e342bb5ebded9c3fa2e4d, RTL 65313a67377282469b6d8060a175a65ed532bb5357d0a8a41d59c1c21f6ea6a8. Commands and results under Desktop/CW-S2/v1-ram-candidate/cpu-execute/alu-acyclic*. CandidateOnly. Functional equivalence, other instruction families and whole-CPU RTL remain NotRun.

### Actual8080 · combined ALU structural synthesis

The ALU 80–BF image of actual8080_clocked_execute, RTL SHA 65313a67377282469b6d8060a175a65ed532bb5357d0a8a41d59c1c21f6ea6a8, passed Yosys hierarchy -check, synth and check -assert, exit 0. Output has 1032 cells and 136 retained state bits. Exact command and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/alu-synth*. Log SHA 2208d6c06a104a6df96c42466e364bb90b71bdca621dc1731b081b9accafd0e6 and JSON SHA d4d6687fc22b463ca61167f36d792e0d5ad9aefed583d3582a239396b711bd65. This is structural CandidateOnly evidence for fetch, PC, NOP/HLT, MOV and ALU. Other instruction families, independent semantic verification and whole CPU RTL remain open.

### Actual8080 · immediate ALU and register MVI RTL

Studio/Core evidence. The immediate operand is read at PC+1 and PC advances by two on completion. The eight immediate ALU opcodes share the register ALU and PSW logic. Register MVI shares one register write path with MOV, reducing duplicated CFG branches after the first attempts refused with HWI0304. Core packed emission and managed Release --no-restore build exited 0. Request 38969c7e66926e4fd4b7fea0db940c27f1b05f0821f7f288a4a2d6d1584f5b23, manifest b5434d7d3ab3f1fcb7093be033462e743472881cfb7fdd28e01ed6a588be233c, raw RTL 3ce48a5266c85c3a0d3f41812f6db646a9c79f13790439606cdea43d34a5c612. Commands and results under Desktop/CW-S2/v1-ram-candidate/cpu-execute/immediate-shared*. CandidateOnly. MVI M requires the second bus transaction and remains unsupported. Whole CPU RTL and independent behavior verification remain NotRun.

### Actual8080 · immediate instruction structural synthesis

The immediate ALU and register MVI revision of actual8080_clocked_execute, RTL SHA 3ce48a5266c85c3a0d3f41812f6db646a9c79f13790439606cdea43d34a5c612, passed Yosys hierarchy -check, synth and check -assert, exit 0. Output has 876 cells and 136 retained state bits. Exact command and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/immediate-synth*. Log SHA abb238f639d26f84c071227f944737787cadcc5dc7c5e0359f28aae4496142a9 and JSON SHA cb0ff0d18fbf78e88e01529da11f19375e56d6b6577e1e9563606a54bb1cdf21. Structural CandidateOnly. This revision excludes MVI (HL). Whole-CPU RTL and independent behavioral verification remain open.

### Actual8080 · MVI (HL) two-transaction RTL

ClockedCpuExecute.Tick reads the immediate at PC+1, latches it as the write payload and changes the pending transaction to write at HL. PC stays fixed on read acknowledgment and advances by two on write acknowledgment. The final change explicitly excludes the first acknowledgment from the PC advance condition. Managed Release --no-restore and pinned Core packed emission exited 0. Request f835537791354051689e1633dfe40e14dafac4ef90694801062237e2caf0ab1b, manifest a9fe418fd1f865a322d3682f1a3accb8571da0af74b100410d159e7b13e5e3de, raw RTL c9c8e7a40c7149bc70e0c05472769095c6d29c860227c619205ce8f84af9d92a. Commands and results under Desktop/CW-S2/v1-ram-candidate/cpu-execute/mvi-memory*. CandidateOnly. Independent behavior verification, remaining instruction families and whole-CPU RTL remain NotRun.

### Actual8080 · MVI (HL) structural synthesis

The exact MVI (HL) revision of actual8080_clocked_execute, RTL SHA c9c8e7a40c7149bc70e0c05472769095c6d29c860227c619205ce8f84af9d92a, passed Yosys hierarchy -check, synth and check -assert, exit 0. Output has 917 cells and 136 retained state bits. Exact command and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/mvi-memory-synth*. Log SHA 278455d7ca5b5637963ba0066650b1bea306f705736a1efed12e18024c921ef1 and JSON SHA 20c32f43d48227af31d4543429da9a2a19761c186cc6227ec1a2c1443fb89c9d. Structural CandidateOnly. Whole-CPU RTL and independent behavioral verification remain open.

### Actual8080 · INR and DCR in the combined clocked RTL

ClockedCpuExecute.Tick implements register and (HL) forms including preserved CY and sample AC semantics. The memory forms capture the updated byte on the read response, hold it through the write transaction, and commit flags and PC on write acknowledgment. The first packed attempt refused at the CFG bound. Consolidating fetch and bus handshake booleans brought the same C# behavior through admission. Managed Release --no-restore and pinned Core packed emission exited 0. Request f1e1d2f92205d02bfaccb558545ce94b95871b5375e2ff884101c8119a396790, manifest a37689ef5b93e5b038e4f6e6a2418c56ae95172f9912963fc71054054feb3b28, raw RTL b8b5115b9f83e439f6a5c088545e493dc3aad5997fa59b7ff65ab0dcb2bb96f9. Commands and results under Desktop/CW-S2/v1-ram-candidate/cpu-execute/inc-dec-flat*. The preceding MVI (HL) artifact was also replayed with identical manifest and RTL digests. CandidateOnly. Independent execution validation and whole CPU RTL remain open.

### Actual8080 · JMP/Jcc in the combined clocked RTL

ClockedCpuExecute.Tick handles C3 JMP and the eight conditional jumps. The target is read little-endian at PC+1 and PC+2. PC remains fixed until high-byte acknowledgment, then loads the target when the selected PSW flag satisfies the condition or advances by three otherwise. Managed Release --no-restore and pinned Core packed emission exited 0. Request 7e75eae920c0776adba767a21d83ad4e1b7b03cc0d2eac5a45b1da3b5c1e5018, manifest 00be7a9baa56f12bba419c477a614a0828d289312ee418b5f09c451e6fcb1f25, raw RTL 989a92ab34fd9b161e09e4be7bdd75f8a3f17aee2dbd1e49044002d112c1525e. Commands and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/jump*. The preceding INR/DCR RTL passed Yosys check -assert, with 1055 cells and 137 retained state bits. CandidateOnly. Independent behavior validation and whole CPU RTL remain open.

### Actual8080 · JMP/Jcc structural synthesis

The exact JMP/Jcc revision of actual8080_clocked_execute, RTL SHA 989a92ab34fd9b161e09e4be7bdd75f8a3f17aee2dbd1e49044002d112c1525e, passed Yosys hierarchy -check, synth and check -assert, exit 0. Output has 1215 cells and 137 retained state bits. Exact command and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/jump-synth*. Log SHA 908f55777cd4b80693ffdcadc3be9cec31203e34f602fa10b3aa001581b45292 and JSON SHA c910b3bf5f879033f249f7f304e0c0f3dc05555c95d32cf8d116b1e02780c4b9. Structural CandidateOnly. Whole-CPU RTL and independent behavioral verification remain open.

### Actual8080 · SP and register-pair instructions in combined RTL

ClockedCpuExecute.Tick now owns SP and handles LXI, INX, DCX and DAD for BC, DE, HL and SP. LXI shares the existing little-endian operand reads. DAD updates HL and CY. Initial packed attempts exceeded the CFG bound. A packed byte selector and masked register write removed the repeated byte-register branches. Managed Release --no-restore and pinned Core packed emission exited 0. Request 010248e08569b4aafa842e210c94b2e303efcf38a1ea371d6b242fe44330bf9d, manifest db5d713d091254336952b1515a4f711e7c6bdf89dda80632dbd75e546bef69df, raw RTL 62b042c91702b346e07c553ce315cb7adc73298ae1631e4f61edde21ec392397. Commands and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/pairs-packed*. CandidateOnly. Stack transactions and other remaining instruction families, independent validation and whole CPU RTL remain open.

### Actual8080 · PUSH/POP in combined RTL

ClockedCpuExecute.Tick handles PUSH and POP for BC, DE, HL and PSW. PUSH writes high then low at SP-1 and SP-2. POP reads low then high at SP and SP+1. SP and PC commit after the second acknowledgment; PSW reserved bits are normalized. The original Core refused the exact request at the 128-block CFG bound. PackedStateSsaBuilder now caps reachable acyclic CFGs at 256 blocks and retains the 1024 access and lowering limits. Core Release --no-restore built with 5939 warnings and zero errors; sample managed build passed. Pinned Core image 728ff4389df85d7c3a57850ec8436cfc4b9f6e4f359300314272499c5f3a6921 emitted CandidateOnly. Request ed366fcb9bb4cb7273894f0cfcb9bdd76e3ec47776ffe07f64aac182eb2d2b3a, manifest 6bf36253f3bb1084fe0388e8cf97b8760d66f1c3a96c60b018c5f8f6fc1d1f0b, raw RTL 96fe9fca95e9e8a64c9276f0318f0a7de532691f5f213be4064dd013a9ff1c36. Commands and outputs under Desktop/CW-S2/v1-ram-candidate/cpu-execute/stack-grown*. The preceding SP and register-pair RTL passed Yosys check -assert, with 1989 cells and 155 state bits. CALL/RET, remaining instructions and independent behavior verification remain open.
