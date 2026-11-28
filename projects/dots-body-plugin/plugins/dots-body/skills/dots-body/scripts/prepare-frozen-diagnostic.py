"""Coordinator-only: prepare an isolated, explicitly unscored frozen-snapshot copy.
No input, fixture, worker, or trial is started. Never modifies the source study.
Requires Python 3 and the installed/bundled Dots Body helper.
"""
import argparse
import hashlib
import json
import re
import subprocess
from datetime import datetime, timezone
from pathlib import Path, PureWindowsPath

def digest(path):
    return hashlib.sha256(path.read_bytes()).hexdigest()

def checked_files(folder, manifest):
    root = folder.resolve(strict=True)
    result = []
    for entry in manifest:
        relative = PureWindowsPath(entry['path'])
        if relative.is_absolute() or '..' in relative.parts or relative.parts[0] not in ('functions', 'toolkits') or relative.suffix != '.json':
            raise ValueError('Invalid frozen manifest path')
        file = folder.joinpath(*relative.parts)
        resolved = file.resolve(strict=True)
        if not resolved.is_relative_to(root) or file.is_symlink() or file.stat().st_file_attributes & 0x400:
            raise ValueError('Frozen evidence must be regular files within its snapshot')
        if digest(file) != entry['sha256']:
            raise ValueError('Frozen snapshot differs from recorded manifest: ' + entry['path'])
        result.append((relative, file))
    actual = {str(PureWindowsPath(*p.relative_to(folder).parts)) for p in folder.rglob('*.json')}
    if actual != {str(relative) for relative, _ in result}:
        raise ValueError('Frozen file set differs from recorded manifest')
    if len(result) > 1000 or sum(p.stat().st_size for _, p in result) > 64 * 1024 * 1024:
        raise ValueError('Diagnostic snapshot exceeds setup limits')
    return result

def prepare(helper, source_id, study_id):
    for name in (source_id, study_id):
        if not re.fullmatch(r'[a-zA-Z0-9_-]{1,24}', name):
            raise ValueError('Study IDs must use 1..24 safe letters/digits/_/-')
    if source_id == study_id:
        raise ValueError('Diagnostic must have a new study ID')
    def call(tool, args):
        response = subprocess.run([str(helper), 'call', tool, '--stdin'], input=json.dumps(args),
            text=True, capture_output=True, encoding='utf-8', timeout=40,
            creationflags=getattr(subprocess, 'CREATE_NO_WINDOW', 0))
        data = json.loads(response.stdout)
        if response.returncode or not data['ok']:
            raise RuntimeError(json.dumps(data))
        return data['result']
    status = call('body_benchmark', {'action': 'status'})
    if status['active'] is not None:
        raise RuntimeError('End the active trial explicitly before diagnostic preparation')
    runs = call('body_flow', {'action': 'list'})['runs']
    if any(r['state'] in ('running', 'waiting', 'awaiting_observation', 'awaiting_hands') for r in runs):
        raise RuntimeError('Finish/cancel active flows explicitly first')
    root = Path(status['root']).resolve(strict=True)
    source = root / source_id
    target = root / study_id
    if target.exists():
        raise FileExistsError('Destination already exists; no overwrite or implicit retry')
    source_study = json.loads((source / 'study.json').read_text(encoding='utf-8-sig'))
    freeze_path = source / 'freeze.json'
    freeze_hash = digest(freeze_path)
    freeze = json.loads(freeze_path.read_text(encoding='utf-8-sig'))
    files = checked_files(source / 'frozen', freeze['manifest'])
    protocol = {'purpose': 'UNSCORED toolkit adoption diagnostic; excluded from original study outcomes and A/B aggregates',
        'scored': False, 'source_study_id': source_id, 'source_freeze_sha256': freeze_hash,
        'source_frozen_manifest': freeze['manifest'],
        'starting_manifest': 'Empty generic baseline; frozen diagnostic store is an exact developer-seeded snapshot with original names/revisions.',
        'allowed_condition': 'frozen only; no edits or learning',
        'procedure': 'Begin a fresh frozen trial here before worker discovery. List/get exact frozen functions; test two product/quantity combinations through UI/DOM. Return checkpoint overhead and invocation evidence. No scored reruns.',
        'preservation': 'Original study, trials, artifacts, revisions and owner library remain unchanged.'}
    call('body_benchmark', {'action': 'create', 'study_id': study_id, 'domain': source_study['domain'],
        'baseline': [], 'protocol': protocol, 'model': 'Unscored diagnostic; actual worker model/settings must be recorded at begin'})
    frozen = target / 'frozen'
    frozen.mkdir()
    for relative, file in files:
        dest = frozen.joinpath(*relative.parts)
        dest.parent.mkdir(parents=True, exist_ok=True)
        with dest.open('xb') as output:
            output.write(file.read_bytes())
    (frozen / 'functions').mkdir(exist_ok=True)
    (frozen / 'toolkits').mkdir(exist_ok=True)
    checked_files(frozen, freeze['manifest'])
    checked_files(source / 'frozen', freeze['manifest'])
    if digest(freeze_path) != freeze_hash:
        raise RuntimeError('Source freeze changed during preparation; do not start diagnostic')
    receipt = {'frozen_utc': datetime.now(timezone.utc).isoformat(), 'manifest': freeze['manifest'],
        'diagnostic_only': True, 'source_study_id': source_id, 'source_freeze_sha256': freeze_hash,
        'meaning': 'Exact coordinator-prepared frozen copy; no source revision or study modified.'}
    with (target / 'freeze.json').open('x', encoding='utf-8') as output:
        json.dump(receipt, output, indent=2)
    return {'ok': True, 'unscored': True, 'study_id': study_id, 'path': str(target),
        'copied_revision_files': len(files), 'source_freeze_sha256': freeze_hash,
        'next': {'tool': 'body_benchmark', 'arguments': {'action': 'begin', 'study_id': study_id,
            'trial_id': 'two-products', 'condition': 'frozen', 'task_index': 1}},
        'warning': 'Context is NOT mounted until begin. No fixture/worker/input started. Do not use the original study ID.'}

if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--source-study', required=True)
    parser.add_argument('--study', required=True)
    parser.add_argument('--helper', type=Path, default=Path(__file__).resolve().parents[1] / 'bin/DotsBody.Helper.exe')
    args = parser.parse_args()
    print(json.dumps(prepare(args.helper, args.source_study, args.study), indent=2))
