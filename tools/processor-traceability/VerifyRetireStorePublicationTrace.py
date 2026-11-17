import argparse
import hashlib
import json
import pathlib
import subprocess

EXPECTED_ACTIVE = '1bfe41a49cf11c80fa6c6aee87accb54b78b331f'
EXPECTED_GOLDEN = '6946ccab9d888f7dae0a4d8e18480f436138acd9'


def sha(data: bytes) -> str:
    return hashlib.sha256(data).hexdigest()


def git_blob(git_dir: pathlib.Path, commit: str, relative: str) -> tuple[str, bytes]:
    spec = f'{commit}:{relative}'
    blob = subprocess.run(['git', f'--git-dir={git_dir}', 'rev-parse', spec],
                          check=True, capture_output=True, text=True).stdout.strip()
    data = subprocess.run(['git', f'--git-dir={git_dir}', 'cat-file', 'blob', blob],
                          check=True, capture_output=True).stdout
    return blob, data


def require(ok: bool, message: str) -> None:
    if not ok:
        raise ValueError(message)


def main() -> None:
    ap = argparse.ArgumentParser()
    ap.add_argument('--artifact-root', required=True, type=pathlib.Path)
    ap.add_argument('--model-root', required=True, type=pathlib.Path)
    ap.add_argument('--golden-git-dir', required=True, type=pathlib.Path)
    ap.add_argument('--bridge-probe', required=True, type=pathlib.Path)
    args = ap.parse_args()
    root = args.artifact_root.resolve()
    receipt = json.loads((root / 'comparison.json').read_text(encoding='utf-8-sig'))
    require(receipt.get('status') == 'ACTIVE_GOLDEN_SELECTED_TESTS_AND_OBSERVATIONS_MATCH', 'runtime status mismatch')
    require(receipt.get('activeModelCommit') == EXPECTED_ACTIVE and receipt.get('activeModelGitHead') == EXPECTED_ACTIVE,
            'active model commit/head mismatch')
    require(receipt.get('goldenCommit') == EXPECTED_GOLDEN, 'pinned Golden mismatch')
    require(receipt.get('scalarStorePublicationProbeIncluded') is True, 'store probe not included')
    require(receipt.get('scalarStorePublicationProbeSourceSha256') == sha(args.bridge_probe.read_bytes()),
            'Bridge probe source hash mismatch')

    active_path = root / 'active-trace.jsonl'
    golden_path = root / 'golden-trace.jsonl'
    active_bytes = active_path.read_bytes()
    golden_bytes = golden_path.read_bytes()
    require(active_bytes == golden_bytes, 'active and Golden raw trace bytes differ')
    require(receipt.get('activeTraceSha256') == sha(active_bytes), 'active trace SHA mismatch')
    require(receipt.get('goldenTraceSha256') == sha(golden_bytes), 'Golden trace SHA mismatch')
    active = [json.loads(row) for row in active_bytes.decode('utf-8').splitlines() if row]
    golden = [json.loads(row) for row in golden_bytes.decode('utf-8').splitlines() if row]
    require(active == golden and len(active) == 15 and receipt.get('scenarioCount') == 15,
            '15-row active/Golden observation equality failed')
    by_name = {row['scenario']: row for row in active}
    require(len(by_name) == 15, 'duplicate or missing scenario rows')

    success = by_name['legacy-deferred-store-success']
    require(success == {
        'scenario': 'legacy-deferred-store-success', 'address': 0x1A00, 'accessSize': 4,
        'data': 0x11223344, 'before': 'AAAAAAAAAAAAAAAA', 'after': '44332211AAAAAAAA',
        'retired': 1, 'scalarRetired': 1, 'exception': None
    }, 'successful four-byte deferred Store oracle mismatch')
    rejected = by_name['legacy-deferred-store-prevalidation-reject']
    require(rejected == {
        'scenario': 'legacy-deferred-store-prevalidation-reject', 'address': 0xFFFFFFFFFFFFFFFC,
        'accessSize': 4, 'before': '5A5A5A5A5A5A5A5A', 'after': '5A5A5A5A5A5A5A5A',
        'retired': 0, 'exception': 'InvalidOperationException'
    }, 'out-of-range prevalidation reject oracle mismatch')
    older_fault = by_name['lane7-fault-before-lane4-store']
    require(older_fault.get('address') == 0xDEADBEEF and older_fault.get('isWrite') is True and
            older_fault.get('storeValue') == 0 and older_fault.get('retired') == 0,
            'older-fault store-suppression oracle mismatch')

    suites = receipt['suiteCounts']
    for side in ('active', 'golden'):
        require(sum(entry['passed'] for entry in suites[side].values()) == 18 and
                all(entry['failed'] == 0 and entry['total'] == entry['passed'] for entry in suites[side].values()),
                f'{side} test-count mismatch')
        store_suite = suites[side].get('RetireStorePublicationTrace')
        require(store_suite and store_suite['passed'] == 1 and store_suite['failed'] == 0,
                f'{side} store-probe suite missing/failing')
        trx = root / f'{side}-RetireStorePublicationTrace.trx'
        log = root / f'{side}-RetireStorePublicationTrace.log'
        require(sha(trx.read_bytes()) == store_suite['trxSha256'] and
                sha(log.read_bytes()) == store_suite['logSha256'], f'{side} store-probe test receipt digest mismatch')

    raw_manifest_path = root / 'golden-raw-blob-materialization.json'
    raw_manifest_bytes = raw_manifest_path.read_bytes()
    require(sha(raw_manifest_bytes) == receipt['pinnedGoldenMaterialization']['manifestSha256'],
            'raw Golden materialization manifest digest mismatch')
    raw_manifest = json.loads(raw_manifest_bytes.decode('utf-8-sig'))
    require(raw_manifest.get('schema') == 'circuitweave.pinned-git-raw-blob-materialization/v1' and
            raw_manifest.get('commit') == EXPECTED_GOLDEN and raw_manifest.get('fileCount') == 3091,
            'raw Golden materialization identity mismatch')

    pins = {pin['path']: pin for pin in receipt['sourcePins']}
    raw_by_path = {entry['path']: entry for entry in raw_manifest['files']}
    support_path = 'HybridCPU_ISE/CloseToHSL/Core/Pipeline/Core/CPU_Core.TestSupport.cs'
    retire_path = 'HybridCPU_ISE/CloseToHSL/Core/Pipeline/Retire/Evidence/CPU_Core.PipelineExecution.Retire.cs'
    active_commit = subprocess.run(['git', '-C', str(args.model_root), 'rev-parse', 'HEAD'],
                                   check=True, capture_output=True, text=True).stdout.strip()
    require(active_commit == EXPECTED_ACTIVE, 'model HEAD changed after selected run')
    verified_source_hashes = {}
    for relative in (support_path, retire_path):
        active_source = (args.model_root / pathlib.Path(relative)).read_bytes()
        active_hash = sha(active_source)
        if relative in pins:
            require(active_hash == pins[relative]['activeSha256'], f'active source hash mismatch: {relative}')
        golden_entry = raw_by_path[relative]
        blob, raw = git_blob(args.golden_git_dir, EXPECTED_GOLDEN, relative)
        require(blob == golden_entry['blob'] and sha(raw) == golden_entry['sha256'],
                f'raw Golden source identity mismatch: {relative}')
        verified_source_hashes[relative] = {'activeSha256': active_hash, 'goldenSha256': sha(raw), 'goldenGitBlob': blob}

    report = {
        'schema': 'circuitweave.processor-retire-store-independent-runtime-check/v1',
        'status': 'PASS_LEGACY_DEFERRED_STORE_ACTIVE_GOLDEN_TRACE_AND_RAW_GOLDEN_PROVENANCE',
        'comparisonSha256': sha((root / 'comparison.json').read_bytes()),
        'activeTraceSha256': sha(active_bytes), 'goldenTraceSha256': sha(golden_bytes),
        'traceRows': 15, 'selectedTestsPerSide': 18,
        'goldenCommit': EXPECTED_GOLDEN, 'rawGoldenBlobCount': raw_manifest['fileCount'],
        'verifiedGoldenSourcePaths': [support_path, retire_path],
        'verifiedSourceHashes': verified_source_hashes,
        'verifiedScenarios': ['legacy-deferred-store-success', 'legacy-deferred-store-prevalidation-reject',
                              'lane7-fault-before-lane4-store'],
        'scope': 'Legacy TESTING deferred-store seam with no SelectedStoreLayout; success is a bounded byte-write software observation, invalid virtual/memory range is rejected at prevalidation with no retire. Does not test canonical selected-store translation/layout revalidation, typed attempt identity, prepared backing, RAM clock/ports/latency/reset/collisions, or RTL equivalence.'
    }
    out = root / 'independent-store-runtime-check.json'
    out.write_text(json.dumps(report, ensure_ascii=False, indent=2) + '\n', encoding='utf-8')
    print(json.dumps({'status': report['status'], 'traceRows': 15,
                      'selectedTestsPerSide': 18, 'receipt': str(out), 'receiptSha256': sha(out.read_bytes())}))


if __name__ == '__main__':
    main()
