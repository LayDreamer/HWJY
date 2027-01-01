"""Change-aware engineering checks. Report locations and rule names, never source values."""
import argparse
import json
import os
import re
import subprocess
import sys
from pathlib import Path
from urllib.parse import unquote

ROOT = Path(__file__).resolve().parents[2]
sys.path.insert(0, str(ROOT/'tools/db'))
import catalog

TOP = {'src', 'tools', 'ui', 'database', 'deploy', '.github', 'docs'}
GROUPS = {'development','environment','build','deployment','collection','testing','quality',
          'diagnostics','experiments','common','db'}
PUBLIC = ['start-dev','run-quality-gate','run-p0-gate','run-mysql-acceptance',
          'New-DevSigning','run-dependency-audit','Platform03/Check-Projects','hwjy']
RULES = {
    'absolute': r'(?i)(?:[a-z]:[\\/](?:Users|Code|Projects|Work|Temp|tools)[\\/]|(?<![\w./])/(?:Users|home)/[\w.-]+/)',
    'history': r'(?i)\bworktrees[\\/]+[\w.-]+[\\/]+(?:source|runtime)\b',
    'source-output': r'(?i)(?:writeFile|Set-Content|Out-File|WriteAllText).{0,80}src[/\\].*\.(?:log|tmp|trx|png)',
    'secret': r'''(?i)["']?(?:password|passwd|token|apikey|secret|connectionstring)["']?\s*[:=]\s*["'](?!<|\$|\{)[^"'\s]{3,}["']|BEGIN (?:RSA )?PRIVATE KEY''',
    'cleanup': r'(?i)\b(?:docker\s+(?:system|volume)\s+prune|docker\s+compose\s+down\s+.*-v\b|git\s+clean\s+-[a-z]*[fd]|rm\s+-rf\b|Stop-Process\s+-(?:Name|ProcessName)|[R]emove-Item\b.*-Recurse.*-Force)',
    'shared-write': r'(?i)(?:\.\.[/\\]){2,}(?:Runtime|Temp|Evidence|Worktrees)[/\\]|(?:[w]riteFile|[S]et-Content|[O]ut-File).*(?:USERPROFILE|APPDATA)',
    'child': r'(?i)\b(?:os\.system|subprocess\.(?:call|Popen))\(|\bsubprocess\.run\((?!.*check\s*=\s*True)',
}
ENTRY = {'.ps1','.py','.csproj','.sh','.js','.mjs','.cjs','.cmd','.bat','.psm1','.ts','.exe'}


def git(root, *args):
    return subprocess.run(['git','-c','core.quotepath=false',*args], check=True,
                          cwd=root, capture_output=True).stdout.decode('utf8')


def comparison(root, base=None, integration=False):
    if root.resolve() != Path.cwd().resolve():
        raise ValueError('请从仓库根运行')
    head = catalog.git('rev-parse','--verify','HEAD').strip()
    common, scope = catalog.trusted_base(head, base, integration)
    if common == head and not base and not catalog.git('for-each-ref','--format=%(objectname)','refs/heads/develop').strip():
        raise ValueError('缺少本地 develop')
    print('INFO',scope)
    return common


# These suites already have dedicated commands or require non-default fixtures.
DEDICATED = {
    'src/modules/admin/ZhonTai.Admin.Tests/ZhonTai.Admin.Tests.csproj',
    'src/collectors/HWJY.Collector.Offline.Tests/HWJY.Collector.Offline.Tests.csproj',
    'src/collectors/HWJY.Collector.Collect02.Tests/HWJY.Collector.Collect02.Tests.csproj',
}


def registry_rows(text):
    entries={}
    for line in text.splitlines():
        cells=[x.strip() for x in line.strip().strip('|').split('|')]
        if not cells[0].startswith(chr(96)+'tools/'):
            continue
        name=cells[0].strip(chr(96))
        if len(cells)!=9 or not all(cells) or name in entries or not re.search('[一-龥]',cells[1]):
            raise ValueError('工具登记重复或缺失字段 '+name)
        entries[name]=cells[1]
    return entries


def is_test(name, body):
    return name.lower().endswith('.csproj') and (
        'test' in name.lower() or re.search(r'IsTestProject|Microsoft.NET.Test.Sdk',body,re.I))


def registered(name, tests):
    return any(row.startswith('|') and row.split('|')[1].strip()==name for row in tests.splitlines())


def independent_projects(root, names, tests):
    # Git supplies paths, never execute commands parsed from Markdown.
    projects=[]
    for name in sorted(set(names)):
        if not name.lower().endswith('.csproj'):
            continue
        path=root/name
        if not path.is_file() or not path.resolve().is_relative_to(root) or path.is_symlink():
            raise ValueError('测试发现遇到缺失或越界的工程 '+name)
        if is_test(name,path.read_text('utf-8-sig')):
            if not registered(name,tests):
                raise ValueError('unregistered-test '+name)
            if name not in DEDICATED:
                projects.append(name)
    return projects


