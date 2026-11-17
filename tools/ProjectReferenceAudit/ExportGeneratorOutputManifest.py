import argparse
import hashlib
import json
import pathlib

parser = argparse.ArgumentParser()
parser.add_argument('--root', required=True)
parser.add_argument('--output', required=True)
args = parser.parse_args()
root = pathlib.Path(args.root)

def extended(path):
    value = str(path)
    if value.startswith('\\\\?\\'):
        return pathlib.Path(value)
    return pathlib.Path('\\\\?\\' + value)

files = []
for path in sorted(root.rglob('*.cs')):
    content = extended(path).read_bytes()
    relative = path.relative_to(root).as_posix()
    parts = relative.split('/')
    files.append({
        'path': relative,
        'project': parts[0] if parts else '',
        'generator': parts[1] if len(parts) > 1 else '',
        'hintName': parts[-1],
        'bytes': len(content),
        'sha256': hashlib.sha256(content).hexdigest(),
    })
if not files:
    raise SystemExit('No compiler-generated C# outputs found')
manifest = {
    'schema': 'circuitweave.msbuild-generator-output-manifest/v1',
    'status': 'PASS_HASHED_EMITTED_GENERATOR_FILES',
    'root': str(root.resolve()),
    'fileCount': len(files),
    'fileSetSha256': hashlib.sha256('\n'.join(
        f"{item['path']}\t{item['bytes']}\t{item['sha256']}" for item in files
    ).encode()).hexdigest(),
    'files': files,
}
output = pathlib.Path(args.output)
output.parent.mkdir(parents=True, exist_ok=True)
if output.exists():
    raise SystemExit(f'Immutable output already exists: {output}')
output.write_text(json.dumps(manifest, indent=2), encoding='utf-8')
print(json.dumps({'output': str(output), 'files': len(files), 'sha256': manifest['fileSetSha256']}))
