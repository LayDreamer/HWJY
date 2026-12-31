"""Run from Source with Python 3. Local-only, additive synthetic deployment."""
from pathlib import Path
import hashlib,json,os,re,secrets,subprocess as sp,sys,time
root=Path.cwd()
state=root.parent/'Runtime'/'LocalDemo'
assert root==Path(r'D:\Code\HWJY\Source') and state.is_dir() and not state.is_symlink()
def run(*cmd,stdin='',check=True):
    r=sp.run(cmd,input=stdin.encode(),stdout=sp.PIPE,stderr=sp.PIPE)
    if check and r.returncode:
        # SQL and credentials are never printed.
        err=r.stderr.decode(errors='replace')
        print([line[:170] for line in err.splitlines() if re.match(r'^(MySQL |SQL |[a-zA-Z]+Exception |G1\.)',line) and not re.search(r'password|token|key=|[a-f0-9]{16}',line,re.I)])
        codes=re.findall(r'ERROR \d+[^\n]{0,25}|(?:Exception|error): [A-Za-z0-9. ]{1,100}|[^\n]{0,80}failed[^\n]{0,40}',err,re.I)
        print(cmd[:2],r.returncode,[v for v in codes if not re.search('password|token|key|secret|[0-9a-f]{16}',v,re.I)][:4],re.findall('Release preflight rejected: [a-z,A-Z0-9. ]+',err)[:1])
        raise RuntimeError('command failed')
    return r.stdout.decode('utf8',errors='replace').strip()
if run('docker','context','show')!='desktop-linux' or os.getenv('DOCKER_HOST'): raise Exception('Local Docker only')
if run('git','-c','safe.directory=D:/Code/HWJY/Source','rev-parse','HEAD')!='a3bd0f2c6e02e49209e1b7e6ff525b1dfbba60bb': raise Exception('Recheck deployment')
def save(path,val):
    path.parent.mkdir(parents=True,exist_ok=True)
    path.write_text(json.dumps(val,ensure_ascii=False,indent=2),encoding='utf8')
def read(file):return Path(file).read_text(encoding='utf-8-sig')
def key(name):
    file=state/name
    if not file.exists():
        file.parent.mkdir(parents=True,exist_ok=True)
        file.write_text(secrets.token_hex(24 if name.endswith('.key') else 32),encoding='ascii')
    return read(file)
