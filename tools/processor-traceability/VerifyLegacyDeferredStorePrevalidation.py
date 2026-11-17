import argparse
import hashlib
import json
import os
import pathlib
import subprocess
import tempfile


def sha(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()


def run(cmd, env):
    return subprocess.run(cmd, text=True, capture_output=True, env=env)


def main():
    p = argparse.ArgumentParser()
    p.add_argument("--candidate", required=True, type=pathlib.Path)
    p.add_argument("--iverilog", required=True, type=pathlib.Path)
    p.add_argument("--vvp", required=True, type=pathlib.Path)
    p.add_argument("--receipt", required=True, type=pathlib.Path)
    a = p.parse_args()
    c = a.candidate.resolve()
    vectors_path = c / "legacy-deferred-store-prevalidation.vectors.json"
    rtl_path = c / "legacy-deferred-store-prevalidation.sv"
    tb_path = c / "legacy-deferred-store-prevalidation.tb.sv"
    rows = json.loads(vectors_path.read_text(encoding="utf-8"))
    assert len(rows) == 650, len(rows)
    for row in rows:
        applicable = row["effect"] == 1 and row["selected"] == 0
        normalized = 8 if row["size"] == 0 else row["size"]
        carrier = row["lane"] < 8 and row["occupied"] == row["deferred"] == row["memop"] == 1 and row["load"] == 0
        payload = row["size"] in (0, 1, 2, 4, 8) and row["len"] >= normalized and row["addr"] <= row["len"] - normalized
        expected = (applicable and carrier and payload, applicable and not (carrier and payload), row["effect"] == 1 and row["selected"] == 1)
        actual = (row["pass"], row["reject"], row["outScope"])
        if actual != expected:
            raise AssertionError({"vector": row, "expected": expected})
    env = os.environ.copy()
    env["PATH"] = str(a.iverilog.resolve().parent) + os.pathsep + str(a.vvp.resolve().parent) + os.pathsep + str(a.iverilog.resolve().parent.parent / "lib") + os.pathsep + env.get("PATH", "")
    with tempfile.TemporaryDirectory(prefix="cw-legacy-store-rtl-") as td:
        exe = pathlib.Path(td) / "sim.vvp"
        build = run([str(a.iverilog), "-g2012", "-s", "tb", "-o", str(exe), str(rtl_path), str(tb_path)], env)
        if build.returncode:
            raise RuntimeError("iverilog failed: " + build.stdout + build.stderr)
        sim = run([str(a.vvp), str(exe)], env)
        if sim.returncode or "PASS legacy deferred store prevalidation vectors=650" not in sim.stdout:
            raise RuntimeError("original RTL failed: " + sim.stdout + sim.stderr)
        rtl = rtl_path.read_text(encoding="utf-8-sig")
        mutant_text = rtl.replace("assign prevalidation_pass = _GEN_2;", "assign prevalidation_pass = ~_GEN_2;")
        if mutant_text == rtl:
            raise AssertionError("mutation point absent")
        mutant = pathlib.Path(td) / "mutant.sv"
        mutant.write_text(mutant_text, encoding="utf-8")
        mutant_exe = pathlib.Path(td) / "mutant.vvp"
        mutant_build = run([str(a.iverilog), "-g2012", "-s", "tb", "-o", str(mutant_exe), str(mutant), str(tb_path)], env)
        if mutant_build.returncode:
            raise RuntimeError("mutant iverilog failed: " + mutant_build.stdout + mutant_build.stderr)
        mutant_sim = run([str(a.vvp), str(mutant_exe)], env)
        if mutant_sim.returncode == 0:
            raise AssertionError("RTL mutation escaped the testbench")
    prov = json.loads((c / "candidate-provenance.json").read_text(encoding="utf-8"))
    receipt = {
        "schema": "circuitweave.legacy-deferred-store-independent-check/v1",
        "status": "PASS_SOURCE_HASHES_TRUTH_TABLE_RTL_AND_MUTANT",
        "candidateStatus": prov["status"],
        "goldenCommit": prov["goldenCommit"],
        "vectorCount": len(rows),
        "independentTruthTable": "PASS",
        "icarus": "PASS 650 vectors",
        "mutant": "CAUGHT inverted prevalidation_pass",
        "artifacts": {name: sha(c / name) for name in ("candidate-provenance.json", "legacy-deferred-store-prevalidation.hwir.json", "legacy-deferred-store-prevalidation.mlir", "legacy-deferred-store-prevalidation.sv", "legacy-deferred-store-prevalidation.vectors.json", "legacy-deferred-store-prevalidation.tb.sv", "source-active-retire.cs", "source-golden-retire.cs", "source-active-memory.cs", "source-golden-memory.cs")},
        "source": prov["source"],
        "limitations": prov["limits"],
    }
    a.receipt.parent.mkdir(parents=True, exist_ok=True)
    a.receipt.write_text(json.dumps(receipt, indent=2) + "\n", encoding="utf-8")
    print("PASS_LEGACY_DEFERRED_STORE_PREVALIDATION_INDEPENDENT_ORACLE vectors=650 mutant=caught")


if __name__ == "__main__":
    main()
