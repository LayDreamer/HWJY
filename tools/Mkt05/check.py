"""Synthetic black-box regression of real API, ACL, transaction and MySQL facts."""
from client import *
from copy import deepcopy
from datetime import datetime,timedelta,timezone
from threading import Barrier
import time
tag=uuid.uuid4().hex[:6].upper()
print('batch',tag,flush=True)
maker,checker,pub,other,viewer,dual=[User(i) for i in ['maker','checker','publisher','outside','observer','dual']]
org=maker.scope['org']
row=next(r for r in maker.call('catalog/options?kind=product&expectedOrgId='+org)['items'] if r['code']=='LAB01')
batch=next(r for r in maker.scope['batches'] if r['product']==row['id'])
def dt(seconds):return (datetime.now(timezone(timedelta(hours=8)))+timedelta(seconds=seconds)).strftime('%Y-%m-%d %H:%M:%S')
def plan(play='cash'):
    prizes=[dict(kind=k,count=2,priceCents=200,value=1) for k in (['cash','coupon'] if play=='combo' else [play])]
    return dict(name={'combo':'双重好礼','cash':'开瓶迎春','coupon':'周末礼券','bottle':'同款换饮'}[play],play=play,intro='有效开瓶参与，享单份好礼',owner='合成运营岗',start=dt(-300),end=dt(864000),region='河西',shops=1,target=5,wins=2,item=None,participant='会员',grade='普通',dealer=batch['dealer'],shop=batch['shop'],participationLimit=5,winLimit=4,claimLimit=1,period='活动期',legacy=True,history='拒绝重复',pending='待核阻断',abnormal='拒绝',prizes=prizes,miss=1,cap=500,budget=1000,offer=dict(type='抵扣券',terms='满额使用',stores='活动门店',days=30,exchange='同款'),channel=dict(dealer=1,shop=2,extra=0,reverse=True,amount=3,tier='门店',condition='有效参与',range='活动范围',payer='营销中心',budget=100,product=''),page=dict(title='开瓶有喜，好礼相伴',intro='汉武春酿 · 开瓶季',rules='每瓶仅可参与一次',button='立即参与',reward='单次至多中一项',material='poster',tips=['欢迎参加','恭喜中奖','感谢参与','本轮奖励已发完','活动暂停中'],component='mobile.210.1'))
def code(prefix='HD'):return prefix+'-'+tag+'-'+uuid.uuid4().hex[:4].upper()
def do(user,action,op,h=None,**kw):
    if h:kw.update(id=h['id'],stamp=h['stamp'])
    return user.post(action,op=op,product=row['id'],**kw)
def deny(name,fn,reason=None):
    try:fn()
    except ValueError as e:
        assert 'Storage' not in str(e) and (not reason or reason in str(e)),(name,str(e))
        print('PASS denied',name,e.args[-2:],flush=True)
        return
    raise AssertionError(name)
def race(name,funcs,target=1):
    barrier=Barrier(len(funcs))
    def one(f):
        barrier.wait()
        try:return f()
        except ValueError as e:
            assert 'Storage' not in str(e),e
            return None
    with ThreadPoolExecutor(len(funcs)) as pool:res=list(pool.map(one,funcs))
    wins=[r for r in res if r]
    assert len(wins)==target,(name,len(wins))
    print('PASS race',name,len(wins),'/',len(res),flush=True)
    return wins[0]
def detail(h):return maker.post('detail',id=h['id'])
def template(play):
    p=plan(play)
    h=do(maker,'edit','create',kind='template',plan=p,code=code('FA'))
    return do(maker,'edit','enable',h)
def campaign(t,actor=maker,**kw):
    p=detail(t)['row']['card']['plan']
    p['item']=dict(product=row['id'],name=row['name'],spec=row['spec'],unit=row['unitName'],unitId=row['unitId'],revision=row['revision'],batch=batch['batch'],quantity=10)
    p['channel']['product']=row['id']
    p.update(kw)
    return do(actor,'edit','create',kind='campaign',plan=p,code=code(),template=t['id'],templateRev=t['rev'])
def submit(h,actor=maker):
    for op in ['calculate','simulate']:
        result=do(actor,'trial',op,h,scenario='有效码')
        assert result['decision']=='通过',result
    return do(actor,'edit','submit',h)
def live(h):
    h=submit(h)
    h=do(checker,'review','approve',h)
    return do(pub,'release','publish',h)
def scan(h,i=1,entry='cap',member='M03',key=None):
    return do(pub,'scan','scan',h,ticket=entry+':P1%04d'%i,member=member,key=key)
