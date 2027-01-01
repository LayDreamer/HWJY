"""Offline catalog compiler. A filesystem walk can reject files, never select what to execute."""
from pathlib import Path
import datetime
import hashlib
import json
import os
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[2]
DB = 'database/mysql/'
LOCK = DB + 'manifests/history.json'
PIN = 'b36ea2d79b051fae7c828609b99bae0c263eb4ab3fff09e4ba77a27e06debe5b'
MODULES = 'platform product collection governance channel inventory marketing membership traceability messaging integration'.split()
# The names in the immutable source manifests also identify old offline packages.
PROFILES = {
    'platform': ('admincore_acceptance', 'mysql/manifest.json'),
    'main': ('admincore_host', 'mysql/dev-main.json'),
    'log': ('admincore_log', 'mysql/dev-log.json'),
    'catalog': ('admincore_host', 'mysql/pub01-main.json'),
    'messaging': ('hwjy_g2_test', 'mysql/g2-main.json'),
    'traceability': ('ct_main', 'i01-a03.json'),
    'units': ('hwjy_a04_main', 'i01-a04.json'),
    'inventory': ('admincore_host', 'i01-a05.json'),
    'channel': ('admincore_host', 'i01-channel.json'),
    'design': ('hwjy_m02_main', 'i01-a06.json'),
    'collection': ('hwjy_g1_main', 'mysql/dev-main.json', 'mysql/g1-local/main.v7.json'),
    'ods': ('hwjy_g1_capture', 'mysql/g1-local/ods.v6.json'),
}
TRIALS = set(PROFILES) - {'platform', 'main', 'log'}


def require(condition, code):
    if not condition:
        raise ValueError(code)


def unique(pairs):
    require(len(pairs) == len(dict(pairs)), 'duplicate JSON key')
    return dict(pairs)


def read(file):
    return json.loads(Path(file).read_text('utf-8-sig'), object_pairs_hook=unique)


def digest(path):
    return hashlib.sha256(Path(path).read_bytes()).hexdigest()


def safe(file):
    p = Path(file)
    require(not p.is_absolute() and '..' not in p.parts and p.as_posix() == file, 'unsafe path')
    for part in [p, *p.parents]:
        require(not part.is_symlink() and not part.is_junction(), 'linked path')
    return p


def check_file(file, expected):
    p = safe(file)
    require(all(part.name in os.listdir(part.parent) for part in [p, *p.parents] if part.name), 'path case ' + file)
    require(p.is_file() and p.stat().st_nlink == 1 and digest(p) == expected.lower(), 'missing/drift: ' + file)


def legacy():
    check_file(LOCK, PIN)
    files = read(LOCK)
    for old, (path, checksum) in files.items():
        check_file(path, checksum)
    require(len({v[0] for v in files.values()}) == len(files), 'path collision')
    # Historical candidates have several different roots and checksum field names.
    for old, (path, _) in files.items():
        if not path.endswith('.json'):
            continue
        doc = read(path)
        if old.startswith('database/code-trace/') or old.endswith(('mkt03-local/candidate.json',)):
            base = 'database/'
        elif '/nd-product/' in old:
            base = DB
        else:
            base = old.rsplit('/', 1)[0] + '/'
        for item in doc.get('migrations', [doc]):
            for key, h in [('path', 'checksum'), ('rollbackPath', 'rollbackChecksum'), ('check', 'checksumCheck')]:
                if key in item:
                    require(files[base + item[key]][1] == item[h].lower(), 'reference drift ' + old)
        for name, h in doc.get('sha256', doc.get('files', {})).items():
            require(files[base + name][1] == h.lower(), 'candidate drift')
        for step in doc.get('steps', []):
            require(files[step['path']][1] == step['sha256'].lower(), 'step drift')
    return files


def ordered(entries):
    seen = set()
    for e in entries:
        v = e['version']
        require(e['provider'] == 'MySql' and e['direction'] == 'Forward', 'direction')
        require(v > max(seen, default='') and set(e['dependsOn']) <= seen, 'version conflict / dependency / cycle ' + v)
        seen.add(v)


def profile(name, files):
    database, *sources = PROFILES[name]
    entries = []
    for source in sources:
        path = files['database/' + source][0]
        for e in read(path)['migrations']:
            for key in ['path', 'rollbackPath']:
                if key in e:
                    e[key] = files['database/' + source.rsplit('/', 1)[0] + '/' + e[key] if '/' in source else 'database/' + e[key]][0][9:]
            e['policy'] = '专用安装器' if e['version'] == '20261229.301' else '备份恢复或补偿，禁止通用回退'
            entries.append(e)
    ordered(entries)
    return dict(database=database, trial=name in TRIALS, migrations=entries, source=files['database/' + sources[-1]][0])


