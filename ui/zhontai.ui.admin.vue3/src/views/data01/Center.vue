<template>
  <div class="d01">
    <form v-if="!me" class="access" @submit.prevent="login">
      <small>汉武数智运营平台 / D03</small>
      <h1>数据治理工作台</h1>
      <p>仅供隔离联验，使用本次会话签发的访问凭证。</p>
      <el-input v-model="token" type="password" placeholder="访问凭证" autocomplete="off" />
      <el-button type="primary" native-type="submit">进入工作台</el-button>
    </form>
    <template v-else>
      <aside>
        <h2><span>汉</span> 汉武数智</h2>
        <small>数据中台 / 治理</small>
        <button v-for="[key, label] in menu" :key="key" :class="{ selected: key === view }" @click="open(key)">{{ label }}</button>
      </aside>
      <main>
        <header>
          <b>数据中台 / {{ section[1] }}</b
          ><span>{{ integrated ? '本地模拟' : '隔离联验' }} · {{ me.tenant }} / {{ me.org }} · {{ me.actor }} <el-button v-if="!integrated" link @click="logout">退出</el-button></span>
        </header>
        <article>
          <div class="title">
            <div>
              <h1>{{ section[1] }}</h1>
              <small>{{ section[2] }} · 数据时点 {{ asOf }}</small>
            </div>
            <el-button @click="load()">刷新</el-button>
          </div>
          <div v-if="view === 'home'" class="cards">
            <button v-for="card in totals" :key="card.key" @click="open(card.key)">
              {{ card.label }}<strong>{{ card.total }}</strong>
            </button>
          </div>
          <section>
            <div class="tools">
              <b v-if="view === 'home'">近期治理记录</b>
              <el-input v-model="search" clearable placeholder="搜索编码、名称或单号" @keyup.enter="load(1)" />
              <el-button type="primary" @click="load(1)">查询</el-button>
              <el-button @click="more = !more">筛选</el-button>
              <el-button v-if="can('export')" @click="download">导出本页</el-button>
              <el-button
                v-if="view === 'objects'"
                @click="toggleDuplicates"
                >{{ duplicates ? '全部对象' : '同名核查' }}</el-button
              >
              <el-button v-if="kind && can('edit')" type="primary" @click="edit()">新增{{ section[1] }}</el-button>
              <el-button v-if="view === 'mappings' && can('edit')" @click="bulk = true">批量导入</el-button>
            </div>
            <div v-if="more" class="filters">
              <el-input v-for="key in filters" :key="key" v-model="params[key]" :placeholder="names[key] || key" clearable />
              <el-button @click="open(view)">重置</el-button>
            </div>
            <el-alert v-if="error" :title="error" type="error" :closable="false" />
            <el-table
              v-loading="busy"
              :data="rows"
              stripe
              empty-text="当前范围暂无记录"
              :header-cell-style="{ background: '#f1f5f9', color: '#485973' }"
            >
              <el-table-column
                v-for="key in columns"
                :key="key"
                :label="names[key] || key"
                :min-width="key === 'reason_code' || key === 'reason' ? 165 : 92"
                show-overflow-tooltip
              >
                <template #default="{ row }"
                  ><el-tag v-if="key === 'state'" :type="row.state === 'Approved' || row.state === 'Done' ? 'success' : 'info'">{{
                    stateNames[row.state] || row.state
                  }}</el-tag
                  ><span v-else>{{ value(row, key) ?? '—' }}</span></template
                >
              </el-table-column>
              <el-table-column fixed="right" label="操作" :width="view === 'home' ? 108 : 236">
                <template #default="{ row }">
                  <el-button link type="primary" @click="detail = row">详情</el-button>
                  <el-button v-if="row.row_key || view === 'checks' || view === 'objects'" link type="primary" @click="trace(row)">追溯</el-button>
                  <template v-if="view === 'approval' && can('approve')"
                    ><el-button v-for="a in ['Approve', 'Return']" :key="a" link type="primary" @click="act(a, row)">{{
                      labels[a]
                    }}</el-button></template
                  >
                  <el-button v-if="row.state === 'Pending' && row.maker === me.actor && can('edit')" link @click="act('Withdraw', row)">撤回</el-button>
                  <el-button v-if="view === 'issues' && can('edit') && row.reason_code === 'MissingUnit'" link type="primary" @click="prepare(row, true)">补单位</el-button>
                  <el-button v-if="kind && can('edit')" link type="primary" @click="edit(row)">修订</el-button>
                  <el-button v-if="kind && row.state === 'Approved' && can('approve')" link @click="act('Expire', row)">失效</el-button>
                  <el-button v-if="view === 'issues' && can('edit') && row.reason_code === 'MissingMapping'" link type="primary" @click="prepare(row)"
                    >建映射</el-button
                  >
                  <template v-if="view === 'issues'"
                    ><el-button v-for="a in buttons(row.state, me.grants)" :key="a" link type="primary" @click="act(a, row)">{{
                      labels[a]
                    }}</el-button></template
                  >
                  <el-button v-if="['jobs', 'batches', 'checks', 'issues'].includes(view) && can('run')" link type="primary" @click="replay(row)"
                    >重放</el-button
                  >
                  <el-button v-if="view === 'jobs' && can('run') && row.state === 'Done'" link type="primary" @click="act('Check', row)"
                    >对账</el-button
                  >
                  <el-button v-if="view === 'jobs' && can('run') && row.state === 'Done'" link type="primary" @click="act('Rebuild', row)"
                    >重建</el-button
                  >
                  <el-button v-if="view === 'checks' && !row.reviewer && can('approve')" link type="primary" @click="act('Review', row)"
                    >复核</el-button
                  >
                </template>
              </el-table-column>
            </el-table>
            <el-pagination v-model:current-page="page" :page-size="10" layout="total, prev, pager, next" :total="total" @current-change="load" />
          </section>
          <p class="note">按业务发生时间匹配版本。治理结果须由下游确认采用，当前尚未联调记账。</p>
        </article>
      </main>
      <el-drawer :model-value="!!detail" title="记录详情" size="520px" @close="detail = null">
        <el-alert v-if="detail?.reason_code === 'InvalidAdjustment' || detail?.reason === 'InvalidAdjustment'"
          title="退货或冲销待核" type="warning" :closable="false"
          description="按原单行核对每笔调整发生时的商品、规格、单位和换算版本。累计退货不能超过原销售标准量，整笔冲销不得与退货并用。核实前请勿采用。" />
        <template v-if="detail?.input_line">
          <h3>原始记录与标准值</h3>
          <el-descriptions border :column="1">
            <el-descriptions-item label="来源定位">{{ detail.source }} / {{ detail.instance }} / {{ detail.row_key }}</el-descriptions-item>
            <el-descriptions-item label="原单及版本">{{ detail.doc }} · {{ detail.original_version }}</el-descriptions-item>
            <el-descriptions-item label="商品编码">{{ detail.input_line.code }} → {{ detail.standard_id || '待核' }}</el-descriptions-item>
            <el-descriptions-item label="规格及数量">{{ detail.input_line.spec }} · {{ detail.input_line.quantity ?? '—' }} {{ detail.input_line.unit }}</el-descriptions-item>
            <el-descriptions-item label="标准数量">{{ detail.output_line?.quantity ?? '待核' }} {{ detail.output_line?.standardUnit }}</el-descriptions-item>
            <el-descriptions-item label="映射 / 换算版本">{{ detail.map_version || '—' }} / {{ detail.unit_version || '—' }}</el-descriptions-item>
          </el-descriptions>
        </template>
        <dl v-for="(v, k) in detail" :key="String(k)">
          <dt>{{ names[String(k)] || k }}</dt>
          <dd>
            <span v-if="k === 'state'">{{ stateNames[String(v)] || v }}</span>
            <span v-else-if="k === 'reason_code' || k === 'reason'">{{ text[String(v)] ? `${text[String(v)]}（${v}）` : (v || '—') }}</span>
            <pre v-else>{{ typeof v === 'object' && v ? JSON.stringify(v, null, 2) : (v ?? '—') }}</pre>
          </dd>
        </dl>
      </el-drawer>
      <el-dialog v-model="editing" title="提交新版本" width="680px">
        <div class="fields">
          <label v-for="key in editKeys" :key="key"
            >{{ key === 'code' && kind === 'Unit' ? '标准单位' : names[key] || key }}
            <el-select v-if="options[key]" v-model="form[key]"><el-option v-for="opt in options[key]" :key="opt" :value="opt" /></el-select>
            <el-input v-else v-model="form[key]" :placeholder="names[key] || key"
          /></label>
        </div>
        <el-input v-if="['Enum', 'Code'].includes(form.conversion)" v-model="dict" placeholder="字典 JSON" />
        <p>时间使用含时区的 ISO 格式。修订会新增待审版本，原版本继续保留。</p>
        <el-button type="primary" @click="submit">提交审批</el-button>
      </el-dialog>
      <el-dialog v-model="bulk" title="导入映射" width="600px"
        ><el-input v-model="raw" type="textarea" :rows="10" placeholder="粘贴映射规则 JSON 数组，最多 200 条" /><el-button @click="submitBatch"
          >提交导入</el-button
        ></el-dialog
      >
    </template>
  </div>
