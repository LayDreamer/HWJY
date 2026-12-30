// Only accept a local development Host. Keep platform and other candidates' generated types intact.
import fs from 'node:fs/promises'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const root = path.resolve('../../..')
const state = JSON.parse(await fs.readFile(path.join(root, 'Lab/state.json'), 'utf8'))
if (!/^m02-[a-f0-9]+$/.test(state.tag) || !Number.isInteger(state.api) || state.api < 20000) throw Error('Missing M02 lab')
const reply = await fetch('http://127.0.0.1:' + state.api + '/doc/admin/swagger/admin/swagger.json', {redirect:'error'})
if (!reply.ok) throw Error('Missing OpenAPI')
const spec = await reply.json()
const prefix = '/api/admin/campaign-design/'
spec.paths = Object.fromEntries(Object.entries(spec.paths).filter(([name]) => name.startsWith(prefix)))
const actions = ['scope','list','detail','trial','edit','review','authorize','preview','inbox']
if (Object.keys(spec.paths).length !== actions.length) throw Error('Unexpected M02 endpoints')
for (const key of actions) {
  const op = spec.paths[prefix + key]?.[key === 'scope' ? 'get' : 'post']
  if (!op) throw Error('Missing ' + key)
  if (op['x-permission'] !== 'api:admin:campaign-design:' + key) throw Error('Missing runtime permission ' + key)
  for (const status of ['200','401','403','500']) {
    const response = op.responses?.[status]
    if (!response?.headers?.['X-Trace-Id'] || !response.description.includes('traceId')) throw Error('Missing trace/error contract ' + key)
  }
  const keys = op.parameters?.filter(p => p.in === 'header' && p.name === 'Idempotency-Key') || []
  if (['edit','review','authorize'].includes(key)) {
    if (keys.length !== 1 || !keys[0].required || keys[0].schema.format !== 'uuid' || !op.description.includes('M02.Key'))
      throw Error('Missing required runtime key ' + key)
  } else if (keys.length) throw Error('Unexpected write key ' + key)
}
const schemas = {}
function follow(node) {
  if (!node || typeof node !== 'object') return
  if (node.$ref) {
    const name = node.$ref.split('/').at(-1)
    if (schemas[name]) return
    schemas[name] = spec.components.schemas[name]
    if (!schemas[name]) throw Error('Missing schema ' + name)
    follow(schemas[name])
  } else Object.values(node).forEach(follow)
}
follow(spec.paths)
spec.components.schemas = schemas
spec.info = {title:'A06-M02 · 仅限合成预演',version:'M02.lab.1'}
delete spec.servers
delete spec.tags
await fs.mkdir(path.join(root,'Checks'),{recursive:true})
await fs.writeFile(path.join(root, 'Checks/M02.openapi.json'), JSON.stringify(spec,null,2))
const result = await generateApi({
  spec, output: false, templates: path.resolve('gen/templates'),
  httpClientType: 'axios', modular: true, moduleNameIndex: 2, moduleNameFirstTag: true,
  unwrapResponseData: true, generateUnionEnums: true, defaultResponseType: 'AxiosResponse'
})
const output = path.resolve('src/api/marketing')
await fs.mkdir(output, { recursive: true })
for (const name of ['CampaignDesign','data-contracts']) {
  const file = result.files.find(f => f.fileName === name)
  if (!file) throw Error('Missing M02 output ' + name)
  const code = file.fileContent.replaceAll('./http-client','../admin/http-client')
  // The R1 procedure-call template must retain all three mandatory headers.
  if (name === 'CampaignDesign' && (code.match(/"Idempotency-Key":\s*string/g) || []).length !== 3)
    throw Error('Required M02 headers omitted from the generated client')
  await fs.writeFile(path.join(output,name+'.ts'),code)
}
console.log('M02 checked',actions.length,'routes and',Object.keys(schemas).length,'schemas')

