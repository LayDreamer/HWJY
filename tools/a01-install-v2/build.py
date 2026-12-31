"""Build a deterministic A01 v2 local installer from a reviewed path -> SHA-256 manifest."""
import argparse
import hashlib
import io
import json
from pathlib import Path
import re
import stat
import subprocess
import zipfile


HERE = Path(__file__).resolve().parent
SOURCE = HERE.parents[1]
R1 = 'tools/a01-install-r1/'
V2 = 'tools/a01-install-v2/'
# Normalized text digest for all 15 scripts, in ordinal name order, cb0f0737.
LEGACY = 'd367d43b80d2e325565db9676f1c1ca5e95dbc3a8e41ba0ed1c22e535bf0ddb4'
OLD_INVENTORY = '83E69B3010E55260A964153231F08E4A0D2A4CC4FD01977DCD5E86BC31EBF55B'
OLD_BASELINE = '405EE91C9AA7CFF09E408113F97DFF3CAD07038F825D26BED04BC783F9C23325'
TRIAL = r'D:\Code\HWJY\Temp\A01-INT-02'
SKIP = {'.git', 'node_modules', 'bin', 'obj', 'private', 'lab', 'secrets', 'artifacts',
        '__pycache__', 'testresults', 'evidence', '.vs'}


def sha(data):
    return hashlib.sha256(data).hexdigest()


def encode(obj):
    return (json.dumps(obj, sort_keys=True, ensure_ascii=False, indent=2) + '\n').encode()


def pairs(rows):
    result = dict(rows)
    if len({k.casefold() for k, _ in rows}) != len(rows):
        raise ValueError('Duplicate or case-ambiguous paths')
    return result


def read_source(path):
    parts = path.split('/')
    if len(parts) > 70 or any(
        not p or p[-1] in '. ' or p.casefold() in SKIP or
        re.search(r'[\\:*?"<>|\x00-\x1f]', p) or
        re.match(r'^(?:con|prn|aux|nul|com\d|lpt\d)(?:\.|$)', p, re.I)
        for p in parts
    ) or re.search(r'\.(?:zip|key|pfx|pem|p12|dpapi|vault|log|trx|bak)$', path, re.I):
        raise ValueError(f'Unsafe source path: {path}')
    file = SOURCE
    for part in parts:
        file /= part
        info = file.lstat()
        if stat.S_ISLNK(info.st_mode) or getattr(info, 'st_file_attributes', 0) & stat.FILE_ATTRIBUTE_REPARSE_POINT:
            raise ValueError(f'Redirected source: {path}')
    if not stat.S_ISREG(info.st_mode) or info.st_size > 64 * 1024 * 1024:
        raise ValueError(f'Unexpected file: {path}')
    return file.read_bytes()


def archive(files):
    buf = io.BytesIO()
    with zipfile.ZipFile(buf, 'w') as z:
        for path, payload in sorted(files.items()):
            item = zipfile.ZipInfo(path, (2026, 1, 1, 0, 0, 0))
            item.create_system = 3
            item.external_attr = 0o100644 << 16
            z.writestr(item, payload, compress_type=zipfile.ZIP_DEFLATED, compresslevel=6)
    return buf.getvalue()


def replace_once(text, old, new):
    if text.count(old) != 1:
        raise ValueError(f'Unexpected R1 template: {old}')
    return text.replace(old, new)


