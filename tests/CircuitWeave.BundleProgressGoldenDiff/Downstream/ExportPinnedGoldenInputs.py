import hashlib
import json
import pathlib
import subprocess
import sys

commit, git_dir, output = sys.argv[1:4]
expected = "6946ccab9d888f7dae0a4d8e18480f436138acd9"
if commit != expected:
    raise SystemExit(f"refusing unexpected Golden commit: {commit}")
kind = subprocess.check_output(["git", f"--git-dir={git_dir}", "cat-file", "-t", commit], text=True).strip()
if kind != "commit":
    raise SystemExit(f"Golden object is not a commit: {kind}")
files = {
    "StageFlow.cs": "HybridCPU_ISE/CloseToHSL/Core/Pipeline/ExecutionFlow/StageFlow/CPU_Core.PipelineExecution.StageFlow.cs",
    "DecodedBundleDescriptor.cs": "HybridCPU_ISE/CloseToHSL/Core/Decoder/DecodedBundleDescriptor.cs",
    "StateData.cs": "HybridCPU_ISE/CloseToHSL/Core/Architecture/State/Architectural/CPU_Core.StateData.cs",
}
root = pathlib.Path(output)
root.mkdir(parents=True, exist_ok=False)
rows = []
for name, repo_path in files.items():
    data = subprocess.check_output(["git", f"--git-dir={git_dir}", "show", f"{commit}:{repo_path}"])
    path = root / name
    path.write_bytes(data)
    rows.append({"path": repo_path, "capturedFile": name, "bytes": len(data), "sha256": hashlib.sha256(data).hexdigest()})
(root / "manifest.json").write_text(json.dumps({"schema": "circuitweave.pinned-golden-source-capture/v1", "commit": commit, "gitObjectType": kind, "files": rows}, indent=2) + "\n", encoding="utf-8")
print(json.dumps({"commit": commit, "files": rows}, separators=(",", ":")))
