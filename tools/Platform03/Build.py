"""Build from verified I02 local deployment assets and a clean set of current publishes."""
import hashlib, json, sys, zipfile
from pathlib import Path
here = Path(__file__).resolve().parent
template, publish, output, inventory = map(Path, sys.argv[1:])
def sha(data):
    return hashlib.sha256(data).hexdigest()
def check(ok, message):
    if not ok:
        raise ValueError(message)
check(sha(template.read_bytes()) == '1da4e6ae9646794f3f78b17b73ad56320233519c6eaf45a428ec1245be525b5b','I02 template')
with zipfile.ZipFile(template) as z:
    files = {k:z.read(k) for k in z.namelist()}
    check(len(files)==len(z.infolist()), 'duplicate')
old = files.pop('SHA256SUMS.txt').decode('utf-8-sig').splitlines()
check({s[66:]:s[:64] for s in old} == {k:sha(v) for k,v in files.items()},'old manifest')
def read(k):
    return files[k].decode('utf-8-sig').replace('\r','')
def replace(k,a,b):
    text=read(k)
    check(a in text,(k,a))
    files[k]=text.replace(a,b).encode()
for name, folder in [('api','api'),('a05','tools/a05'),('worker','tools/worker'),('init','tools/Hwjy.Init/bin/Release/net10.0')]:
    prefix='Trial/'+folder+'/'
    for k in list(files):
        if not k.startswith(prefix) or not k.endswith(('.dll','.so','.deps.json','.runtimeconfig.json')):
            continue
        new=publish/name/k[len(prefix):]
        check(new.is_file(), k)
        files[k]=new.read_bytes()
    dep=(publish/name/'FreeScheduler.dll').read_bytes()
    check(sha(dep)=='ff99b4085a64e9b378953b60524bc4669022e8153ac071ce2e3be170fc50f70e','FreeScheduler')
    files[prefix+'FreeScheduler.dll']=dep
version=json.loads(files['version.json'])
version.update(task='HWJY-PLATFORM-03',source='PLATFORM-03 standalone candidate',batch=output.parent.name,
               branch='feature/hwjy-platform-03',HEAD='a3bd0f2c6e02e49209e1b7e6ff525b1dfbba60bb',
               count=len(inventory.read_bytes().splitlines()),manifest=sha(inventory.read_bytes()))
files['version.json']=json.dumps(version,indent=2).encode()
k='AB02.ps1'
s=read(k)
s=s[:s.index(" $expected='ff99")]+s[s.index(' foreach($file in Get-ChildItem'):]
files[k]=s.encode()
replace(k,'e91dfdc42bc6040288ce1d5ecd9b23d9bdb6387ef37ede0c8aa3836c785e1751',version['manifest'])
replace(k,'-ne 1918','-ne '+str(version['count']))
replace(k,'HWJY-INTEGRATION-02','HWJY-PLATFORM-03')
replace(k,'if(Test-Path .pub01)',"if((Test-Path .pub01) -or (Test-Path ../Lab))")
replace('Trial/tools/split/setup.ps1'," $lib='C:/Program Files/dotnet/shared/Microsoft.AspNetCore.App/10.0.7'",'')
k='Trial/tools/split/setup.ps1'
replace(k,'function Install-Partition([int]$index) {','function Install-Partition([int]$index,[int]$subjectSuffix=$index) {')
replace(k,'5100$index','5100$subjectSuffix')
replace(k,'MAPV$index','MAPV$subjectSuffix')
k='Trial/tools/split/link.ps1'
replace(k," $lib='C:/Program Files/dotnet/shared/Microsoft.AspNetCore.App/10.0.7'",r""" $runtime=dotnet --list-runtimes|Where-Object {$_ -match '^Microsoft.AspNetCore.App 10\.0\.\d+ \['}|Select-Object -Last 1
 if($runtime -notmatch '^Microsoft.AspNetCore.App (10\.0\.\d+) \[(.+)\]$'){throw 'ASP.NET Core 10 required'}
 $lib=Join-Path $Matches[2] $Matches[1]""")
replace(k," $id=docker run", """ $storage=@('--tmpfs','/var/lib/mysql:rw,size=768m')
 if(Test-Path "$t/persistent"){
  if(docker volume ls -q --filter "name=^$name-data$"){throw 'Existing data'}
  docker volume create --label "hwjy.integration=$name" "$name-data"|Out-Null
  $storage=@('--mount',"type=volume,source=$name-data,target=/var/lib/mysql")
  $boot=$boot.Replace('openssl rand -hex 32 >/tmp/.a05-root;', 'if [ -s /var/lib/mysql/.p03 ]; then cp /var/lib/mysql/.p03 /tmp/.a05-root; elif [ -d /var/lib/mysql/mysql ]; then exit 3; else openssl rand -hex 32 >/tmp/.a05-root; fi;')
 }
 $id=docker run""")
