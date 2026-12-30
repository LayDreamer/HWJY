// Follow gen/g1.mjs with a dedicated output directory and the local A04 API only.
import fs from 'node:fs/promises'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const port = Number(process.argv[2])
if (!Number.isInteger(port) || port < 1024 || port > 65535) throw Error('Usage: node gen/a04.mjs <A04 loopback port>')
const response = await fetch('http://127.0.0.1:' + port + '/doc/admin/swagger/admin/swagger.json', { redirect: 'error' })
if (!response.ok) throw Error('A04 local OpenAPI unavailable')
const spec = await response.json()
const root = '/api/admin/unit-review/'
const actions = ['scope', 'board', 'detail', 'lookup', 'import', 'propose', 'review', 'queue', 'replay', 'adopt']
spec.paths = Object.fromEntries(Object.entries(spec.paths).filter(([name]) => name.startsWith(root)))
if (Object.keys(spec.paths).length !== actions.length) throw Error('Unexpected A04 action count')
for (const action of actions) {
  const endpoint = spec.paths[root + action]
  if (!endpoint?.post || Object.keys(endpoint).length !== 1) throw Error('Check A04 POST ' + action)
  const key = endpoint.post.parameters?.some(p => p.in === 'header' && p.name === 'Idempotency-Key' && p.required) ?? false
  if (key !== (actions.indexOf(action) >= 4)) throw Error('Check A04 write header ' + action)
  endpoint.post.tags = ['UnitReview']
}
const selected = Object.create(null)
function visit(node) {
  if (!node || typeof node !== 'object') return
  if (node.$ref) {
    if (!node.$ref.startsWith('#/components/schemas/')) throw Error('Unexpected schema reference')
    const name = node.$ref.split('/').at(-1)
    if (selected[name]) return
    if (!Object.hasOwn(spec.components.schemas, name)) throw Error('Missing schema ' + name)
    selected[name] = spec.components.schemas[name]
    visit(selected[name])
  } else Object.values(node).forEach(visit)
}
visit(spec.paths)
spec.components.schemas = selected
const result = await generateApi({
  spec,
  output: false,
  templates: path.resolve('gen/templates'),
  httpClientType: 'axios',
  modular: true,
  moduleNameIndex: 2,
  moduleNameFirstTag: true,
  unwrapResponseData: true,
  enumStyle: 'union',
  defaultResponseType: 'AxiosResponse',
})
const output = path.resolve('src/api/unit-review')
const files = ['UnitReview', 'data-contracts'].map((name) => {
  const item = result.files.find((file) => file.fileName === name)
  if (!item) throw Error('Missing A04 output ' + name)
  return [path.join(output, name + '.ts'), item.fileContent.replaceAll('./http-client', '../admin/http-client')]
})
await fs.mkdir(output, { recursive: true })
for (const [name, content] of files) await fs.writeFile(name, content)
console.log('Generated A04 only', actions.length, 'POST operations and', Object.keys(selected).length, 'schemas')
