import axios from 'axios'
import ejs from 'ejs'
import fs from 'node:fs'
import path from 'node:path'
import { generateApi } from 'swagger-typescript-api'

const localGenerators = new Map([
  ['--code-trace', './codeTrace.mjs'],
  ['--unit-review', './a04.mjs'],
  ['--stocktake', './stocktake.mjs'],
  ['--m02-local', './m02.mjs'],
  ['--g1-local', './g1.mjs'],
])
const selected = process.argv.filter(arg => localGenerators.has(arg) || arg === '--pub01')
if (selected.length > 1) throw new Error('Select a single isolated client')
if (localGenerators.has(selected[0])) {
  if (selected[0] === '--unit-review') process.argv.splice(process.argv.indexOf(selected[0]), 1)
  await import(localGenerators.get(selected[0]))
  process.exit(0)
}

const projectPath = process.cwd()
// Isolated candidate generation must never overwrite the checked-in API tree.
const localFlag = process.argv.indexOf('--pub01')
const candidate = localFlag !== -1
if (candidate && !process.argv[localFlag + 1]) throw new Error('Provide a fresh output directory for --pub01')
const output = path.resolve(projectPath, candidate ? process.argv[localFlag + 1] : './src/api/admin')
if (candidate) fs.mkdirSync(output)
const apiUrl = candidate ? 'http://127.0.0.1:19511' : 'http://localhost:18010'

const apis = [
  {
    output,
    url: `${apiUrl}/doc/admin/swagger/admin/swagger.json`,
    enumUrl: `${apiUrl}/api/admin/get-enums`,
  },
]

const genEnums = async (api) => {
  const res = await axios.get(api.enumUrl).catch((error) => {
    if (candidate) throw new Error('Local enum endpoint unavailable')
    console.error(error)
  })

  if (res?.data?.data?.length > 0) {
    const content = await ejs.renderFile(path.resolve(projectPath, './gen/templates/enum-contracts.ejs'), res.data, {})
    await fs.promises.writeFile(path.resolve(api.output, 'enum-contracts.ts'), content)
  }
}

for (const api of apis) {
  if (api.enumUrl) {
    await genEnums(api)
  }

  await generateApi({
    output: api.output,
    templates: path.resolve(projectPath, './gen/templates'),
    url: api.url,
    httpClientType: 'axios',
    modular: true,
    cleanOutput: false,
    moduleNameIndex: 2, // 0 api, 1 api htt-client data-contracts, 2 apis htt-client data-contracts
    moduleNameFirstTag: true, //apis htt-client data-contracts
    unwrapResponseData: true,
    generateUnionEnums: true,
    defaultResponseType: 'AxiosResponse',
  }).catch((error) => {
    if (candidate) throw error
    console.error(error)
  })
}
