# CW-INT-01 R0 replay, 2026-12-16

Core HEAD 820f5cba7324725b97ed233616324e2275d9dec0, SDK 11.0.101. Other work was in progress in this checkout during the replay. This is a working-tree run.

`& .\eng\build.ps1 -ReceiptOut C:\Users\Yuriy\AppData\Local\Temp\cw-r0-final-3a547dec53f8487ead64ea5f2cb159dd` exited 0. Receipt `receipt.v1.json` is 6,244 bytes, SHA-256 `812ba5f06e051896aa1931f79d55ac9e024cc53e551fc8b13119a3513bc01daa`. The output is retained at the specified local temporary path.

Managed and conditional CLI passed. Native execution and Golden integrity were NotRun. Native downstream acceptance remains Blocked. The historical failure was not reproduced. Its original invocation and receipt are still required to establish its cause. No CLI behavior was changed.

## Final replay at f67478d

Core HEAD f67478d44491bcbbc650ab4ba320587339a09750, SDK 11.0.101. The same command with output C:\Users\Yuriy\AppData\Local\Temp\cw-r0-f674-17c722e1d9f7490fa818cff21417215c exited 0. receipt.v1.json is 6,250 bytes, SHA-256 909dfef5943988cbc1729964bc61c9745673add901c104217813c1c9ed49a836. Managed and CLI Passed, native NotRun, native downstream Blocked. Remote master remained 820f5cb at the check. Golden integrity remains NotRun.

## Subsequent attempt

A restricted-PATH replay exited 20 before managed commands with 'git HEAD unavailable'. The R0 runner requires Git to identify HEAD. This environment failure does not establish a CLI regression. Receipt at %TEMP%/cw-r0-rf6-b213a431061b4939bab12d29bf19c560. Retry with Git available for the runner's read-only revision query.

## Successful retry with Git available

At e19a92c582bb3f406f323e920b53cbeb375134b0, the original eng/build.ps1 command exited 0 with SDK 11.0.101. Output is %TEMP%/cw-r0-rf6-final-de62522b40714e3ba5758584a81fffc8. The 6,250-byte receipt.v1.json has SHA-256 72961b199e5f6144769372b11cd028221ee7c1d2538091b1669ef3cb56520270. Managed and CLI Passed, native NotRun, downstream Blocked. The earlier exit 20 was caused by the restricted PATH.

## Current replay after bounded memory and packed-oracle updates

Core reference e19a92c582bb3f406f323e920b53cbeb375134b0, SDK 11.0.101. The same eng/build.ps1 command exited 0 after adding the installed runtime Git cmd directory to the subprocess PATH. Managed and conditional CLI groups passed. The 6,250-byte receipt is at %TEMP%/cw-r0-current-e81c57611f4a4e678aadf48ca50e6e02/receipt.v1.json, SHA-256 ed368cef28b9694813a6ddc7c1ca742e1a301d06d6429016c65f22ebb4e1678f. Native execution and Golden integrity remain NotRun. The original historical CLI failure still cannot be attributed without its original invocation and receipt.

## Independently repeated current-head R0 · 2026-12-16

Core HEAD `e19a92c582bb3f406f323e920b53cbeb375134b0`, SDK `11.0.101`; exact `& .\eng\build.ps1 -ReceiptOut C:\Users\Yuriy\AppData\Local\Temp\cw-r0-continuation-20261216` exited `0`. The runner's pinned receipt reports SDK `11.0.101`, `mandatoryManaged=Passed`, `conditionalCli=Passed`, native/Golden `NotRun`, downstream `Blocked`. Retained `receipt.v1.json`: 6,250 bytes, SHA-256 `bf55d883851e8122decf1f62f0983a95ce83386de69acc955beac49a49fbeff9`; all 11 command logs and receipt.sha256 are retained in the same temp directory. The prior restricted-PATH exit 20 remains an environment failure, not a reproduced CLI regression. The original external-audit failure is still unattributable without its original invocation and receipt.