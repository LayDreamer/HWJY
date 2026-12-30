"""Isolated full database logical restore after application exit. No dumps on disk."""
from pathlib import Path
from hashlib import sha256
import os,sys,subprocess,json,secrets,re,time
assert __debug__
F=Path(__file__).resolve().parent
T=sys.argv[1];assert T in ('T3','T4')
base=F/T
assert Path.cwd().resolve()==base/'Source' and not Path('.git').exists()
assert not any(os.environ.get(k) for k in ('HWJY_FORMAL_PROFILE','HWJY_G1_LOCAL','DOCKER_HOST'))
ct=T=='T3'
p=json.loads((base/('Lab/proof.json' if ct else 'private/state.json')).read_bytes())
source=p['id'];assert re.fullmatch('[0-9a-f]{64}',source)
origin=p['serverUuid' if ct else 'uuid']
assert re.fullmatch('[0-9a-f-]{36}',origin)
prefix='ct_' if ct else 'hwjy_a04_'
dbs=[prefix+x for x in ('main','log')]
lab=base/('Lab/'+p['project'] if ct else 'private')
assert (re.fullmatch(r'ct[0-9a-f]{32}',p['project']) and lab.parent==base/'Lab') if ct else re.fullmatch('a04d03-[0-9a-f]{14}',p['name'])
for mark in ('api','web'):
  if ct:
    assert not (lab.parent/(mark+'.pid')).exists()
  else:
    pid=json.loads((lab/(mark+'.json')).read_bytes())
    assert pid['name']==p['name'] and str(pid['pid']).isdigit() and str(pid['start']).isdigit()
    q=f"$ErrorActionPreference='Stop';$pr=Get-Process|Where-Object Id -eq {pid['pid']};if($pr -and $pr.StartTime.ToUniversalTime().Ticks.ToString() -eq '{pid['start']}'){{exit 1}};exit 0"
    subprocess.run(['pwsh','-NoProfile','-Command',q],check=True)
ports=[p['api'],p['api']+1,p['web']] if ct else [p['apiPort'],p['grpcPort'],p['webPort']]
assert all(type(x)==int and 36000<=x<65536 for x in ports)
q='$ps=[Net.NetworkInformation.IPGlobalProperties]::GetIPGlobalProperties().GetActiveTcpListeners().Port;if(@('+','.join(map(str,ports))+')|Where-Object {$_ -in $ps}){exit 1}'
subprocess.run(['pwsh','-NoProfile','-Command',q],check=True)
def run(args,data=None,secret=None,timeout=180,quiet=False):
  env=os.environ.copy()
  if secret:env['MYSQL_PWD']=secret
  r=subprocess.run(args,env=env,input=data,capture_output=True,timeout=timeout)
  if r.returncode:
    if quiet:return b''
    err=re.search(rb'(ERROR \d+ \(\w+\)(?: at line \d+)?|Error: \d+)',r.stderr)
    raise RuntimeError((args[0],args[3] if len(args)>3 else '-',r.returncode,err[0] if err else 'suppressed'))
  return r.stdout
def dock(*args,**opts):return run(['docker','--context','desktop-linux',*args],**opts)
assert dock('context','inspect','desktop-linux','--format','{{.Endpoints.docker.Host}}').strip()==b'npipe:////./pipe/dockerDesktopLinuxEngine'
def check_source():
  run(['pwsh','-NoProfile','-File','tools/CodeTrace/Lab.ps1' if ct else 'tools/a04-lab/Lab.ps1','-Action','Proof' if ct else 'Check'])
  live=json.loads(dock('inspect',source))[0]
  assert live['Id']==source and live['State']['Running']
  assert live['Config']['Image'].startswith('mysql:8.4.11')
  return live['Image']
image=check_source()
assert image==dock('image','inspect','mysql:8.4.11','--format','{{.Id}}').decode().strip()
def k(name):return (lab/(name if ct else name+'.key')).read_text().strip()
srcroot=k('mysql_root' if ct else 'root')
migrate=k('migrate')
dstroot=secrets.token_hex(32)
dstmigrate=secrets.token_hex(32)
def sql(cid,query,db='',admin=True,quiet=False):
  key=(srcroot if admin else migrate) if cid==source else (dstroot if admin else dstmigrate)
  user='root' if admin else (prefix+'migrate' if cid==source else 'i01_restore')
  args=['-uroot'] if admin else ['-u'+user,'--protocol=tcp','-h127.0.0.1','--ssl-mode=REQUIRED','-P'+str(p['port'] if ct and cid==source else 3306)]
  return dock('exec','-i','-e','MYSQL_PWD',cid,'mysql','--binary-mode','--default-character-set=utf8mb4','--batch','--skip-column-names',*args,*([db] if db else []),secret=key,data=query if type(query) is bytes else query.encode(),quiet=quiet).decode().strip()
