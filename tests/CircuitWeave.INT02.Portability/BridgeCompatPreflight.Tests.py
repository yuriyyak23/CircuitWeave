#!/usr/bin/env python3
"""Execute only real Git + Bash preflight over throwaway repositories.

These are permission, pin, source-mutation and path tests, NOT an EDA, .NET,
HardwareBridge exporter or Golden verification simulation.
"""
import hashlib
import os
from pathlib import Path
import shutil
import subprocess
import sys
import tempfile

SCRIPT = (Path(__file__).resolve().parents[2] / 'eng/cw-int-02-bridge-compat.sh')
assert SCRIPT.exists(), SCRIPT
checks = 0
SDK_PIN = '11.0.100-rc.2.26504.105'  # isolated fixture only; real pin comes from reviewed call arguments

def command(*args, env=None):
    return subprocess.run(args, capture_output=True, text=True, env=env, check=False)

def git(root, *args):
    r = command('git', '-C', str(root), *args)
    if r.returncode:
        raise RuntimeError(f'git {args}: exit {r.returncode} {r.stderr}')
    return r.stdout.strip()

def check(ok, name):
    global checks
    if not ok:
        raise AssertionError(name)
    checks += 1
    print(f'PASS [{checks}] {name}')

def invocation(script, bridge, core_sha, bridge_sha, *flags):
    return command('bash', str(script), str(bridge), bridge_sha, core_sha, SDK_PIN, SDK_PIN, *flags)

def refused(result, code, name):
    check(result.returncode != 0 and code in result.stderr,
          f'{name}: expected nonzero/{code}, got {result.returncode} {result.stderr!r} stdout={result.stdout!r}')

