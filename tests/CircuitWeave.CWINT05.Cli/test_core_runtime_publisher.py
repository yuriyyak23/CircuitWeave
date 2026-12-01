import hashlib
import importlib.util
import json
from pathlib import Path
import shutil
import subprocess
import tempfile
import unittest
from unittest import mock


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/publish-csharp-hls-runtime.py"
SPEC = importlib.util.spec_from_file_location("core_runtime_v3_publisher", SCRIPT)
publisher = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(publisher)


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


class CoreRuntimePublisherV3Tests(unittest.TestCase):
    def test_locked_publish_preflights_all_cli_project_restore_locks(self):
        repo = SCRIPT.parents[2]
        project = repo / "src/CircuitWeave.Cli/CircuitWeave.Cli.csproj"
        inventory = publisher.locked_project_closure(repo, "dotnet", project)
        self.assertEqual(len(inventory), 19)
        self.assertIn((project, project.parent / "packages.lock.json",
                       sha((project.parent / "packages.lock.json").read_bytes())), inventory)
        for _, lock_path, lock_sha in inventory:
            self.assertTrue(lock_path.is_file())
            self.assertEqual(sha(lock_path.read_bytes()), lock_sha)

        command = publisher.locked_publish_command("dotnet", project, "Release", Path("/tmp/runtime"))
        self.assertIn("/p:RestorePackagesWithLockFile=true", command)
        self.assertIn("/p:RestoreLockedMode=true", command)

    def test_locked_publish_refuses_a_missing_project_lock_before_msbuild(self):
        with tempfile.TemporaryDirectory() as temporary:
            repo = Path(temporary)
            project = repo / "src/Probe/Probe.csproj"
            project.parent.mkdir(parents=True)
            project.write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework>'
                '</PropertyGroup></Project>', encoding="utf-8")
            with mock.patch.object(publisher.subprocess, "run") as run:
                with self.assertRaisesRegex(RuntimeError, "restore lock is missing"):
                    publisher.locked_project_closure(repo, "dotnet", project)
                run.assert_not_called()

    @unittest.skipUnless(shutil.which("dotnet"), "pinned .NET SDK is required for NuGet locked-mode refusal")
    def test_locked_restore_refuses_a_stale_package_request(self):
        repo = SCRIPT.parents[2]
        with tempfile.TemporaryDirectory(prefix="cw-stale-nuget-lock-") as temporary:
            project = Path(temporary) / "Probe.csproj"
            project.write_text(
                '<Project Sdk="Microsoft.NET.Sdk"><PropertyGroup><TargetFramework>net11.0</TargetFramework>'
                '</PropertyGroup><ItemGroup><PackageReference Include="Microsoft.CodeAnalysis" '
                'Version="5.12.0" /></ItemGroup></Project>', encoding="utf-8")
            dotnet = shutil.which("dotnet")
            self.assertIsNotNone(dotnet)
            initial = subprocess.run(
                [dotnet, "restore", str(project), "--runtime", "linux-x64", "--use-lock-file",
                 "-p:RestorePackagesWithLockFile=true", "--ignore-failed-sources"],
                cwd=repo, capture_output=True, text=True, check=False)
            self.assertEqual(initial.returncode, 0, initial.stdout + initial.stderr)
            project.write_text(project.read_text(encoding="utf-8").replace(
                'Version="5.12.0"', 'Version="5.11.0"'), encoding="utf-8")
            stale = subprocess.run(
                [dotnet, "restore", str(project), "--runtime", "linux-x64", "--locked-mode",
                 "-p:RestorePackagesWithLockFile=true", "--ignore-failed-sources"],
                cwd=repo, capture_output=True, text=True, check=False)
            self.assertNotEqual(stale.returncode, 0, stale.stdout + stale.stderr)
            self.assertIn("NU1004", stale.stdout + stale.stderr)

    def test_v4_producer_image_digest_matches_canonical_route_identity(self):
        files = [
            {"path": "z.dll", "bytes": 4, "sha256": "b" * 64},
            {"path": "CircuitWeave.Cli", "bytes": 3, "sha256": "a" * 64},
        ]
        inventory = "CircuitWeave.Cli\t3\t" + "a" * 64 + "\nz.dll\t4\t" + "b" * 64
        payload = "circuitweave-csharp-hls-producer-image/v1\n" + "C" * 64 + "\n" + inventory + "\n"
        expected = sha(payload.encode("utf-8"))
        self.assertEqual(publisher.producer_image_sha256(files, "c" * 64), expected)
        with self.assertRaisesRegex(RuntimeError, "apphost"):
            publisher.producer_image_sha256(files[:1], "c" * 64)
        with self.assertRaisesRegex(RuntimeError, "source snapshot SHA"):
            publisher.producer_image_sha256(files, "C" * 64)
        schema = json.loads((SCRIPT.parents[2] / "schemas/csharp-hls-runtime-lock.v4.schema.json").read_bytes())
        self.assertIn("producerImageSha256", schema["required"])
        self.assertEqual(schema["properties"]["producerImageSha256"]["$ref"], "#/$defs/sha256")

    def make_capture_bundle(self, parent: Path):
        bundle = parent / "capture"
        sdk = bundle / "dotnet/sdk/11.0.100"
        sdk.mkdir(parents=True)
        (bundle / "dotnet/dotnet").write_bytes(b"dotnet-host")
        (sdk / "MSBuild.dll").write_bytes(b"sdk-msbuild")
        rows = []
        for path in sorted(p for p in (bundle / "dotnet").rglob("*") if p.is_file()):
            relative = path.relative_to(bundle / "dotnet").as_posix()
            data = path.read_bytes()
            rows.append({"path": relative, "bytes": len(data), "sha256": sha(data),
                         "executable": bool(path.stat().st_mode & 0o111)})
        sdk_tree_sha = publisher.sdk_tree_identity(sdk)[0]
        capture_tree_sha = sha(json.dumps(rows, separators=(",", ":")).encode())
        manifest_bytes = publisher.SDK_MANIFEST.read_bytes()
        manifest = json.loads(manifest_bytes)
        receipt = {
            "schema": "circuitweave.csharp-hls-capture-runtime-acquisition/v2",
            "manifestSha256": sha(manifest_bytes), "treeSha256": capture_tree_sha,
            "fileCount": len(rows), "totalBytes": sum(row["bytes"] for row in rows),
            "archives": [{"fileName": row["fileName"], "sha512": row["sha512"],
                          "memberCount": 1, "expandedBytes": 1} for row in manifest["archives"]],
        }
        receipt_bytes = json.dumps(receipt, separators=(",", ":")).encode()
        (bundle / publisher.CAPTURE_RECEIPT_NAME).write_bytes(receipt_bytes)
        lock = {
            "schema": "circuitweave.csharp-hls-capture-runtime-lock/v3",
            "runtime": "dotnet-sdk-msbuild-reference-packs", "rid": "linux-x64",
            "sdkVersion": "11.0.100",
            "referencePacks": [
                {"targetFramework": "net10.0", "version": "10.0.15",
                 "path": "packs/Microsoft.NETCore.App.Ref/10.0.15/ref/net10.0"},
                {"targetFramework": "net11.0", "version": "11.0.0",
                 "path": "packs/Microsoft.NETCore.App.Ref/11.0.0/ref/net11.0"},
            ],
            "acquisition": {
                "schema": receipt["schema"], "receiptFile": publisher.CAPTURE_RECEIPT_NAME,
                "receiptSha256": sha(receipt_bytes), "manifestSha256": receipt["manifestSha256"],
                "treeSha256": capture_tree_sha, "fileCount": len(rows), "totalBytes": receipt["totalBytes"],
            },
            "fileCount": len(rows), "totalBytes": receipt["totalBytes"], "files": rows,
        }
        lock_bytes = json.dumps(lock, separators=(",", ":")).encode()
        (bundle / publisher.CAPTURE_LOCK_NAME).write_bytes(lock_bytes)
        return bundle, sdk, lock, receipt

    def test_v3_build_toolchain_links_capture_lock_receipt_manifest_and_sdk_tree(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            repo = parent / "repo"
            repo.mkdir()
            (repo / "global.json").write_text(json.dumps({"sdk": {"version": "11.0.100"}}), encoding="utf-8")
            bundle, sdk, lock, receipt = self.make_capture_bundle(parent)
            dotnet = bundle / "dotnet/dotnet"
            with mock.patch.object(publisher.subprocess, "run",
                                   return_value=subprocess.CompletedProcess([], 0, "11.0.100\n", "")):
                toolchain = publisher.build_toolchain(
                    repo, str(dotnet), bundle, sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()))

            self.assertEqual(toolchain["schema"], "circuitweave.csharp-hls-build-toolchain/v2")
            self.assertEqual(toolchain["sdkTreeSha256"], publisher.sdk_tree_identity(sdk)[0])
            self.assertEqual(toolchain["captureAcquisition"], {
                "lockSha256": sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()),
                "receiptSha256": sha((bundle / publisher.CAPTURE_RECEIPT_NAME).read_bytes()),
                "manifestSha256": receipt["manifestSha256"], "treeSha256": lock["acquisition"]["treeSha256"],
                "fileCount": lock["fileCount"], "totalBytes": lock["totalBytes"],
            })

    def test_v3_refuses_changed_receipt_and_sdk_bytes(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            bundle, sdk, _, _ = self.make_capture_bundle(parent)
            receipt_path = bundle / publisher.CAPTURE_RECEIPT_NAME
            receipt_path.write_bytes(receipt_path.read_bytes() + b" ")
            with self.assertRaisesRegex(RuntimeError, "receipt SHA"):
                publisher._read_capture_binding(bundle, sdk,
                    sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()))

        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            bundle, sdk, _, _ = self.make_capture_bundle(parent)
            (sdk / "MSBuild.dll").write_bytes(b"changed-sdk")
            with self.assertRaisesRegex(RuntimeError, "file SHA"):
                publisher._read_capture_binding(bundle, sdk,
                    sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()))

    def test_v3_refuses_capture_lock_tree_digest_mismatch(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            bundle, sdk, lock, _ = self.make_capture_bundle(parent)
            lock["acquisition"]["treeSha256"] = "0" * 64
            (bundle / publisher.CAPTURE_LOCK_NAME).write_text(json.dumps(lock), encoding="utf-8")
            with self.assertRaisesRegex(RuntimeError, "receipt tree SHA"):
                publisher._read_capture_binding(bundle, sdk,
                    sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()))

    def test_v3_refuses_stale_external_capture_lock_pin(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            bundle, sdk, _, _ = self.make_capture_bundle(parent)
            lock_path = bundle / publisher.CAPTURE_LOCK_NAME
            expected = sha(lock_path.read_bytes())
            lock_path.write_bytes(lock_path.read_bytes() + b" ")
            with self.assertRaisesRegex(RuntimeError, "lock SHA differs from the external pin"):
                publisher._read_capture_binding(bundle, sdk, expected)

    def test_v3_refuses_selected_sdk_different_from_capture_bundle(self):
        with tempfile.TemporaryDirectory() as temporary:
            parent = Path(temporary)
            bundle, _, _, _ = self.make_capture_bundle(parent)
            selected = parent / "selected-sdk"
            selected.mkdir()
            (selected / "MSBuild.dll").write_bytes(b"not-the-captured-sdk")
            with self.assertRaisesRegex(RuntimeError, "selected Core build SDK differs"):
                publisher._read_capture_binding(bundle, selected,
                    sha((bundle / publisher.CAPTURE_LOCK_NAME).read_bytes()))


if __name__ == "__main__":
    unittest.main()
