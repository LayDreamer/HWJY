"""Record only fresh compiler symbols. Never remove directories or follow links."""
import hashlib
import json
import os
import stat
import subprocess
import sys
from pathlib import Path

ROOT = Path(__file__).resolve().parents[2]
LEDGER = Path('artifacts/engineering/symbols.json')


def plain(path):
    for item in [path, *path.parents]:
        if os.path.lexists(item):
            s = item.lstat()
            if stat.S_ISLNK(s.st_mode) or getattr(s, 'st_file_attributes', 0) & 1024:
                raise ValueError('拒绝重解析点')
            if not stat.S_ISDIR(s.st_mode) and (s.st_nlink != 1 or not stat.S_ISREG(s.st_mode)):
                raise ValueError('拒绝共享或特殊文件')


def fingerprint(p):
    plain(p)
    with p.open('rb') as stream:
        if stream.read(4) != b'BSJB':
            raise ValueError('非便携式调试符号')
        return hashlib.sha256(stream.read()).hexdigest()


def candidates(root):
    projects = subprocess.check_output(['git', 'ls-files', '-z', 'src/*.csproj', 'tools/*.csproj'], cwd=root)
    return {p.parent/'bin/Release/net10.0'/p.with_suffix('.pdb').name
            for p in map(Path, projects.decode().strip('\0').split('\0')) if p.suffix == '.csproj'}


def manage(root, allowed, action):
    plain(root)
    ledger = root/LEDGER
    plain(ledger)
    if ledger.exists():
        data = json.loads(ledger.read_text('utf8'))
        if data['owner'] != str(root):
            raise ValueError('其他工作树')
    else:
        data = {'owner': str(root), 'files': {}}
    files = data['files']
    if action in ('before', 'record'):
        if action == 'before':
            data['old'] = {}
        for rel in allowed:
            path = root/rel
            plain(path)
            if not path.is_file():
                continue
            name = rel.as_posix()
            digest = fingerprint(path)
            if action == 'before':
                data['old'][name] = digest
            elif data['old'].get(name) != digest:
                files[name] = digest
        if action == 'record':
            del data['old']
    elif action in ('preview', 'remove'):
        plan = []
        for name, digest in files.items():
            rel = Path(name)
            if rel not in allowed or rel.as_posix() != name:
                raise ValueError('清单越界')
            path = root/rel
            plain(path)
            if path.exists():
                if fingerprint(path) != digest:
                    raise ValueError('文件已更改')
                plan.append(path)
        print(action, len(plan))
        for path in plan:
            print(path.relative_to(root))
            if action == 'remove':
                if fingerprint(path) != files[path.relative_to(root).as_posix()]:
                    raise ValueError('文件已更改')
                path.unlink()
        if action == 'preview':
            return
        files.clear()
    else:
        raise ValueError('未知操作')
    ledger.parent.mkdir(parents=True, exist_ok=True)
    ledger.write_text(json.dumps(data, indent=2), encoding='utf8')


if __name__ == '__main__':
    manage(ROOT, candidates(ROOT), sys.argv[1])