</template>
<script setup lang="ts">
import { computed, ref, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { menu, types, sources, names, labels, buttons } from './menu'
type Row = Record<string, any>
const token = ref(''),
  me = ref<Row | null>(null),
  search = ref(''),
  view = ref('home'),
  page = ref(1),
  total = ref(0),
  rows = ref<Row[]>([]),
  detail = ref<Row | null>(null)
const integrated = import.meta.env.VITE_HWJY_DEMO === 'synthetic-v1' && window.location.pathname === '/data01/center'
onMounted(() => {
  if (integrated) void login()
})
const error = ref(''),
  asOf = ref(''),
  busy = ref(false),
  totals = ref<Row[]>([]),
  more = ref(false),
  params = ref<Row>({})
const form = ref<Row>({}),
  editing = ref(false),
  bulk = ref(false),
  raw = ref(''),
  dict = ref('')
const duplicates = ref(false)
function toggleDuplicates(){duplicates.value=!duplicates.value;load(1)}
const section = computed(() => menu.find((i) => i[0] === view.value)!)
const kind = computed(() => (({ objects: 'Object', mappings: 'Mapping', fields: 'Field', units: 'Unit', merge: 'Merge' }) as Row)[view.value])
const options: Row = {
  source: sources,
  objectType: types,
  method: ['Manual', 'Exact', 'Candidate', 'Rule'],
  conversion: ['Text', 'Code', 'Enum', 'Integer', 'Quantity', 'Money', 'Date', 'Instant'],
}
const editKeys = computed(() => [
  'objectType',
  'target',
  ...(kind.value === 'Unit' ? [] : ['source', 'instance']),
  ...((
    {
      Object: ['name'],
      Mapping: ['key', 'code', 'method', 'spec'],
      Unit: ['unit', 'code', 'spec', 'numerator', 'denominator'],
      Field: ['field', 'conversion'],
      Merge: ['key'],
    } as Row
  )[kind.value] || []),
  'from',
  'until',
  'basis',
])
const columns = computed(
  () =>
    (
      ({
        home: 'batch source row_key standard_id quantity reason',
        issues: 'id severity reason_code state row_key batch',
        checks: 'id batch revision valid exceptions coverage pendingAdoption reviewer',
        audit: 'id actor action ref_id evidence at_utc',
        jobs: 'id batch state revision attempt_no actor',
        batches: 'id source object_type source_version declared published_at',
        objects: 'id name objectType target source state',
        fields: 'id source field conversion target state',
        units: 'id target spec unit numerator denominator code state',
        approval: 'id kind target source maker state',
        merge: 'id objectType key target state',
        mappings: 'id source instance key code target state',
      }) as Row
    )[view.value]?.split(' ') || 'id batch source row_key standard_id quantity revision reason'.split(' ')
)
const filters = computed(() =>
  kind.value
    ? ['target', 'objectType', 'source', 'instance', 'key', 'code', 'at']
    : (
        {
          jobs: ['batch', 'state'],
          batches: ['batch', 'source', 'instance', 'objectType', 'from', 'until'],
          checks: ['batch', 'source', 'objectType', 'state', 'revision', 'from', 'until'],
          audit: ['key', 'from', 'until'],
          issues: ['batch', 'source', 'state', 'key'],
          approval: ['source', 'target', 'objectType'],
        } as Record<string, string[]>
      )[view.value] || [
        'batch',
        'source',
        'instance',
        'objectType',
        'state',
        'key',
        'target',
        'revision',
        'document',
        'from',
        'until',
        'version',
        'mapVersion',
        'unitVersion',
        'issue',
      ]
)
const stateNames: Record<string, string> = {
  Pending: '待处理', Withdrawn: '已撤回', Approved: '已批准', Returned: '已驳回', Rejected: '已驳回',
  Reopened: '已重开', Investigating: '核查中', Handled: '已处理', Retested: '已复测', Closed: '已关闭',
  Done: '已完成', Running: '执行中', Stale: '版本已变更', Quarantined: '已隔离', Published: '已发布',
}
const text: Record<string, string> = {
  InvalidAdjustment: '退货或冲销待核',
  AdjustmentMapping: '原单与调整映射不一致',
  UnitConflict: '换算版本冲突',
  RuleOverlap: '换算时段重叠',
  MissingRule: '缺少有效换算规则',
  QuantityUnit: '数量或单位缺失',
  MappingConflict: '映射版本冲突',
  RoundingPending: '换算精度待核',
  MissingMapping: '缺少映射',
  MissingUnit: '缺少换算',
  CodeDrift: '编码漂移',
  ResultMismatch: '结果不一致',
  DeletionReview: '撤销或缺失待核',
  Status: '状态冲突',
  MissingKey: '缺少主键',
  Duplicate: '重复记录',
  Precision: '精度异常',
  WrongOrg: '组织异常',
  BusinessTime: '业务时间异常',
  MissingField: '字段缺失',
  InvalidCode: '编码无效',
}
function value(r: Row, k: string) {
  if (['reason', 'reason_code'].includes(k)) return text[r[k]] || r[k]
  return k === 'spec' ? r.spec?.spec : (r[k] ?? r.spec?.[k] ?? r.output_line?.[k] ?? r.summary?.[k])
}
function can(g: string) {
  return me.value?.grants.includes(g)
}
async function request(path: string, data?: Row) {
  const access = integrated ? (await import('/@/stores/userInfo')).useUserInfo().getTokenInfo()?.accessToken : token.value
  if (!access) throw Error('请先登录')
  const response = await fetch('/api/data01/v1/' + path, {
    method: data ? 'POST' : 'GET',
    headers: { Authorization: 'Bearer ' + access, 'Content-Type': 'application/json', 'Idempotency-Key': crypto.randomUUID() },
    body: data ? JSON.stringify(data) : undefined,
  })
  const result = await response.json().catch(() => ({}))
  if (!response.ok) throw Error((result.code || '访问被拒绝') + ' ' + (result.traceId || ''))
  return result.data
}
function fail(e: unknown) {
  if (e !== 'cancel' && e !== 'close') ElMessage.error(String(e))
}
async function login() {
  try {
    me.value = await request('me')
    open('home')
  } catch (e) {
    fail(e)
  }
}
function logout() {
  ++sequence
  loaded = undefined
  busy.value = false
  error.value = ''
  total.value = 0
  asOf.value = ''
  bulk.value = false
  me.value = null
  token.value = ''
  detail.value = null
  editing.value = false
  rows.value = []
  raw.value = ''
  totals.value = []
}
function open(v: string, p: Row = {}) {
  duplicates.value = false
  view.value = v
  search.value = ''
  params.value = p
  more.value = !!Object.keys(p).length
  load(1)
}
function filter() {
  return {
    ...params.value,
    view: view.value === 'home' ? 'facts' : view.value === 'objects' && duplicates.value ? 'duplicates' : view.value,
    search: search.value,
    page: page.value,
    size: 10,
  }
}
let sequence = 0
let loaded: string | undefined
async function load(n = page.value) {
  page.value = n
  const turn = ++sequence
  loaded = undefined
  detail.value = null
  busy.value = true
  error.value = ''
  rows.value = []
  try {
    const query = filter()
    const result = await request('query', query)
    if (turn !== sequence) return
    loaded = JSON.stringify(query)
    rows.value = result.items
    total.value = result.total
    asOf.value = new Date(result.asOf).toLocaleString()
    if (view.value === 'home') {
      const summary = await Promise.all(
        ['objects', 'approval', 'issues', 'jobs'].map(async (key) => ({
          key,
          label: key === 'approval' ? '待审规则' : menu.find((i) => i[0] === key)![1],
          total: (await request('query', { view: key, size: 1 })).total,
        }))
      )
      if (turn === sequence) totals.value = summary
    }
  } catch (e) {
    if (turn === sequence) error.value = String(e)
  } finally {
    if (turn === sequence) busy.value = false
  }
}
function trace(r: Row) {
  open(
    'trace',
    r.row_key
      ? { key: r.row_key, source: r.source, instance: r.instance, objectType: r.object_type }
      : r.target
        ? { target: r.target }
        : { batch: r.batch, revision: r.revision }
  )
}
async function replay(r: Row) {
  try {
    await request('replay/' + (r.batch || r.id), {})
    ElMessage.success('已核对治理任务')
    open('jobs')
  } catch (e) {
    fail(e)
  }
}
async function act(action: string, r: Row) {
  const turn = sequence
  try {
    const { value: evidence } = await ElMessageBox.prompt('请输入处理依据编号', labels[action], { inputPattern: /^[\w.-]{1,40}$/ })
    const at = action === 'Expire' ? (await ElMessageBox.prompt('未来失效时间，含时区', '失效')).value : undefined
    if (turn !== sequence || !rows.value.includes(r)) throw Error('记录已变化，请刷新')
    await request('command', { action, evidence, id: ['Check', 'Rebuild'].includes(action) ? r.batch : r.id, at })
    if (action === 'Rebuild') return replay(r)
    ElMessage.success('操作已记录')
    await load()
  } catch (e) {
    fail(e)
  }
}
function edit(r?: Row) {
  form.value = r ? { ...r.spec } : { kind: kind.value, objectType: 'Product', method: 'Manual', source: 'Nanda', conversion: 'Text', denominator: 1 }
  dict.value = JSON.stringify(r?.spec.dictionary || {})
  editing.value = true
}
async function prepare(r: Row, unit = false) {
  const turn = sequence
  try {
    const item = (await request('query', { view: 'trace', id: r.latest_fact })).items[0]
    if (!item || turn !== sequence) throw Error('请重新查询')
    if (unit) {
      open('units')
      edit()
      Object.assign(form.value, { objectType: item.object_type, spec: item.input_line.spec, unit: item.input_line.unit })
      ElMessage.info('请按证据核对标准标识、换算比例及生效时段')
      return
    }
    open('mappings')
    edit()
    Object.assign(form.value, {
      source: item.source,
      instance: item.instance,
      objectType: item.object_type,
      key: item.input_line.key,
      code: item.input_line.code,
      spec: item.input_line.spec,
    })
  } catch (e) {
    fail(e)
  }
}
async function send(rules: Row[]) {
  await request('command', { action: 'Submit', id: '', rules, evidence: rules[0].basis })
  editing.value = false
  bulk.value = false
  ElMessage.success('已提交复核')
  load(1)
}
async function submit() {
  try {
    const rule = { ...form.value }
    if (rule.kind === 'Unit') {
      rule.numerator = Number(rule.numerator)
      rule.denominator = Number(rule.denominator)
    }
    if (['Enum', 'Code'].includes(rule.conversion)) rule.dictionary = JSON.parse(dict.value)
    await send([rule])
  } catch (e) {
    fail(e)
  }
}
async function submitBatch() {
  try {
    const rules = JSON.parse(raw.value)
    if (!rules.every((r: Row) => r.kind === 'Mapping')) throw Error('仅接受来源映射')
    await send(rules)
  } catch (e) {
    fail(e)
  }
}
async function download() {
  try {
    const turn = sequence
    const snapshot = loaded
    if (!snapshot || snapshot !== JSON.stringify(filter())) throw Error('请先按当前条件查询')
    const result = await request('export', JSON.parse(snapshot))
    if (turn !== sequence || snapshot !== JSON.stringify(filter()) || JSON.stringify(result.items) !== JSON.stringify(rows.value))
      throw Error('列表或权限已变化，请刷新后导出')
    const a = document.createElement('a')
    a.href = URL.createObjectURL(new Blob([JSON.stringify(result.items, null, 2)], { type: 'application/json' }))
    a.download = 'D01-' + view.value + '.json'
    a.click()
    URL.revokeObjectURL(a.href)
  } catch (e) {
    fail(e)
  }
}
</script>
<style scoped>
.d01 {
  display: flex;
  min-height: 100vh;
  color: #182f49;
  background: #f3f6fa;
  font:
    14px 'Microsoft Yahei',
    sans-serif;
  --el-color-primary: #087b75;
}
.access {
  margin: auto;
  background: white;
  padding: 48px;
  border-radius: 15px;
  box-shadow: 0 10px 40px #26456116;
}
.access button {
  margin-top: 20px;
  width: 100%;
}
aside {
  width: 184px;
  flex: none;
  padding: 14px 12px;
  background: #142c44;
  color: #fff;
}
aside h2 {
  margin: 10px 12px 20px;
}
aside span {
  background: #1d9489;
  padding: 4px 8px;
  border-radius: 6px;
}
aside small {
  display: block;
  color: #9db7d2;
  margin: 0 16px 14px;
}
aside button {
  width: 100%;
  padding: 11px 17px;
  border: 0;
  border-radius: 6px;
  text-align: left;
  color: #d0deed;
  background: none;
  font: inherit;
  cursor: pointer;
  margin: 1px 0;
}
aside button:hover,
aside .selected {
  background: #23516a;
  color: #fff;
}
aside .selected {
  box-shadow: inset 3px 0 #53ddc1;
}
main {
  flex: 1;
  min-width: 0;
}
header,
.title,
.tools,
.filters,
.cards {
  display: flex;
  align-items: center;
  gap: 12px;
}
header,
.title {
  justify-content: space-between;
}
header {
  background: white;
  padding: 16px 30px;
  color: #516784;
}
article {
  padding: 26px 30px;
}
h1 {
  margin: 0 0 8px;
}
small,
.note {
  color: #60768e;
  font-size: 13px;
}
section,
.cards button {
  background: white;
  border: 1px solid #dfe8ef;
  border-radius: 10px;
  margin: 20px 0 0;
  padding: 20px;
}
.cards button {
  text-align: left;
  flex: 1;
  color: #536980;
  cursor: pointer;
}
.cards strong {
  display: block;
  font-size: 32px;
  color: #087b75;
  margin-top: 12px;
}
.tools,
.filters {
  margin-bottom: 18px;
  flex-wrap: wrap;
}
.tools .el-input {
  width: 230px;
}
.filters .el-input {
  width: 165px;
}
.el-button + .el-button {
  margin-left: 5px;
}
.el-pagination {
  justify-content: flex-end;
  margin-top: 20px;
}
.fields {
  display: grid;
  grid-template-columns: 1fr 1fr;
  gap: 12px;
}
.fields label {
  line-height: 26px;
}
dl {
  display: grid;
  grid-template-columns: 108px minmax(0, 1fr);
  gap: 12px;
  overflow-wrap: anywhere;
  border-bottom: 1px solid #edf0f4;
  padding-bottom: 10px;
}
dd,
pre {
  margin: 0;
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
dt {
  color: #60768e;
}
</style>
