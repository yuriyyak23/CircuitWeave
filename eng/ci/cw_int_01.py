#!/usr/bin/env python3
"""CW-INT-01 R0 build receipt. CI observer only; never an RTL or EDA executor."""
import argparse
import hashlib
import json
import os
from pathlib import Path
import re
import subprocess
import sys

SCHEMA = 'circuitweave.ci.r0-receipt/v1'
NATIVE = ('CIRCT', 'Verilator/cocotb', 'Yosys/SBY', 'FPGA target', 'ASIC physical signoff')
MANDATORY = ('net11-scaffold.yml', 'cw-int-01-baseline.yml')
SMOKE = 'tests/CircuitWeave.Architecture.Smoke/CircuitWeave.Architecture.Smoke.csproj'


def digest(data):
    return hashlib.sha256(data).hexdigest()


def under(path, parent):
    path, parent = path.resolve(), parent.resolve()
    return path == parent or parent in path.parents


def ensure_workspace(root, golden, output):
    if not root.is_dir() or root.is_symlink():
        raise ValueError('invalid or symlinked Core root')
    if output.is_symlink() or under(output, root) or (golden and under(output, golden)):
        raise ValueError('report output must be outside source worktrees and not a symlink')
    if golden:
        if not golden.is_dir() or golden.is_symlink() or under(golden, root) or under(root, golden):
            raise ValueError('Golden root must be a separate non-symlink directory')


def source_snapshot(golden):
    if golden is None:
        return {'status': 'NotRun', 'reason': 'Golden checkout not provided; no source-integrity claim'}
    files, sources = [], []
    for base, dirs, names in os.walk(golden, followlinks=False):
        dirs[:] = sorted(d for d in dirs if d != '.git')
        for d in dirs:
            if (Path(base) / d).is_symlink():
                raise ValueError('Golden source directory symlink refused')
        for name in sorted(names):
            path = Path(base) / name
            if path.is_symlink():
                raise ValueError('Golden file symlink refused')
            relative = path.relative_to(golden).as_posix()
            record = (relative, digest(path.read_bytes()))
            files.append(record)
            if path.suffix.lower() == '.cs':
                sources.append(record)
    if not sources:
        raise ValueError('Golden checkout contains no C# source files')
    canonical = lambda rows: json.dumps(rows, separators=(',', ':'), ensure_ascii=False).encode()
    return {'status': 'Observed', 'fileCount': len(sources),
            'treeSha256': digest(canonical(sources)), 'fileHashes': dict(sources),
            'worktreeFileCount': len(files), 'worktreeSha256': digest(canonical(files))}


def push_branches(content):
    """Extract only top-level on.push.branches; PR filters remain untouched."""
    lines = content.splitlines()
    on = next((i for i, s in enumerate(lines) if s == 'on:'), None)
    if on is None:
        raise ValueError('workflow missing on:')
    section = []
    for s in lines[on + 1:]:
        if s and not s.startswith((' ', '#')):
            break
        section.append(s)
    start = next((i for i, s in enumerate(section) if re.match(r'^  push:\s*$', s)), None)
    if start is None:
        return None
    block = []
    for s in section[start + 1:]:
        if re.match(r'^  [a-z_]+:', s):
            break
        block.append(s)
    match = re.search(r'^    branches:\s*\[([^]]+)\]', '\n'.join(block), re.M)
    if match:
        return [v.strip().strip("'\"") for v in match.group(1).split(',')]
    i = next((i for i, s in enumerate(block) if re.match(r'^    branches:\s*$', s)), None)
    if i is None:
        raise ValueError('push without explicit branch allowlist')
    return [m.group(1).strip("'\"") for s in block[i + 1:]
            if (m := re.match(r'^      -\s+(.+?)\s*$', s))]


