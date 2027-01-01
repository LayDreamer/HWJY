from client import *
u=User('maker')
org=u.scope['org']
nd=u.call('catalog/ndpage?expectedOrgId='+org+'&status=Adopted&size=100')
adopted={x['item']:x for x in map(json.loads,nd['rows']) if x['state']=='Adopted'}
assert len(adopted)==4
items=u.call('catalog/options?kind=product&size=100&expectedOrgId='+org)['items']
assert {x['id'] for x in items if x['unitName']=='个'}==set(adopted)
code=sys.argv[1]
h=u.post('list',kind='campaign',search=code)['rows'][0]['card']
assert h['phase']=='草稿'
body=u.post('detail',id=h['id'])
assert len(body['versions'])==4
for p in body['versions']:
 x=p['item']
 a=adopted[x['product']]
 y=next(i for i in items if i['id']==x['product'])
 assert all(isinstance(x[k],str) for k in ['product','unitId'])
 assert a['name']==x['name']==y['name'] and x['spec']==y['spec']==a['spec'] and x['unit']==y['unitName']==a['unit']=='个'
 assert a['revision'] and a['digest'] and x['unitId']==y['unitId'] and x['revision']==y['revision'] and y['enabled'] and not x['batch']
 print('PASS catalog + mapping + draft',a['revision'],x['revision'])
assert set(p['item']['product'] for p in body['versions'])==set(adopted)
q=dict(id=h['id'],stamp=h['stamp'],product=h['plan']['item']['product'])
cost=u.post('trial',op='calculate',**q)
assert cost['cost']['available']==None and '包装换算' in cost['decision']
for action,op in [('edit','submit'),('release','publish'),('release','resume'),('scan','scan')]:
 try:(u if action=='edit' else User('publisher')).post(action,op=op,**q)
 except ValueError as e:
  if op=='submit':assert e.args[2]=='Mkt05.Rule' and '包装换算' in e.args[3]
  elif op=='scan':assert e.args[2]=='Mkt05.Rule' and '投放凭据' in e.args[3]
  else:assert e.args[2]=='Mkt05.Conflict'
  print('PASS rejected',op,e.args[2])
 else:raise AssertionError(op)
assert u.post('detail',id=h['id'])['row']['card']['phase']=='草稿'
