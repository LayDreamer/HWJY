"""Synthetic fixture only. No source session or real snapshot access."""
import os, sys, ssl
from pathlib import Path
sys.path.insert(0,str(Path(__file__).resolve().parents[1]))
if os.getenv('HWJY_PYMYSQL_DIR'):
    sys.path.insert(0,os.environ['HWJY_PYMYSQL_DIR'])
import publish as p
d=Path(os.environ['TEST_SECRETS'])
proof=p.read(d/'trial.json')
assert proof['port']==33347 and proof['project'].startswith('hwjyndfault')
class Interrupted(Exception): pass
class Cursor(p.pymysql.cursors.Cursor):
    def execute(self,query,args=None):
        if query.startswith('CALL sp_nd_stage') and args[6]==2:
            raise Interrupted()
        return super().execute(query,args)
def trial(role):
    ctx=ssl.SSLContext(ssl.PROTOCOL_TLS_CLIENT)
    ctx.load_verify_locations(cafile=str(d/'ca.pem'))
    ctx.check_hostname=False
    db=p.pymysql.connect(host='127.0.0.1',port=33347,user=role,password=(d/role).read_text(),
        database='nd_product_ods',ssl=ctx,charset='utf8mb4',autocommit=True,cursorclass=cursor)
    with db.cursor() as c:
        c.execute('select @@server_uuid,current_user()')
        assert c.fetchone()==(proof['serverUuid'],role+'@%')
    return db
p.connect=trial
cursor=Cursor
rows=[dict(zip(p.fields,[i,8,1,'fixture '+str(i),'000'+str(i),'2026-01-01 00:00:00','','','1:6','500ML',0,1])) for i in range(1,66)]
x=dict(batch='SyntheticProduct01',company=8,count=len(rows),rows=rows,digest=p.sha(p.pack(rows)),schema=p.sha(p.pack(p.contract())),start=p.stamp(),end=p.stamp())
try:
    p.publish(x)
    raise AssertionError('expected fault')
except Interrupted:
    with trial('nd_project') as db,db.cursor() as c:
        c.execute("SELECT (SELECT COUNT(*) FROM nd_published),(SELECT COUNT(*) FROM int_projection_work)")
        assert c.fetchone()==(0,0)
        print("PASS A07 interrupted before second stage, 0 visible, 0 projection")
cursor=p.pymysql.cursors.Cursor
p.publish(x)
p.verify(x)
(d/'fixture.json').write_text(p.pack(dict(uuid=proof['serverUuid'],company=8,job=x['batch'],digest=x['digest'],schema=x['schema'],org=p.org)))
