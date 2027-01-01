<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view nd" v-loading="busy">
      <header>
        <div>
          <h2>{{ section || '基础数据与编码映射' }} <el-tag size="small">本地验证</el-tag></h2>
          <small>{{ orgName }} · 南大 / Product {{ run?.job }}</small>
        </div>
        <div>
          <el-button @click="load()">刷新</el-button><el-button type="primary" @click="router.push('/platform/nd/selection')">盘点选品</el-button>
        </div>
      </header>
      <el-tabs v-if="!section" v-model="tab" @tab-change="switchTab">
        <el-tab-pane v-for="label in ['经销商', '门店', '商品', '组织', '编码映射']" :key="label" :label="label" :name="label" />
      </el-tabs>
      <el-alert v-if="error" type="error" title="读取失败，请核对登录、权限和组织" :closable="false" />
      <el-empty
        v-if="!section && !['商品', '编码映射'].includes(tab)"
        :description="tab === '组织' ? '组织以 OA 为基准，本次未接入组织数据' : tab + '不在本次商品采集范围'"
      />
      <template v-else-if="run">
        <template v-if="section">
          <h3>采集方式与运行状态 <small>只读查看</small></h3>
          <div class="note">数据库只读采集为主，接口补充。页面不发起真实连接。南大仅取一次授权快照，末次迁移后停采。待核数据不进入正式报表。</div>
          <div class="nav">
            <el-button @click="router.push(section === tabs[0] ? '/platform/nd/monitor' : '/platform/nd/access')">{{
              section === tabs[0] ? '任务日志' : '来源批次'
            }}</el-button>
            <el-button @click="router.push('/platform/nd/products?view=map')">编码映射</el-button>
          </div>
          <div v-if="section === tabs[0]" class="sources">
            <div v-for="s in sources" :key="s.name">
              <b>{{ s.name }}</b>
              <p>{{ s.scope }}</p>
              <small>{{ s.status }}</small>
            </div>
          </div>
          <div v-else class="metrics">
            <div v-for="(v, k) in totals" :key="k">
              <small>{{ k }}</small
              ><strong>{{ v }}</strong>
            </div>
          </div>
          <h3>{{ section === tabs[0] ? '授权台账与来源批次' : '采集任务执行记录' }}</h3>
          <el-radio-group v-model="scopeFilter" size="small"
            ><el-radio-button value="">全部</el-radio-button><el-radio-button value="本次">已授权</el-radio-button
            ><el-radio-button value="待核">待核实</el-radio-button></el-radio-group
          >
          <el-table :data="sources.filter((x) => x.status.includes(scopeFilter))">
            <el-table-column label="系统" prop="name" width="140" /><el-table-column
              :label="section === tabs[0] ? '范围 / 主键' : '任务名称'"
              prop="scope"
              min-width="218"
            />
            <el-table-column label="授权" prop="status" width="150" />
            <el-table-column label="方式 / 频率" width="135"
              ><template #default="{ row: s }">{{ s.real ? '只读 · 一次性' : '未配置' }}</template></el-table-column
            >
            <el-table-column label="最近成功 (UTC)" min-width="190"
              ><template #default="{ row: s }">{{ s.real ? run.published : '—' }}</template></el-table-column
            >
            <el-table-column label="记录 / 状态" width="138"
              ><template #default="{ row: s }">{{ s.real ? run.expected + ' 条 · 已发布' : '未执行' }}</template></el-table-column
            >
            <el-table-column label="操作"
              ><template #default="{ row: s }"
                ><el-button type="primary" link :disabled="!s.real" @click="expanded = !expanded">{{
                  s.real ? '批次详情' : '—'
                }}</el-button></template
              ></el-table-column
            >
          </el-table>
          <p v-if="section === tabs[1]">告警记录 · 当前已发布批次无失败。失败通道由本地工具重试，不开启定时取数或外部通知。</p>
        </template>
        <div v-if="!section" class="note">
          汉武统一台账 · 仅南大商品。按单品维护包装规格，NC / 销售名称、单位字典与换算依据待甲方提供。未接入门店库存及净售。
        </div>
        <div v-if="!section" class="metrics">
          <button v-for="m in metrics" :key="m[0]" @click="filter(m[2])">
            <small>{{ m[0] }}</small
            ><strong>{{ m[1] }}</strong>
          </button>
        </div>
        <template v-if="section"
          ><div v-show="expanded">
            <h3>
              {{ tab === tabs[0] ? '南大 · 一次性开发采集' : '商品档案全量快照' }} <el-tag type="success">已发布</el-tag>
              <el-tag type="info">正式服务未上线</el-tag>
            </h3>
            <el-descriptions :column="2" border>
              <el-descriptions-item label="来源">{{ run.instance }} / ndb.Product</el-descriptions-item>
              <el-descriptions-item label="授权">汉武单企业 · 12 列 · 本次已用</el-descriptions-item>
              <el-descriptions-item label="批次">{{ run.job }} / {{ run.run }}</el-descriptions-item>
              <el-descriptions-item label="最近成功发布">{{ run.published }} UTC</el-descriptions-item>
              <el-descriptions-item label="采集开始">{{ run.started }} UTC</el-descriptions-item>
              <el-descriptions-item label="采集结束">{{ run.ended }} UTC</el-descriptions-item>
              <el-descriptions-item label="耗时">{{ elapsed }} 秒</el-descriptions-item>
              <el-descriptions-item label="源行 / 采集 / 发布">{{ run.expected }} / {{ run.governed }} / {{ run.governed }}</el-descriptions-item>
              <el-descriptions-item label="新增 / 变化">{{ run.added }} / {{ run.changed }}</el-descriptions-item>
              <el-descriptions-item label="治理 / 有提示 / 驳回">{{ run.governed }} / {{ run.issues }} / {{ run.rejected }}</el-descriptions-item>
              <el-descriptions-item label="批次失败原因">无</el-descriptions-item>
              <el-descriptions-item label="执行方式">受控本机入口 · 源连接已释放，无后台远程重采</el-descriptions-item>
            </el-descriptions>
            <p>仅展示完整发布、治理已入库的快照。失败重试由本地工具按批次执行。</p>

            <el-button @click="filter('')">采集记录</el-button><el-button @click="filter('Pending')">待核异常</el-button>
          </div>
        </template>
        <template v-else>
          <form @submit.prevent="resetPage">
            <el-input v-model="query.keyword" placeholder="商品名称或来源编码" maxlength="200" clearable />
            <el-select v-model="query.source" clearable placeholder="全部来源"><el-option label="南大" value="Nanda" /></el-select>
            <el-select v-model="query.condition" clearable placeholder="商品状态"
              ><el-option v-for="(v, k) in conditions" :key="k" :label="v" :value="k"
            /></el-select>
            <el-select v-model="query.status" clearable placeholder="映射状态"
              ><el-option label="待核与复核" value="Outstanding" /><el-option v-for="(v, k) in states" :key="k" :label="v" :value="k"
            /></el-select>
            <el-select v-model="query.anomaly" clearable placeholder="异常类型"
              ><el-option v-for="v in anomalies" :key="v" :label="v" :value="v"
            /></el-select>
            <el-button type="primary" native-type="submit">查询</el-button><el-button @click="filter('')">清空</el-button>
          </form>
          <el-table :data="rows" stripe row-key="id" height="calc(100vh - 481px)" style="min-height: 275px">
            <el-table-column v-if="tab === '编码映射'" label="来源系统" width="110"><template #default>南大存量</template></el-table-column>
            <el-table-column label="商品 / 编码" min-width="213" fixed
              ><template #default="{ row: r }"
                ><b class="private">{{ r.name }}</b
                ><small class="private line">{{ r.code }}</small></template
              ></el-table-column
            >
            <el-table-column v-if="tab === '编码映射'" label="标准对象 / 统一编号" min-width="215"
              ><template #default="{ row: r }"
                ><span class="private">{{ catalog[r.item]?.name || '未匹配' }}</span
                ><small class="private line">{{ catalog[r.item]?.code || '—' }}</small></template
              ></el-table-column
            >
            <template v-else>
              <el-table-column min-width="222"
                ><template #header>名称对照 (NC / 销售) <i>待甲方</i></template
                ><template #default>未提供</template></el-table-column
              >
              <el-table-column min-width="152"
                ><template #header>包装规格 <i>待甲方</i></template
                ><template #default="{ row: r }">{{ r.spec || '待核' }} · {{ r.raw.pack_rate || '—' }}</template></el-table-column
              >
              <el-table-column min-width="178"
                ><template #header>计量单位与换算 <i>待甲方</i></template
                ><template #default="{ row: r }"
                  >{{ r.unit || '待核' }} / {{ r.factor ? '1' + r.packUnit + '=' + r.factor + r.unit : '未设换算' }}</template
                ></el-table-column
              >
            </template>
            <el-table-column label="映射 / 采用" width="138"
              ><template #default="{ row: r }"
                ><el-tag :type="r.item ? 'success' : 'info'">{{ states[r.state] }}</el-tag></template
              ></el-table-column
            >
            <el-table-column label="商品状态" width="102"
              ><template #default="{ row: r }">{{ condition(r) }}</template></el-table-column
            >
            <el-table-column label="治理提示" prop="flags" min-width="235" show-overflow-tooltip />
            <el-table-column v-if="tab === '商品'" label="统一编码" min-width="220"
              ><template #default="{ row: r }"
                ><span class="private">{{ catalog[r.item]?.code || '—' }}</span></template
              ></el-table-column
            >
            <el-table-column label="标准 ID" prop="item" min-width="175" />
            <el-table-column label="净含量" prop="raw.pure" width="100" />
            <el-table-column label="层级" prop="raw.pack_level" width="85" /><el-table-column label="比例" prop="raw.pack_rate" width="85" />
            <el-table-column label="来源" width="100"><template #default>南大</template></el-table-column>
            <el-table-column label="来源名称" class-name="private" prop="raw.name" min-width="180" />
            <el-table-column label="最近同步 (UTC)" min-width="205"
              ><template #default>{{ run.published }}</template></el-table-column
            >
            <el-table-column fixed="right" width="125" label="操作"
              ><template #default="{ row }"><el-button link type="primary" @click="detail(row.id)">详情与映射</el-button></template></el-table-column
            >
          </el-table>
          <el-pagination v-model:current-page="page" :total="total" :page-size="20" layout="total, prev, pager, next" @current-change="load()" />
        </template>
      </template>
      <el-drawer v-model="opened" title="商品档案 · 来源追溯与映射" size="min(760px,96%)" destroy-on-close>
        <template v-if="row && run"
          ><h3>
            {{ row.name }} <el-tag>{{ states[row.state] }}</el-tag>
          </h3>
          <el-descriptions :column="2" border>
            <el-descriptions-item label="来源批次">{{ row.job }}</el-descriptions-item>
            <el-descriptions-item label="实例 / 对象">{{ run.instance }} / Product</el-descriptions-item>
            <el-descriptions-item label="来源编码">{{ row.raw.pcode }}</el-descriptions-item>
            <el-descriptions-item label="企业 / 主键">{{ run.company }} / {{ row.raw.id }}</el-descriptions-item>
            <el-descriptions-item label="标准编码">{{ catalog[row.item || '']?.code || '—' }}</el-descriptions-item>
            <el-descriptions-item label="业务商品 ID">{{ row.item || '尚未采用' }}</el-descriptions-item>
            <el-descriptions-item label="规格 / 单位">{{ row.spec || '待核' }} / {{ row.unit || '待核' }}</el-descriptions-item>
            <el-descriptions-item label="换算">{{
              row.factor ? '1 ' + row.packUnit + ' = ' + row.factor + ' ' + row.unit : '未设换算'
            }}</el-descriptions-item>
            <el-descriptions-item label="映射版本">V{{ row.revision }}</el-descriptions-item>
            <el-descriptions-item label="有效期">{{ row.effective ? row.effective + ' UTC 至撤销' : '未生效' }}</el-descriptions-item>
            <el-descriptions-item label="经办 / 复核"
              >{{ row.operator === '0' ? '授权规则' : row.operator }} / {{ row.reviewer || '—' }}</el-descriptions-item
            >
            <el-descriptions-item label="拟关联 ID">{{ row.candidate || '—' }}</el-descriptions-item>
            <el-descriptions-item label="依据" :span="2">{{ row.basis }}</el-descriptions-item>
            <el-descriptions-item label="治理提示" :span="2">{{ row.flags }}</el-descriptions-item>
          </el-descriptions>
          <el-collapse
            ><el-collapse-item title="原始记录 · 白名单字段"
              ><div v-for="(v, k) in row.raw" :key="k" class="raw">{{ k }} {{ JSON.stringify(v) }}</div>
              <small>SHA-256 {{ row.digest }}</small></el-collapse-item
            ></el-collapse
          >
          <h3>映射历史</h3>
          <p v-for="h in history" :key="h.revision">
            V{{ h.revision }} · {{ h.date }} UTC · {{ h.action }} · {{ states[h.detail.state] }} · {{ h.detail.basis }}
            <small v-if="h.detail.item"> · 标准 ID {{ h.detail.item }}</small>
          </p>
          <template v-if="canWrite">
            <h3>异常处理</h3>
            <el-form label-width="118px" @submit.prevent>
              <template v-if="['Pending', 'Rejected'].includes(row.state)">
                <el-form-item label="标准商品 ID"><el-input v-model="edit.item" placeholder="关联现有商品，留空申请新建" /></el-form-item>
                <el-form-item label="标准规格"><el-input v-model="edit.spec" maxlength="60" /></el-form-item>
                <el-form-item label="基本单位"><el-input v-model="edit.unit" maxlength="60" /></el-form-item>
                <el-form-item label="包装单位"><el-input v-model="edit.packUnit" maxlength="30" placeholder="无依据留空" /></el-form-item>
                <el-form-item label="每包装基本量"
                  ><el-input-number v-model="edit.factor" :precision="6" :min="0.000001" :controls="false"
                /></el-form-item>
              </template>
              <el-form-item label="处理依据"
                ><el-input v-model="edit.basis" maxlength="140" placeholder="必填，记录核验依据或驳回原因"
              /></el-form-item>
              <el-form-item
                ><el-button v-if="row.state === 'Adopted'" type="warning" @click="save('hold')">挂起并停用</el-button>
                <template v-else-if="row.state === 'Review'"
                  ><el-button type="primary" @click="save('approve')">复核通过</el-button
                  ><el-button @click="save('reject')">驳回</el-button></template
                >
                <el-button v-else type="primary" @click="save('submit')">提交复核</el-button></el-form-item
              ></el-form
            >
          </template></template
        >
      </el-drawer>
    </div>
  </section>
