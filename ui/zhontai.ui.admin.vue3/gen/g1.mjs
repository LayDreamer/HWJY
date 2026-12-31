// Use only the isolated lab spec. Never overwrite the platform client or shared DTOs.
import fs from 'node:fs/promises'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const port = Number(process.env.HWJY_G1_API_PORT) || (process.env.HWJY_G1_LAB_SLOT === 'r1' ? (process.env.HWJY_G1_R2_CLONE === 'isolated' ? 18512 : 18502) : process.env.HWJY_G1_LAB_SLOT === 'isolated' ? 18492 : 18482)
const reply = await fetch('http://127.0.0.1:' + port + '/doc/admin/swagger/admin/swagger.json', { redirect: 'error' })
if (!reply.ok) throw Error('G1 local OpenAPI unavailable')
const spec = await reply.json()
spec.paths = Object.fromEntries(Object.entries(spec.paths).filter(([name]) => name.startsWith('/api/admin/nanda/')))
console.log(Object.keys(spec.paths))
if (Object.keys(spec.paths).length !== 27) throw Error('Check registered G1 endpoints')
const schema = {}
function follow(node) {
  if (typeof node !== 'object' || !node) return
  if (node.$ref) {
    const name = node.$ref.split('/').at(-1)
    if (schema[name]) return
    schema[name] = spec.components.schemas[name]
    follow(schema[name])
  } else Object.values(node).forEach(follow)
}
follow(spec.paths)
spec.components.schemas = schema
const output = path.resolve('src/api/g1')
const result = await generateApi({
  spec, output: false, templates: path.resolve('gen/templates'),
  httpClientType: 'axios', modular: true, moduleNameIndex: 2, moduleNameFirstTag: true,
  unwrapResponseData: true, generateUnionEnums: true, defaultResponseType: 'AxiosResponse'
})
await fs.mkdir(output, { recursive: true })
for (const name of ['Nanda', 'data-contracts']) {
  const file = result.files.find(f => f.fileName === name)
  if (!file) throw Error('Missing G1 output ' + name)
  await fs.writeFile(path.join(output, name + '.ts'), file.fileContent.replaceAll('./http-client', '../admin/http-client'))
}