def project_paths(root):
    return git(root,'ls-files','-co','--exclude-standard','-z','--',':(icase)*.csproj').split('\0')


def inspect(path, body, registry, tests, root, new=True, existing_groups=()):
    parts = Path(path).parts
    suffix = Path(path).suffix.lower()
    if len(parts)>1 and parts[0] not in TOP:
        yield 'top'
    if re.search(r'(?i)(^|/)(?:Runtime|Temp|Evidence|artifacts|bin|obj|node_modules|TestResults|logs|dist|\.env\.local)(?:/|$)|\.(?:pfx|snk|pem|key|dpapi|sqlite|bak|trx|log)$', path):
        yield 'resource'
    if (parts[0]=='tools' and new and len(parts)>2 and parts[1] not in GROUPS
            and parts[1] not in existing_groups and re.search(r'\d',parts[1])):
        yield 'task-dir'
    if parts[0]=='tools' and suffix in ENTRY:
        if path not in registry:
            yield 'unregistered-tool'
        elif not re.search('[一-龥]',registry[path]):
            yield 'description'
        if new and len(parts)>2 and parts[1] not in GROUPS:
            yield 'uncategorized'
    if is_test(path,body) and not registered(path,tests):
        yield 'unregistered-test'
    if suffix in ('.md','.csproj','.props','.targets','.sln','.yml','.yaml','.ps1','.mjs','.cjs','.js','.ts','.vue','.cs','.py','.json','.xml','.sh','.txt','.ini','.toml','.config','') or 'Dockerfile' in path or '.env' in path:
        for label,pattern in RULES.items():
            if any(re.search(pattern,line) for line in body.splitlines()):
                yield label
        refs=[]
        if suffix=='.md':
            refs += [(r,False) for r in re.findall(r'\]\(([^)\s]+)\)',body)]
        if suffix in ('.csproj','.props','.targets','.sln','.xml'):
            refs += [(r,False) for r in re.findall(r'(?:ProjectReference Include=|EmbeddedResource Include=|, )"([^"]+\.(?:csproj|json|sql|xml))"',body)]
        if suffix in ('.js','.mjs','.ts','.vue','.cjs'):
            refs += [(r,False) for r in re.findall(r'''(?:from\s+|require\()["'](\.[^"']+\.\w+)''',body)]
        if suffix in ('.ps1','.yml','.yaml'):
            refs += [(r,True) for r in re.findall(r'''(?:^|[\s'"])(?:\./)?(tools/[a-zA-Z0-9_./-]+\.ps1)\b''',body)]
            refs += [(r,False) for r in re.findall(r'''\$PSScriptRoot/([a-zA-Z0-9_./-]+\.ps1)''',body)]
        for ref,absolute in refs:
            if re.match(r'^(?:https?:|mailto:|#)',ref) or any(c in ref for c in '$*{}'):
                continue
            target=((root if absolute else (root/path).parent)/unquote(ref.split('#')[0]).replace('\\','/')).resolve()
            if not target.is_relative_to(root) or not target.exists():
                yield 'broken-link'
            elif any(piece.name not in os.listdir(piece.parent) for piece in (target,*target.parents)
                     if piece != root and piece.is_relative_to(root)):
                yield 'case-mismatch'
        if suffix=='.ps1':
            # Remove literal help blocks before checking executable statements.
            code=re.sub(r"""(?ms)@(["'])\s*$.*?^\1@""",'',body)
            lines=[x.strip() for x in code.splitlines() if x.strip() and not x.lstrip().startswith('#')]
            native=False
            stop=False
            for i,line in enumerate(lines):
                if re.match(r'(?i)^\$PSNativeCommandUseErrorActionPreference\s*=',line):
                    native=bool(re.fullmatch(r'(?i)\$PSNativeCommandUseErrorActionPreference\s*=\s*\$true',line))
                if re.match(r'(?i)^\$ErrorActionPreference\s*=',line):
                    stop=bool(re.fullmatch(r"""(?i)\$ErrorActionPreference\s*=\s*['"]Stop['"]""",line))
                if not re.match(r'^(?:&\s+)?(?:dotnet|node|git|python|pnpm|pwsh|docker)\s+',line,re.I):
                    continue
                if native and stop:
                    continue
                # Check the next statement, or follow a captured result to its guard.
                after=lines[i+1:]
                if line.endswith('{') and after and 'ForEach-Object' in line:
                    while after and after.pop(0) != '}':
                        pass
                status=r'\$LASTEXITCODE'
                capture=re.fullmatch(r'(?i)(\$\w+)\s*=\s*\$LASTEXITCODE',after[0] if after else '')
                if capture:
                    status=re.escape(capture[1])
                    after=after[1:]
                guard=rf'(?i)(?:if\s*\(+\s*!?{status}\b|exit\s+{status}\b)'
                if not after or not re.match(guard,after[0]):
                    yield 'child'
        if suffix=='.json' and ('example' in path or 'template' in path):
            try:
                json.loads(body)
            except ValueError:
                yield 'invalid-json'
        if '.env' in path or suffix in ('.ini','.yaml','.yml','.toml','.config'):
            if re.search(r'(?im)^\s*[\w.-]*(?:PASSWORD|TOKEN|SECRET|API_KEY)\s*[:=]\s*[a-z0-9_-]{4,}',body):
                yield 'secret'