def controls(files, inventory, baseline, count):
    legacy = {p[len(R1):]: b.replace(b'\r\n', b'\n') for p, b in files.items() if p.startswith(R1)}
    if len(legacy) != 15 or sha(b''.join(
            k.encode() + b'\0' + hashlib.sha256(v).digest()
            for k, v in sorted(legacy.items()))) not in (LEGACY,
                '4817ca01f0388b32a1dbde0dcd4b04834c8b52e81a67858d3f80e3fded34218a'):
        raise ValueError('Expected all 15 approved R1 scripts')
    # The historical entry points and special-case workaround remain in Unified.zip only.
    for name in ['Manage.ps1', 'Replay.ps1', 'recover5.ps1']:
        del legacy[name]
    for name in ['local34.ps1', 'local5.ps1', 'local6.ps1']:
        script = replace_once(legacy[name].decode(), OLD_INVENTORY, inventory.upper())
        if name == 'local34.ps1':
            script = replace_once(script, OLD_BASELINE, baseline.upper())
            start = script.index("    if($Action -ne 'Install' -and $name -eq 'src/platform/")
            end = script.index('    $file="$src/$name"', start)
            # No generated XML exemption. The candidate builds documentation outside source.
            script = script[:start] + script[end:]
        if name == 'local5.ps1':
            script = replace_once(script, r"$allowed='D:\Code\HWJY\I01'", '$allowed=$PSScriptRoot')
            script = replace_once(script, '1734', str(count))
        if name == 'local6.ps1':
            script = replace_once(script, r'$existing=$Root -eq "$base\F6"', '$existing=$false')
            start = script.index('        # The SDK emits')
            end = script.index('        if($hash -ne $item.Value)', start)
            script = script[:start] + script[end:]
        legacy[name] = script.encode()

    stop = replace_once(legacy['StopTrace.ps1'].decode(),
                        r'^D:\\Code\\HWJY\\I01\\(?:[a-zA-Z0-9_-]+\\){1,2}T3j?\\Source$',
                        r'^D:\\Code\\HWJY\\Temp\\A01-INT-02\\[A-Za-z0-9]{1,8}\\Run[A-Za-z0-9_-]{1,12}\\T3j?\\Source$')
    legacy['StopTrace.ps1'] = stop.encode()

    # Host verification at the recovery target needs only a backend build, no Web installation.
    trial = replace_once(legacy['accept5.ps1'].decode(), r'D:\Code\HWJY\I01', TRIAL)
    trial = replace_once(trial, '    Build-I01Tool $dest', """    Build-I01Tool $dest
    Invoke-I01Step TargetRestore @('dotnet','restore','src/modules/admin/ZhonTai.Admin.Host','--source',"$env:USERPROFILE/.nuget/packages",'-p:NuGetAudit=false') $dest
    Invoke-I01Step TargetBuild @('dotnet','build','src/modules/admin/ZhonTai.Admin.Host','-c','Release','--no-restore','-m:3') $dest""")
    trial = replace_once(trial, '"$PSScriptRoot/recover5.ps1"', "'tools/a05verify/Recover.ps1','-VerifyApplication'")
    trial = replace_once(trial, '        Invoke-I01Lab Start Start', '''        Invoke-I01Lab Start Start
        Invoke-I01Step Matrix @('python','-B','matrix.py','T5') $base''')
    legacy['accept5.ps1'] = trial.encode()

    for name in ['joint.ps1', 'trial34.ps1']:
        # Freeze restore sources just as in the other three lab installers.
        build = legacy[name].decode().replace("'-nr:false','--tl:off'",
            """'-nr:false','--tl:off','-p:NuGetAudit=false','--source',"$env:USERPROFILE/.nuget/packages" """)
        legacy[name] = build.encode()
    legacy['matrix.py'] = b"if not __debug__: raise RuntimeError('Assertions required')\n" + legacy['matrix.py']
    matrix = replace_once(legacy['matrix.py'].decode(), "'POST' if j==0 else 'GET'", "'POST' if j in (0,1) else 'GET'")
    matrix = replace_once(matrix, ' closed={}', ''' scope='/api/admin/'+names[i]+'/scope'
 assert keys[scope]['method']==('post' if i in (0,1) else 'get')
 closed={}''')
    legacy['matrix.py'] = matrix.encode()
    legacy['recover34.py'] = b"if not __debug__: raise RuntimeError('Assertions required')\n" + legacy['recover34.py']
    return legacy


def build(manifest, output):
    raw = manifest.read_bytes()
    index = json.loads(raw, object_pairs_hook=pairs)
    if not isinstance(index, dict) or any(not isinstance(v, str) for v in index.values()):
        raise ValueError('Expected a flat path-to-SHA256 inventory')
    if (SOURCE / '.git').exists():
        native = subprocess.check_output(['git', '-c', 'safe.directory=' + SOURCE.as_posix(),
                    '--no-optional-locks', 'ls-files', '--cached', '--others', '--exclude-standard', '-z'], cwd=SOURCE)
        missing = set(native.decode().split('\0')[:-1]) - set(index)
        if missing:
            raise ValueError(f'Unlisted repository paths: {sorted(missing)[:5]}')
    required = {'src/ZhonTai.sln', 'tools/a05verify/Recover.ps1', 'tools/int/Verify.ps1',
                'ui/zhontai.ui.admin.vue3/pnpm-lock.yaml', 'tools/CodeTrace/Lab.ps1',
                V2 + 'build.py', V2 + 'TrialNetwork.ps1',
                *(f'database/i01-a0{n}.json' for n in range(3, 7)),
                *(f'tools/{name}/Lab.ps1' for name in ['a04-lab', 'm02lab', 'a05lab'])}
    if required - set(index):
        raise ValueError('Incomplete source inventory')
    if any(k.casefold().startswith(('runtime/', 'docs/', 'temp/', 'worktrees/')) for k in index):
        raise ValueError('Workspace material in source inventory')
    files, rows = {}, []
    for path, digest in sorted(index.items()):
        data = read_source(path)
        if not re.fullmatch('[0-9a-fA-F]{64}', digest) or sha(data) != digest.lower():
            raise ValueError(f'Frozen source mismatch: {path}')
        files[path] = data
        rows.append({'file': path, 'size': len(data), 'sha256': sha(data)})
    source = archive(files)
    baseline = encode({'inventorySha256': sha(raw), 'entries': rows})
    package = controls(files, sha(raw), sha(baseline), len(files))
    package.update({'Unified.json': raw, 'Unified.zip': source, 'baseline.json': baseline})
    for name in ['Replay.ps1', 'Recover6.ps1']:
        package[name] = files[V2 + name]
    checks = encode({name: sha(data) for name, data in package.items()})
    package['Checksums.json'] = checks
    manage = replace_once(files[V2 + 'Manage.ps1'].decode(), '@CHECKS@', sha(checks))
    package['Manage.ps1'] = replace_once(manage, '@COUNT@', str(len(files))).encode()
    result = archive(package)
    if output.resolve().is_relative_to(SOURCE):
        raise ValueError('Choose an output outside Source')
    with output.open('xb') as dest:
        dest.write(result)
    with zipfile.ZipFile(output) as z:
        if z.testzip() or z.namelist() != sorted(package) or any(z.read(k) != v for k, v in package.items()):
            raise ValueError('Installer verification failed')
    if sha(output.read_bytes()) != sha(result):
        raise ValueError('On-disk installer digest changed')
    print(json.dumps(dict(files=len(index), source=sha(source), manifest=sha(raw), installer=sha(result))))


if __name__ == '__main__':
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('manifest', type=Path)
    parser.add_argument('output', type=Path)
    build(**vars(parser.parse_args()))
