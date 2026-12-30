// Produce local-only, separately versioned projections. Never edit released bytes.
import fs from 'node:fs'
import { createHash } from 'node:crypto'
import assert from 'node:assert/strict'
const dir = 'database/mysql/'
const [boot, base] = JSON.parse(fs.readFileSync(dir+'manifest.json')).migrations
const sha = b => createHash('sha256').update(b).digest('hex')
const sql = fs.readFileSync(dir+base.path)
assert.equal(sha(sql),base.checksum)
const tables = [...sql.toString().matchAll(/^CREATE TABLE `(base_\w+)` [\s\S]*?^\) ENGINE=.*?;$/gm)]
assert.equal(new Set(tables.map(m=>m[1])).size,33)
for (const target of ['main','log']) {
  const group = tables.filter(m=>['base_login_log','base_operation_log'].includes(m[1]) === (target==='log'))
  assert.equal(group.length,target==='log'?2:31)
  const forward = group.map(m=>m[0]).join('\n')+'\n'
  const reverse = group.map(m=>'DROP TABLE `'+m[1]+'`;').reverse().join('\n')+'\n'
  const entry = {...base,name:'G0 development '+target, version:'20261227.00'+(target==='main'?1:2),
    path:'dev/'+target+'.sql',checksum:sha(forward),rollbackPath:'dev/'+target+'.down.sql',rollbackChecksum:sha(reverse)}
  fs.mkdirSync(dir+'dev',{recursive:true})
  fs.writeFileSync(dir+entry.path,forward)
  fs.writeFileSync(dir+entry.rollbackPath,reverse)
  const file = dir+'dev-'+target+'.json'
  const extra = fs.existsSync(file) ? JSON.parse(fs.readFileSync(file)).migrations.slice(2) : []
  fs.writeFileSync(file,JSON.stringify({migrations:[boot,entry,...extra]},null,2)+'\n')
}
