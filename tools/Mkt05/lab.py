if not __debug__: raise RuntimeError("Safety checks require normal Python execution")
"""Unified V2.10 local candidate. Run only in its own worktree. No external services."""
from pathlib import Path
import json,os,re,secrets,subprocess as sp,sys,time,hashlib
# Frozen replay. Never attach this legacy harness to the retained service from another checkout.
root=Path(__file__).resolve().parents[2]
if root != Path.cwd().resolve() or root.parent.is_junction() or root.is_junction():
    raise RuntimeError('Dedicated historical checkout required')
rt=root.parent/'Runtime'
private=rt/'private'
assert root==Path(__file__).resolve().parents[2] and root.parts[-3:]==('Worktrees','HWJY-V210-INT-01','Source') and private.is_dir()
if rt.is_junction() or private.is_junction() or private.resolve().parent != rt:
    raise RuntimeError('Dedicated runtime required')
assert not os.getenv('DOCKER_HOST') and not os.getenv('HWJY_FORMAL_PROFILE')
name='hwjyv210int01r1'
def run(*args,data='',silent=False):
    p=sp.run(['docker','--context','desktop-linux',*args],input=data.encode(),capture_output=True)
    if p.returncode:
        err=p.stderr.decode(errors='replace')
        if silent:
            print(re.findall(r'ERROR \d+[^\n]{0,23}|\w+Exception|checksum mismatch for [0-9.]+',err)[:6])
            (private/'failure.log').write_bytes(p.stderr+p.stdout)
        else:print('Docker operation failed:',args[0])
        raise RuntimeError(args[0])
    return p.stdout.decode().strip()
def key(label):
    f=private/(label+'.key')
    if not f.exists():f.write_text(secrets.token_hex(28))
    return f.read_text()
def compose(*args):
    return run('compose','-p',name,'-f',str(rt/'campaign.json'),*args)
def bind(path,where):return str(path.resolve()).replace('\\','/')+':'+where+':ro'
host=root/'src/modules/admin/ZhonTai.Admin.Host'
base='mcr.microsoft.com/dotnet/aspnet:10.0'
labels={'hwjy.task':'HWJY-V210-INT-01','hwjy.batch':'R1','hwjy.use':'local-integration','hwjy.life':'retained'}
def config(uid=''):
    dev=dict(ASPNETCORE_ENVIRONMENT='Development',DOTNET_ENVIRONMENT='Development',HWJY_MKT05='synthetic-210',HWJY_CAMPAIGN_PORT='19862',HWJY_PRODUCT_LOCAL='v1',HWJY_PUB01='1',HWJY_PUB01_SERVER=uid,DB_HOST='db',DB_PORT='33307',ADMINCORE_CONFIGCENTER_PATH='/config',ReliableMessaging__Enabled='false')
    services=dict(
      db=dict(image='mysql:8.4.11',command=['--port=33307','--mysqlx=OFF'],environment=dict(MYSQL_ROOT_PASSWORD_FILE='/run/root'),volumes=['data:/var/lib/mysql',bind(private/'root.key','/run/root')]),
      api=dict(image=base,working_dir='/app',volumes=[bind(rt/'api','/app'),bind(root/'database','/app/database'),bind(private/'config','/config'),bind(host/'appsettings.json','/app/appsettings.json'),bind(host/'appsettings.Development.json','/app/appsettings.Development.json')],environment=dev,entrypoint=['dotnet','ZhonTai.Admin.Host.dll'],ports=['127.0.0.1:19861:80']),
      web=dict(image='nginx:stable-alpine',network_mode='service:api',volumes=[bind(rt/'web','/usr/share/nginx/html'),bind(root/'tools/Mkt05/nginx.conf','/etc/nginx/conf.d/default.conf')]))
    for service in services.values(): service.update(labels=labels,pull_policy='never')
    (rt/'campaign.json').write_text(json.dumps(dict(services=services,networks=dict(default=dict(labels=labels)),volumes=dict(data=dict(labels=labels)))))
def identify():
    cid=compose('ps','-q','db')
    assert len(cid)==64 and (rt/'db.id').read_text()==cid
    meta=json.loads(run('inspect',cid))[0]
    assert meta['Config']['Labels']['hwjy.task']=='HWJY-V210-INT-01' and meta['Config']['Image']=='mysql:8.4.11'
    assert [m['Name'] for m in meta['Mounts'] if m['Type']=='volume']==[name+'_data']
    return cid
