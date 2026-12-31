<template>
  <Panel
    title="南大采集中心"
    :busy="board.state.busy || list.state.busy || saving"
    :error="board.state.error"
    :page="page"
    :size="size"
    :total="total"
    @flip="load"
    @search="load(1)"
  >
    <template #actions>
      <el-button @click="load(page)">刷新</el-button>
      <el-button v-if="can('dispatch')" type="primary" :disabled="!center?.setting?.enabled || saving" @click="dispatch('full')">立即采集</el-button>
    </template>
    <template #filters>
      <el-radio-group v-model="source" @change="reset">
        <el-radio-button v-for="(label, key) in groups" :key="key" :value="key">{{ label }}</el-radio-button>
      </el-radio-group>
    </template>
    <div v-if="center" class="nd">
      <section class="meter">
        <div v-for="(num, label) in metrics" :key="label">
          <span>{{ label }}</span
          ><strong>{{ num }}</strong>
        </div>
      </section>
      <div class="g1-sub">
        {{ center.instance }} · 企业 {{ center.company }} · {{ center.setting?.enabled ? '已启用' : '已暂停' }} · 最新完整发布
        {{ center.objects?.[0]?.published || '暂无' }} UTC · 中心租约至 {{ center.pulse || '未启动' }} UTC
      </div>
      <div class="g1-sub nd-activity">
        采集器 {{ center.collector === 'Running' ? '执行中' : center.collector === 'Expired' ? '租约已过期' : '无有效租约，在线状态未知' }}
        <span v-if="center.leaseUntil"> · 租约至 {{ center.leaseUntil }}</span>
        · 最近任务活动 {{ center.lastActivity || '暂无' }} · 下次计划 {{ center.nextDue || '暂无' }}（UTC）
      </div>
      <div class="g1-sub nd-check">
        独立进程 {{ agentLabels[center.agentState || ''] || '未知' }} · 最近心跳 {{ center.agentHeartbeat || '暂无' }} UTC · 源端预检
        {{ center.policy?.enabled ? checkLabels[center.preflight || ''] || '未确认' : '授权已停用' }} · 最近检查 {{ center.checkedAt || '暂无' }} UTC
        · 发布前按任务重新核验
      </div>
      <el-tabs v-model="tab" @tab-change="load(1)">
        <el-tab-pane v-for="label in tabs" :key="label" :label="label" :name="label" />
      </el-tabs>
      <template v-if="tab === '来源与对象'">
        <div class="bar">
          <span>一致快照 · 主键升序 · V{{ config.version }}</span>
          <el-switch v-model="config.enabled" :disabled="!can('configure')" active-text="启用" />
          每批 <el-input-number v-model="config.page" size="small" :min="1" :max="500" /> 超时秒
          <el-input-number v-model="config.timeout" size="small" :min="1" :max="30" /> 重试
          <el-input-number v-model="config.retries" size="small" :min="0" :max="4" />
          <el-button v-if="can('configure')" @click="saveConfig">保存配置</el-button>
        </div>
        <el-collapse v-if="center.policy">
          <el-collapse-item
            :title="'接入检查与企业授权 · V' + center.policy.revision + (center.policy.enabled ? ' · 授权中' : ' · 已停用')"
            name="policy"
          >
            <el-alert type="warning" :closable="false" title="正式接入待核验网络、只读列权限、TLS 信任链与业务签认。下列计划仅对应标注的配置版本。" />
            <div class="bar" v-if="can('configure')">
              <el-select v-model="policyTable" clearable placeholder="清册对象" style="width: 185px">
                <el-option v-for="name in center.policy.roster" :key="name" :label="name" :value="name" />
              </el-select>
              <el-input v-model="policyKey" placeholder="批准的主键" style="width: 155px" />
              <el-button :disabled="!policyTable || !policyKey" @click="amend('remove')">撤销主键</el-button>
              <el-button :disabled="!policyTable || !policyKey" @click="amend('restore')">恢复批准键</el-button>
              <el-button type="warning" plain @click="amend('switch')">{{ center.policy.enabled ? '停用企业授权' : '恢复企业授权' }}</el-button>
            </div>
            <p v-for="line in center.policy.plans" :key="line" class="contract">{{ line }}</p>
            <p>最近操作（动作 · 操作人）</p>
            <p>{{ center.policy.audit?.join(' / ') || '暂无记录' }}</p>
          </el-collapse-item>
        </el-collapse>
        <el-table :data="center.objects || []" stripe>
          <el-table-column type="expand"
            ><template #default="{ row }"
              ><p class="contract">{{ row.fields }}<br />结构摘要 {{ row.schema }}</p></template
            ></el-table-column
          >
          <el-table-column prop="table" label="已预检对象" min-width="220" />
          <el-table-column prop="scope" label="企业限定" width="140" />
          <el-table-column prop="round" label="轮次" />
          <el-table-column prop="staged" label="暂存" />
          <el-table-column prop="rows" label="发布" />
          <el-table-column prop="changed" label="变化" />
          <el-table-column label="查询"
            ><template #default="{ row }"
              ><el-button link type="primary" @click="showTable(row.table)">查看记录</el-button></template
            ></el-table-column
          >
        </el-table>
      </template>
      <template v-if="tab === '任务管理'">
        <div class="bar" v-if="can('dispatch')">
          <el-button v-if="can('backfill')" @click="backfill()">本组全范围补采</el-button>
          周期秒 <el-input-number v-model="period" :min="30" :max="86400" />
          <el-button @click="dispatch('periodic')">创建周期任务</el-button>
          <span class="g1-sub">按当前组完整发布。取消请求在下一次检查时处理，已提交的发布保留。</span>
        </div>
        <el-table :data="center.tasks?.items || []">
          <el-table-column type="expand">
            <template #default="{ row }">
              <p class="contract">
                {{ center.instance }} · 任务 {{ row.id }} · 第 {{ row.cycle }} 次 · {{ row.state }}
                <br />最近关联轮次 {{ row.round || '暂无' }} · 最近心跳 {{ row.heartbeat || '暂无' }} ·
                {{ row.state === 'Queued' ? '计划时间 ' + row.due : '当前无排队计划' }}（UTC）
                <br />异常 {{ row.error || '无' }}
              </p>
            </template>
          </el-table-column>
          <el-table-column
            v-for="(label, prop) in taskHead"
            :key="prop"
            :prop="prop"
            :label="label"
            :min-width="prop === 'due' || prop === 'heartbeat' ? 180 : 90"
          />
          <el-table-column label="操作" width="165"
            ><template #default="{ row }">
              <el-button
                link
                type="danger"
                v-if="can('dispatch') && row.state === 'Running' && row.action !== 'replay'"
                @click="dispatch('cancel', row.id)"
                >请求取消</el-button
              >
              <template v-if="can('dispatch') && ['Queued', 'Failed', 'Paused'].includes(row.state)">
                <el-button
                  link
                  type="primary"
                  @click="dispatch(row.state === 'Failed' ? 'retry' : row.state === 'Paused' ? 'resume' : 'pause', row.id)"
                  >{{ row.state === 'Failed' ? '重试' : row.state === 'Paused' ? '恢复' : '暂停' }}</el-button
                >
                <el-button link type="danger" @click="dispatch('cancel', row.id)">取消</el-button>
              </template>
            </template></el-table-column
          >
        </el-table>
      </template>
      <el-table v-if="tab === '运行监控'" :data="center.runs?.items || []">
        <el-table-column type="expand"
          ><template #default="{ row }"
            ><p class="contract">
              调度键 {{ row.schedule }} · 检查点 {{ row.checkpoint }} · 前序 {{ row.previous }} · 新增 {{ row.added }} · 变更 {{ row.changed }} ·
              观察缺失 {{ row.absent }}<br />{{ row.failure ? '核对结构与范围后重试 ' + row.failure : row.digest }}
            </p>
            <p v-for="batch in row.recentBatches" :key="batch.attempt + '-' + batch.sequence" class="contract">
              最近十批 · 尝试 {{ batch.attempt }} / 批次 {{ batch.sequence }} · {{ batch.rows }} 行 · {{ batch.state }} · {{ batch.at }} UTC ·
              {{ batch.digest }}
            </p></template
          ></el-table-column
        >
        <el-table-column v-for="(label, prop) in runHead" :key="prop" :prop="prop" :label="label" :min-width="prop === 'table' ? 200 : 85" />
        <el-table-column label="历史" width="130"
          ><template #default="{ row }">
            <el-button v-if="row.state === 'Published'" link type="primary" @click="showTable(row.table, row.round)">查看</el-button>
            <el-button v-if="can('replay') && row.state === 'Published'" link type="primary" @click="dispatch('replay', row.round)">核验</el-button>
          </template></el-table-column
        >
      </el-table>
      <el-table v-if="tab === '映射历史'" :data="center.mappings?.items || []">
        <el-table-column
          v-for="(label, prop) in linkHead"
          :key="prop"
          :prop="prop"
          :label="label"
          :min-width="['start', 'end'].includes(prop) ? 188 : 105"
        />
        <el-table-column label="复核"
          ><template #default="{ row }"
            ><el-button link type="primary" v-if="can('approve') && !row.start && !row.disposition" @click="approve(row)">复核映射</el-button>
            <el-button v-if="can('approve') && !row.start && !row.disposition" link @click="approve(row, 'reject')">拒绝</el-button>
            <el-button v-if="can('maintain') && !row.start && !row.disposition" link @click="approve(row, 'withdraw')">撤回</el-button></template
          ></el-table-column
        >
      </el-table>
      <template v-if="evidence">
        <div class="bar">
          <el-select v-model="table" style="width: 226px" @change="selectTable"
            ><el-option v-for="o in center.objects" :key="o.table!" :value="o.table!"
          /></el-select>
          <el-select v-model="field" clearable placeholder="全部展示字段" style="width: 145px"
            ><el-option v-for="key in keys" :key="key" :value="key"
          /></el-select>
          <el-input v-model="keyword" placeholder="指定字段精确查找" style="width: 170px" clearable @keyup.enter="load(1)" />
          <el-input v-model="round" placeholder="最新轮次" style="width: 110px" clearable />
          <el-checkbox v-model="historical" @change="load(1)">发布时映射</el-checkbox>
          <el-button type="primary" @click="load(1)">查询</el-button>
          <el-button v-if="can('export')" :disabled="!displayed" @click="download">导出脱敏结果</el-button>
        </div>
        <el-alert v-if="list.state.error" :title="list.state.error" type="error" />
        <template v-if="list.state.data">
          <el-alert v-if="!displayed" title="筛选已改变，请重新查询后再操作" type="warning" :closable="false" />
          <div class="g1-sub">
            轮次 {{ list.state.data.round }} · {{ list.state.data.total }} 行 · {{ list.state.data.summary }} {{ hints[active?.group || ''] }}
          </div>
          <div class="bar" v-if="can('preview') || can('backfill')">
            <el-input v-model="first" placeholder="起始主键" style="width: 130px" @input="comparison.clear" />
            <el-input v-model="last" placeholder="结束主键" style="width: 130px" @input="comparison.clear" />
            <el-button v-if="can('backfill')" :disabled="!first || !last" @click="backfill(true)">按主键补采</el-button>
            <el-input v-model="revision" placeholder="映射版本，默认最新" style="width: 180px" @input="comparison.clear" />
            <el-button v-if="can('preview')" @click="compare">预览重放</el-button>
          </div>
          <el-alert v-if="comparison.state.error || path.state.error" type="error" :title="comparison.state.error || path.state.error" />
          <div v-if="comparison.state.data" class="contract">
            映射版本 {{ comparison.state.data.mapping }} · 新增 {{ comparison.state.data.added }} · 变更 {{ comparison.state.data.changed }} · 失效
            {{ comparison.state.data.retired }} · 未变化 {{ comparison.state.data.same }}
            <el-button v-if="can('rebuild')" type="primary" @click="applyProjection">确认重建投影</el-button>
            <p>差异前 30 项 {{ comparison.state.data.differences?.join('，') }}</p>
          </div>
          <div v-if="path.state.data" class="contract">
            固定版本组合 · {{ path.state.data.total }} 条证据 · 同码及同门店仅供核对
            <el-table :data="path.state.data.items || []" max-height="340">
              <el-table-column v-for="(label, k) in nodeColumns" :key="k" :prop="k" :label="label" :min-width="k === 'basis' ? 250 : 114" />
            </el-table>
            <el-pagination
              :current-page="pathPage"
              :total="path.state.data.total"
              :page-size="25"
              layout="prev,pager,next"
              @current-change="tracePath(undefined, $event)"
            />
          </div>
          <el-table :data="list.state.data.items || []" stripe>
            <el-table-column prop="effective" :label="historical ? '发布时生效版' : '当前生效版'" width="112" />
            <el-table-column prop="rebuilt" label="重建采用版" width="110" />
            <el-table-column prop="rebuiltTarget" label="重建目标" width="126" />
            <el-table-column prop="id" label="源主键" width="112" />
            <el-table-column label="来源观察" min-width="355"
              ><template #default="{ row }"
                ><div class="fields">
                  <span v-for="[key, value] in preview(row)" :key="key"
                    >{{ key }} <b>{{ display(value) }}</b></span
                  >
                </div></template
              ></el-table-column
            >
            <el-table-column label="映射" width="110"
              ><template #default="{ row }">{{ row.mapping || (canMap ? '未映射' : '—') }}</template></el-table-column
            >
            <el-table-column prop="note" label="核对结果" min-width="185" />
            <el-table-column prop="state" label="办理状态" width="105" />
            <el-table-column label="操作" width="176"
              ><template #default="{ row }">
                <el-button v-if="can('chain')" link type="primary" @click="tracePath(row.id)">版本追溯</el-button>
                <el-button link type="primary" @click="detail = row">详情</el-button>
                <el-button link type="primary" v-if="can('maintain') && canMap" :disabled="!displayed || historical" @click="map(row)">映射</el-button>
                <el-button link type="warning" v-if="can('handle') && row.state === 'Pending'" @click="resolve(row, 'handle')">办理</el-button>
                <el-button link type="primary" v-if="can('review') && row.state === 'Handled'" @click="resolve(row, 'review')">复核</el-button>
              </template></el-table-column
            >
          </el-table>
        </template>
      </template>
      <el-drawer :model-value="!!detail" :title="table + ' · 观察 ' + detail?.observation" size="520px" @close="detail = undefined">
        <template v-if="detail">
          <dl class="observation" aria-label="观察与治理依据">
            <div><dt>来源行</dt><dd>{{ detail.id }}</dd></div>
            <div><dt>发布轮次</dt><dd>{{ list.state.data?.round }}</dd></div>
            <div><dt>统一编号</dt><dd>{{ detail.mapping || '待映射' }}</dd></div>
            <div><dt>有效版本</dt><dd>{{ detail.effective || '无' }}</dd></div>
            <div><dt>重放目标</dt><dd>{{ detail.rebuiltTarget || '未重放' }}</dd></div>
            <div><dt>异常状态</dt><dd>{{ detail.state || '无' }}</dd></div>
          </dl>
          <p class="contract">{{ detail.seen }} UTC · {{ detail.change }} · {{ detail.note }}</p>
          <div class="bar">
            <el-button v-for="edge in nextLinks[table]" :key="edge[1]" link type="primary" @click="follow(edge, values(detail)[edge[3] || 'id'])"
              >{{ edge[4] || edge[1] }} →</el-button
            >
          </div>
          <el-descriptions title="来源字段与脱敏值" border :column="1">
            <el-descriptions-item v-for="(v, k) in values(detail)" :key="k" :label="String(k)">
              <span style="white-space: pre-wrap">{{ display(v) }}</span>
              <el-button v-if="related(String(k)) && v" link type="primary" @click="jump(String(k), String(v))">查关联</el-button>
            </el-descriptions-item>
          </el-descriptions>
        </template>
      </el-drawer>
    </div>
  </Panel>