</template>
<script setup lang="ts" name="ndProducts">
import { ref, reactive, computed, onMounted, onBeforeUnmount } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import { ElMessage, ElMessageBox } from 'element-plus'
import { NdApi, type Batch, type Mapping, type Review, type Decision } from '/@/api/admin/NdProduct'
import { auth } from '/@/utils/authFunction'
import { loginScope, onLoginChange } from '/@/utils/loginScope'
const { section = '' } = defineProps<{ section?: string }>()
const expanded = ref(false),
  scopeFilter = ref('')
const sources = [
  { name: '南大存量', scope: '汉武商品 · Product / id', status: '本次单表授权', real: true },
  { name: '用友 NC', scope: '出入库、生产与采购', status: '待核实 · 未接入' },
  { name: '金蝶 EAS', scope: '收款及部分凭证', status: '待核实 · 未接入' },
  { name: 'OA', scope: '组织、岗位与审批', status: '待核实 · 未接入' },
  { name: 'ETS', scope: '扫码、出库、开瓶与终端库存', status: '待核实 · 未接入' },
]
const route = useRoute()
const tabs = ['五源接入', '采集监控', '商品', '编码映射'],
  tab = ref(section || (route.query.view === 'map' ? '编码映射' : '商品')),
  router = useRouter()
