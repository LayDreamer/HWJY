"""No writes to the repository, fixtures only below the process temp directory."""
import os
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

import engineering as rules
sys.path.insert(0,str(rules.ROOT/'tools/build'))
import outputs


class Policy(unittest.TestCase):
    def test_cases(self):
        cases=[
            ('unowned/doc.md','','top'),
            ('tools/common/missing.ps1','','unregistered-tool'),
            ('tools/B99/run.py','','task-dir'),
            ('src/a.cs', 'D:'+ '/Code/Personal', 'absolute'),
            ('src/a.cs', 'Worktrees'+'/old/Source', 'history'),
            ('tools/other/run.py','', 'uncategorized'),
            ('docs/index.md', '[missing]'+'(broken.md)', 'broken-link'),
            ('src/a.csproj','<ProjectReference Include="absent.csproj"/>','broken-link'),
            ('config.example.json','{','invalid-json'),
            ('config.example.json','{"password":'+'"synthetic"}','secret'),
            ('.env.example','SERVICE_TOKEN='+'synthetic','secret'),
            ('src/Example.Tests/Example.Tests.csproj','', 'unregistered-test'),
            ('tools/common/run.ps1','dotnet build', 'child'),
            ('tools/common/run.py','subprocess.'+'run(["example"])', 'child'),
            ('tools/common/run.py','docker system '+'prune','cleanup'),
            ('src/a.cs','WriteAllText("src'+'/out.log")','source-output'),
            ('src/a.cs','../'+'../Runtime/example','shared-write'),
            ('src/logs/file.log','','resource')
        ]
        for name,data,expected in cases:
            with self.subTest(rule=expected):
                self.assertIn(expected,list(rules.inspect(name,data,{},'',rules.ROOT)))
        self.assertFalse(list(rules.inspect('tools/common/x.py','print(1)',{'tools/common/x.py':'验证'},'',rules.ROOT)))
        print('policy cases',len(cases)+1)

    def test_committed(self):
        base=rules.comparison(rules.ROOT,rules.git(rules.ROOT,'rev-parse','HEAD^').strip())
        self.assertNotEqual(base,rules.git(rules.ROOT,'rev-parse','HEAD').strip())
        paths=rules.git(rules.ROOT,'diff','--name-only',base,'HEAD','--').splitlines()
        self.assertTrue(paths)
        self.assertTrue(set(paths).issubset(rules.candidate_paths(rules.ROOT,base)))
        with self.assertRaises(ValueError):
            rules.comparison(rules.ROOT,'refs/heads/unknown-nonexistent-comparison')

    def test_control_flow(self):
        def findings(code):
            return set(rules.inspect('tools/common/sample.ps1',code,{},'',rules.ROOT))
        self.assertNotIn('absolute',findings('tables/users/cases'))
        self.assertIn('absolute',findings('root="/'+'home/person/config"'))
        self.assertIn('child',findings('dotnet build\nnode next\nif($LASTEXITCODE){throw}'))
        self.assertNotIn('child',findings('dotnet build\n'+'# comment\n'*10+'if($LASTEXITCODE){throw}'))

    def test_registered_project_execution(self):
        project='src/Feature.Tests/Feature.Tests.csproj'
        with tempfile.TemporaryDirectory() as folder:
            root=Path(folder)
            file=root/project
            file.parent.mkdir(parents=True)
            file.write_text('<Project><IsTestProject>true</IsTestProject></Project>')
            with self.assertRaises(ValueError):
                rules.independent_projects(root,[project],'missing')
            self.assertEqual([project],rules.independent_projects(root,[project],'|'+project+'|说明|运行|合成|'))
            self.assertEqual([],rules.independent_projects(root,[],''))
        self.assertNotIn('task-dir', rules.inspect('tools/App2/file.cs','',{},'',rules.ROOT,True,{'App2'}))
        for sample in ('tools/B99/notes.md','tools/Task25/dummy.json'):
            self.assertIn('task-dir', rules.inspect(sample,'',{},'',rules.ROOT))
        with self.assertRaises(ValueError):
            rules.registry_rows('|'+chr(96)+'tools/common/demo.py'+chr(96)+'|缺参数|')

    def test_shared_baseline(self):
        from unittest.mock import patch
        import json
        head=rules.git(rules.ROOT,'rev-parse','HEAD').strip()
        parent=rules.git(rules.ROOT,'rev-parse','HEAD^').strip()
        with tempfile.TemporaryDirectory() as folder:
            event=Path(folder)/'event.json'
            tag='refs/tags/v-test'
            event.write_text(json.dumps(dict(repository=dict(full_name='org/test'),ref=tag,
                                             before='0'*40,after=head)))
            env=dict(GITHUB_ACTIONS='true',GITHUB_SHA=head,GITHUB_REPOSITORY='org/test',
                     GITHUB_REF=tag,GITHUB_EVENT_NAME='push',GITHUB_EVENT_PATH=str(event))
            real=rules.catalog.git
            def local(*args):
                if args[0]=='remote':
                    return 'https://github.com/org/test'
                return real(*args)
            with patch.dict(os.environ,**env), patch.object(rules.catalog,'git',side_effect=local):
                for checkpoint in ('',head,'invalid',parent):
                    os.environ['HWJY_DB_BASELINE_SHA']=checkpoint
                    if checkpoint==parent:
                        self.assertEqual(parent,rules.comparison(rules.ROOT))
                    else:
                        with self.assertRaises(ValueError):
                            rules.comparison(rules.ROOT)

    def test_clean(self):
        with tempfile.TemporaryDirectory(prefix='隔离 clean ') as d:
            root=Path(d).resolve()
            rel=Path('src/Sample/bin/Release/net10.0/Sample.pdb')
            allowed={rel}
            p=root/rel
            p.parent.mkdir(parents=True)
            outputs.manage(root,allowed,'before')
            p.write_bytes(b'BSJBtest')
            outputs.manage(root,allowed,'record')
            outputs.manage(root,allowed,'preview')
            self.assertTrue(p.exists())
            ledger=root/outputs.LEDGER
            original=ledger.read_text()
            for protected in ['../foreign','Runtime/DevSigning/a.snk','database/schema.sql','uploads/a.txt','Evidence/a','../neighbor/Source/a']:
                ledger.write_text(original.replace(rel.as_posix(),protected))
                with self.assertRaises(ValueError):
                    outputs.manage(root,allowed,'remove')
            ledger.write_text(original)
            link=root/'link'
            os.link(p,link)
            with self.assertRaises(ValueError):
                outputs.manage(root,allowed,'remove')
            link.unlink()
            p.write_bytes(b'BSJBmodified')
            with self.assertRaises(ValueError):
                outputs.manage(root,allowed,'remove')
            p.write_bytes(b'BSJBtest')
            outputs.manage(root,allowed,'remove')
            self.assertFalse(p.exists())
            ledger.write_text(original)
            p.symlink_to(ledger)
            with self.assertRaises(ValueError):
                outputs.manage(root,allowed,'preview')
            p.unlink()


if __name__=='__main__':
    unittest.main(verbosity=2)
