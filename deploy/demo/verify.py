"""One transient instance tests the deployed menu DLL against synthetic PUB only."""
from populate import *
proof=root.parent/'docs/06-验收记录/HWJY-LOCAL-DEMO'/batch
dbinfo=json.loads(run('docker','inspect',ids['db']))[0]
assert list(dbinfo['NetworkSettings']['Networks'])==['hwjydemo_private']
net=dbinfo['NetworkSettings']['Networks']['hwjydemo_private']
assert json.loads(run('docker','network','inspect',net['NetworkID']))[0]['Internal']
settings=read(state/'api-PUB/zzDemo.Development.json')
assert 'Server=db;Port=33307;' in settings and uuids['db'] in settings
cfg=json.loads(settings.replace('Server=db;', 'Server=mysql;').replace('127.0.0.1:42050','127.0.0.1:18010').replace('127.0.0.1:42051','127.0.0.1:18011'))
cfg['JwtConfig']['securityKey']=secrets.token_hex(32)
cfg['AppConfig']['assemblyNames']=['ZhonTai.Admin','Hwjy.G0']
img=run('docker','inspect','hwjydev-api-1','--format','{{.Image}}')
assert img==run('docker','image','inspect','hwjy-host:demo-a3bd0f2','--format','{{.Id}}')
name='hwjydemo-auth-'+secrets.token_hex(5)
plan=dict(name=name,batch=batch,image=img,network=net['NetworkID'],purpose='isolated menu verification, no ports, no new volume',cleanup='AutoRemove + stop in finally, timeout 80s')
save(proof/(name+'.json'),plan)
cmd=['docker','create','--rm','-i','--name',name,'--network','hwjydemo_private','--add-host','mysql:'+net['IPAddress'],'--tmpfs','/tmp','--entrypoint','bash']
for k,v in dict(label,**{'hwjy.lifecycle':'temporary','hwjy.purpose':'menu-check'}).items():cmd+=['--label',k+'='+v]
for k,v in dict(dev,DB_HOST='mysql',DB_PORT='33307',HWJY_LOCAL_DEMO='synthetic-v1',ADMINCORE_CONFIGCENTER_PATH='/tmp/config',ReliableMessaging__Enabled='false').items():
    cmd+=['-e',k+'='+v]
src='src/modules/admin/ZhonTai.Admin.Host/'
for source,target in [('database','/app/database'),(src+'ConfigCenter','/config'),(src+'appsettings.json','/app/appsettings.json'),(src+'appsettings.Development.json','/app/appsettings.Development.json')]:
    cmd+=['-v',vol(source,target)]
cmd+=[img,'-ec','umask 077; mkdir /tmp/config; cp /config/*.json /tmp/config/; cat >/tmp/config/zzDemo.Development.json; exec timeout 80s dotnet ZhonTai.Admin.Host.dll']
cid_test=run(*cmd)
try:
    info=json.loads(run('docker','inspect',cid_test))[0]
    assert info['HostConfig']['AutoRemove'] and not info['HostConfig']['PortBindings']
    plan.update(id=cid_test,mounts=[m['Source'] for m in info['Mounts']])
    save(proof/(name+'.json'),plan)
    p=sp.Popen(['docker','start','-ai',cid_test],stdin=sp.PIPE,stdout=sp.DEVNULL,stderr=sp.DEVNULL)
    p.stdin.write(json.dumps(cfg).encode())
    p.stdin.close()
    for _ in range(30):
        time.sleep(1)
        if p.poll()!=None:raise ValueError('test host startup')
        if run('docker','exec',cid_test,'bash','-c','exec 3<>/dev/tcp/127.0.0.1/18010 && echo ready',check=False)=='ready':break
    for actor,cred in [('admin','private/PUBadmin'),('catalogdemo','keys/catalogdemo')]:
        def request(resource,auth='',payload=None,marker=False):
            return api(18010,'admin/auth/'+resource,auth,payload,container=cid_test,marker=marker)
        res=request('login',payload=dict(userName=actor,password=read(state/cred),accountType=1))
        menus=request('get-user-menus',res['accessToken'],marker=actor=='admin')
        demo=[m for m in menus if 8900100<=int(m['id'])<=8900306]
        counts=[sum(int(m.get('parentId') or 0)==parent for m in demo) for parent in [0,8900100,8900200,8900300]]
        print(actor,counts)
        assert counts==([3,4,4,6] if actor=='admin' else [0]*4)
        if actor=='admin':
            for endpoint in ['get-user-permissions','get-user-info']:
                permissions=request(endpoint,res['accessToken'])['permissions']
                required={'api:admin:nanda:'+action for action in ['dispatch','configure','trace','products','product-scope','activity-scope','runs','unified','catalog','board']}
                required.add('api:admin:catalog:page')
                assert required.issubset(set(permissions))
                plan[endpoint]='verified'
                print(endpoint,'button grants verified')
            assert {m['name'] for m in demo if int(m.get('parentId') or 0)==0}=={'demoCollection','demoGovernance','demoMarketing'}
            for m in demo:
                if m.get('viewPath'):
                    assert (root/'ui/zhontai.ui.admin.vue3/src/views'/(m['viewPath']+'.vue')).is_file(),m['path']
            plan.update(routes=[m['path'] for m in demo])
        else:plan.update(otherRole=len(demo))
except Exception:
    log=run('docker','logs',cid_test,check=False)
    print('diagnostics',re.findall(r'\w+Exception|[Ee]rror \d+|[A-Za-z]+\.Rejected',log)[-8:])
    raise
finally:
    if run('docker','ps','-aq','--no-trunc','--filter','id='+cid_test)==cid_test:
        current=json.loads(run('docker','inspect',cid_test))[0]
        assert current['Name']=='/'+name and current['Config']['Labels']['hwjy.lifecycle']=='temporary'
        assert all(m['Type']=='bind' and not m['RW'] for m in current['Mounts'])
        run('docker','stop','--time','12',cid_test)
    plan['removed']=not run('docker','ps','-aq','--filter','id='+cid_test)
    print('temporary removed',plan['removed'])
    save(proof/(name+'.json'),plan)