with tempfile.TemporaryDirectory(prefix='cw-int02-portable-') as work:
    home = Path(work)
    core = home / 'Core-renamed with spaces'
    bridge = home / 'Some totally different compiler directory'
    source = core / 'src/CircuitWeave.Frontend.Roslyn/CircuitWeave.Frontend.Roslyn.csproj'
    script = core / 'eng/cw-int-02-bridge-compat.sh'
    hwir = bridge / 'Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/HardwareBridge.Hwir.csproj'
    for path in (source, script, hwir):
        path.parent.mkdir(parents=True, exist_ok=True)
    source.write_text('<Project Sdk="Microsoft.NET.Sdk" />\n', encoding='utf-8')
    hwir.write_text('<Project Sdk="Microsoft.NET.Sdk" />\n', encoding='utf-8')
    shutil.copy2(SCRIPT, script)
    (core / 'global.json').write_text('{"sdk":{"version":"' + SDK_PIN + '"}}\n', encoding='utf-8')
    (core / '.gitignore').write_text('obj/\nbin/\n*.evil-targets\n', encoding='utf-8')
    (bridge / '.gitignore').write_text('obj/\nbin/\n*.evil-targets\n', encoding='utf-8')
    for root in (core, bridge):
        r = command('git', '-C', str(root), 'init', '-q')
        check(r.returncode == 0, 'create isolated Git fixture')
        git(root, 'config', 'user.email', 'isolated-test@example.invalid')
        git(root, 'config', 'user.name', 'Isolated Fixture')
        git(root, 'add', '-A')
        git(root, 'commit', '-qm', 'isolated minimal fixture')
    cs = git(core, 'rev-parse', 'HEAD')
    bs = git(bridge, 'rev-parse', 'HEAD')
    golden = home / 'Golden outside both checkouts - do not touch.txt'
    golden.write_bytes(b'Immutable Golden sentinel outside both projects\n')
    before = hashlib.sha256(golden.read_bytes()).hexdigest()

    one = invocation(script, bridge, cs, bs, '--preflight-only')
    check(one.returncode == 0 and 'PreflightOnly' in one.stdout and
          'physical signoff NotRun' in one.stdout, 'valid clean separate checkouts: preflight only')
    two = invocation(script, bridge, cs, bs, '--preflight-only')
    check(one.stdout == two.stdout, 'preflight deterministically records both exact Git trees')
    print('SHA256 deterministic preflight output:', hashlib.sha256(one.stdout.encode()).hexdigest())

    no_tools = dict(os.environ)
    no_tools['PATH'] = '/nonexistent-cw-int02-tools'
    no_git = command('/bin/bash', str(script), str(bridge), bs, cs, SDK_PIN, SDK_PIN, '--preflight-only', env=no_tools)
    refused(no_git, 'CWINT0208', 'typed missing Git/Python prerequisite')

    refused(command('bash', str(script), str(bridge), bs, cs, SDK_PIN, '--preflight-only'),
            'CWINT0201', 'missing independently reviewed Bridge SDK pin')
    refused(command('bash', str(script), str(bridge), bs, cs, SDK_PIN, '11.0.100', '--preflight-only'),
            'CWINT0209', 'mismatched joint-build SDK pins')
    refused(command('bash', str(script), str(bridge), bs, cs, '11.0.100', '11.0.100', '--preflight-only'),
            'CWINT0209', 'SDK pins mismatch Core global.json')
    refused(command('bash', str(script), str(bridge), bs, cs, SDK_PIN, 'not-a-version', '--preflight-only'),
            'CWINT0209', 'malformed SDK pin')
    refused(invocation(script, bridge, '0' * 40, bs, '--preflight-only'), 'CWINT0203', 'wrong Core SHA')
    refused(invocation(script, bridge, cs, '0' * 40, '--preflight-only'), 'CWINT0203', 'wrong Bridge SHA')
    refused(invocation(script, bridge / 'missing', cs, bs, '--preflight-only'), 'CWINT0201', 'missing Bridge checkout')
    refused(invocation(script, '..', cs, bs, '--preflight-only'), 'CWINT0202', 'relative path')
    refused(invocation(script, str(bridge.parent / '..' / bridge.name), cs, bs, '--preflight-only'),
            'CWINT0206', 'checkout traversal')

    source.write_text('<Project Sdk="Incorrect.Modified" />\n', encoding='utf-8')
    refused(invocation(script, bridge, cs, bs, '--preflight-only'), 'CWINT0207', 'dirty Core tracked project')
    git(core, 'restore', '--', str(source.relative_to(core)))
    hwir.write_text('<Project Sdk="Evil.Modified" />\n', encoding='utf-8')
    refused(invocation(script, bridge, cs, bs, '--preflight-only'), 'CWINT0207', 'dirty Bridge tracked project')
    git(bridge, 'restore', '--', str(hwir.relative_to(bridge)))

    extra = bridge / 'Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/Evil.targets'
    extra.write_text('<Project />\n', encoding='utf-8')
    refused(invocation(script, bridge, cs, bs, '--preflight-only'), 'CWINT0207', 'untracked MSBuild import')
    extra.unlink()
    ignored = bridge / 'Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/hidden.evil-targets'
    ignored.write_text('<Project />\n', encoding='utf-8')
    # This file is ignored deliberately, so it would not be visible in normal Git status.
    check(git(bridge, 'status', '--porcelain') == '', 'ignored file invisible to basic Git status')
    # .targets is the build-import suffix; make this one ignored as an exact pattern.
    ignored.unlink()
    hidden = bridge / 'Compilers/HybridCPU_Compiler/HardwareBridge/HWIR/hidden.targets'
    with (bridge / '.gitignore').open('a', encoding='utf-8') as out:
        out.write('hidden.targets\n')
    # Track the ignore policy so only the ignored build input is dirty.
    git(bridge, 'add', '.gitignore')
    git(bridge, 'commit', '-qm', 'record ignored build input policy')
    bs = git(bridge, 'rev-parse', 'HEAD')
    hidden.write_text('<Project />\n', encoding='utf-8')
    check(git(bridge, 'status', '--porcelain') == '', 'ignored .targets not shown in clean status')
    refused(invocation(script, bridge, cs, bs, '--preflight-only'), 'CWINT0207', 'ignored build input blocked')
    hidden.unlink()
    symlink_supported = True
    try:
        backup = hwir.with_name('real-hwir-content.txt')
        hwir.rename(backup)
        hwir.symlink_to(backup.name)
    except (OSError, NotImplementedError) as error:
        symlink_supported = False
        print('NotRun symlink creation:', repr(error))
    if symlink_supported:
        refused(invocation(script, bridge, cs, bs, '--preflight-only'),
                'CWINT0206', 'linked HWIR project rejected')
        hwir.unlink()
        backup.rename(hwir)
    git(bridge, 'restore', '--', str(hwir.relative_to(bridge)))

    after = hashlib.sha256(golden.read_bytes()).hexdigest()
    check(before == after, 'Golden external source sentinel SHA-256 unchanged')
    print('SHA256 unchanged Golden fixture:', after)
    print(f'PASS ({checks} checks) real Bash/Git preflight; dotnet/native/RTL NotRun')