const states: Record<string, string> = { Adopted: '已映射 · 已采用', Pending: '待核', Review: '待复核', Archived: '停用留档', Rejected: '已驳回' }
const conditions = { active: '正常', unchecked: '待审核', deleted: '停用留档', unknown: '未知' }
const anomalies = ['分类缺失', '同名多条', '编码重复', '净含量待核', '包装层级缺失', '单位待核', '规格冲突', '状态未知']
function condition(x: Mapping) {
  return x.raw.delete === 1
    ? conditions.deleted
    : x.raw.delete !== 0
      ? conditions.unknown
      : x.raw.is_checked === 1
        ? conditions.active
        : x.raw.is_checked === 0
          ? conditions.unchecked
          : conditions.unknown
}
const api = new NdApi(),
  orgName = ref(''),
  owner = loginScope()
const busy = ref(false),
  error = ref(false),
  opened = ref(false),
  row = ref<Mapping>(),
  run = ref<Batch>(),
  history = ref<Review[]>([])
const totals = computed(() => {
  const today =
    new Date().toLocaleDateString('zh-CN', { timeZone: 'Asia/Shanghai' }) ===
    new Date((run.value?.published || '').replace(' ', 'T') + 'Z').toLocaleDateString('zh-CN', { timeZone: 'Asia/Shanghai' })
  return { 今日任务: Number(today), 今日成功: Number(today), 本批失败: 0, 本批待重试: 0 }
})
const query = reactive({ keyword: '', source: '', condition: '', status: String(route.query.status || ''), anomaly: '' }),
  rows = ref<Mapping[]>([]),
  total = ref(0),
  page = ref(1)
