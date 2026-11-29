# Core C# HLS capture runtime bundle

`capture-project` needs a pinned .NET SDK/MSBuild tree and the exact framework reference pack. The self-contained producer bundle does not include these inputs. Build a separate capture runtime package from a Linux x64 .NET installation containing SDK `11.0.100` and both supported reference packs:

```text
python tools/linux/publish-csharp-hls-capture-runtime.py --dotnet-root <absolute-dotnet-root> --bundle-dir <absolute-new-directory>
```

The package contains:

```text
<bundle>/dotnet/                            # complete SDK, MSBuild, muxer and reference packs
<bundle>/csharp-hls-capture-runtime-lock.json
```

The `circuitweave.csharp-hls-capture-runtime-lock/v2` lock binds the SDK version, supported TFM/reference-pack pairs, every regular file's relative path, byte length, SHA-256 and executable bit. The publisher resolves only internal file symlinks into regular-file copies, rejects directory or escaping links, and preserves zero-length SDK files as pinned entries. It refuses unexpected SDK/reference-pack versions, oversized closures, and output paths that overlap the Core checkout or input SDK root. Current bounds are 20,000 files, 512 MiB per file and 4 GiB aggregate.
The exact JSON contract is [csharp-hls-capture-runtime-lock.v2.schema.json](../schemas/csharp-hls-capture-runtime-lock.v2.schema.json); v1 remains strict about non-empty files and cannot represent all official SDK files.

Studio must validate the lock's external SHA-256 and every listed file before staging the `dotnet/` directory, then pass its absolute staged root to Core:

```text
/runtime/capture/dotnet/CircuitWeave.Cli csharp-hls capture-project --project <project.csproj> --tfm <net10.0|net11.0> --configuration <Debug|Release> --reference-pack <matching-pack-under-dotnet-root> --output <new-capture.json> --dotnet-root /runtime/capture/dotnet
```

Core requires the chosen reference-pack path to match the selected TFM and version under this same root. It invokes only the already allowlisted SDK evaluation targets; capture still reports `ProjectEvaluated`, which does not prove generator execution or HLS admission. The capture runtime lock proves input-byte identity only. It does not claim the SDK process is isolated; the Studio host remains responsible for the execution boundary and bounded receipt.

For local development, omitting `--dotnet-root` retains the current Core CLI runtime-root behavior. Studio production calls should always supply the separately locked capture runtime root. The producer bundle and capture runtime have distinct locks and identities because they serve different purposes and have different closure sizes.