</template>
<script setup lang="ts" name="g1/center">
import { computed, ref, onMounted, watch, shallowRef } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import type {
  Dataset,
  PreviewResult,
  RebuildInput,
  PathInput,
  PathResult,
  Center,
  Fact,
  EvidencePage,
  ScopeSetting,
  LinkInfo,
} from '/@/api/g1/data-contracts'
import { exportGuard, freezeQuery } from '../shared/display'
import Panel from '../shared/Panel.vue'
import { api, can as granted, useCommand, useQuery } from '../shared/requests'
const titles: Record<string, string> = {
  Company: '企业与渠道',
  ApplyCode: '生码与包装',
  Sheet: '单据与库存',
  Sails: '活动与布奖',
  SailsScanLog: '扫码中奖与支付',
  t_activity_user: '兑换与核销',
}
const hints: Record<string, string> = {
  Company: '保留原始编码，不按名称合并。',
  ApplyCode: '合成码仅展示摘要。',
  Sheet: '分层观察，不作为期初。',
  Sails: '类型 4 只保留引用。',
  SailsScanLog: '领取或交易状态不证明到账，金额未确认。',
  t_activity_user: '缺少单头时履约未知。',
}
const agentLabels: Record<string, string> = { Online: '在线', Stale: '心跳超时', Stopped: '已停止' }
const checkLabels: Record<string, string> = {
  Paused: '已暂停',
  Missing: '待检查',
  Version: '授权或配置版本已变化',
  Failed: '未通过，请查看对象检查结果',
  Verified: '通过',
  Expired: '已过期',
}
const tabs = ['来源与对象', '任务管理', '运行监控', '业务查询', '质量与对账', '映射历史']
const nodeColumns = {
  instance: '来源',
  company: '企业',
  table: '对象',
  id: '主键',
  round: '轮次',
  published: '发布 UTC',
  seen: '观察 UTC',
  mapping: '映射版本',
  basis: '依据',
  confidence: '可信状态',
}
const taskHead = {
  id: '编号',
  action: '类型',
  state: '状态',
  round: '轮次',
  period: '周期秒',
  cycle: '执行次序',
  heartbeat: '心跳 UTC',
  due: '到期 UTC',
  error: '异常',
}
const linkHead = {
  effective: '生效版本',
  objectName: '对象',
  row: '主键',
  target: '目标（空为解除）',
  basis: '依据',
  creator: '办理人',
  reviewer: '复核人',
  disposition: '申请状态',
  start: '生效 UTC',
  end: '截至 UTC',
}
const runHead = {
  id: '运行号',
  round: '轮次',
  table: '对象',
  state: '阶段',
  batches: '批次',
  rows: '读取',
  staged: '暂存',
  published: '发布',
  governance: '治理',
  seconds: '耗时秒',
}
const groups = ref<Record<string, string>>({})
const roster = ref<Dataset[]>([])
const first = ref(''),
  last = ref(''),
  revision = ref('')