def audit_workflows(root):
    found = sorted((root / '.github/workflows').glob('*.yml'))
    if not found:
        raise ValueError('missing workflows')
    rows = []
    for path in found:
        content = path.read_text(encoding='utf-8')
        branches = push_branches(content)
        if branches is not None and ('master' not in branches or 'main' in branches or
                                     any(x.startswith(('feat/', 'fix/')) for x in branches)):
            raise ValueError(f'{path.name}: push must include master, not main/feature-only: {branches}')
        # Structural job definitions only; runtime proof requires stepsExecuted > 0.
        for job in re.finditer(r'^  ([\w-]+):\s*\n(.*?)(?=^  [\w-]+:\s*\n|\Z)',
                               content.split('jobs:', 1)[-1] if '\njobs:' in content else '', re.M | re.S):
            block = job.group(2)
            if not re.search(r'^    (steps:|uses:)', block, re.M):
                raise ValueError(f'{path.name}/{job.group(1)}: job without steps or reusable workflow')
            if re.search(r'^    steps:\s*$', block, re.M) and not re.search(r'^      - ', block, re.M):
                raise ValueError(f'{path.name}/{job.group(1)}: empty steps')
        rows.append({'name': path.name, 'pushBranches': branches,
                     'sha256': digest(path.read_bytes())})
    if not set(MANDATORY).issubset({x['name'] for x in rows}):
        raise ValueError('mandatory R0 workflow missing')
    return rows


def validate_step_record(record):
    if record.get('status') == 'Passed' and (record.get('stepsExecuted', 0) < 1 or
        not record.get('commands') or any(x.get('exitCode') != 0 for x in record['commands'])):
        raise ValueError('false green: zero steps, missing commands or nonzero exit')
    if record.get('nativeStatus') == 'Passed' and not record.get('nativeExecutionReceipt'):
        raise ValueError('false green: skipped native tool presented as Passed')


def get_command(argv, cwd):
    try:
        proc = subprocess.run(argv, cwd=cwd, capture_output=True, timeout=600, check=False)
        return proc.returncode, proc.stdout + proc.stderr
    except FileNotFoundError as exc:
        return 127, str(exc).encode()
    except subprocess.TimeoutExpired as exc:
        return 124, (exc.stdout or b'') + (exc.stderr or b'') + b'\nTIMEOUT (600s)'


