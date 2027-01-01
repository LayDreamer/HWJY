"""Negative cases run in a private copy containing only the pinned catalog inputs."""
import json
import os
from pathlib import Path
import shutil
import tempfile
import unittest
import re
from unittest.mock import patch
import catalog as c


class CatalogTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        os.chdir(c.ROOT)
        cls.temp = tempfile.TemporaryDirectory()
        cls.addClassCleanup(cls.temp.cleanup)
        cls.addClassCleanup(os.chdir, c.ROOT)
        for file in [c.LOCK, c.DB+'templates/migration.sql.txt', *(v[0] for v in c.legacy().values())]:
            out = Path(cls.temp.name)/file
            out.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(file, out)
        os.chdir(cls.temp.name)
        env = patch.dict(os.environ, GITHUB_ACTIONS='false')
        env.start()
        cls.addClassCleanup(env.stop)
        cls.info = c.fields('main','product','20270101.001','migration_probe','DB-TEST','20261227.003')
        c.generate(cls.info)
        cls.files = c.paths(cls.info)
        cls.row = Path(c.descriptor(cls.info))

    def modify(self, file, transform):
        path = Path(file)
        data = path.read_bytes()
        self.addCleanup(path.write_bytes, data)
        path.write_bytes(transform(data))

    def reject(self):
        with self.assertRaises((ValueError, KeyError, FileNotFoundError)):
            c.validate()

    def test_valid_addition_and_release_boundary(self):
        plans = c.validate()
        self.assertEqual(plans['main']['migrations'][-1]['version'], '20270101.001')
        self.assertEqual(len(plans['platform']['migrations']), 2)
        self.assertTrue(all(p['trial'] for k,p in plans.items() if k in c.TRIALS))

    def test_missing_manifest(self):
        file = Path(c.DB+'dev-log.json')
        self.addCleanup(file.write_bytes, file.read_bytes())
        file.unlink()
        self.reject()

    def test_protected_bytes(self):
        self.modify(c.DB+'dev/main.sql', lambda b:b+b' ')
        self.reject()

    def test_unregistered(self):
        file = Path(c.DB+'dev/free.sql')
        file.write_text('SELECT 1;')
        self.addCleanup(file.unlink)
        self.reject()

    def test_task_directory(self):
        folder = Path(c.DB+'a99')
        folder.mkdir()
        self.addCleanup(folder.rmdir)
        self.reject()

    def test_release_expansion(self):
        self.modify(c.DB+'manifest.json', lambda b:b.replace(b'baseline/',b'experiments/'))
        self.reject()

    def test_missing_dependency(self):
        self.modify(self.row, lambda b:b.replace(b'20261227.003',b'20261227.009'))
        self.reject()

    def test_cycle(self):
        self.modify(self.row, lambda b:b.replace(b'20261227.003',b'20270101.001'))
        self.reject()

    def test_duplicate_version(self):
        c.generate(dict(self.info,name='migration_second'))
        for path in [*c.paths(dict(self.info,name='migration_second')).values(),
                     c.descriptor(dict(self.info,name='migration_second'))]:
            self.addCleanup(Path(path).unlink)
        self.reject()

    def test_wrong_scope(self):
        self.modify(self.row, lambda b:b.replace(b'admincore_host',b'admincore_log'))
        self.reject()

    def test_illegal_filename(self):
        with self.assertRaises(ValueError):
            c.fields('main','product','20270101.002','../Bad','TEST','20270101.001')

    def test_wrong_case(self):
        path = Path(self.files['check'])
        target = path.with_name(path.name.upper())
        path.rename(target)
        self.addCleanup(target.rename,path)
        self.reject()

    def test_missing_down(self):
        self.modify(self.files['down'],lambda b:b'')
        self.reject()

    def test_missing_check(self):
        self.modify(self.files['check'],lambda b:b'')
        self.reject()

    def test_forbidden_even_with_new_hash(self):
        for kind, sql in [('up','USE other;'),('down','DROP TABLE base_user;'),
                          ('check','DELETE FROM base_user;'),('up','-- token=fixture'),
                          ('up','ALTER TABLE x MODIFY n INT;'),('up','UPDATE t SET x=1;'),
                          ('up','CREATE TABLE a.b(id INT);'),('up','TRUNCATE x;')]:
            with self.subTest(sql=sql):
                path = Path(self.files[kind])
                old, row = path.read_bytes(), self.row.read_bytes()
                try:
                    path.write_bytes(old + sql.encode())
                    data = c.read(self.row)
                    data['hashes'][kind] = c.digest(path)
                    self.row.write_text(json.dumps(data),'utf8')
                    self.reject()
                finally:
                    path.write_bytes(old)
                    self.row.write_bytes(row)


