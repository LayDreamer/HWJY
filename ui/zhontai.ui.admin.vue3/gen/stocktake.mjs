// pnpm gen:api --stocktake --port <isolated API loopback port>
import fs from 'node:fs/promises'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const index = process.argv.indexOf('--port')
const port = Number(process.argv[index + 1])
if (index < 0 || !Number.isInteger(port) || port < 1024 || port > 65535) throw Error('Specify the isolated API port with --port')
const response = await fetch(`http://127.0.0.1:${port}/doc/admin/swagger/admin/swagger.json`, { redirect: 'error' })
if (!response.ok) throw Error('Isolated stocktake OpenAPI unavailable')
const spec = await response.json()
const prefix = '/api/admin/stocktake/'
const actions = ['scope', 'page', 'detail', 'create', 'report', 'review', 'precheck']
const paths = Object.entries(spec.paths).filter(([key]) => key.startsWith(prefix))
if (paths.length !== actions.length || !actions.every((action) => spec.paths[prefix + action]?.[action === 'scope' ? 'get' : 'post'])) {
  throw Error('Unexpected stocktake operations')
}
spec.paths = Object.fromEntries(paths)
for (const action of actions) {
  const operation = spec.paths[prefix + action][action === 'scope' ? 'get' : 'post']
  if (['review', 'precheck'].includes(action) &&
    (!operation.responses[503]?.content?.['application/json']?.schema || !operation.responses[503]?.description?.includes('ST.Upstream'))) {
    throw Error('Missing split review error for ' + action)
  }
  const keys = (operation.parameters ?? []).filter((x) => x.in === 'header' && x.name === 'Idempotency-Key')
  if (['create', 'report', 'review', 'precheck'].includes(action) &&
    (keys.length !== 1 || !keys[0].required || keys[0].schema?.format !== 'uuid')) throw Error('Missing request key for ' + action)
  if (![400, 401, 403, 409, 500].every((http) => operation.responses[http]?.content?.['application/json']?.schema)) {
    throw Error('Missing error contract for ' + action)
  }
}
const schemas = {}
function follow(value) {
  if (!value || typeof value !== 'object') return
  if (value.$ref) {
    if (!value.$ref.startsWith('#/components/schemas/')) throw Error('Only local schema references are supported')
    const key = value.$ref.split('/').at(-1)
    if (Object.hasOwn(schemas, key)) return
    schemas[key] = spec.components.schemas[key]
    if (!schemas[key]) throw Error('Unknown contract ' + key)
    follow(schemas[key])
  } else Object.values(value).forEach(follow)
}
follow(spec.paths)
spec.components.schemas = schemas
const result = await generateApi({
  spec,
  output: false,
  templates: path.resolve('gen/templates'),
  httpClientType: 'axios',
  modular: true,
  moduleNameIndex: 2,
  moduleNameFirstTag: true,
  unwrapResponseData: true,
  generateUnionEnums: true,
  defaultResponseType: 'AxiosResponse',
})
const output = path.resolve('src/api/stocktake')
const files = ['Stocktake', 'data-contracts'].map((name) => {
  const file = result.files.find((entry) => entry.fileName === name)
  if (!file) throw Error('Missing generated file ' + name)
  return [name, file.fileContent.replaceAll('./http-client', '../admin/http-client')]
})
await fs.mkdir(output, { recursive: true })
for (const [name, body] of files) await fs.writeFile(path.join(output, name + '.ts'), body)
console.log('Stocktake OpenAPI • 7 operations • ' + Object.keys(schemas).length + ' schemas')
