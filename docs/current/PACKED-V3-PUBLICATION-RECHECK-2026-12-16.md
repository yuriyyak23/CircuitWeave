# Packed v3 publication map recheck · 2026-12-16

## Confirmed regression and fix

The direct packed route returned early through `PublishTransition`, before the scalar producer path that writes the v3 RTL location-map supplement. It therefore published `circuitweave.csharp-hls-design-index/v3` without the required `csharp-hls-rtl-location-map` artifact. The current Studio loader correctly rejected that publication with `C# HLS design-index v3 requires one admitted RTL location map.`

`PublishTransition` now writes the same canonical location-map schema for the selected root, bound to the exact request snapshot and packed companion. The row remains `Unmapped`; it asserts no source-to-RTL lineage. The packed publication now includes the map artifact and the Studio loader accepts it as candidate structural data.

## Production-boundary verification

SDK `11.0.101`; target build was run with `-m:1 -nr:false --no-restore` and explicit `HardwareBridgeRoot` and `StudioRoot` properties because this smoke project consumes their built assemblies.

The Core `CircuitWeave.PackedInterop` Release build exited `0` (978 warnings, 0 errors); its runner exited `0`. It exercised one canonical packed v3 descriptor through the HardwareBridge production request writer, Core production reader/producer, and Studio request reader. It also checked the published design index and map pins, 50 independently compiled Pair.Step source/HWIR vectors, reset/return/arity refusals, CWHLS1017/2010/2018, and preservation of the prior publication/session/result on CWHLS2010.

The real request SHA-256 is `a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb`; packed v3 companion is 897 bytes / `623cafa1bfbbf665d391595bd206bfe1c1d3bddb712e3b3beb5fd743ca02829e`; request snapshot SHA-256 is `27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05`. The published location map is 802 bytes / `8bc86f4b1a837e0091cfbd281c3527c1c35975562a8138af6cf7aa84c0633fb1`, schema `circuitweave.csharp-hls-rtl-location-map/v1`, one root, status `Unmapped`, and exact snapshot/companion pins. The Studio project manifest is 3,830 bytes / `961d89a8a4580013524b4d1113aebad5ebd86fcdb2ffc9c3e70e923fe028188f`.

UIv2 smoke rebuilt in Release (20 existing nullable warnings, 0 errors). `--traceability-publication` exited `0` with 2,125 checks and loaded the real publication; output reports zero RTL candidate endpoint rows. A disposable manifest mutation removed the location-map reference. `--expect-traceability-refusal` exited `0` after asserting the exact missing-map refusal. This verifies reader strictness without changing the source publication.

The raw UIv2 checks remain managed test-only evidence: native GUI/UIA and accepted stateful HLS publication are `NotRun`. The publication remains `CandidateOnly` / `Blocked`; RTL is `NotRun`, Source→RTL is `Unmapped`, and no hardware admission is claimed.

## Retained run artifacts

Current build, run, publication, and UIv2 evidence was moved from the process temporary directory to:

`C:\Users\Yuriy\Desktop\HybridCPU Compilers\HWEnv\TempEnv\HardwareBridge\20261216\cross-project-v3\`

- Core build log: 794,301 bytes, SHA-256 `e3ca6efccdc81b14d5bb7dc4f4e9daae60970cc115130ef1d04c651151f8f2d4`.
- Core runner log: 1,923 bytes, SHA-256 `f52614e542c67ff6d30d623f913080989c06b4dbab1e965eb54d4bbbbbe0e60cd`.
- UIv2 smoke build log: 20,377 bytes, SHA-256 `8d7ae0a4016be7030f8be63ae9518148fb687a2d3aa2fecefd16eb3e16a3e4cd`.
- Final UIv2 positive loader log: 878 bytes, SHA-256 `89aec394ac553db3fd087496a4b85281a6f91f72c3724d8dc52392ac3dc85ca4`.
- Final UIv2 missing-map refusal log: 635 bytes, SHA-256 `885614966cc8c049dae5bb0cd46644ed55819a10726f8456dcd0c621a64d08c2`.
- The Core run input, response, v1/v2/v3 fixtures, producer source inventory, and complete publication snapshot are retained under `core-packed-run/`; its per-file inventory is `core-packed-run/inventory.json`.

The HardwareBridge and Studio smoke projects were not changed for this fix. The only Studio source change in this recheck adds a test-only strict-refusal mode to `CircuitWeave.Studio.UIv2.Smoke`; WinUI was not inspected or built.

## Current local-ref correlation boundary

The retained bundle continues to establish its recorded archived run: request SHA-256 `a25d4e8e8dc313b2c2bc131130f02e9d99207d5cfc79ba669c879e07f26825eb`, companion SHA-256 `623cafa1bfbbf665d391595bd206bfe1c1d3bddb712e3b3beb5fd743ca02829e`, snapshot SHA-256 `27f55ae054c49e1b44ae953e7688d6ab657dda849c2ca125be367bf729615c05`, location-map SHA-256 `8bc86f4b1a837e0091cfbd281c3527c1c35975562a8138af6cf7aa84c0633fb1`, and map disposition `Unmapped`. Its runner log records assertions for `CWHLS1017/2010/2018` and preservation of prior publication/session/result on `CWHLS2010`; the Studio missing-map refusal has a retained log. The bundle does not record Core/HB/Studio commit IDs or the requested/effective mode tuple, so it cannot be correlated to the current local refs (Core `47318e63d10159f68a7377d743fc4738d4d1f330`, HB `94d09e7189dc17814e17c8512171325a4aee7f19`, Studio `c942e290ffbb4cf3874916c5e5f86a2cc5cdd490`). Current-ref production route status remains `NotRun`; do not promote this historical receipt to current tuple evidence.
