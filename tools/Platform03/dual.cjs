const fs=require('node:fs'),assert=require('node:assert/strict')
const {api,accounts}=JSON.parse(fs.readFileSync(0,'utf8').replace(/^\uFEFF/,''))
assert(/^http:\/\/127\.0\.0\.1:46\d{3}$/.test(api))
const auth={}
async function call(user,route,body,key=crypto.randomUUID()){
 if(!auth[user]){
 const r=await fetch(api+'/api/admin/auth/login',{method:'POST',headers:{'content-type':'application/json'},body:JSON.stringify({userName:user,password:accounts[user],accountType:1})}).then(r=>r.json())
 assert(r.data?.accessToken);auth[user]='Bearer '+r.data.accessToken
 }
 const response=await fetch(api+'/api/admin/'+route,{redirect:'error',method:body?'POST':'GET',headers:{Authorization:auth[user],'content-type':'application/json','Idempotency-Key':key},body:JSON.stringify(body)})
 const b=await response.json()
 return {http:response.status,b,cache:response.headers.get('cache-control')}
}
const req=(n,identity,op,rest={})=>({expectedOrgId:'85080200000000000'+n,subject:'5100'+n,identity,action:{op},...rest})
async function test(user,body,expected=200,key,route='integration/execute'){
 const {http,b,cache}=await call(user,route,body,key)
 console.log(user,body?.subject,body?.identity,body?.action?.op||route,http,b.code,b.data?.code||'',cache)
 assert.equal(http,expected)
 assert.equal(!!b.success,expected===200)
 if(http===200&&route.includes('integration'))assert(cache.includes('no-store'))
 return b.data
}

async function run(){
 const list=await test('owner',undefined,200,undefined,'integration/scope')
 assert.deepEqual([...new Set(list.map(x=>x.subject))].sort(),['51001','51003'])
 const member=subject=>req(1,'member','mine',{subject})
 if(process.argv.includes('--read')){
  for(const subject of ['51001','51003']){
   const r=await test('owner',member(subject))
   assert.equal(r.members.length,1)
  }
  console.log('PASS restored dual membership')
  return
 }
 const same=crypto.randomUUID()
 const ids=await Promise.all(['51001','51003'].map(async subject=>{
  const b=await test('owner',req(1,'member','register',{subject}),200,same)
  const r=await test('owner',member(subject))
  assert.equal(r.members.length,1)
  return r.members[0].id
 }))
 assert.notEqual(ids[0],ids[1])
 await Promise.all(Array.from({length:24},async(_,i)=>{
  const n=i%2
  const res=await call('owner','integration/execute',member(n?'51003':'51001'))
  assert.equal(res.http,200)
  assert.deepEqual(res.b.data.members.map(m=>m.id),[ids[n]])
 }))
 console.log('PASS same org, same actor, 2 subjects, 1 request key and 24 concurrent reads')
}
run().catch(e=>{console.log('failure',e.name,e.code);process.exitCode=1})
