from inputs import *
import urllib.request as u,urllib.error,sys
Op=u.build_opener(u.ProxyHandler({}))
names=['code-trace','unit-review','stocktake','campaign-design']
metaPath=['Lab/proof.json','private/state.json','Lab/instance.json','Lab/state.json']
write=['execute','import propose review queue replay adopt','create report review precheck','edit review authorize']
def call(url,verb='GET'):
 try:
  with Op.open(u.Request(url,headers={'Content-Type':'application/json'},method=verb,data=b'{}' if verb=='POST' else None),timeout=15) as x:return x.status,x.read()
 except urllib.error.HTTPError as err:return err.code,err.read()
out=Path('kit/contracts');out.mkdir(exist_ok=True)
for folder in sys.argv[1:]:
 i=int(folder[1])-3;d=json.loads((Path(folder)/metaPath[i]).read_bytes());port=d.get('api',d.get('apiPort'));url=f'http://127.0.0.1:{port}'
 code,b=call(url+'/doc/admin/swagger/admin/swagger.json');assert code==200
 doc=json.loads(b)
 selected={p:op for p,op in doc['paths'].items() if any('/'+name+'/' in p for name in names+['nanda','catalog'])}
 keys={};types=set()
 def walk(obj):
  if type(obj)==dict:
   for k,v in obj.items():
    if k=='$ref' and v.startswith('#/components/schemas/'):
     name=v.split('/')[-1]
     if name not in types:types.add(name);walk(doc['components']['schemas'][name])
    else:walk(v)
  elif type(obj)==list:
   for v in obj:walk(v)
 walk(selected)
 for p,ops in selected.items():
  for verb,op in ops.items():
   keys[p]=dict(method=verb,required=any(a.get('name')=='Idempotency-Key' and a.get('required') and a.get('in')=='header' for a in op.get('parameters',[])),responses=list(op['responses']))
 closed={}
 for j,n in enumerate(names):
  if j==i:continue
  route='/api/admin/'+n+'/scope'
  closed[n]=call(url+route,'POST' if j==0 else 'GET')[0]
 safe=dict(port=port,doc=h(b),routes=keys,disabled=closed)
 print(folder,len(selected),[p.split('/')[-1] for p in keys if keys[p]['required']],closed)
 save(out/(folder+'.json'),safe)
 save(Path(folder)/'openapi-subset.json',dict(openapi=doc['openapi'],info=dict(title=folder,version="1"),paths=selected,components=dict(schemas={k:doc['components']['schemas'][k] for k in sorted(types)},securitySchemes=doc['components'].get('securitySchemes',{}))))
 assert len(keys)==[6,10,7,9][i] and all('/'+names[i]+'/' in p for p in selected)
 assert all(c==404 for c in closed.values())
 assert set(p.split('/')[-1] for p in keys if keys[p]['required'])==set(write[i].split())