def check():
    deny('anonymous',lambda:send('campaign-ops/scope'))
    ts=[template(play) for play in ['cash','coupon','bottle','combo']]
    print('four active templates',[t['id'] for t in ts])
    t=ts[-1]
    tc=do(maker,'edit','copy',t,code=code('FA'))
    assert tc['phase']=='草稿'
    h=campaign(t,dual)
    deny('pre-publish',lambda:scan(h))
    deny('org',lambda:other.post('detail',id=h['id']))
    deny('read only',lambda:do(viewer,'edit','save',h))
    deny('no trial',lambda:do(dual,'edit','submit',h))
    for scene in maker.scope['scenarios']:
        x=do(dual,'trial','simulate',h,scenario=scene)
        assert x['decision']==('通过' if scene=='有效码' else scene),x
    assert not detail(h)['row']['totals']['participants']
    print('PASS 19 scenarios, no business facts')
    old=h
    h=submit(h,dual)
    deny('stale',lambda:do(dual,'edit','submit',old))
    deny('self approval',lambda:do(dual,'review','approve',h))
    deny('empty rejection',lambda:do(checker,'review','reject',h))
    h=do(checker,'review','reject',h,reason='核对奖池')
    h=do(dual,'edit','save',h,plan=detail(h)['row']['card']['plan'])
    h=submit(h,dual)
    h=race('approve',[lambda:do(checker,'review','approve',h)]*3)
    deny('self publish',lambda:do(dual,'release','publish',h))
    revised=do(dual,'edit','save',h,plan=detail(h)['row']['card']['plan'])
    deny('old approved',lambda:do(pub,'release','publish',h))
    h=submit(revised,dual)
    h=do(checker,'review','approve',h)
    h=race('publish',[lambda:do(pub,'release','publish',h)]*3)
    before=detail(h)['row']['card']['plan']
    t=do(maker,'edit','disable',t)
    deny('referenced template',lambda:do(maker,'edit','delete',t))
    tp=detail(t)['row']['card']['plan']
    tp['name']+=' 新版'
    t=do(maker,'edit','save',t,plan=tp)
    assert detail(h)['row']['card']['plan']==before
    t=do(maker,'edit','enable',t)
    for i in [41,42,43,44,45]:deny('exception '+str(i),lambda:scan(h,i))
    first=race('one physical two entry',[lambda:scan(h),lambda:scan(h,1,'body')]*2)
    key=str(uuid.uuid4())
    b=scan(h,2,key=key)
    assert b==scan(h,2,key=key)
    deny('key conflict',lambda:scan(h,3,key=key))
    for op in ['claim','redeem','pay']:do(pub,'fulfill',op,h,fact=first['fact'])
    deny('claim limit',lambda:do(pub,'fulfill','claim',h,fact=b['fact']),'超领取')
    h=do(pub,'release','pause',h,reason='现场复核')
    deny('paused',lambda:scan(h,3))
    h=do(pub,'release','resume',h)
    scan(h,3)
    scan(h,4)
    scan(h,5)
    h=do(pub,'release','terminate',h,reason='完成演练')
    deny('terminated',lambda:scan(h,6))
    h=do(pub,'release','settle',h)
    assert h['phase']=='待结算'
    data=detail(h)
    totals=data['row']['totals']
    facts=maker.post('facts',id=h['id'])
    assert facts['total']==totals['participants']==5 and totals['awards']==4 and totals['occupied']==800 and totals['remaining']==0 and totals['balance']==200
    assert totals['claims']==totals['redeemed']==totals['paid']==1 and totals['disbursed']==200
    assert maker.post('list',kind='campaign',search=data['row']['card']['code'])['rows'][0]==data['row']
    print('PASS reconcile',totals)
    Path('../Runtime/trace.json').write_text(json.dumps(dict(detail=data,facts=facts),ensure_ascii=False,indent=2),encoding='utf8')
    h=campaign(t,budget=1)
    h=do(maker,'edit','submit',h)
    assert h['phase']=='预算复核'
    deny('budget escalation',lambda:do(checker,'review','approve',h))
    h=submit(campaign(t))
    h=do(dual,'review','approve',h)
    deny('reviewer publish',lambda:do(dual,'release','publish',h))
    h=live(campaign(ts[0],miss=0,prizes=[dict(kind='cash',priceCents=100,value=1,count=1)]))
    race('last slot',[lambda i=i:scan(h,i) for i in range(6,11)])
    assert detail(h)['row']['totals']['occupied']==100
    do(pub,'release','terminate',h,reason='名额试验结束')
    for index,op in enumerate(['pause','terminate']):
        h=live(campaign(ts[0]))
        def control():return do(pub,'release',op,h,reason='并发')
        with ThreadPoolExecutor(2) as pool:
            a=pool.submit(control)
            b=pool.submit(scan,h,11+index)
            state=a.result()
            try:b.result();n=1
            except ValueError:n=0
        assert detail(h)['row']['totals']['participants']==n
        deny(op+' after race',lambda:scan(state,15))
        if op=='pause':do(pub,'release','terminate',state,reason='并发验证结束')
    h=live(campaign(ts[0],start=dt(5),end=dt(9)))
    assert h['phase']=='待生效'
    deny('scheduled',lambda:scan(h))
    time.sleep(5)
    scan(h,13)
    time.sleep(5)
    assert detail(h)['row']['card']['phase']=='已结束'
    deny('expired',lambda:scan(h,2))
    print('PASS API lifecycle',tag)
if __name__=='__main__':check()
