import importlib.util
import os
from pathlib import Path
import shutil
import tempfile
import unittest


SCRIPT = Path(__file__).resolve().parents[2] / "tools/linux/build-csharp-hls-route-cgroup-helper.py"
SPEC = importlib.util.spec_from_file_location("route_cgroup_helper_build", SCRIPT)
builder = importlib.util.module_from_spec(SPEC)
SPEC.loader.exec_module(builder)


class RouteCgroupHelperBuildTests(unittest.TestCase):
    def test_pinned_studio_source_rebuilds_to_the_locked_binary_twice(self):
        source_repository = os.environ.get("CWINT05_CGROUP_HELPER_SOURCE_REPO")
        if not source_repository:
            self.skipTest("set CWINT05_CGROUP_HELPER_SOURCE_REPO to the Studio checkout for the pinned Linux build test")
        with tempfile.TemporaryDirectory(prefix="cw-cgroup-helper-build-test-") as temporary:
            destination = Path(temporary) / "helper-bundle"
            published = builder.build_bundle(Path(source_repository), destination)
            lock, rows = builder.verify_bundle(destination, published["lockSha256"])
            self.assertEqual(lock["sourceCommit"], "d4e4684ad6bf6e153600c4cf00f9ed7a316b5388")
            self.assertEqual(lock["binarySha256"], "3951e8dda3a65d97661d93f6ce8bb1fc4b59ad63464525e7e203ea87a9182ece")
            self.assertEqual(lock["binaryBytes"], 822800)
            self.assertEqual(len(rows), 4)
            self.assertEqual(published["reproducibility"], "two-clean-builds-byte-identical")

    def test_external_lock_sha_mismatch_refuses(self):
        source_repository = os.environ.get("CWINT05_CGROUP_HELPER_SOURCE_REPO")
        if not source_repository:
            self.skipTest("set CWINT05_CGROUP_HELPER_SOURCE_REPO to the Studio checkout for the pinned Linux build test")
        with tempfile.TemporaryDirectory(prefix="cw-cgroup-helper-lock-negative-") as temporary:
            output = builder.build_bundle(Path(source_repository), Path(temporary) / "helper-bundle")
            with self.assertRaises(builder.Refused):
                builder.verify_bundle(Path(output["bundleDirectory"]), "0" * 64)

    def test_changed_bundled_source_refuses_even_when_lock_bytes_are_unchanged(self):
        source_repository = os.environ.get("CWINT05_CGROUP_HELPER_SOURCE_REPO")
        if not source_repository:
            self.skipTest("set CWINT05_CGROUP_HELPER_SOURCE_REPO to the Studio checkout for the pinned Linux build test")
        with tempfile.TemporaryDirectory(prefix="cw-cgroup-helper-source-negative-") as temporary:
            output = builder.build_bundle(Path(source_repository), Path(temporary) / "helper-bundle")
            source_bundle = Path(output["bundleDirectory"])
            mutated_bundle = Path(temporary) / "mutated-helper-bundle"
            shutil.copytree(source_bundle, mutated_bundle)
            source_path = mutated_bundle / "provenance/cw-cgroup-dir/source.c"
            source_path.write_bytes(source_path.read_bytes() + b"\n")
            with self.assertRaises(builder.Refused):
                builder.verify_bundle(mutated_bundle, output["lockSha256"])

    def test_missing_source_repository_refuses_without_publication(self):
        with tempfile.TemporaryDirectory(prefix="cw-cgroup-helper-missing-source-") as temporary:
            root = Path(temporary)
            empty_repo = root / "empty-repository"
            empty_repo.mkdir()
            destination = root / "must-not-publish"
            with self.assertRaises(builder.Refused):
                builder.build_bundle(empty_repo, destination)
            self.assertFalse(destination.exists())


if __name__ == "__main__":
    unittest.main()
