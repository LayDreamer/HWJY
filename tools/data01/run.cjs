// Run from the task checkout root. All lab credentials and dump bytes stay in process memory.
const fs=require('node:fs'), cp=require('node:child_process'), crypto=require('node:crypto')
const assert=require('node:assert/strict'), path=require('node:path')
const {setTimeout:wait}=require('node:timers/promises')
const uid=()=>crypto.randomBytes(32).toString('hex')
const digest=x=>crypto.createHash('sha256').update(x).digest('hex').toUpperCase()
const name='hwjy_data01_'+uid().slice(0,12), env={...process.env,MYSQL_ROOT_PASSWORD:uid(),D01_DB:uid(),D01_FAULT:'enabled'}
const root='http://127.0.0.1:19641'
for(const role of ['maker','checker','outside','other','limited','second'])env['D01_'+role]=uid()
function docker(args,input,silent=false) {
 const r=cp.spawnSync('docker',args,{env,input,encoding:'utf8',maxBuffer:33554432,windowsHide:true})
 if(r.status!==0 && !silent)throw Error('docker '+args[0]+' failed '+(r.stderr?.match(/ERROR \d+[^:]*:/)?.[0]||r.status))
 return r.status===0?r.stdout.trim():''
}
let id,net,host
const sql=(input,silent=false)=>docker(['exec','-i','-e','MYSQL_PWD',id,'mysql','--default-character-set=utf8mb4','-BNr'],input,silent)
const read=file=>fs.readFileSync(file,'utf8')
const tables='mdm_d01_scope mdm_d01_rule std_d01_audit std_d01_fact dq_d01_case std_d01_check'.split(' ')
const up=read('database/mysql/experiments/governance/mapping/candidate.sql')
function migrate(schema,down=false){
 assert(['data01_main','data01_restore'].includes(schema))
 const prefix='USE '+schema+';\n'
 const found=sql(prefix+"SELECT table_name FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name LIKE '%d01%'")
 if(down||found){
   assert.deepEqual(found.split('\n').sort(),tables.slice().sort())
   if(!down)return 'present'
   assert.equal(sql(prefix+'SELECT '+tables.map(t=>'(SELECT COUNT(*) FROM '+t+')').join('+')),'0')
 } else assert.equal(sql(prefix+"SELECT COUNT(*) FROM information_schema.tables WHERE table_schema=DATABASE() AND table_name IN ('dq_issue','std_projection_applied','pub_worker_lease')"),'3')
 sql(prefix+(down?read('database/mysql/experiments/governance/mapping/down.sql'):up))
 return down?'empty':'created'
}
function fixture(){
 const extract=(which,table)=>read('database/mysql/experiments/collection/access/001.'+which+'.sql').match(new RegExp('CREATE TABLE '+table+' [^;]+;'))[0]
 const main=['pub_worker_lease','dq_issue','std_projection_applied'].map(t=>extract('main',t)).join('\n')
 sql("CREATE DATABASE data01_main COLLATE utf8mb4_0900_bin;CREATE DATABASE data01_ods COLLATE utf8mb4_0900_bin;USE data01_main;"+main+
 "INSERT INTO pub_worker_lease(resource_key) VALUES ('goods');USE data01_ods;\n"+read('tools/data01/fixture.sql'))
 for(const value of ['created','present','empty','created','present'])assert.equal(migrate('data01_main',value==='empty'),value)
 const schema=sql("SELECT table_name,column_name,column_type FROM information_schema.columns WHERE table_schema='data01_main' AND table_name LIKE '%d01%' ORDER BY 1,ordinal_position")
 console.log('migration preflight up repeat down up repeat',digest(up),digest(schema))
 sql("CREATE USER 'g1_def'@'%' ACCOUNT LOCK;GRANT SELECT,INSERT,UPDATE,EXECUTE ON data01_ods.* TO 'g1_def'@'%';")
 for(const migration of ['001','002','004','005','006','007']){
   const file=read('database/mysql/experiments/collection/access/'+migration+'.ods.sql')
   const ddl=file.replace(/CREATE DEFINER=[^\n]+ PROCEDURE [\s\S]*?\nEND;/g,p=>'\nDELIMITER $$\n'+p.slice(0,-1)+'$$\nDELIMITER ;\n')
   sql('USE data01_ods;\n'+ddl)
 }
 sql("CREATE USER 'data01'@'%' IDENTIFIED BY '"+env.D01_DB+"';GRANT SELECT,INSERT,UPDATE ON data01_main.* TO 'data01'@'%';GRANT SELECT ON data01_ods.lab_publication TO 'data01'@'%';GRANT SELECT,INSERT,UPDATE ON data01_ods.int_projection_work TO 'data01'@'%';INSERT INTO data01_main.mdm_d01_scope VALUES ('T1','E1',0),('T1','E2',0),('T2','E1',0)")
 const line={key:'P01',code:'A01',row:'L01',doc:'SO-01',unit:'箱',spec:'500ml',quantity:2,org:'E1',at:'2025-01-01T00:00:00Z',fields:{state:'S',amount:'3.40'}}
 const insert=(num,rows,source='Nanda',type='Product',state='Published',count=rows.length)=>{
  const body=JSON.stringify(rows)
  sql("INSERT INTO data01_ods.lab_publication VALUES ("+num+",'T1','E1','"+source+"','S1','"+type+"','v"+num+"',DATE_ADD('2026-06-01',INTERVAL "+num+" SECOND),"+count+",'"+digest(body)+"',CONVERT(0x"+Buffer.from(body).toString('hex')+" USING utf8mb4),'"+state+"')")
 }
 insert(1,[line,{...line,row:'L02',at:'2026-01-01T00:00:00Z'},{...line,row:'L03',status:'Reversal',quantity:-2,original:'L01',at:'2026-01-01T00:00:00Z'}])
 const sale={...line,quantity:4}
 const first={...line,row:'R1',doc:'RT-1',status:'Return',quantity:-2,original:'L01',at:'2025-03-01T00:00:00Z'}
 const next={...first,row:'R2',doc:'RT-2',quantity:-1.5,at:'2026-02-01T00:00:00Z'}
 const adjustments=()=>{
  insert(6,[next,sale,first])
  insert(7,[{...next,quantity:-1},sale,first])
 }
 insert(2,[{...line,previous:'v1',quantity:3}])
 insert(3,[line],'Nanda','Product','Staging')
 insert(4,[line],'Nanda','Product','Published',2)
 insert(5,['Missing','Deleted','Sale','Sale','Sale','Sale','Sale','Sale','Sale','Sale','Sale','Sale'].map((status,i)=>({...line,status,row:'ERR'+i,...[{}, {},{unit:'桶'},{org:'OTHER'},{code:'Drift'},{key:''},{expected:'wrong'},{at:null},{row:'DUP'},{row:'DUP'},{fields:{state:'?',amount:'1.00'}},{fields:{state:'S',amount:'1.234'}}][i]})))
 for(const [i,src] of ['ETS','NC','EAS','OA'].entries())insert(10+i,[line],src)
 insert(20,Array.from({length:1000},(_,i)=>({...line,row:'PERF'+i,doc:'ORD'+(i>>1)})))
 for(const [i,t] of JSON.parse(read('tools/data01/tables.json')).entries())insert(100+i,[{...line,row:'ND'+i}], 'Nanda',t)
 return adjustments
}
async function run(){
 assert.equal(docker(['context','show']),'desktop-linux')
 assert(!process.env.DOCKER_HOST)
 const label='hwjy.task='+(process.env.D01_TASK==='HWJY-DATA-BATCH-02'?'HWJY-DATA-BATCH-02':process.env.D01_TASK==='HWJY-INTEGRATION-01'?'HWJY-INTEGRATION-01':'HWJY-DATA-BATCH-01')
 const image='mysql:8.4.11@sha256:0f51e63e537a1f176423fa03ef559aabe6fa4372a53160a44bc7e75da7d15364'
 console.log(name,'disposable regression, tmpfs, retire in finally',new Date().toISOString())
 net=docker(['network','create','--label',label,name])
 console.log('network',net)
 id=docker(['run','-d','--name',name,'--network',name,'--label',label,'--label','purpose=disposable-regression','-p','127.0.0.1:39641:3306','--tmpfs','/var/lib/mysql:rw,size=768m','-e','MYSQL_ROOT_PASSWORD','-e','MYSQL_ROOT_HOST=localhost',image,'--default-time-zone=+00:00','--mysqlx=OFF'])
 console.log('mysql',id,image,'127.0.0.1:39641')
 env.MYSQL_PWD=env.MYSQL_ROOT_PASSWORD
 for(let i=0;i<80;i++){
   env.D01_UUID=sql("SELECT @@server_uuid WHERE @@port=3306",true)
   if(env.D01_UUID)break
   await wait(800)
 }
 assert.match(env.D01_UUID,/^[0-9a-f-]{36}$/)
 const adjustments=fixture()
 const publish=require('./publish.cjs')({sql,uid,read,digest,agent:query=>{
   const saved=env.MYSQL_PWD
   try{
     env.MYSQL_PWD=env.D01_AGENT
     return docker(['exec','-i','-e','MYSQL_PWD',id,'mysql','--default-character-set=utf8mb4','-BNr','-ulink_agent','data01_ods'],query)
   } finally {env.MYSQL_PWD=saved}
 },env})
 sql("INSERT INTO data01_ods.int_projection_work(projector_id,scope_version_id,projector_version,mapping_version,subject_key,inputs) VALUES ('OTHER',999,1,0,'FULL',JSON_OBJECT()),('D01',998,1,0,'FULL',JSON_OBJECT('org','outside'))")
 const webEnv={...env};delete webEnv.D01_AGENT;delete webEnv.MYSQL_PWD;delete webEnv.MYSQL_ROOT_PASSWORD
 host=cp.spawn('dotnet',['bin/Release/net10.0/Data01.dll'],{cwd:__dirname,windowsHide:true,env:webEnv,stdio:['ignore','inherit','pipe']})
 host.stderr.on('data',d=>console.log('host diagnostics',d.toString().match(/\w+Exception/g)?.slice(0,2)))
 for(let i=0;i<60;i++){
   if(host.exitCode!==null)throw Error('Host failed')
   if(await fetch(root+'/api/data01/v1/me').then(r=>r.status===401).catch(()=>false))break
   await wait(300)
 }
 await require('./checks.cjs')({root,env,sql,wait,publish,adjustments})
 assert.equal(sql("SELECT COUNT(*) FROM data01_ods.int_projection_work WHERE scope_version_id IN (998,999) AND attempt_no=0 AND state='Pending' AND fencing_token=0"),'2')
 console.log('foreign consumer + outside scope untouched, token zero')

 const dump=docker(['exec','-e','MYSQL_PWD',id,'mysqldump','--single-transaction','--skip-comments','--no-tablespaces','--set-gtid-purged=OFF','data01_main'])
 sql('CREATE DATABASE data01_restore COLLATE utf8mb4_0900_bin;USE data01_restore;\n'+dump)
 for(const t of [...tables,'dq_issue','std_projection_applied']){
   const checksum=db=>digest(sql('SELECT * FROM '+db+'.'+t+' ORDER BY 1,2'))
   assert.equal(checksum('data01_main'),checksum('data01_restore'))
 }
 console.log('restore 8 tables byte comparison PASS',digest(dump))
 if(process.env.D01_SCREEN)await require('./browser.cjs')({root,env})
}
run().catch(e=>{console.error(e.message,e.stack.split('\n').slice(1,4).join('\n'));process.exitCode=1}).finally(async()=>{
 if(host&&host.exitCode===null){host.kill();await wait(900)}
 if(id){
   const c=JSON.parse(docker(['inspect','--size',id]))[0]
   assert(c.Id===id&&c.Name==='/'+name&&c.NetworkSettings.Networks[name].NetworkID===net&&c.Mounts.every(m=>m.Type==='tmpfs'))
   console.log('write layer',c.SizeRw,'mounts',JSON.stringify(c.HostConfig.Tmpfs))
   if(env.D01_UUID)assert.equal(sql("SELECT COUNT(*) FROM information_schema.processlist WHERE ID<>CONNECTION_ID() AND USER NOT IN ('event_scheduler','system user')"),'0')
   docker(['stop','--time','60',id])
   assert.equal(docker(['inspect','--format','{{.State.ExitCode}} {{.State.OOMKilled}}',id]),'0 false')
   docker(['rm',id])
 }
 if(net){assert.equal(docker(['network','inspect','--format','{{len .Containers}}',net]),'0');docker(['network','rm',net])}
 console.log('retired',name)
})