const catalog = ref<Record<string, { code: string; name: string }>>({})
const edit = reactive({ spec: '', unit: '', packUnit: '', factor: undefined as number | undefined, basis: '', item: '' })
const canWrite = computed(
  () => row.value && row.value.state !== 'Archived' && auth('api:admin:catalog:' + (row.value.state === 'Review' ? 'ndreview' : 'ndsubmit'))
)
const elapsed = computed(() =>
  run.value ? (Date.parse(run.value.ended.replace(' ', 'T') + 'Z') - Date.parse(run.value.started.replace(' ', 'T') + 'Z')) / 1000 : 0
)
const metrics = computed<[string, number, string][]>(() =>
  run.value
    ? [
        ['发布商品', run.value.expected, ''],
        ['业务采用', run.value.adopted, 'Adopted'],
        ['待核与复核', run.value.pending, 'Outstanding'],
        ['停用留档', run.value.archived, 'Archived'],
        ['已驳回', run.value.rejected, 'Rejected'],
      ]
    : []
)
let org = '',
  seq = 0
function clear() {
  seq++
  busy.value = false
  opened.value = false
  row.value = undefined
  run.value = undefined
  rows.value = []
  history.value = []
  catalog.value = {}
  error.value = true
}
const off = onLoginChange(() => {
  if (owner !== loginScope()) clear()
})
onBeforeUnmount(() => {
  off()
  clear()
})
function filter(status: string) {
  if (section) {
    router.push({ path: '/platform/nd/products', query: { status } })
    return
  }
  Object.assign(query, { keyword: '', source: '', condition: '', anomaly: '', status })
  tab.value = tabs[2]
  resetPage()
}
function switchTab() {
  if (!['商品', '编码映射'].includes(tab.value)) return
  if (tab.value === tabs[3]) query.status = ''
  resetPage()
}
function resetPage() {
  page.value = 1
  load()
}
async function load(id = '') {
  const n = ++seq
  busy.value = true
  try {
    const s = await api.scope()
    if (n !== seq) return
    if (!s.success || !s.data?.orgId || (org && org !== s.data.orgId) || owner !== loginScope()) return clear()
    org = s.data.orgId
    orgName.value = s.data.orgName
    const result = await api.mappings({ expectedOrgId: org, ...(id ? { id } : { ...query, page: page.value, size: section ? 1 : 20 }) })
    if (n !== seq) return
    if (!result.success || !result.data || owner !== loginScope()) return clear()
    const data = result.data,
      items: Mapping[] = data.rows.map((x) => JSON.parse(x))
    const products: Record<string, { code: string; name: string }> = {}
    for (const item of items.filter((x) => x.item && !section)) {
      const d = await api.detail({ kind: 'product', id: item.item!, expectedOrgId: org })
      if (n !== seq) return
      if (!d.success || !d.data || owner !== loginScope()) return clear()
      products[item.item!] = d.data
    }
    catalog.value = id ? { ...catalog.value, ...products } : products
    error.value = false
    run.value = JSON.parse(data.run)
    if (!id) {
      rows.value = items
      total.value = Number(data.total)
      return
    }
    const current = items[0]
    if (!current) return clear()
    row.value = current
    history.value = data.history.map((x) => JSON.parse(x))
    Object.assign(edit, {
      spec: current.spec,
      unit: current.unit,
      packUnit: current.packUnit,
      factor: current.factor ?? undefined,
      basis: '',
      item: current.candidate || '',
    })
    opened.value = true
  } catch {
    if (n === seq) clear()
  } finally {
    if (n === seq) busy.value = false
  }
}
function detail(id: string) {
  load(id)
}
let last = '',
  key = ''
