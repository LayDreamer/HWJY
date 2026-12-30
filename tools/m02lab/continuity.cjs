const {login,lab}=require('./API.cjs')
const fs=require('node:fs'), path=require('node:path')
const {createHash}=require('node:crypto')
;(async()=>{
  const a=await login('owner')
  const {id,revision,template}=JSON.parse(fs.readFileSync(path.join(lab,'last-run.json'),'utf8'))
  const campaign=await a.call('detail',{id})
  const original=await a.call('detail',{id,revision:1})
  const master=await a.call('detail',{id:template})
  const rows=await a.call('list',{kind:'campaign',keyword:id})
  if (campaign.revision!==revision || original.config.account || campaign.history.length!==revision ||
      rows.total!==1 || rows.items[0].revision!==revision || !master.enabled || campaign.templateId!==template) throw Error('state')
  const digest=createHash('sha256').update(JSON.stringify({campaign,original,master,rows})).digest('hex')
  const p=path.join(lab,'before.sha256')
  if(process.argv.includes('--before')) fs.writeFileSync(p,digest)
  else if(fs.readFileSync(p,'utf8')!==digest) throw Error('changed')
  console.log('PASS historical version, latest revision, campaign list, authority references, source template and grants digest '+digest)
})().catch(()=>{console.error('M02 continuity check failed');process.exitCode=1})

