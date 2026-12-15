# CW-INT-01 R0 replay, 2026-12-16

Core HEAD 820f5cba7324725b97ed233616324e2275d9dec0, SDK 11.0.101. Other work was in progress in this checkout during the replay. This is a working-tree run.

`& .\eng\build.ps1 -ReceiptOut C:\Users\Yuriy\AppData\Local\Temp\cw-r0-final-3a547dec53f8487ead64ea5f2cb159dd` exited 0. Receipt `receipt.v1.json` is 6,244 bytes, SHA-256 `812ba5f06e051896aa1931f79d55ac9e024cc53e551fc8b13119a3513bc01daa`. The output is retained at the specified local temporary path.

Managed and conditional CLI passed. Native execution and Golden integrity were NotRun. Native downstream acceptance remains Blocked. The historical failure was not reproduced. Its original invocation and receipt are still required to establish its cause. No CLI behavior was changed.

## Final replay at f67478d

Core HEAD f67478d44491bcbbc650ab4ba320587339a09750, SDK 11.0.101. The same command with output C:\Users\Yuriy\AppData\Local\Temp\cw-r0-f674-17c722e1d9f7490fa818cff21417215c exited 0. receipt.v1.json is 6,250 bytes, SHA-256 909dfef5943988cbc1729964bc61c9745673add901c104217813c1c9ed49a836. Managed and CLI Passed, native NotRun, native downstream Blocked. Remote master remained 820f5cb at the check. Golden integrity remains NotRun.