def sql(statement,main=True):
    return run('exec','-i',identify(),'sh','-ec','export MYSQL_PWD=$(cat /run/root); exec mysql -uroot -BN --default-character-set=utf8mb4',data=('USE admincore_host;\n' if main else '')+statement,silent=True)
manifest='database/mysql/pub01-main.json'
org='726122930110001'
users=['maker','checker','publisher','observer','outside','dual','catalogtest']
def seed(uid):
    for i,actor in enumerate(users):
        role=str(705220000000010+i)
        dep=org if actor!='outside' else '705220000000050'
        # Seed utility assigns the same temporary grant keys on each call. Reserve unique IDs before next role.
        extra="UPDATE base_role_permission SET Id=Id-100000 WHERE Id BETWEEN 890600000000000001 AND 890600000000000090 AND RoleId BETWEEN 705220000000010 AND 705220000000019;".replace('100000',str((i+1)*100000))
        if i==0:extra+="INSERT INTO base_org(Id,TenantId,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES(@org,0,0,'本机联验','LAB-A',1,1,1,0);"
        if actor=='outside':extra+="INSERT INTO base_org(Id,TenantId,ParentId,Name,Code,MemberCount,Enabled,Sort,IsDeleted) VALUES(@org,0,0,'合成二部','LAB-B',1,1,1,0);"
        extra+=f"INSERT INTO base_role(Id,TenantId,ParentId,Name,Code,Type,DataScope,Hidden,Sort,IsDeleted) VALUES(@role,0,0,'{actor}','MKT-{i}',2,3,0,1,0);"
        conf=dict(kind='PUB',log='admincore_host_log',main='admincore_host',migrator='hwjy_migrate',password=key('migrate'),port='33307',manifest=manifest,uuid=uid,admin=key('admin'),actor=actor,actorKey=key(actor),uid=str(705220000000100+i),org=dep,role=role,grants=' p.Id BETWEEN 726122930100010 AND '+('726122930100027' if i==6 else '726122930100023'),seed=extra)
        print(actor,run('run','--rm','--pull=never','--label','hwjy.task=HWJY-V210-INT-01','--label','hwjy.use=R1-temp-seed','--network',name+'_default','-i','-e','DOTNET_ENVIRONMENT=Development','-v',bind(rt/'seed','/seed'),'-v',bind(root/'database','/app/database'),'-v',bind(host/'InitData','/app/src/modules/admin/ZhonTai.Admin.Host/InitData'),'-w','/app',base,'dotnet','/seed/Seed.dll','install',data=json.dumps(conf),silent=True)[-14:])
def migrate():
    folder=root/'database/mysql/experiments/marketing/campaign'
    def count():return sql("SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE 'mkt!_210!_%' ESCAPE '!'")
    assert count()=='0'
    pins=json.loads((folder/'manifest.json').read_text('utf8'))
    for f,h in pins['files'].items():
        if hashlib.sha256((folder/f).read_bytes()).hexdigest()!=h: raise RuntimeError('migration checksum mismatch')
    for op,total in [('up','6'),('down','0'),('up','6')]:
        raw=(folder/('20261231.705.'+op+'.sql')).read_bytes()
        sql(raw.decode())
        actual=count()
        print(op,hashlib.sha256(raw).hexdigest(),actual,flush=True)
        assert actual==total
    sql((folder/'menu.sql').read_text(encoding='utf8'))
    for i,allowed in enumerate([[23,24],[25],[26,27,29],[],[23,24],[23,24,25,26,27,29]]):
        codes=','.join(str(705210000000000+n) for n in [10,11,12,13,14,20,21,22,28,*allowed])
        sql(f'INSERT INTO base_role_permission(Id,RoleId,PermissionId) SELECT Id+{2000000+i*100},70522000000001{i},Id FROM base_permission WHERE Id IN ({codes})')
    sql("GRANT UPDATE ON admincore_host.base_user TO 'hwjy_app'@'%';")
    for table in ['pub_catalog_audit','pub_catalog_item','mkt_210_head','mkt_210_revision','mkt_210_fact','mkt_210_fulfillment','mkt_210_event']:
        rights='INSERT,UPDATE' if table in ['pub_catalog_item','mkt_210_head'] else 'INSERT'
        sql(f"GRANT {rights} ON admincore_host.{table} TO 'hwjy_app'@'%';")