# Reviewed persistent table/view namespace for the exact SQL bytes pinned by legacy().
# Keep no-object scripts explicit. Do not guess object names from descriptions or
# dynamic SQL. Procedures use a different namespace; unit.sql drops temporary a04_guard.
_ADMIN = """base_api base_app_log base_dict base_dict_type base_doc base_doc_image base_file
base_msg base_msg_type base_msg_user base_org base_permission base_permission_api base_pkg
base_pkg_permission base_print_template base_region base_role base_role_org base_role_permission
base_search_template base_task base_task_ext base_task_log base_tenant base_tenant_pkg base_user
base_user_org base_user_role base_user_staff base_view"""
_LOG = 'base_login_log base_operation_log'
_PERSISTENT = {
    'mysql/bootstrap/V20260916.001_bootstrap.sql': 'p0_schema_migration p0_release_metadata',
    'mysql/baseline/V20260916.002_platform_baseline.sql': _ADMIN + ' ' + _LOG,
    'mysql/dev/main.sql': _ADMIN,
    'mysql/dev/log.sql': _LOG,
    'mysql/dev/category.sql': 'pub_g0_category pub_g0_command',
    'mysql/dev/pub01.sql': 'pub_catalog_item pub_catalog_audit',
    'mysql/experiments/channel/channel.sql': 'mkt_ch_party mkt_ch_event mkt_ch_item mkt_ch_fact',
    'mysql/experiments/inventory/stocktake.sql': 'mkt_st_source mkt_st_task mkt_st_history mkt_st_receipt mkt_st_item',
    'mysql/experiments/marketing/design/main.sql': 'mkt_cd_head mkt_cd_revision mkt_cd_grant mkt_cd_receipt mkt_cd_access',
    'mysql/experiments/messaging/messages.sql': 'pub_outbox pub_inbox',
    'mysql/experiments/product/units/unit.sql': 'std_ur_scope std_ur_line std_ur_command std_ur_event',
    'mysql/experiments/traceability/001.up.sql': 'mkt_ct_case mkt_ct_event mkt_ct_receipt',
    **{'mysql/experiments/collection/access/' + file: objects for file, objects in {
        '001.main.sql': 'pub_worker_lease mdm_product mdm_mapping_revision mdm_product_mapping dq_issue std_projection_applied',
        '001.ods.sql': 'int_source_object int_checkpoint int_run ods_batch ods_stage ods_observation int_projection_work v_nd_history v_nd_last',
        '002.main.sql': '',  # indexes
        '002.ods.sql': '',
        '003.main.sql': '',  # API metadata
        '004.main.sql': 'std_nd_fact int_nd_task int_nd_command mdm_nd_link int_nd_setting',
        '004.ods.sql': '',  # index
        '005.main.sql': 'int_nd_access std_nd_rebuild',
        '005.ods.sql': 'int_nd_guard',
        '006.main.sql': 'std_nd_slice v_nd_fact',
        '006.ods.sql': '',  # procedure replacement
        '007.main.sql': 'mdm_nd_effect int_nd_duty int_nd_policy int_nd_roster int_nd_plan',
        '007.ods.sql': 'int_nd_floor int_nd_permit',
        '008.main.sql': 'int_nd_policy_log',
    }.items()},
}


def identifier(value):
    # The managed lane uses portable ASCII names on Windows MySQL.
    require(re.fullmatch(r'(?:[A-Za-z0-9_]+|\x60[A-Za-z0-9_]+\x60)', value), 'invalid object identifier')
    return value.strip(chr(96)).lower()


def namespace(plan):
    # A profile is a separate installation even when two labs use admincore_host.
    objects = {}
    for entry in plan['migrations']:
        if 'checkHash' in entry:  # addition() proved exactly one matching CREATE TABLE
            names = [entry['name']]
        else:
            path = entry['path']
            require(path in _PERSISTENT, 'review required: missing object registry ' + path)
            names = _PERSISTENT[path].split()
        for name in names:
            key = identifier(name)
            require(key not in objects, 'duplicate historical object ' + key)
            objects[key] = entry['version']
    # P0MigrationExecutor.EnsureHistory also runs for chains without bootstrap (ODS).
    objects.setdefault('p0_schema_migration', 'P0MigrationExecutor.EnsureHistory')
    return objects


def available(plan, info):
    require(plan['database'] == info['database'], 'database mismatch')
    existing = namespace(plan).get(identifier(info['name']))
    if existing is not None:
        raise ValueError('duplicate table/view {profile}/{database}.{name} at '.format(**info) + existing)


