if not __debug__: raise RuntimeError("Safety checks require normal Python execution")
from pathlib import Path
from http.client import HTTPConnection
import json,uuid,sys
from concurrent.futures import ThreadPoolExecutor
def send(route,body=None,token='',key=None):
    c=HTTPConnection('127.0.0.1',19861,timeout=15)
    headers={'Content-Type':'application/json','Idempotency-Key':key or str(uuid.uuid4())}
    if token:headers['Authorization']='Bearer '+token
    c.request('GET' if body is None else 'POST','/api/admin/'+route,None if body is None else json.dumps(body).encode(),headers)
    resp=c.getresponse()
    raw=resp.read()
    try:r=json.loads(raw)
    except ValueError:raise ValueError(route,resp.status)
    if resp.status!=200 or not r.get('success'):raise ValueError(route,resp.status,str(r.get('code'))[:32],str(r.get('msg'))[:55])
    return r.get('data')
class User:
    def __init__(self,name):
        self.name=name
        self.token=send('auth/login',dict(userName=name,password=Path('../Runtime/private/'+name+'.key').read_text(),accountType=1))['accessToken']
        self.scope=self.call('campaign-ops/scope') if name!='catalogtest' else self.call('catalog/scope')
    def call(self,path,data=None,key=None):
        return send(path,data,self.token,key)
    def post(self,action,key=None,**kwargs):
        return self.call('campaign-ops/'+action,{'org':self.scope['org'],**kwargs},key)
def fixtures():
    from lab import sql,rt
    assert sql('SELECT @@server_uuid')==(rt/'uuid').read_text()
    cat=User('catalogtest')
    org=cat.scope['orgId']
    unit=None
    for kind,code,name,spec in [('unit','BTL','瓶',''),('product','LAB01','汉武春酿 · 合成','500ml / 52°'),('product','LAB02','河西小酿 · 合成','250ml / 42°'),('product','LAB03','无凭据样本','750ml')]:
        q='?kind='+kind+'&expectedOrgId='+org
        def find():return next((x for x in cat.call('catalog/options'+q+'&keyword='+code)['items'] if x['code']==code),None)
        if not find():cat.call('catalog/create'+q,dict(code=code,name=name,spec=spec,unitId=unit))
        row=find()
        if kind=='unit':unit=row['id'];continue
        print(code,'fixture verified')
        if code=='LAB03':continue
        k=int(code[-1])
        if sql(f"SELECT COUNT(*) FROM mkt_210_evidence WHERE org={int(org)} AND product={int(row['id'])}")!='0':continue
        values=[]
        for i in range(1,46):
            status={41:'已退货',42:'已撤核',43:'历史权益待核',44:'历史参与',45:'无效码'}.get(i,'正常')
            origin='汉武新码' if i%2 else '接管旧码'
            region,dealer,shop=('河西','合成经销一部','滨河店') if k==1 else ('城关','合成经销二部','新城店')
            values.append(f"({int(org)},{int(row['id'])},'B0{k}','P{k}{i:04}','{region}','{dealer}','{shop}','{origin}','{status}')")
        sql('INSERT INTO mkt_210_evidence VALUES '+','.join(values))
if __name__=='__main__':
    if 'fixtures' in sys.argv:fixtures()
    u=User('maker')
    print('authorized actions',len(u.scope['actions']))
    print(u.post('list',kind='template')['total'])