class IsolatedCatalog(unittest.TestCase):
    def setUp(self):
        os.chdir(c.ROOT)
        root = Path(self.enterContext(tempfile.TemporaryDirectory()))
        self.addCleanup(os.chdir, c.ROOT)
        self.enterContext(patch.dict(os.environ, GITHUB_ACTIONS='false'))
        self.history = c.legacy()
        for f in [c.LOCK, c.DB+'templates/migration.sql.txt', *(v[0] for v in self.history.values())]:
            out = root / f
            out.parent.mkdir(parents=True, exist_ok=True)
            shutil.copyfile(f, out)
        os.chdir(root)

    def add(self, name, profile='main', version='20270101.001'):
        c.new_migration(c.validate(), [profile, 'product', version, name, 'DB-TEST'])


class ObjectTests(IsolatedCatalog):
    def test_known_tables_rejected_before_writing(self):
        before = set(Path('database').rglob('*'))
        for name, profile in [('pub_g0_category','main'), ('pub_g0_command','main'),
                              ('mdm_mapping_revision','collection'), ('std_ur_event','units'),
                              ('pub_inbox','messaging'), ('v_nd_last','ods'), ('v_nd_fact','collection')]:
            with self.subTest(name=name), self.assertRaisesRegex(ValueError, 'duplicate table/view'):
                self.add(name, profile)
            self.assertEqual(before, set(Path('database').rglob('*')))

    def test_manual_registration_rejected_even_with_valid_hashes(self):
        c.generate(c.fields('main','product','20270101.001','pub_g0_command','DB-TEST','20261227.003'))
        with self.assertRaisesRegex(ValueError, 'duplicate table/view'):
            c.validate()

    def test_new_then_duplicate_in_same_chain(self):
        self.add('fresh_probe')
        with self.assertRaisesRegex(ValueError, 'duplicate table/view'):
            self.add('fresh_probe', version='20270101.002')
        c.generate(c.fields('main','product','20270101.002','fresh_probe','DB-TEST','20270101.001'))
        with self.assertRaisesRegex(ValueError, 'duplicate table/view'):
            c.validate()

    def test_isolated_databases_and_labs(self):
        self.add('pub_g0_category','log')
        self.add('fresh_probe','inventory')
        self.add('fresh_probe','catalog')  # same DB name, different installation
        self.add('pub_catalog_item','main')
        plans = c.validate()
        for name in ('log','inventory','catalog','main'):
            self.assertEqual('20270101.001', plans[name]['migrations'][-1]['version'])

    def test_identifier_normalization_and_scope(self):
        self.assertEqual(c.identifier(chr(96)+'PuB_G0_Command'+chr(96)), 'pub_g0_command')
        with self.assertRaises(ValueError):
            c.identifier('other.pub_g0_command')
        with self.assertRaisesRegex(ValueError, 'database mismatch'):
            c.available(c.validate()['main'], {'database': 'admincore_log', 'name':'good_table'})

    def test_executor_history_without_bootstrap(self):
        objects = c.namespace(c.validate()['ods'])
        self.assertEqual(objects['p0_schema_migration'], 'P0MigrationExecutor.EnsureHistory')
        self.assertNotIn('p0_release_metadata', objects)

    def test_unreviewed_script_never_guessed(self):
        with patch.dict(c._PERSISTENT):
            del c._PERSISTENT['mysql/dev/category.sql']
            with self.assertRaisesRegex(ValueError, 'missing object registry'):
                c.validate()

    def test_registry_matches_all_pinned_declarations(self):
        # Independent cross-check for these audited scripts only. Never compile
        # executable scope from a regex, descriptions or database-wide guesses.
        paths = {e['path'] for p in c.validate().values() for e in p['migrations']}
        self.assertEqual(paths, set(c._PERSISTENT))
        for path in paths:
            sql = Path('database', path).read_text('utf-8-sig')
            tables = re.findall(r'(?i)\bCREATE\s+TABLE\s+(?:IF\s+NOT\s+EXISTS\s+)?([\x60\w]+)\s*\(', sql)
            views = re.findall(r'(?i)\bVIEW\s+([\x60\w]+)\s+AS\b', sql)
            self.assertCountEqual([c.identifier(x) for x in tables + views], c._PERSISTENT[path].split(), path)


