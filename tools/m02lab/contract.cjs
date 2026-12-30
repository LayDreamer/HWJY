// Optional read-only projection check against the independently produced A03 synthetic sample.
// Never copy the input block, physical identifiers, or raw codes.
const fs = require('node:fs')
const path = require('node:path')
const assert = require('node:assert/strict')
const {output,upstream}=JSON.parse(fs.readFileSync(process.argv[2],'utf8').replace(/^\uFEFF/,''))
const root=path.resolve(__dirname,'../../src/modules/company/HWJY.Marketing/CampaignDesign/Rules')
const archive=JSON.parse(fs.readFileSync(path.join(root,'A03.archive.json'),'utf8'))
const old=JSON.parse(fs.readFileSync(path.join(root,'A03-A04.samples.json'),'utf8')).find(x=>x.caseId==='old')
for(const key of ['codeId','rootCodeId','physicalItemId','relationVersion','productId','observedAt','reason','batchId','status','evidenceRef']){
  if(typeof output[key]!=='string'||!output[key])throw Error('Missing A03 output field '+key)
}
for(const [key,value] of Object.entries(archive)){
  if(output[key]!==value)throw Error('Check version of field '+key)
}
assert.equal(upstream.productCode,'00017')
assert.equal(upstream.batchId,old.a04Input.batchId)
assert.equal(archive.evidenceRef,old.a04Output.evidenceRef)
assert.ok(Date.parse(archive.occurredAt)<Date.parse(old.validFrom))
assert.notEqual(archive.productId,old.a04Output.productId)
console.log('A03 projected fields match including source version, OLD-01, evidence and times. Same-period A04 mapping missing. Pending only.')

