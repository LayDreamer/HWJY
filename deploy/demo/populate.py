"""Illustrative records only, on the verified local synthetic services."""
from install import *
from http.client import HTTPResponse
import io,uuid
class Socket:
    def __init__(self,buf):self.buf=buf
    def makefile(self,*args):return io.BytesIO(self.buf)
def api(port,resource,auth='',payload=None,command=None,container=None,marker=False):
    body=json.dumps(payload,ensure_ascii=False,separators=(',',':')).encode() if payload is not None else b''
    headers=['Host: 127.0.0.1:'+str(port),'Connection: close','Content-Type: application/json','Content-Length: '+str(len(body))]
    if auth:headers.append('Authorization: Bearer '+auth)
    if command:headers.append('Idempotency-Key: '+str(uuid.uuid5(uuid.NAMESPACE_URL,'hwjy-demo-a3bd0f2/'+command)))
    packet=(('POST' if body else 'GET')+' /api/'+resource+' HTTP/1.1\r\n'+'\r\n'.join(headers)+'\r\n\r\n').encode()+body
    r=sp.run(['docker','exec','-i',container or ids['edge'],'bash','-ec',f'exec 3<>/dev/tcp/127.0.0.1/{port}; cat >&3; cat <&3'],input=packet,capture_output=True,timeout=55,check=True)
    resp=HTTPResponse(Socket(r.stdout))
    resp.begin()
    item=json.loads(resp.read())
    if marker:assert resp.getheader('X-Hwjy-Local-Access')=='synthetic-v1'
    if resp.status!=200 or item.get('success')==False or 'data' not in item:
        reason=str(item.get('msg') or item.get('code') or item.get('message'))
        raise ValueError((resource.split('?')[0],resp.status,reason if re.fullmatch(r'[A-Za-z0-9_ .\u4e00-\u9fff，。！-]{1,70}',reason) else 'denied'))
    return item['data']
def login(kind):
    actor=profiles[kind][5]
    port=profiles[kind][9]
    data=api(port,'admin/auth/login',payload=dict(userName=actor,password=read(state/'keys'/actor),accountType=1))
    print(kind,'session life type',type(data.get('accessTokenLifeTime')).__name__)
    return lambda name,body=None,key=None:api(port,'admin/'+name,data['accessToken'],body,key)
def governance():
    def post(path,body,key,role='maker'):
        return api(19641,'data01/v1/'+path,read(state/'governance'/('D01_'+role)),body,key)
    obj=dict(kind='Object',objectType='Product',name='示例商品',target='STD01',basis='AB01',source='Nanda',instance='S1',until='2030-01-01T00:00:00Z')
    obj['from']='2024-01-01T00:00:00Z'
    rules=[obj,dict(obj,kind='Mapping',key='P01',code='A01',spec='500ml'),dict(obj,kind='Unit',spec='500ml',unit='箱',code='瓶',numerator=6,denominator=1),dict(obj,kind='Field',field='state',target='status',conversion='Enum',dictionary={'S':'Sold'}),dict(obj,kind='Field',field='amount',target='amt',conversion='Money')]
    for i,rule in enumerate(rules):
        doc=post('command',dict(action='Submit',id='',evidence='EV-1',rules=[rule]),'rule'+str(i))
        post('command',dict(action='Approve',id=doc['ids'][0],evidence='EV-1'),'approve'+str(i),'checker')
        print(rule['kind'],'approved')
    for batch in range(1,6):
        post('replay/'+str(batch),{},'replay'+str(batch))
        print('queued',batch)
def catalog():
    call=login('PUB')
    org=call('catalog/scope')['orgId']
    unit=None
    for kind,code,name in [('unit','BTL','瓶'),('product','DEMO18','汉武示例商品')]:
        q='?kind='+kind+'&expectedOrgId='+str(org)
        call('catalog/create'+q,dict(code=code,name=name,spec='500ml' if unit else '',unitId=unit),'catalog'+code)
        page=call('catalog/page'+q+'&page=1&size=10&keyword='+code)
        print(kind,list(page),page.get('total'))
        unit=next(x['id'] for x in page.get('items',page.get('list',[])) if x['code']==code)
def channel():
    call=login('A05')
    org=call('channel/scope')['orgId']
    for code,name,tier in [('DL01','河西示例总经销',1),('SHOP01','滨河示例门店',3)]:
        party=dict(code=code,name=name,tier=tier,parent='' if tier==1 else 'DL01',managerId='850803000000000001',region='河西',starts='2026-01-01',ends='2027-12-31',enabled=True,revision=0)
        call('channel/save',dict(expectedOrgId=org,party=party),'channel'+code)
        print('channel',code)
def stock():
    call=login('A05')
    org=call('stocktake/scope')['orgId']
    plan=dict(cycle='first',category='channel1',period='2026-10',scopeVersion='V1',warehouse='W01',bin='B01',productCode='00018',batchId='OLD-01',cutoff='2026-10-31T23:59:59+08:00',evidenceRef='TEST-REF-01',dealer='DL01',shop='SHOP01')
    receipt=call('stocktake/create',dict(expectedOrgId=org,plan=plan),'stocktake18')
    print('stocktake',receipt['status'])
def review():
    call=login('A04')
    org=call('unit-review/scope',{})['orgId']
    call('unit-review/import',dict(expectedOrgId=org),'review1')
    print('review import complete')
def membership():
    call=login('A05')
    options=call('integration/scope')
    member=next(r for r in options if r['identity']=='member')
    base=dict(identity='member',subject=member['subject'],expectedOrgId=member['org'])
    call('integration/execute',dict(base,action=dict(op='register')),'memberdemo')
    result=call('integration/execute',dict(base,action=dict(op='mine'),page=1,member=''),'membermine')
    print('sample members',len(result['members']))
def templates():
    call=login('A06')
    info=call('campaign-design/scope')
    for code,name in [('cash','新春现金奖励演示'),('coupon','门店礼券演示')]:
        draft=dict(expectedOrgId=info['orgId'],action='create',kind='template',name=name,config=info['examples'][code])
        call('campaign-design/edit',draft,'template'+code)
        print('template draft',code)
if __name__=='__main__':
    for name in sys.argv[1:]:
        {'catalog':catalog,'governance':governance,'channel':channel,'stock':stock,'review':review,
            'membership':membership,'templates':templates}[name]()
