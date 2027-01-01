"""Adverse tests. Changes confined to synthetic roles and fixtures in pinned MKT05 only."""
from lab import sql,rt
assert sql('SELECT @@server_uuid')==(rt/'uuid').read_text()
from check import maker,checker,pub,dual,do,live,campaign,deny,detail,scan,submit,uuid,row,org
from client import User

t=next(x['card'] for x in maker.post('list',kind='template',size=100,state='已启用')['rows'] if x['card']['plan']['play']=='cash' and x['card']['plan']['legacy'])
h=campaign(t)
deny('forged directory revision',lambda:do(maker,'trial','simulate',
     do(maker,'edit','save',h,plan={**detail(h)['row']['card']['plan'],'item':{**detail(h)['row']['card']['plan']['item'],'revision':999}}),scenario='有效码'),'目录版本')
h=campaign(t)
p=detail(h)['row']['card']['plan']
p['item']['quantity']=100
h=do(maker,'edit','save',h,plan=p)
deny('insufficient stock',lambda:do(maker,'edit','submit',h),'可投放')
h=campaign(t)
perm="RoleId=705220000000015 AND PermissionId=705210000000025"
grant=sql('SELECT Id FROM base_role_permission WHERE '+perm)
assert grant.isdigit()
h=submit(h)
try:
    sql('DELETE FROM base_role_permission WHERE '+perm+' AND Id='+grant)
    deny('old session after role revocation',lambda:do(dual,'review','approve',h))
finally:
    sql('INSERT INTO base_role_permission(Id,RoleId,PermissionId) SELECT '+grant+',705220000000015,705210000000025 WHERE NOT EXISTS(SELECT 1 FROM base_role_permission WHERE '+perm+')')
h=do(checker,'review','approve',h)
h=do(pub,'release','publish',h)
assert h['id'].isdigit()
trigger='mkt05_r1_'+uuid.uuid4().hex[:10]
before=detail(h)
key=str(uuid.uuid4())
sql(f"""CREATE TRIGGER {trigger} BEFORE INSERT ON mkt_210_event FOR EACH ROW
SET NEW.op=IF(NEW.id={h['id']} AND NEW.op='scan',NULL,NEW.op)""")
try:
    try:scan(h,16,key=key)
    except ValueError as ex:assert 'Storage' in str(ex)
    else:raise AssertionError('expected failure')
finally:
    sql('DROP TRIGGER '+trigger)
assert detail(h)==before and not maker.post('facts',id=h['id'])['total']
a=scan(h,16,key=key)
assert a==scan(h,16,key=key) and maker.post('facts',id=h['id'])['total']==1
print('PASS post-insert failure rollback and same-key recovery')
h=do(pub,'release','pause',h,reason='资格复核')
catalog=User('catalogtest')
path='?kind=product&expectedOrgId='+org+'&id='+row['id']
# Disable and re-enable through the published catalog contract only.
def change(op):
    v=catalog.call('catalog/detail'+path)
    return catalog.call('catalog/'+op+path+'&revision='+str(v['revision']),{})
try:
    change('disable')
    deny('product disabled before resume',lambda:do(pub,'release','resume',h))
finally:
    if not catalog.call('catalog/detail'+path)['enabled']:change('enable')
deny('product revision changed before resume',lambda:do(pub,'release','resume',h))
h=do(pub,'release','terminate',h,reason='商品修订')
print('PASS retained unclaimed award',detail(h)['row']['totals'])