const selected = ref<RebuildInput>()
const comparison = useQuery<PreviewResult>()
const path = useQuery<PathResult>()
const origin = ref<PathInput>()
const pathPage = ref(1)
const source = ref(''),
  tab = ref(tabs[0]),
  table = ref('Company'),
  keyword = ref(''),
  field = ref(''),
  round = ref('')
const page = ref(1),
  size = 20,
  period = ref(300),
  saving = ref(false),
  historical = ref(false)
const config = ref<ScopeSetting>({}),
  detail = ref<Fact>()
const board = useQuery<Center>(),
  list = useQuery<EvidencePage>()
const center = computed(() => board.state.data)
const active = computed(() => roster.value.find((item) => item.source === source.value))
let frozen: Record<string, string> = {}
async function versions() {
  const current = source.value
  const root = list.state.data?.round || round.value
  if (root && frozen[current] !== root) {
    const response = await api.catalog()
    if (!response.success || current !== source.value || root !== round.value) return
    const next: Record<string, string> = {}
    for (const item of response.data || []) {
      if (item.family === active.value?.family && item.company === active.value?.company && item.source && item.round && item.round !== '0')
        next[item.source] = item.round
    }
    if (!next[current]) return
    next[current] = root
    frozen = next
  }
  return frozen
}
const evidence = computed(() => tab.value === tabs[3] || tab.value === tabs[4])
const total = computed(() =>
  evidence.value
    ? list.state.data?.total
    : tab.value === tabs[1]
      ? center.value?.tasks?.total
      : tab.value === tabs[2]
        ? center.value?.runs?.total
        : tab.value === tabs[5]
          ? center.value?.mappings?.total
          : 0
)
const metrics = computed(() => {
  const c = center.value
  return {
    '已登记 / 可运行': (c?.objects?.length || 0) + ' / ' + (c?.setting?.enabled && c?.policy?.enabled ? c.objects?.length : 0),
    暂存: c?.objects?.reduce((n, o) => n + (o.staged || 0), 0),
    发布: c?.objects?.reduce((n, o) => n + (o.rows || 0), 0),
    已治理: c?.governed,
    '异常 / 待办': c?.issues + ' / ' + c?.pending,
    治理积压: c?.backlog,
    失败任务: c?.failures,
  }
})
const keys = computed(
  () =>
    center.value?.objects
      ?.find((o) => o.table === table.value)
      ?.fields?.split(', ')
      .map((s) => s.split(' ')[0])
      .filter((k) => k !== 'mock_scope' && k !== 'roster') || []
)
const canMap = computed(() => ['Company', 'Product', 'Distributer', 'User', 'Point', 't_activity_user'].includes(table.value))
const filter = () => ({
  source: source.value,
  table: table.value,
  keyword: keyword.value,
  field: field.value,
  round: round.value,
  page: page.value,
  size,
  historical: historical.value,
  exceptions: tab.value === tabs[4],
})
type Snapshot = ReturnType<typeof freezeQuery<ReturnType<typeof filter>>>
const displayed = shallowRef<Snapshot>()
let edit = 0
watch(filter, () => {
  ++edit
  displayed.value = undefined
  comparison.clear()
  detail.value = undefined
}, { flush: 'sync' })