def execute(root, output, golden=None):
    ensure_workspace(root, golden, output)
    output.mkdir(parents=True, exist_ok=True)
    before = source_snapshot(golden)
    sdk_pin = json.loads((root / 'global.json').read_text())['sdk']['version']
    commit_rc, commit_data = get_command(['git', 'rev-parse', '--verify', 'HEAD'], root)
    report = {'schema': SCHEMA, 'scope': 'CW-INT-01/R0 managed build only',
              'root': str(root.resolve()), 'commit': commit_data.decode(errors='replace').strip() if commit_rc == 0 else None,
              'toolchain': {'sdkPin': sdk_pin, 'globalJsonSha256': digest((root / 'global.json').read_bytes()),
                            'python': sys.version.split()[0],
                            'packagesSha256': digest((root / 'Directory.Packages.props').read_bytes()) if (root / 'Directory.Packages.props').is_file() else None,
                            'cliProjectSha256': digest((root / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj').read_bytes()) if (root / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj').is_file() else None},
              'commands': [], 'goldenSource': {'before': before},
              'matrix': {'mandatoryManaged': 'NotRun', 'conditionalCli': 'NotRun',
                         'conditionalNative': 'NotRun', 'documentedNativeNoGo': 'Blocked'},
              'native': {n: {'status': 'NotRun', 'reason': 'No approved native executable/signoff invoked by R0'} for n in NATIVE},
              'trustLimit': 'CI exit 0 is not RTL acceptance, independent verification, target observation or physical signoff'}
    status = 'NotRun'

    def run(argv, group):
        nonlocal status
        rc, raw = get_command(argv, root)
        log = output / f'{len(report["commands"]):02d}.log'
        log.write_bytes(raw)
        cmd = {'argv': argv, 'group': group, 'exitCode': rc, 'log': log.name,
               'logSha256': digest(raw), 'logBytes': len(raw)}
        report['commands'].append(cmd)
        if rc != 0:
            status = 'Failed'
        return rc, raw

    try:
        if commit_rc != 0:
            status = 'Blocked'
            report['blocker'] = 'git HEAD unavailable'
        else:
            rc, raw = run(['dotnet', '--version'], 'sdk')
            observed = raw.decode(errors='replace').strip()
            report['toolchain']['sdkObserved'] = observed
            if rc == 127:
                status = 'NotRun'
                report['blocker'] = 'dotnet executable unavailable'
            elif rc != 0 or observed != sdk_pin:
                status = 'Blocked'
                report['blocker'] = f'SDK mismatch: expected {sdk_pin}, observed {observed}'
            else:
                info_rc, _ = run(['dotnet', '--info'], 'sdk')
                if info_rc != 0:
                    raise ValueError('dotnet --info failed; no managed qualification')
                checks = [['dotnet', 'restore', SMOKE],
                          ['dotnet', 'build', SMOKE, '--no-restore', '-c', 'Release'],
                          ['dotnet', 'run', '--project', SMOKE, '--no-build', '--no-restore', '-c', 'Release']]
                status = 'Passed'
                for argv in checks:
                    if run(argv, 'mandatoryManaged')[0] != 0:
                        break
                report['matrix']['mandatoryManaged'] = status
                if status == 'Passed':
                    cli = root / 'src/CircuitWeave.Cli/CircuitWeave.Cli.csproj'
                    import xml.etree.ElementTree as ET
                    external = []
                    for e in ET.parse(cli).iter('ProjectReference'):
                        ref = (cli.parent / e.attrib['Include'].replace('\\', '/')).resolve()
                        if not under(ref, root) or not ref.is_file():
                            external.append(str(ref))
                    if external:
                        report['matrix']['conditionalCli'] = 'Blocked'
                        report['cliBlocker'] = 'Unresolved external ProjectReference(s): ' + '; '.join(external)
                    else:
                        for argv in (['dotnet', 'restore', 'CircuitWeave.slnx'],
                                     ['dotnet', 'build', 'CircuitWeave.slnx', '--no-restore', '-c', 'Release'],
                                     ['dotnet', 'run', '--project', 'tests/CircuitWeave.P14.Cli/CircuitWeave.P14.Cli.csproj', '--no-build', '--no-restore', '-c', 'Release']):
                            if run(argv, 'conditionalCli')[0] != 0:
                                break
                        report['matrix']['conditionalCli'] = status
    except Exception as exc:
        status = 'Failed'
        report['blocker'] = f'R0 managed preflight/execution failure: {type(exc).__name__}: {exc}'
    finally:
        try:
            after = source_snapshot(golden)
        except (ValueError, OSError) as exc:
            after = {'status': 'Failed', 'reason': str(exc)}
            status = 'Failed'
        report['goldenSource']['after'] = after
        if golden and before != after:
            status = 'Failed'
            report['goldenSource']['status'] = 'Failed'
            report['goldenSource']['reason'] = 'Golden C# source bytes changed during R0'
        elif golden:
            report['goldenSource']['status'] = 'Passed'
        else:
            report['goldenSource']['status'] = 'NotRun'
        report['result'] = status
        report['downstream'] = 'Blocked: independent RTL acceptance, native signoff and full Processor CPU'
        receipt = output / 'receipt.v1.json'
        payload = (json.dumps(report, indent=2, sort_keys=True, ensure_ascii=False) + '\n').encode()
        receipt.write_bytes(payload)
        (output / 'receipt.v1.sha256').write_text(digest(payload) + '  receipt.v1.json\n')
    return 0 if status == 'Passed' else 20


def main():
    p = argparse.ArgumentParser()
    p.add_argument('action', choices=['audit', 'run', 'check-step'])
    p.add_argument('--root', type=Path, default=Path('.'))
    p.add_argument('--out', type=Path)
    p.add_argument('--golden-root', type=Path)
    p.add_argument('--step-json', type=Path)
    a = p.parse_args()
    try:
        if a.action == 'audit':
            rows = audit_workflows(a.root)
            print(json.dumps({'status': 'Passed', 'workflowCount': len(rows), 'workflows': rows}, indent=2))
            return 0
        if a.action == 'check-step':
            validate_step_record(json.loads(a.step_json.read_text()))
            print('CI step evidence validated (not native proof)')
            return 0
        if not a.out:
            raise ValueError('--out required for run')
        return execute(a.root.absolute(), a.out.absolute(), a.golden_root.absolute() if a.golden_root else None)
    except (ValueError, OSError, KeyError, json.JSONDecodeError) as exc:
        print(f'CW-INT-01 FAIL CLOSED: {exc}', file=sys.stderr)
        return 21


if __name__ == '__main__':
    sys.exit(main())
