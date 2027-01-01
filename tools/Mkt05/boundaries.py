from check import *
assert (batch['available'],batch['withLegacy'])==(20,40)
t=template('cash')
def configured(legacy,q):
 h=campaign(t,legacy=legacy)
 p=detail(h)['row']['card']['plan']
 p['item']['quantity']=q
 return do(maker,'edit','save',h,plan=p)
for old,limit in [(False,20),(True,40)]:
 h=configured(old,limit+1)
 result=do(maker,'trial','calculate',h)
 assert result['cost']['available']==limit and '不足' in result['decision']
 deny('over limit '+str(limit+1),lambda:do(maker,'edit','submit',h),'不足')
 h=submit(configured(old,limit))
 assert h['phase']=='待审批'
 print('PASS capacity',old,limit)
 if not old:
  accepted=h
h=campaign(t,shop='异店')
deny('wrong shop',lambda:do(maker,'edit','submit',h),'凭据')
h=campaign(t)
do(maker,'trial','calculate',h)
do(maker,'trial','simulate',h,scenario='有效码')
h=do(maker,'edit','save',h,plan={**detail(h)['row']['card']['plan'],'legacy':False})
deny('invalidate trial',lambda:do(maker,'edit','submit',h),'本版本')
h=do(checker,'review','approve',accepted)
h=do(pub,'release','publish',h)
deny('legacy disabled',lambda:scan(h,2),'旧码')
deny('conflicting campaign',lambda:do(maker,'edit','submit',campaign(t)),'不足')
do(pub,'release','terminate',h,reason='边界验证完成')
print('PASS eligibility')