batch='20261231-2217'
label={'hwjy.task':'HWJY-LOCAL-DEMO','hwjy.batch':batch,'hwjy.lifecycle':'persistent','hwjy.purpose':'local-synthetic-business'}
dbs={'work':39641,'link':46001,'feed':46002,'db':33307,'source':3306,'ods':3306,'g1main':3306}
image='mcr.microsoft.com/dotnet/aspnet:10.0@sha256:482bca7e7729e4a3231f67968b91a9ae167943e8d9f1c9b3e8f4ec0216c3afeb'
project='hwjydemo'
def path(p):return Path(p).resolve().as_posix()
def vol(p,d):return path(p)+':'+d+':ro'
base={'restart':'unless-stopped','labels':label,'pull_policy':'never','logging':{'driver':'local','options':{'max-size':'6m','max-file':'2'}}}
ns={'network_mode':'service:edge','depends_on':['edge']}
net={'networks':['private']}
dev={'DOTNET_ENVIRONMENT':'Development','ASPNETCORE_ENVIRONMENT':'Development','DOTNET_PROCESSOR_COUNT':'2','DOTNET_EnableDiagnostics':'0'}
art=root/'artifacts'/'demo'
conf=state/'compose.json'
dc=['docker','compose','-p',project,'-f',str(conf)]
def compose():
    (state/'keys').mkdir(exist_ok=True)
    services={'edge':dict(base,image=image,networks={'private':{},'backend':{'aliases':['business-demo']}},environment=dev,
        volumes=[vol(art/'Edge','/edge'),vol(art/'Seed','/seed'),vol('database','/app/database'),vol('src/modules/admin/ZhonTai.Admin.Host/InitData','/app/src/modules/admin/ZhonTai.Admin.Host/InitData'),vol(state/'keys','/keys')],
        user='app',working_dir='/app',entrypoint=['dotnet','/edge/Edge.dll'])}
    volumes={}
    for name,port in dbs.items():
        key('mysql/'+name)
        v='sourceexactdata' if name=='source' else name+'data'
        volumes[v]={'labels':label}
        local=name in ['work','link','feed']
        args=['--port='+str(port),'--lower-case-table-names=1','--skip-name-resolve','--skip-log-bin','--innodb-buffer-pool-size=64M','--performance-schema=OFF','--max-connections=75','--character-set-server=utf8mb4','--collation-server=utf8mb4_bin']
        if name!='source':args+=['--mysqlx=OFF']
        else:args[1]='--lower-case-table-names=0'
        if local:args+=['--bind-address=127.0.0.1']
        services[name]=dict(base,**(ns if local else net),image='mysql:5.7.44' if name=='source' else 'mysql:8.4.11',
            environment={'MYSQL_ROOT_PASSWORD_FILE':'/run/secrets/root','MYSQL_ROOT_HOST':'localhost'},
            volumes=[v+':/var/lib/mysql',vol(state/'mysql'/name,'/run/secrets/root')],command=args,
            healthcheck={'test':['CMD-SHELL','mysqladmin -h127.0.0.1 -P'+str(port)+' ping --silent'],'interval':'12s','retries':12,'timeout':'5s','start_period':'45s'})
    if (state/'services.json').exists():services.update(json.loads(read(state/'services.json')))
    save(conf,{'services':services,'volumes':volumes,'networks':{'private':{'internal':True,'labels':label},'backend':{'external':True,'name':'hwjy_db'}}})
def cid(name):
    result=run(*dc,'ps','-q',name)
    if not re.fullmatch('[a-f0-9]{64}',result) or run('docker','inspect',result,'--format','{{index .Config.Labels "hwjy.batch"}}')!=batch:raise RuntimeError(name+' identity')
    return result
def sql(name,stmt):
    assert name in dbs
    return run('docker','exec','-i',ids[name],'bash','-ec','export MYSQL_PWD=$(cat /run/secrets/root); exec mysql --protocol=socket -uroot --default-character-set=utf8mb4 -BNr',stdin=stmt)
def inventory():
    data=json.loads(run('docker','inspect',*run(*dc,'ps','-a','-q').split()))
    rows=[]
    for item in data:
        assert item['Config']['Labels']['hwjy.batch']==batch
        rows.append(dict(name=item['Name'],id=item['Id'],image=item['Image'],status=item['State']['Status'],mounts=[(m['Source'],m['Destination'],m['RW']) for m in item['Mounts']],ports=item['NetworkSettings']['Ports'],networks=[x['NetworkID'] for x in item['NetworkSettings']['Networks'].values()],compose=str(conf)))
    save(state/('resources-'+str(time.time_ns())+'.json'),rows)
def dbproof():
    global ids,uuids
    ids={name:cid(name) for name in dbs}
    ids['edge']=cid('edge')
    uuids={}
    for name,port in dbs.items():
        proof=sql(name,'select @@server_uuid,@@port,@@datadir,@@lower_case_table_names').split('\t')
        if proof[1:]!=[str(port),'/var/lib/mysql/','0' if name=='source' else '1']:raise Exception(name+' identity')
        uuids[name]=proof[0]
    assert len(set(uuids.values()))==len(dbs)
    if (state/'uuids.json').exists():
        if json.loads(read(state/'uuids.json'))!=uuids: raise Exception('UUID drift')
    else:
        for name in dbs:
            if sql(name,"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','information_schema','performance_schema','sys')")!='0':raise Exception('nonempty')
        save(state/'uuids.json',uuids)
if __name__=='__main__':
    compose()
    if sys.argv[1]=='infra':
        try:run(*dc,'up','-d','--wait','--wait-timeout','175','edge',*dbs)
        finally:inventory()
    dbproof()
    print('Verified dedicated DB instances',list(uuids))