def dump(cid,db):
  key=migrate if cid==source else dstmigrate
  user=prefix+'migrate' if cid==source else 'i01_restore'
  return dock('exec','-e','MYSQL_PWD',cid,'mysqldump','--protocol=tcp','-h127.0.0.1','--ssl-mode=REQUIRED','-P'+str(p['port'] if ct and cid==source else 3306),'-u'+user,'--single-transaction','--no-tablespaces','--skip-triggers','--skip-comments','--skip-add-drop-table','--skip-add-locks','--skip-lock-tables','--hex-blob','--set-gtid-purged=OFF','--order-by-primary','--skip-disable-keys','--default-character-set=utf8mb4',db,secret=key)
def count(cid):
  return int(sql(cid,"SELECT COUNT(*) FROM information_schema.processlist WHERE id <> connection_id() AND user NOT IN ('event_scheduler','system user')"))
def idle(cid):
  for i in range(15):
    if count(cid)==0:return 0
    time.sleep(1)
  raise RuntimeError('Active clients')
def inspect(cid,db):
  for table,col in (('triggers','trigger_schema'),('routines','routine_schema'),('events','event_schema'),('views','table_schema')):
    assert sql(cid,f"SELECT COUNT(*) FROM information_schema.{table} WHERE {col}='{db}'")=='0'
  tables=int(sql(cid,f"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema='{db}' AND table_type='BASE TABLE'"))
  assert tables>0
  migration=sql(cid,"SELECT Version,Status FROM p0_schema_migration ORDER BY Version",db,False)
  assert migration and all(re.fullmatch(r'\d{8}\.\d+\tSucceeded',s) for s in migration.splitlines())
  rows=sql(cid,f"SELECT table_name FROM information_schema.tables WHERE table_schema='{db}' ORDER BY table_name").splitlines()
  assert all(re.fullmatch(r'[a-zA-Z_0-9]+',s) for s in rows) and len(rows)==tables
  counts=sql(cid,'\n'.join(f'SELECT COUNT(*) FROM \x60{t}\x60;' for t in rows),db,False)
  vals=list(map(int,counts.splitlines()))
  assert len(vals)==len(rows)
  return dict(tables=tables,rows=sum(vals),countsHash=sha256(counts.encode()).hexdigest(),migrations=migration.splitlines())
def ver(cid):return sql(cid,'SELECT VERSION(),@@lower_case_table_names,@@collation_server,@@character_set_server')
def restore_stream(data):
  # mysqldump expands inherited _0900_bin collation into column COLLATE clauses.
  # Feeding them back literally makes MySQL 8.4 print an extra CHARACTER SET on re-export.
  # Recreate the original implicit column attributes only within those table declarations.
  # Never rewrite any INSERT, candidate SQL, migration, or on-disk dump.
  changes=0
  def ddl(m):
    nonlocal changes
    block=m[0]
    assert b'DEFAULT CHARSET=utf8mb4 COLLATE=utf8mb4_0900_bin' in block
    block,n=re.subn(rb'(?m)^(  `[a-z_]+` (?:var)?char\(\d+\)) COLLATE utf8mb4_0900_bin ',rb'\1 ',block)
    changes+=n
    return block
  stream=re.sub(rb'(?ms)^CREATE TABLE `(?:mkt_ct|std_ur)_[a-z_]+` \(.*?^\) ENGINE=InnoDB[^;]*;',ddl,data)
  assert [x for x in data.splitlines() if x.startswith(b'INSERT')] == [x for x in stream.splitlines() if x.startswith(b'INSERT')]
  return stream,changes
assert sql(source,'SELECT @@server_uuid')==origin
assert idle(source)==0
character=ver(source)
assert re.fullmatch(r'8\.4\.11\t[01]\tutf8mb4_[a-z0-9_]+\tutf8mb4',character)
dumps={};proof={}
for db in dbs:
  proof[db]=inspect(source,db)
  dumps[db]=dump(source,db)
  assert dumps[db] and b'CREATE TABLE' in dumps[db] and b'DROP TABLE' not in dumps[db] and b'CREATE DATABASE' not in dumps[db]
  proof[db].update(bytes=len(dumps[db]),sourceSHA256=sha256(dumps[db]).hexdigest())