async function save(action: string) {
  if (!row.value || !edit.basis.trim()) return ElMessage.warning('请填写处理依据')
  const body: Decision = { ...edit, id: row.value.id, revision: row.value.revision, action, item: edit.item || null, factor: edit.factor ?? null }
  const prompt = action === 'approve' ? '确认采用？若关联原挂起商品，将重新启用并恢复选品。' : '确认记录此操作并更新商品治理状态？'
  if (!(await ElMessageBox.confirm(prompt, '确认处理').catch(() => false))) return
  if (loginScope() !== owner) return clear()
  const text = JSON.stringify(body)
  if (last !== text) {
    last = text
    key = crypto.randomUUID()
  }
  const result = await api.decide(org, body, key).catch(() => null)
  if (!result) return clear()
  if (result.success) {
    opened.value = false
    ElMessage.success('处理完成')
    await load()
  }
}
onMounted(() => load())
</script>
<style scoped>
.nd {
  padding: 22px;
  overflow: auto;
}
header,
form,
.metrics {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
}
header {
  justify-content: space-between;
}
h2,
h3 {
  margin: 8px 0 14px;
}
small,
p {
  color: var(--el-text-color-secondary);
}
p {
  margin: 14px 0;
  line-height: 1.7;
}
.metrics,
form {
  margin: 12px 0 20px;
}
.metrics button {
  flex: 1;
  min-width: 118px;
  cursor: pointer;
  border: 1px solid var(--el-border-color-lighter);
  padding: 14px 18px;
  text-align: left;
  border-radius: 8px;
  background: var(--el-fill-color-lighter);
  color: inherit;
}
.metrics button:hover {
  border-color: var(--el-color-primary);
}
strong {
  display: block;
  font-size: 22px;
  margin-top: 6px;
}
.metrics button:nth-child(2) strong {
  color: var(--el-color-success);
}
.metrics button:nth-child(3) strong {
  color: var(--el-color-warning);
}
form > .el-input {
  width: 212px;
}
form > .el-select {
  width: 135px;
}
.el-pagination {
  margin-top: 16px;
  justify-content: end;
}
.raw {
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
.el-form {
  display: block;
  width: 100%;
}

.note {
  background: var(--el-fill-color-light);
  color: var(--el-text-color-regular);
  padding: 12px 16px;
  line-height: 1.7;
  border-radius: 6px;
  font-size: 13px;
}
.sources,
.nav {
  display: flex;
  gap: 12px;
  flex-wrap: wrap;
  margin: 16px 0;
}
.sources > div,
.metrics > div {
  flex: 1;
  min-width: 140px;
  background: var(--el-fill-color-lighter);
  padding: 16px;
  border-radius: 10px;
}
.sources > div:first-child,
.metrics > div:first-child {
  background: var(--el-color-danger-light-9);
}
.line {
  display: block;
}
i {
  font: normal 10px sans-serif;
  color: var(--el-color-warning-dark-2);
  background: var(--el-color-warning-light-9);
  padding: 2px 4px;
  border-radius: 6px;
}
.nd :deep(.el-tabs__nav) {
  background: var(--el-fill-color-light);
  border-radius: 8px;
  padding: 4px;
}
.nd :deep(.el-tabs__item) {
  height: 32px;
  padding: 0 15px !important;
}
.nd :deep(.el-tabs__item.is-active) {
  background: var(--el-bg-color);
  border-radius: 6px;
  color: #b42142;
  font-weight: 600;
}
.nd :deep(.el-tabs__active-bar),
.nd :deep(.el-tabs__nav-wrap:after) {
  display: none;
}
.nd :deep(.el-table th) {
  background: var(--el-fill-color-light);
}
.nd :deep(.el-button.is-link) {
  color: #b42142;
}
</style>