def new_migration(plans, args):
    plan = plans[args[0]]
    info = fields(*args, plan['migrations'][-1]['version'])
    available(plan, info)
    generate(info)


def fields(profile, module, version, name, task, previous):
    require(profile in PROFILES and profile != 'platform' and module in MODULES, 'scope')
    require(re.fullmatch(r'\d{8}\.\d{3}', version) and version > previous, 'version')
    datetime.datetime.strptime(version[:8], '%Y%m%d')
    require(re.fullmatch('[a-z][a-z0-9_]{2,47}', name) and re.fullmatch('[A-Za-z0-9_-]{2,64}', task), 'name/task')
    require(not name.startswith(('base_', 'p0_', 'mysql_', 'sys_')), 'reserved table')
    return dict(profile=profile, module=module, version=version, name=name, task=task,
                previous=previous, database=PROFILES[profile][0])


def paths(info):
    stem = '{module}/{profile}/V{version}_{name}'.format(**info)
    prefix = 'experiments/additions' if info['profile'] in TRIALS else 'migrations'
    return {kind: DB + folder + '/' + stem + '.' + kind + '.sql'
            for kind, folder in [('up', prefix), ('down', 'rollback'), ('check', 'verification')]}


def statements(name):
    return {'up': f'CREATE TABLE {name} (id BIGINT NOT NULL PRIMARY KEY) ENGINE=InnoDB;',
            'down': f'DROP TABLE {name};',
            'check': "SELECT COUNT(*) = 1 FROM information_schema.statistics WHERE table_schema = DATABASE() "
                     f"AND table_name = '{name}' AND index_name = 'PRIMARY' AND column_name = 'id';"}


def descriptor(info):
    return DB + 'manifests/{profile}/V{version}_{name}.json'.format(**info)


def generate(info):
    template = Path(DB + 'templates/migration.sql.txt').read_text('utf8')
    files = paths(info)
    for file in [*files.values(), descriptor(info)]:
        require(not safe(file).exists(), 'occupied')
    for kind, file in files.items():
        p = Path(file)
        p.parent.mkdir(parents=True, exist_ok=True)
        with p.open('x', encoding='utf8', newline='\n') as stream:
            stream.write(template.format(**info, statement=statements(info['name'])[kind]))
    p = Path(descriptor(info))
    p.parent.mkdir(parents=True, exist_ok=True)
    with p.open('x', encoding='utf8', newline='\n') as stream:
        json.dump(dict(**info, risk='high', policy='empty-table-only',
                       hashes={k:digest(v) for k,v in files.items()}), stream, indent=2)
        stream.write('\n')


def addition(path, plans):
    d = read(safe(path))
    name = d['profile']
    chain = plans[name]['migrations']
    info = fields(name, d['module'], d['version'], d['name'], d['task'], chain[-1]['version'])
    require(d == dict(**info, risk='high', policy='empty-table-only', hashes=d['hashes'])
            and descriptor(info) == path, 'registration or dependency')
    require(set(d['hashes']) == {'up','down','check'}, 'artifact roles')
    available(plans[name], info)
    files = paths(info)
    for kind, file in files.items():
        check_file(file, d['hashes'][kind])
        sql = Path(file).read_bytes().decode('utf8')
        require('\r' not in sql and sql.startswith('-- 迁移版本 '+d['version']) and
                all(k in sql for k in [d['module'], d['database'], d['previous'], d['task'], '高风险',
                                       '变更目的', '影响范围', '验证方法', '回退或补偿', '执行说明']), 'header')
        require(not re.search(r'(?i)(password|secret|token|pwd|连接串|私钥)\s*[:=]|-----BEGIN|://',sql), 'credential')
        body = re.sub(r'^-- [^\n]*', '', sql, flags=re.M).strip()
        # Fail closed. Only a single additive DDL with a matching, deterministic check
        # may enter this self-service lane. Data changes require a reviewed extension.
        if kind == 'up':
            require(re.fullmatch(r'CREATE TABLE '+d['name']+r' \(id BIGINT NOT NULL PRIMARY KEY'
                                 r'(?:,\s*[a-z][a-z0-9_]* (?:BIGINT|INT|DATETIME|VARCHAR\([1-9]\d{0,3}\))(?: NOT NULL)?)*'
                                 r'\) ENGINE=InnoDB;',body), 'unsupported / high-risk SQL')
        else:
            require(body == statements(d['name'])[kind], 'unsafe check/rollback')
    chain.append(dict(version=d['version'], name=d['name'], provider='MySql', direction='Forward',
                      dependsOn=[d['previous']], path=files['up'][9:], checksum=d['hashes']['up'],
                      rollbackPath=files['down'][9:], rollbackChecksum=d['hashes']['down'],
                      check=files['check'][9:], checkHash=d['hashes']['check'], policy=d['policy']))
    ordered(chain)
    return set(files.values())