idle(source)
print('source quiescent, schemas and logical backups checked',flush=True)
name='i01r'+T[1]+'-'+secrets.token_hex(9)
work=F/name;work.mkdir()
run(['icacls',str(work),'/inheritance:r','/grant:r',os.environ['USERNAME']+':(OI)(CI)F','*S-1-5-18:(OI)(CI)F'])
rootfile=work/'restore.key';rootfile.write_text(dstroot)
(work/'migrate.key').write_text(dstmigrate)
assert name not in dock('volume','ls','-q').decode().splitlines()
assert name not in dock('ps','-a','--format','{{.Names}}').decode().splitlines()
assert dock('volume','create','--label','hwjy.i01.restore='+name,name).strip().decode()==name
dest=dock('run','-d','--pull','never','--network','none','--name',name,'--label','hwjy.i01.restore='+name,'--memory','800m','--cpus','2','--mount','type=volume,src='+name+',dst=/var/lib/mysql','--mount','type=bind,src='+str(rootfile)+',dst=/run/secrets/root,readonly','-e','MYSQL_ROOT_PASSWORD_FILE=/run/secrets/root',image,'--lower-case-table-names='+character.split('\t')[1],'--collation-server='+character.split('\t')[2],'--character-set-server=utf8mb4','--mysqlx=OFF','--skip-log-bin','--innodb-buffer-pool-size=128M').decode().strip()
assert re.fullmatch('[a-f0-9]{64}',dest) and dest!=source
(work/'state.json').write_text(json.dumps(dict(restore=dest,trial=T,image=image,volume=name)))
def target():
  m=json.loads(dock('inspect',dest))[0]
  assert m['Id']==dest and m['Name']=='/'+name and m['Image']==image and m['Config']['Labels']['hwjy.i01.restore']==name
  assert m['HostConfig']['NetworkMode']=='none' and not m['HostConfig']['PortBindings']
  assert [v['Name'] for v in m['Mounts'] if v['Destination']=='/var/lib/mysql' and v['Type']=='volume']==[name]
  return m['State']
assert target()['Running']
for _ in range(120):
  if dock('exec',dest,'cat','/proc/1/comm',quiet=True).strip()==b'mysqld' and sql(dest,'SELECT 1',quiet=True)=='1':break
  time.sleep(1)
else:raise RuntimeError('Restore server startup timeout')
uuid=sql(dest,'SELECT @@server_uuid')
assert re.fullmatch('[0-9a-f-]{36}',uuid) and uuid!=origin and ver(dest)==character
result=dict(trial=T,isolatedNoNetwork=True,noPublishedPorts=True,differentServerAndVolume=True,sameImage=True,serverSettings=character,sourceUUIDSHA256=sha256(origin.encode()).hexdigest(),restoreUUIDSHA256=sha256(uuid.encode()).hexdigest(),databases=proof)
try:
  assert sql(dest,"SELECT COUNT(*) FROM information_schema.schemata WHERE schema_name NOT IN ('mysql','sys','information_schema','performance_schema')")=='0'
  result['initialSchemas']=0
  sql(dest,f"CREATE USER 'i01_restore'@'%' IDENTIFIED BY '{dstmigrate}' REQUIRE SSL;")
  for db in dbs:
    col=sql(source,f"SELECT default_collation_name FROM information_schema.schemata WHERE schema_name='{db}'")
    assert re.fullmatch(r'utf8mb4_[a-z0-9_]+',col)
    grant=db.replace('_',r'\_')
    sql(dest,f'CREATE DATABASE \x60{db}\x60 CHARACTER SET utf8mb4 COLLATE {col};GRANT SELECT,INSERT,CREATE,INDEX,REFERENCES ON \x60{grant}\x60.* TO \x27i01_restore\x27@\x27%\x27;')
    assert sql(dest,'SELECT @@server_uuid,DATABASE(),CURRENT_USER()',db,False)==f'{uuid}\t{db}\ti01_restore@%'
    stream,changes=restore_stream(dumps[db])
    proof[db].update(inheritedCollationFields=changes,restoreStreamSHA256=sha256(stream).hexdigest())
    sql(dest,stream,db,False)
    back=inspect(dest,db)
    assert all(proof[db][k]==v for k,v in back.items())
    proof[db].update(tableCountsAndVersionsEqual=True,restoreSHA256=sha256(dump(dest,db)).hexdigest())
    assert proof[db]['sourceSHA256']==proof[db]['restoreSHA256']
    print(db,'logical restore equal',proof[db]['tables'],proof[db]['rows'],flush=True)
  assert check_source()==image
  result['sourceClients']=idle(source)
  result['passed']=True
finally:
  result['restoreClients']=idle(dest)
  assert target()['Running'] and sql(dest,'SELECT @@server_uuid')==uuid
  dock('stop','-t','45',dest)
  end=target()
  result.update(stopped=not end['Running'],exit=end['ExitCode'],oom=end['OOMKilled'])
  out=F/'kit'/'Web';out.mkdir(exist_ok=True,parents=True)
  (out/(T+'-recovery-'+name+'.json')).write_text(json.dumps(result,indent=2))
  assert not end['Running'] and end['ExitCode']==0 and not end['OOMKilled']
print('PASS two-schema recovery, no live app clients and restore instance exited, volume retained')