function current(snapshot?: Snapshot, row?: Fact) {
  if (snapshot && snapshot === displayed.value && snapshot.matches(filter(), list.state.data?.stamp) &&
    (!row || list.state.data?.items?.some((item) => item.id === row.id && item.observation === row.observation))) return true
  ElMessage.warning('查询条件或数据已变化，请重新查询')
  return false
}
let seq = 0
async function load(next: number) {
  displayed.value = undefined
  const ticket = ++seq
  page.value = next
  detail.value = undefined
  list.clear()
  path.clear()
  comparison.clear()
  await board.request(() => api.board({ source: source.value, page: next, size }))
  if (ticket !== seq || !center.value) return
  config.value = { ...center.value.setting }
  if (!center.value.objects?.some((o) => o.table === table.value)) table.value = center.value.objects?.[0]?.table || ''
  if (evidence.value) {
    const query = filter()
    const revision = edit
    await list.request(() => api.browse(query))
    if (ticket !== seq) return
    const data = list.state.data
    if (revision !== edit || !data?.round || !data.stamp || (query.round && data.round !== query.round)) {
      if (data) list.clear()
      return
    }
    round.value = data.round
    displayed.value = freezeQuery(query, data.round, data.stamp)
  }
}
function selectTable() {
  field.value = ''
  keyword.value = ''
  load(1)
}
function reset() {
  policyKey.value = ''
  policyTable.value = ''
  frozen = {}
  round.value = ''
  table.value = ''
  selectTable()
}
function showTable(name: string, version = '') {
  table.value = name
  frozen = {}
  round.value = version
  tab.value = tabs[3]
  selectTable()
}
function values(row: Fact): Record<string, string | null> {
  return JSON.parse(row.fields || '{}')
}
function preview(row: Fact) {
  return Object.entries(values(row))
    .filter(([k]) => !['id', 'company_id', 'companyID'].includes(k))
    .slice(0, 6)
}
function display(v: unknown) {
  return v == null ? 'NULL' : v === '' ? '空字符串' : String(v)
}
const links: Record<string, string[]> = {
  product_id: ['Company', 'Product'],
  catgory_id: ['Company', 'Catgory'],
  dcatgory_id: ['Company', 'DCatgory'],
  ptask_id: ['ApplyCode', 'PTask'],
  line_id: ['ApplyCode', 'Line', 'line_id'],
  ruleID: ['ApplyCode', 'ApplyCodeCfgRule'],
  orderID: ['ApplyCode', 'ApplyCode'],
  sheet_id: ['Sheet', 'Sheet'],
  user_id: ['Sheet', 'User'],
  sails_id: ['Sails', 'Sails'],
  awardSailsID: ['Sails', 'Sails'],
  prize_id: ['Sails', 'Prize'],
  srule_id: ['Sails', 'SRule'],
  winner_id: ['SailsScanLog', 'Winner'],
  order_id: ['t_activity_user', 't_activity_order'],
  point_id: ['t_activity_user', 'Point'],
  channel_id: ['t_activity_user', 't_activity_channel'],
  region_id: ['t_activity_user', 't_activity_region'],
  activity_user_id: ['t_activity_user', 't_activity_user'],
  acode: ['SailsScanLog', 'SailsScanLog', 'code'],
}
const nextLinks: Record<string, string[][]> = {
  Company: [
    ['Company', 'Product', 'company_id'],
    ['Company', 'Distributer', 'company_id'],
  ],
  Product: [
    ['ApplyCode', 'PTask', 'product_id'],
    ['Sheet', 'SheetItem', 'product_id'],
    ['Sheet', 'Stock', 'product_id'],
    ['Sails', 'Sails', 'product_id'],
  ],
  Catgory: [['Company', 'Product', 'catgory_id']],
  DCatgory: [['Company', 'Distributer', 'dcatgory_id']],
  Distributer: [['Company', 'Distributer', 'company_p_id', 'company_b_id', '下级渠道候选']],
  ApplyCode: [['ApplyCode', 'GenCodeResult', 'orderID']],
  ApplyCodeCfgRule: [['ApplyCode', 'ApplyCode', 'ruleID']],
  Line: [['ApplyCode', 'PTask', 'line_id', 'line_id']],
  PTask: [
    ['ApplyCode', 'CodeRelation', 'ptask_id'],
    ['Sheet', 'Sheet', 'ptask_id'],
  ],
  CodeRelation: [
    ['ApplyCode', 'CodeRelation', 'parent_id', 'id', '下级包装'],
    ['Sheet', 'SheetDetail', 'code', 'code', '出入库同码'],
    ['SailsScanLog', 'Winner', 'code', 'acode', '同码中奖候选'],
  ],
  Sheet: [
    ['Sheet', 'SheetItem', 'sheet_id'],
    ['Sheet', 'SheetDetail', 'sheet_id'],
  ],
  SheetDetail: [
    ['ApplyCode', 'CodeRelation', 'code', 'code', '包装候选'],
    ['Sheet', 'StockDetail', 'code', 'code', '库存同码'],
  ],
  Stock: [
    ['Sheet', 'StockItem', 'product_id', 'product_id'],
    ['Sheet', 'StockDetail', 'product_id', 'product_id'],
  ],
  StockItem: [['Sheet', 'StockDetail', 'batchno', 'batchno', '同批候选']],
  Sails: [
    ['Sails', 'SailsDetail', 'sails_id'],
    ['Sails', 'SailsPolicy', 'sails_id'],
    ['Sails', 'RateDistPlan', 'sails_id'],
    ['SailsScanLog', 'SailsScanLog', 'awardSailsID'],
  ],
  SRule: [['Sails', 'SRuleDetail', 'srule_id']],
  Prize: [['SailsScanLog', 'Winner', 'prize_id']],
  SailsScanLog: [
    ['SailsScanLog', 'Winner', 'code', 'code', '同码中奖候选'],
    ['ApplyCode', 'CodeRelation', 'acode', 'code'],
  ],
  Winner: [
    ['SailsScanLog', 'wx_mch_pay_log', 'code', 'code', '同码支付尝试'],
    ['t_activity_user', 't_activity_exchange_record', 'winner_id'],
    ['t_activity_user', 'WriteOffDetail', 'winner_id'],
  ],
  t_activity_user: [['t_activity_user', 't_activity_writeoff_channel', 'activity_user_id']],
  t_activity_order: [['t_activity_user', 't_activity_order_item', 'order_id']],
  t_activity_exchange_record: [
    ['t_activity_user', 't_activity_order', 'shop_id', 'shop_id', '同门店订单候选'],
    ['t_activity_user', 't_activity_order_item', 'code', 'code', '同码核销候选'],
  ],
  Point: [['t_activity_user', 'WriteOffItem', 'point_id']],
  User: [['Sheet', 'Sheet', 'user_id']],
}
function related(k: string) {
  return k === 'parent_id' ? [active.value?.group || '', table.value] : links[k]
}
function jump(k: string, v: string) {
  follow(related(k), v)
}
async function follow(edge: string[], v: string | null) {
  if (!v) {
    ElMessage.warning('缺少关联标识')
    return
  }
  const [dataset, name, column] = edge
  const matches = roster.value.filter((x) => x.family === active.value?.family && x.company === center.value?.company && x.group === dataset)
  const group = matches.length === 1 && matches[0].source
  const set = await versions()
  if (!group || !set?.[group]) {
    ElMessage.warning('没有唯一获授权的目标版本')
    return
  }
  round.value = set[group]
  source.value = group
  table.value = name
  field.value = column || 'id'
  keyword.value = v
  tab.value = tabs[3]
  load(1)
}
let command = useCommand()
async function send(fn: () => Promise<{ success?: boolean; msg?: string | null }>) {
  if (saving.value) return
  saving.value = true
  try {
    const result = await fn()
    if (!result.success) {
      ElMessage.error(result.msg || '操作失败，请检查权限与状态')
      return
    }
    command = useCommand()
    ElMessage.success('已提交')
    await load(1)
  } catch {
    ElMessage.error('请求失败，请核对权限或刷新后重试')
  } finally {
    saving.value = false
  }
}
const policyTable = ref('')
const policyKey = ref('')
function can(action: string) {
  if (!granted(action)) return false
  if (['review', 'approve'].includes(action)) return center.value?.policy?.duty === 'review'
  if (['handle', 'maintain', 'configure', 'dispatch', 'backfill', 'rebuild', 'replay'].includes(action))
    return center.value?.policy?.duty === 'operate'
  return true
}
async function amend(mode: 'switch' | 'remove' | 'restore') {
  const p = center.value?.policy
  if (!p) return
  const settings = { ...config.value }
  const change = mode === 'switch' ? {} : { table: policyTable.value, key: policyKey.value }
  const approval = await ElMessageBox.prompt('将撤下本组旧版本、取消排队任务，重新全量采集后方可查询。请输入脱敏依据编号。', '变更企业授权', {
    inputPattern: /^[A-Za-z0-9_-]{3,64}$/,
  }).catch(() => null)
  if (!approval || settings.source !== source.value) return
  const policy = {
    ...change,
    revision: p.revision,
    enabled: mode === 'switch' ? !p.enabled : p.enabled,
    allow: mode === 'restore',
    basis: approval.value,
  }
  const body = { ...settings, policy }
  frozen = {}
  round.value = ''
  send(() => api.configure(body, command(body)))
}
function saveConfig() {
  const s = config.value
  send(() => api.configure(s, command(s)))
}
function dispatch(action: string, id?: string) {
  const input = { action, id, source: source.value, seconds: action === 'periodic' ? period.value : 0 }
  send(() => (action === 'replay' ? api.replay(input, command(input)) : api.dispatch(input, command(input))))
}
async function resolve(row: Fact, action: 'handle' | 'review') {
  const snapshot = displayed.value
  if (!current(snapshot, row)) return
  const input = await ElMessageBox.prompt('仅填脱敏核查单号', '核查记录', {
    inputPattern: /^[A-Za-z0-9_-]{3,64}$/,
    inputErrorMessage: '请输入 3–64 位标识',
  }).catch(() => null)
  if (!input || !current(snapshot, row)) return
  const body = { action, id: row.issue, evidence: input.value }
  send(() => api[action](body, command(body)))
}
async function map(row: Fact) {
  const snapshot = displayed.value
  if (!snapshot || !current(snapshot, row) || snapshot.query.historical || !row.observation) return
  const { source, table, round } = snapshot.query
  const view = snapshot.stamp.split('.')[0] + '.' + row.observation
  const refId = await ElMessageBox.prompt('填写依据编号，如 CHECK-01', '来源映射', { inputPattern: /^[A-Za-z0-9_-]{3,64}$/ }).catch(() => null)
  if (!refId || !current(snapshot, row)) return
  const prefix = active.value?.targetPrefix || ''
  const code = await ElMessageBox.prompt('统一编号前缀 ' + prefix + '，解除请输入 UNBIND', '确认目标', {
    inputValidator: (v: string) => v === 'UNBIND' || (v.startsWith(prefix) && v.length > prefix.length && /^[A-Z0-9_-]{1,40}$/.test(v)),
  }).catch(() => null)
  if (!code || !current(snapshot, row)) return
  const body = {
    source,
    table,
    id: row.id,
    basis: refId.value,
    target: code.value === 'UNBIND' ? null : code.value,
    round,
  }
  const { headers } = command({ body, view })
  send(() => api.maintain(body, { headers: { ...headers, 'X-G1-View': view } }))
}
function approve(row: LinkInfo, decision?: string) {
  const body = {
    application: row.id,
    decision,
    source: source.value,
    table: row.objectName,
    id: row.row,
    basis: row.basis,
    target: row.target,
    round: row.round,
  }
  send(() => api[decision === 'withdraw' ? 'maintain' : 'approve'](body, command(body)))
}
async function download() {
  const snapshot = displayed.value
  if (!snapshot || !current(snapshot)) return
  const f = snapshot.query
  try {
    const parts: string[] = []
    const count = list.state.data?.total ?? 0
    const check = exportGuard(f.round, count, snapshot.stamp)
    if (count > (center.value?.policy?.exportLimit || 20000)) {
      ElMessage.warning('超过当前导出行数预算，请缩小筛选范围')
      return
    }
    let bytes = 0
    let exported = 0
    for (let i = 1; i <= Math.max(1, Math.ceil(count / 100)); i++) {
      const r = await api.export({ ...f, page: i, size: 100 })
      if (!current(snapshot) || !r.success || !r.data?.items || r.data.round !== f.round) throw Error()
      const part = r.data.items.map((item) => JSON.stringify(item) + '\n').join('')
      bytes += new TextEncoder().encode(part).length
      if (bytes > 16 * 1024 * 1024) {
        ElMessage.warning('导出超过 16 MiB，请缩小筛选范围')
        return
      }
      exported += r.data.items.length
      parts.push(part)
      if (check(r.data)) break
    }
    if (exported !== count) throw Error()
    const a = document.createElement('a')
    a.download = f.table + '-' + f.round + '.jsonl'
    a.href = URL.createObjectURL(new Blob(parts, { type: 'application/x-ndjson' }))
    a.click()
    setTimeout(() => URL.revokeObjectURL(a.href), 5000)
  } catch {
    ElMessage.error('导出中止，权限或数据校验失败')
  }
}
onMounted(async () => {
  await board.request(async () => {
    const response = await api.catalog()
    roster.value = response.data || []
    for (const item of roster.value) {
      if (!item.source) continue
      const label = titles[item.group || '']
      groups.value[item.source] = label && !Object.values(groups.value).includes(label) ? label : item.instance || item.source
    }
    source.value = Object.keys(groups.value)[0] || ''
    if (!source.value) throw Error()
    return api.board({ source: source.value, page: 1, size })
  })
  if (center.value) config.value = { ...center.value.setting }
})
async function compare() {
  if (!current(displayed.value)) return
  const input = {
    source: source.value,
    table: table.value,
    round: round.value,
    first: first.value || null,
    last: last.value || null,
    mapping: revision.value || null,
  }
  selected.value = input
  await comparison.request(() => api.preview(input))
}
function applyProjection() {
  const body = { ...selected.value, mapping: comparison.state.data?.mapping, preview: comparison.state.data?.digest }
  send(() => api.rebuild(body, command(body)))
}
async function tracePath(id?: string, next = 1) {
  if (id) origin.value = { source: source.value, table: table.value, key: id }
  const set = id ? await versions() : path.state.data?.versions
  if (!set?.[source.value]) return ElMessage.warning('版本组合已失效，请重新选择')
  const input = { ...origin.value, versions: set, page: next, size: 25 }
  await path.request(() => api.chain(input))
  pathPage.value = next
}
function backfill(scoped = false) {
  const body = { source: source.value, action: 'backfill', range: scoped ? { table: table.value, first: first.value, last: last.value } : undefined }
  send(() => api.backfill(body, command(body)))
}
</script>
<style scoped>
.nd {
  font-size: 14px;
}
.meter {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(108px, 1fr));
  background: var(--el-fill-color-light);
  padding: 16px;
  border-radius: 8px;
  gap: 12px;
  margin-bottom: 10px;
}
.meter span {
  font-size: 13px;
  color: var(--el-text-color-secondary);
}
.meter strong {
  display: block;
  font-size: 23px;
  margin-top: 5px;
  font-variant-numeric: tabular-nums;
}
.bar,
.fields {
  display: flex;
  flex-wrap: wrap;
  gap: 8px 14px;
  align-items: center;
}
.bar {
  margin: 0 0 14px;
}
.contract {
  margin: 16px;
  line-height: 1.9;
  overflow-wrap: anywhere;
}
.fields {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  gap: 0 12px;
}
.fields b {
  font-weight: 500;
  color: var(--el-text-color-primary);
  white-space: pre-wrap;
}
.observation {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 12px;
  padding: 16px;
  border-radius: 8px;
  background: var(--el-fill-color-light);
  overflow-wrap: anywhere;
}
.observation dt {
  font-size: 12px;
  color: var(--el-text-color-secondary);
}
.observation dd {
  margin: 4px 0 0;
  font-weight: 500;
}
</style>