def scan(plans, files):
    registered_history = {v[0] for v in files.values()}
    registered = registered_history | {LOCK}
    for p in sorted(Path(DB+'manifests').glob('*/*.json')):
        file = p.as_posix()
        registered.add(file)
        registered.update(addition(file, plans))
    parents = {q for file in registered for q in Path(file).parents} | {Path(DB+'templates')}
    for p in Path('database').rglob('*'):
        safe(p.as_posix())
        if p.is_dir():
            require(p in parents, 'unregistered directory '+p.as_posix())
        else:
            require(p.suffix == '.md' or p.as_posix() in registered or
                    p.as_posix() == DB+'templates/migration.sql.txt', 'unregistered '+p.as_posix())
    for root, dirs, names in os.walk('.'):
        dirs[:] = [d for d in dirs if d not in {'.git','node_modules','bin','obj','dist','artifacts','TestResults','.pnpm-store'}]
        for name in names:
            if name.lower().endswith('.sql'):
                require((Path(root)/name).as_posix() in registered, 'unregistered SQL outside catalog')


def git(*args):
    try:
        return subprocess.check_output(['git', '--no-replace-objects', *args], stderr=subprocess.DEVNULL).decode('utf8')
    except (OSError, subprocess.CalledProcessError) as exc:
        raise ValueError('Git history unavailable or unrelated: ' + args[0]) from exc


def commit(value):
    require(isinstance(value, str) and re.fullmatch(r'[0-9a-f]{40}', value) and value != '0'*40,
            'need trusted full baseline SHA')
    require(git('rev-parse', '--verify', value+'^{commit}').strip() == value, 'baseline is not a commit')
    return value


def event_base(env, event, head):
    require(env['GITHUB_SHA'] == head, 'checkout does not match event')
    kind, ref = env['GITHUB_EVENT_NAME'], env['GITHUB_REF']
    repo = env['GITHUB_REPOSITORY']
    require(repo == event['repository']['full_name'] and
            git('remote', 'get-url', 'origin').strip().removesuffix('.git').lower() ==
            ('https://github.com/' + repo).lower(), 'repository mismatch')
    if kind == 'pull_request':
        require(ref == 'refs/pull/{}/merge'.format(event['number']), 'wrong PR ref')
        pr = event['pull_request']
        target = pr['base']
        require(target['ref'] == env['GITHUB_BASE_REF'] and target['repo']['full_name'] == env['GITHUB_REPOSITORY'],
                'wrong target branch or repository')
        base, tip = target['sha'], pr['head']['sha']
        commit(tip)
        # Default Actions checkout is a synthetic merge; a head checkout must
        # already contain the exact target (checked by the ancestry test below).
        require(head == tip or git('rev-list', '--parents', '-n', '1', head).split() == [head, base, tip],
                'unexpected PR merge parents')
        return base
    if kind == 'push' and ref.startswith('refs/heads/'):
        require(ref == event['ref'] and ref.removeprefix('refs/heads/') in {'main', 'master', 'dev', 'develop'}
                and head == event['after'] and not any(event.get(k) for k in ('created','deleted','forced')),
                'untrusted branch push')
        return event['before']
    require(kind in ('schedule', 'workflow_dispatch') or (kind == 'push' and ref.startswith('refs/tags/')),
            'unknown CI baseline source')
    if kind == 'push':
        require(ref == event['ref'] and ref.startswith('refs/tags/v') and
                head == event['after'] and not event.get('deleted') and not event.get('forced'),
                'untrusted tag push')
    elif kind == 'workflow_dispatch':
        require(event['ref'] in (ref, ref.split('/', 2)[-1]), 'dispatch ref mismatch')
    else:
        require(ref == 'refs/heads/' + event['repository']['default_branch'], 'schedule ref mismatch')
    # A tag's "before" is not the protected branch tip. Never guess HEAD^.
    return env.get('HWJY_DB_BASELINE_SHA')


def protected_tree(revision):
    result = {}
    for record in git('ls-tree', '-r', '-z', revision, '--', 'database').split('\0'):
        if not record:
            continue
        meta, path = record.split('\t', 1)
        if path.endswith(('.sql', '.json')):
            mode, kind, oid = meta.split()
            require(mode == '100644' and kind == 'blob', 'unexpected migration mode ' + path)
            result[path] = oid
    return result