def candidate_paths(root, common):
    changed=set(git(root,'diff','--name-only','-z','--no-renames',common,'--').split('\0'))
    changed.update(git(root,'ls-files','--others','--exclude-standard','-z').split('\0'))
    # Include staged paths even when the working copy no longer matches them.
    changed.update(git(root,'diff','--cached','--name-only','-z',common,'--').split('\0'))
    changed.update(git(root,'diff','--name-only','-z',common,'HEAD','--').split('\0'))
    changed.discard('')
    return changed


def check(root, base=None, integration=False):
    common=comparison(root, base, integration)
    changed=candidate_paths(root, common)
    old=set(git(root,'ls-tree','-r','--name-only','-z',common).split('\0'))
    existing_groups={p.split('/')[1] for p in old if p.startswith('tools/') and p.count('/')>=2}
    registry=(root/'tools/README.md').read_text('utf8')
    entries=registry_rows(registry)
    tests=(root/'tools/testing/README.md').read_text('utf8')
    independent_projects(root,project_paths(root),tests)
    errors=set()
    for name in old:
        if name.startswith('tools/') and Path(name).suffix in ENTRY and (root/name).is_file() and name not in entries:
            errors.add(('unregistered-tool',name))
    for name in PUBLIC:
        if not (root/f'tools/{name}.ps1').is_file():
            errors.add(('public',name))
    for name in entries:
        if not (root/name).resolve().is_relative_to(root) or not (root/name).is_file():
            errors.add(('missing-entry',name))
    if not (root/'tools/database.ps1').exists():
        errors.add(('database','tools/database.ps1'))
    elif ('database.ps1' not in (root/'tools/hwjy.ps1').read_text('utf8') or
          'database.ps1' not in (root/'tools/run-quality-gate.ps1').read_text('utf8')):
        errors.add(('database','tools/hwjy.ps1'))
    staged=set(git(root,'diff','--cached','--name-only','--diff-filter=ACMR','-z','HEAD','--').split('\0'))
    for path in sorted(changed):
        p=root/path
        if path in staged:
            indexed=subprocess.check_output(['git','show',':'+path], cwd=root)
            if b'\0' not in indexed:
                for rule in inspect(path,indexed.decode('utf-8-sig',errors='replace'),entries,tests,root,path not in old,existing_groups):
                    errors.add(('index-'+rule,path))
        if not p.exists():
            continue
        if not p.resolve().is_relative_to(root) or p.is_symlink():
            errors.add(('link',path))
            continue
        if not p.is_file():
            continue
        raw=p.read_bytes()
        text=raw.decode('utf-8-sig',errors='replace') if b'\0' not in raw else ''
        for rule in inspect(path,text,entries,tests,root,path not in old,existing_groups):
            errors.add((rule,path))
    for rule,path in sorted(errors):
        print('ERROR',rule,path)
    if not changed:
        print('WARNING 无候选差异，仅检查公共入口及登记表')
    print('INFO files',len(changed),'errors',len(errors))
    return int(bool(errors))


if __name__ == '__main__':
    parser=argparse.ArgumentParser()
    parser.add_argument('--base')
    try:
        parser.add_argument('--integration',action='store_true')
        parser.add_argument('--list-trx',action='store_true')
        options=parser.parse_args()
        os.chdir(ROOT)
        if options.list_trx:
            tests=(ROOT/'tools/testing/README.md').read_text('utf8')
            print(json.dumps(independent_projects(ROOT,project_paths(ROOT),tests)))
            sys.exit(0)
        sys.exit(check(ROOT,options.base,options.integration))
    except ValueError as error:
        print('ERROR',error)
        sys.exit(2)
    except (OSError,KeyError,subprocess.CalledProcessError):
        print('ERROR 基线、Git 或登记表不可用，无法完成检查')
        sys.exit(2)
