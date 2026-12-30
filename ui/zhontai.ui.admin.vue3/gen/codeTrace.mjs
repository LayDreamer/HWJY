import fs from 'node:fs/promises'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const port = Number(process.env.CT_API_PORT)
if (!Number.isInteger(port) || port < 42010 || port >= 44000) throw Error('CT lab port required')
const response = await fetch('http://127.0.0.1:' + port + '/doc/admin/swagger/admin/swagger.json', { redirect: 'error' })
const spec = await response.json()
spec.paths = Object.fromEntries(Object.entries(spec.paths).filter(([p]) => p.startsWith('/api/admin/code-trace/')))
if (Object.keys(spec.paths).length !== 6 || Object.values(spec.paths).some(value => !value.post)) throw Error('CT endpoints')
for (const [route, operations] of Object.entries(spec.paths)) {
  operations.post.tags = ['CodeTrace']
  const key = operations.post.parameters?.some(p => p.name === 'Idempotency-Key' && p.in === 'header' && p.required) ?? false
  if (key !== route.endsWith('/execute')) throw Error('Unexpected CT command contract')
}
const schemas = {}
function follow(value) {
  if (!value || typeof value !== 'object') return
  if (!value.$ref) return Object.values(value).forEach(follow)
  const name = value.$ref.split('/').at(-1)
  if (schemas[name]) return
  schemas[name] = spec.components.schemas[name]
  follow(schemas[name])
}
follow(spec.paths)
spec.components.schemas = schemas
const result = await generateApi({
  spec, output: false, templates: path.resolve('gen/templates'), httpClientType: 'axios', modular: true,
  moduleNameIndex: 2, moduleNameFirstTag: true, unwrapResponseData: true, generateUnionEnums: true, defaultResponseType: 'AxiosResponse'
})
const output = path.resolve('src/api/codeTrace')
await fs.mkdir(output, { recursive: true })
const dto = result.files.find(file => file.fileName === 'data-contracts')
if (!dto || !dto.fileContent.includes('TraceResult')) throw Error('No trace schema')
const api = result.files.find(file => file.fileName === 'CodeTrace')
if (!api?.fileContent.includes('Idempotency-Key')) throw Error('Missing CT write header')
await fs.writeFile(path.join(output, 'CodeTrace.ts'), api.fileContent.replaceAll('./http-client', '../admin/http-client'))
await fs.writeFile(path.join(output, 'data-contracts.ts'), dto.fileContent)
console.log('6 POST operations and ' + Object.keys(schemas).length + ' schemas')