def file_oid(path):
    data = safe(path).read_bytes()
    return hashlib.sha1(b'blob %d\0' % len(data) + data, usedforsecurity=False).hexdigest()


def compare_tree(protected, candidate, files):
    # Only a byte-identical, one-way move listed in the SHA-256-pinned map is
    # allowed. A missing descriptor or any rewritten digest is itself a failure.
    for path, oid in protected.items():
        mapped = files.get(path, (path,))[0]
        if candidate is None:
            actual = file_oid(mapped) if Path(mapped).is_file() else None
        else:
            actual = candidate.get(path, candidate.get(mapped))
        require(actual == oid, 'protected migration changed or missing: ' + path)


def history(files, baseline=None, integration=False):
    ci = os.environ.get('GITHUB_ACTIONS') == 'true'
    strict = integration or ci
    if not Path('.git').exists():
        require(not strict and baseline is None, 'trusted history requires Git checkout')
        return 'LOCAL 无 Git，仅离线清单检查，未完成整合校验'
    head = git('rev-parse', '--verify', 'HEAD').strip()
    current = protected_tree(head)
    compare_tree(current, None, files)
    base, scope = trusted_base(head, baseline, integration)
    if base != head:
        compare_tree(protected_tree(base), current, files)
    return scope


def trusted_base(head, baseline=None, integration=False):
    ci = os.environ.get('GITHUB_ACTIONS') == 'true'
    strict = integration or ci
    if ci:
        source = event_base(os.environ, read(os.environ['GITHUB_EVENT_PATH']), head)
        require(baseline is None or baseline == source, 'baseline conflicts with CI event')
        baseline = source
    else:
        target = git('for-each-ref', '--format=%(objectname)', 'refs/heads/develop').strip()
        if strict:
            require(commit(baseline) == commit(target), 'expected current local develop SHA')
        elif baseline is None:
            if not target:
                return head, 'LOCAL 无本地 develop，仅工作区与 HEAD，未完成整合校验'
            baseline = git('merge-base', head, commit(target)).strip()
    base = commit(baseline)
    if base == head:
        require(not strict, 'integration requires an independent trusted baseline, not HEAD')
        return head, 'LOCAL 基线与 HEAD 相同，仅核对未提交改动，未完成跨提交整合校验'
    git('merge-base', '--is-ancestor', base, head)
    return base, ('INTEGRATION' if strict else 'LOCAL') + ' baseline=' + base + ' HEAD=' + head


def validate(baseline=None, integration=False, report=False):
    files = legacy()
    plans = {name:profile(name,files) for name in PROFILES}
    for plan in plans.values():
        namespace(plan)
    scan(plans, files)
    scope = history(files, baseline, integration)
    if report:
        print(scope)
    return plans


if __name__ == '__main__':
    os.chdir(ROOT)
    sys.stdout.reconfigure(encoding='utf8')
    try:
        action, *args = sys.argv[1:]
        if action == 'validate':
            import argparse
            parser = argparse.ArgumentParser(allow_abbrev=False)
            parser.add_argument('--baseline-sha')
            parser.add_argument('--integration', action='store_true')
            options = parser.parse_args(args)
            plans = validate(options.baseline_sha, options.integration, report=True)
        else:
            plans = validate()
        if action == 'new':
            new_migration(plans, args)
            plans = validate()
            print('已登记，人工复核高风险 DDL、空表回退及摘要')
        elif action == 'compile':
            print(json.dumps(plans[args[0]]))
        elif action == 'list':
            for key, plan in plans.items():
                print(key, plan['database'], '实验' if plan['trial'] else '基础/开发', plan['source'],
                      '→'.join(m['version'] for m in plan['migrations']))
            active = {p['source'] for p in plans.values()}
            for path, _ in read(LOCK).values():
                if path.endswith('.json') and path not in active:
                    doc = read(path)
                    print('只供专用流程/历史核验',path,doc.get('database',doc.get('schema','见目录对照表')))
        elif action == 'validate':
            print('PASS 历史字节、清单、依赖、目录和登记校验。提示：实验清单与发布隔离。')
            for key, p in plans.items():
                for e in p['migrations']:
                    if 'check' in e:
                        print('REVIEW 高风险 DDL 及空表退回',key,e['version'])
        else:
            raise ValueError('unknown command')
    except (ValueError, OSError, KeyError, TypeError, IndexError) as exc:
        print('BLOCK', str(exc) if type(exc) is ValueError else type(exc).__name__, file=sys.stderr)
        sys.exit(1)