def setup():
    if (rt/'db.id').exists(): raise RuntimeError('existing database')
    key('root')
    config()
    assert not compose('ps','-aq') and not run('volume','ls','-q','--filter','name=^'+name+'_data$')
    compose('up','-d','db')
    (rt/'db.id').write_text(compose('ps','-q','db'))
    for _ in range(60):
        try:
            uid=sql('select @@server_uuid where @@port=33307',False)
            if uid:break
        except RuntimeError:pass
        time.sleep(1)
    assert len(uid)==36
    (rt/'uuid').write_text(uid)
    print(identify(),uid,flush=True)
    for db in ['admincore_host','admincore_host_log']:
        sql(f'CREATE DATABASE {db} CHARACTER SET utf8mb4 COLLATE utf8mb4_0900_bin;',False)
    for user in ['app','log','migrate']:
        sql(f"CREATE USER 'hwjy_{user}'@'%' IDENTIFIED BY '{key(user)}';",False)
        for db in ['admincore_host','admincore_host_log']:
            rights='SELECT,INSERT,UPDATE,DELETE,CREATE,ALTER,DROP,INDEX,REFERENCES,CREATE TEMPORARY TABLES,CREATE VIEW,SHOW VIEW' if user=='migrate' else 'SELECT' if user=='app' and db=='admincore_host' else 'SELECT,INSERT' if user=='log' and db.endswith('_log') else ''
            safe=db.replace('_',r'\_')
            if rights:sql(f"GRANT {rights} ON `{safe}`.* TO 'hwjy_{user}'@'%';")
def configure(uid):
    import shutil
    (rt/"api/database").mkdir(exist_ok=True)
    (rt/'web/env.config.js').write_text('window.__ENV_CONFIG__ = {VITE_API_URL: window.location.origin}\n')
    config(uid)
    cfg=private/'config'
    cfg.mkdir(exist_ok=True)
    for f in (host/'ConfigCenter').glob('*.json'):shutil.copyfile(f,cfg/f.name)
    def cs(db,user):return f"Server=db;Port=33307;Database={db};User ID=hwjy_{user};Password={key(user)};SslMode=Required;MaximumPoolSize=40"
    url='http://127.0.0.1:19862'
    grpc='http://127.0.0.1:19863'
    endpoint=dict(Name='admin',HttpUrl=url,GrpcUrl=grpc)
    opts={'AppConfig':dict(urls=[url],assemblyNames=['ZhonTai.Admin','Hwjy.G0','Hwjy.Public','HWJY.Marketing'],varifyCode={'enable':False},miniProfiler=False,defaultPassword=key('default'),swagger={'url':url,'enableAutoSync':False}),
        'Kestrel':{'Endpoints':{'Default':{'Url':url},'Grpc':{'Url':grpc,'Protocols':'Http2'}}},
        'JwtConfig':{'securityKey':key('jwt')},'RpcConfig':{'Endpoints':[endpoint]},'TaskScheduler':{'Modules':[endpoint]},
        'DbConfig':{'connectionString':cs('admincore_host','app'),'dbs':[{'connectionString':cs('admincore_host_log','log')}]},
        'P0SchemaGuard':dict(Enabled=True,ServerUuid=uid,ManifestPath='/app/'+manifest,LogManifestPath='/app/database/mysql/dev-log.json',Database='admincore_host',LogDatabase='admincore_host_log',Account='hwjy_app@%',LogAccount='hwjy_log@%')}
    (cfg/'zzCampaign.Development.json').write_text(json.dumps(opts))
if __name__=='__main__':
    if 'create' in sys.argv:setup()
    uid=(rt/'uuid').read_text()
    assert sql('SELECT @@server_uuid')==uid
    if 'seed' in sys.argv:seed(uid)
    if 'migrate' in sys.argv:migrate()
    if 'extend' in sys.argv:
        import extend
        extend.install()
    if 'serve' in sys.argv:
        configure(uid)
        compose('up','-d','--no-deps','api','web')
    if 'status' in sys.argv:print(compose('ps'))