replace(k,'--tmpfs /var/lib/mysql:rw,size=768m','@storage')
replace(k,' $link|ConvertTo-Json|Set-Content "$t/$name.json"\n $link', ''' if(Test-Path "$t/persistent"){docker exec $id sh -c 'umask 077; cp /tmp/.a05-root /var/lib/mysql/.p03'}
 $link|ConvertTo-Json|Set-Content "$t/$name.json"
 $link''')
k='Trial/tools/a05lab/Database.ps1'
replace(k,'if [ ! -s /tmp/.a05-root ]; then','if [ -s /var/lib/mysql/.p03 ]; then cp /var/lib/mysql/.p03 /tmp/.a05-root; elif [ ! -s /tmp/.a05-root ]; then')
replace(k,'        Wait-A05Database','''        Wait-A05Database
        if(Test-Path "$lab/persistent"){docker exec $a05.id sh -c 'umask 077; cp /tmp/.a05-root /var/lib/mysql/.p03'}''')
k='Split.ps1'
replace(k,"[string]$Action)","[string]$Action,[switch]$Persistent)")
replace(k,'  @(docker ps',"""  if($Persistent){'PLATFORM-03'|Set-Content "$t/persistent"}
  @(docker ps""")
replace(k,"'HWJY-INTEGRATION-02 disposable synthetic A05 + 3 dedicated tmpfs; Retire after use'",'"PLATFORM-03 synthetic persistent=$Persistent"')
replace(k,'if($index -lt 3){Install-Partition $index}',"""if($Persistent -and $index -eq 2){
    $original=$secrets.link
    try{$secrets.link=$secrets.eastapp;Install-Partition 1 3}finally{$secrets.link=$original}
    # The original browser run creates dealers and stores interactively. A clean extraction has none.
    Invoke-A05Local "INSERT INTO mkt_ch_party (OrgId,SubjectId,Code,ParentCode,Tier,Name,Region,ManagerId,Enabled,Starts,Ends,Revision) VALUES (850802000000000001,51001,'DL01','',1,'合成经销商','河西',850803000000000001,1,'2026-01-01','2027-02-01',1),(850802000000000001,51001,'SHOP01','DL01',3,'合成门店','河西',850803000000000002,1,'2026-01-01','2027-02-01',1);" admincore_host
    Invoke-A05Local "INSERT INTO mkt_ch_party SELECT OrgId,51003,Code,ParentCode,Tier,Name,Region,ManagerId,Enabled,Starts,Ends,Revision FROM mkt_ch_party WHERE SubjectId=51001 AND OrgId=850802000000000001;" admincore_host
   }elseif($index -lt 3){Install-Partition $index}""")
replace(k,'HWJY-INTEGRATION-02 healthy','PLATFORM-03 healthy')
replace(k,' . "$kit/link.ps1"',""" if($Action -eq 'Retire' -and (Test-Path "$t/persistent")){throw 'Persistent data protected'}
 . "$kit/link.ps1" """)
replace(k,'if(Test-Path -LiteralPath $t)',"if((Test-Path -LiteralPath $t) -or (Test-Path .pub01))")
replace('Verify.mjs'," test('unchanged catalog rows", """ if (process.env.P03_TEST_REVOCATION === t.id) {
  proof()
  const toggle=(a,b)=>sql('UPDATE base_role SET IsDeleted='+b+' WHERE Id='+role+' AND IsDeleted='+a+'; SELECT ROW_COUNT()')
  requireOk(toggle(0,1)==='1','synthetic role active')
  try{
   for(const [key,q] of [['scope',{}],['options',units],['detail',{kind:'product',id:x.id}]]){
    await call(user,key,q,null,denied)
    test('revoked old session '+key,true)
   }
  }finally{requireOk(toggle(1,0)==='1','reactivate synthetic role')}
  const granted=await login('pubview')
  await scope(granted)
  test('permissions restored',(await call(granted,'options',filter)).total===2)
 }
 test('unchanged catalog rows""")
for entry in ('Platform03.ps1','README.md','dual.cjs'):
    files[entry]=(here/entry).read_bytes()
files['SHA256SUMS.txt']=''.join(sha(v)+'  '+k+'\n' for k,v in sorted(files.items())).encode()
with zipfile.ZipFile(output,'x',zipfile.ZIP_DEFLATED,compresslevel=3) as z:
    for k,v in sorted(files.items()):
        check(not k.lower().endswith(('.zip','.pfx','.key','.snk','.pem','.dpapi','.env','.log')),k)
        z.writestr(k,v)
with zipfile.ZipFile(output) as z:
    check(len(files)==len(z.infolist()) and all(sha(z.read(k))==sha(v) for k,v in files.items()),'readback')
print(output.name,len(files),sha(output.read_bytes()))