class HistoryTests(IsolatedCatalog):
    # Simulate immutable Git object trees. No repository, commits or refs are created.
    base, head, tip = 'a'*40, 'b'*40, 'c'*40

    def setUp(self):
        super().setUp()
        self.info = c.fields('main','product','20270101.001','fresh_probe','DB-TEST','20261227.003')
        c.generate(self.info)
        self.files = c.paths(self.info)
        self.row = c.descriptor(self.info)
        self.original = self.snapshot()
        self.current = self.original.copy()
        Path('.git').mkdir()
        self.enterContext(patch.object(c, 'git', side_effect=self.simulate))

    def snapshot(self):
        return {p:c.file_oid(p) for p in [*self.files.values(),self.row]}

    def simulate(self, command, *args):
        if command == 'remote':
            return 'https://github.com/org/test.git'
        if command == 'rev-parse':
            return self.head if args[-1] == 'HEAD' else args[-1].split('^')[0]
        if command == 'ls-tree':
            tree = {self.base:self.original, self.head:self.current}[args[2]]
            return ''.join('100644 blob '+oid+'\t'+p+'\0' for p,oid in tree.items())
        if command == 'merge-base':
            self.assertIn(args, [('--is-ancestor',self.base,self.head),(self.head,self.base)])
            return self.base
        if command == 'for-each-ref':
            return self.base
        if command == 'rev-list':
            return ' '.join([self.head,self.base,self.tip])
        self.fail('unexpected Git operation '+command)

    def rewrite(self, role):
        path = Path(self.files[role])
        path.write_bytes(path.read_bytes()+b'\n')
        doc = c.read(self.row)
        doc['hashes'][role] = c.digest(path)
        Path(self.row).write_text(json.dumps(doc), 'utf8')

    def test_worktree_cannot_edit_head(self):
        self.rewrite('up')
        with self.assertRaisesRegex(ValueError, 'protected migration'):
            c.validate()

    def test_candidate_rehashed_scripts(self):
        original = {p:Path(p).read_bytes() for p in self.original}
        for kind in self.files:
            with self.subTest(kind=kind):
                for path, data in original.items():
                    Path(path).write_bytes(data)
                self.rewrite(kind)
                self.current = self.snapshot()
                with self.assertRaisesRegex(ValueError, 'protected migration'):
                    c.validate(self.base, integration=True)
                self.assertNotEqual(self.current[self.files[kind]], self.original[self.files[kind]])

    def test_candidate_descriptor_only(self):
        Path(self.row).write_bytes(Path(self.row).read_bytes()+b'\n')
        self.current = self.snapshot()
        with self.assertRaisesRegex(ValueError, 'protected migration'):
            c.validate()  # local merge-base with develop

    def test_removed_or_renumbered_in_commit_even_if_restored_in_worktree(self):
        for path in self.original:
            with self.subTest(path=path):
                self.current = self.original.copy()
                self.current[path.replace('.001_', '.002_')] = self.current.pop(path)
                with self.assertRaisesRegex(ValueError, 'protected migration'):
                    c.validate(self.base, integration=True)
                self.current.clear()
                with self.assertRaisesRegex(ValueError, 'protected migration'):
                    c.validate(self.base, integration=True)

    def test_append_only_candidate(self):
        self.add('second_probe', version='20270101.002')
        info = dict(self.info, name='second_probe', version='20270101.002')
        self.current.update({p:c.file_oid(p) for p in [*c.paths(info).values(),c.descriptor(info)]})
        self.assertEqual(c.validate(self.base, integration=True)['main']['migrations'][-1]['name'], 'second_probe')

    def test_registered_move_requires_identical_bytes(self):
        self.original = {old:c.file_oid(new) for old,(new,_) in self.history.items() if old != new}
        self.current = {self.history[old][0]:oid for old,oid in self.original.items()}
        self.assertEqual(len(self.current),111)  # 112th move is a Markdown note
        c.validate(self.base, integration=True)
        self.original[next(iter(self.original))] = 'f'*40
        with self.assertRaisesRegex(ValueError, 'protected migration'):
            c.validate(self.base, integration=True)

    def test_missing_self_and_unknown_baseline_block_integration(self):
        for sha in (None, self.tip, self.head, '0'*40, 'develop', 'invalid'):
            with self.subTest(sha=sha), self.assertRaises(ValueError):
                c.validate(sha, integration=True)
        def unrelated(command, *args):
            if command == 'merge-base':
                raise ValueError('unrelated')
            return self.simulate(command, *args)
        with patch.object(c, 'git', side_effect=unrelated):
            with self.assertRaisesRegex(ValueError, 'unrelated'):
                c.validate(self.base, integration=True)
        with patch.object(c,'git',side_effect=ValueError('unavailable')):
            with self.assertRaises(ValueError):
                c.validate(self.base, integration=True)
        Path('.git').rmdir()
        with self.assertRaises(ValueError):
            c.validate(integration=True)
        self.assertIn('LOCAL', c.history(self.history))

    def test_actions_events(self):
        env = dict(GITHUB_ACTIONS='true', GITHUB_SHA=self.head, GITHUB_REPOSITORY='org/test',
                   GITHUB_REF='refs/heads/develop', GITHUB_BASE_REF='develop', GITHUB_EVENT_PATH='event.json')
        pr = dict(number=11, pull_request=dict(base=dict(sha=self.base, ref='develop', repo=dict(full_name='org/test')),
                                    head=dict(sha=self.tip)))
        push = dict(before=self.base, after=self.head, ref=env['GITHUB_REF'])
        for kind,event in [('pull_request',pr),('push',push),('schedule',{}),('workflow_dispatch',{})]:
            event.update(repository=dict(full_name='org/test', default_branch='develop'))
            if kind == 'workflow_dispatch':
                event.update(ref='develop')
            context = dict(env, GITHUB_REF='refs/pull/11/merge') if kind == 'pull_request' else env
            with self.subTest(kind=kind), patch.dict(os.environ, **context, GITHUB_EVENT_NAME=kind,
                                                    HWJY_DB_BASELINE_SHA=self.base):
                Path('event.json').write_text(json.dumps(event))
                c.validate()
                with self.assertRaises(ValueError):
                    c.validate(self.tip)
        with patch.dict(os.environ, **dict(env, GITHUB_REF='refs/tags/v1'), GITHUB_EVENT_NAME='push',
                        HWJY_DB_BASELINE_SHA=self.base):
            Path('event.json').write_text(json.dumps(dict(push, ref='refs/tags/v1', before='0'*40)))
            c.validate()
        tag = dict(push, ref='refs/tags/v1', before='0'*40)
        for changes in [dict(HWJY_DB_BASELINE_SHA=''), dict(GITHUB_SHA=self.tip),
                        dict(GITHUB_REPOSITORY='other/fork'),dict(GITHUB_REF='refs/tags/v2')]:
            ctx = dict(env,GITHUB_REF=tag['ref'],GITHUB_EVENT_NAME='push',HWJY_DB_BASELINE_SHA=self.base)
            with self.subTest(changes=changes), patch.dict(os.environ, **(ctx | changes)), self.assertRaises(ValueError):
                c.validate()
        for branch in ('dev','master','main','develop'):
            ref='refs/heads/'+branch
            Path('event.json').write_text(json.dumps(dict(push,ref=ref)))
            with patch.dict(os.environ, **dict(env,GITHUB_REF=ref), GITHUB_EVENT_NAME='push',
                            HWJY_DB_BASELINE_SHA=''):
                c.validate()
        bad_pr = dict(pr, pull_request=dict(pr['pull_request'],head=dict(sha=self.base)))
        for kind,event in [('push',dict(push,forced=True)), ('push',dict(push,before='0'*40)),
                           ('pull_request',bad_pr),
                           ('schedule',{})]:
            event.update(repository=dict(full_name='org/test', default_branch='develop'))
            if kind == 'workflow_dispatch':
                event.update(ref='develop')
            context = dict(env, GITHUB_REF='refs/pull/11/merge') if kind == 'pull_request' else env
            with self.subTest(kind=kind), patch.dict(os.environ, **context, GITHUB_EVENT_NAME=kind,
                                                    HWJY_DB_BASELINE_SHA=''):
                Path('event.json').write_text(json.dumps(event))
                with self.assertRaises(ValueError):
                    c.validate()


if __name__ == '__main__':
    unittest.main()
