<template>
  <div class="layout-padding">
    <section class="layout-padding-auto channel">
      <header>
        <div>
          <h2>渠道与库存</h2>
          <span>合成验证 · {{ scope?.subjectId }} / {{ scope?.duty }} 仅核对渠道经营库存</span>
        </div>
        <el-button @click="refresh">刷新</el-button>
      </header>
      <el-alert v-if="error" type="error" :title="error" :closable="false" />
      <template v-if="scope">
        <el-tabs v-model="tab">
          <el-tab-pane label="渠道档案" name="party">
            <div class="bar">
              <el-input v-model="filter" placeholder="搜索编码、名称或区域" clearable @keyup.enter="search" />
              <el-button @click="search">搜索</el-button>
              <el-button v-if="can('save')" type="primary" @click="edit()">新增渠道</el-button>
              <el-switch v-model="tree" active-text="本页层级" />
            </div>
            <el-table :data="rows" row-key="code" default-expand-all>
              <el-table-column prop="name" label="渠道名称" min-width="180" />
              <el-table-column prop="code" label="编码" />
              <el-table-column label="层级"
                ><template #default="{ row }">{{ tiers[row.tier] }}</template></el-table-column
              >
              <el-table-column prop="parent" label="上级" />
              <el-table-column prop="region" label="区域" />
              <el-table-column prop="managerId" label="负责人账号 ID" width="190" />
              <el-table-column label="状态"
                ><template #default="{ row }">{{ row.enabled ? '启用' : '停用' }}</template></el-table-column
              >
              <el-table-column label="操作" width="175">
                <template #default="{ row }">
                  <el-button link type="primary" @click="history(row)">详情及历史</el-button>
                  <el-button v-if="can('save')" link @click="edit(row)">编辑</el-button>
                </template>
              </el-table-column>
            </el-table>
            <el-pagination
              v-model:current-page="page"
              :total="data?.total || 0"
              :page-size="10"
              layout="total, prev, pager, next"
              @current-change="refresh"
            />
          </el-tab-pane>
          <el-tab-pane label="库存与对账" name="stock" />
          <el-tab-pane v-if="can('move')" label="收发与动销" name="move" />
          <el-tab-pane v-if="can('trace') && !limited" label="识码与异常" name="trace" />
          <el-tab-pane v-if="can('orders')" label="多行订单与追溯" name="orders">
            <OrderBook v-if="tab === 'orders'" :scope="scope" @invalidate="discard" />
          </el-tab-pane>
          <el-tab-pane label="原单与流水" name="events" />
          <el-tab-pane v-if="can('integration') && scope?.duty === 'owner'" label="治理采用" name="feed">
            <div class="bar">
              <el-input v-model="batch" placeholder="完整发布批次" @input="clearBatch" />
              <el-button type="primary" :loading="busy" :disabled="!batch" @click="adopt(false)">核验并登记采用</el-button>
              <el-button v-if="adoptions.length && adoptions[0].next < adoptions[0].total" :disabled="busy" @click="adopt(true)">继续下一页</el-button>
              <span v-if="adoptions.length">已核对 {{ adoptions[0].next }} / {{ adoptions[0].total }} 行 · 修订 {{ adoptions[0].revision }}</span>
            </div>
            <el-button :disabled="!batch || busy" @click="inspectBatch">查看治理与回执</el-button>
            <BatchReview v-if="selected && tab === 'feed'" :batch="selected" :session-version="org() + '/' + scope.subjectId" :can-run="false" :api="feedApi" @inspect="inspectRow" />
            <el-alert v-if="trace" :title="trace" type="info" />
            <el-table :data="adoptions" empty-text="输入发布批次，核对标准商品与历史单位">
              <el-table-column prop="batch" label="批次" />
              <el-table-column type="expand">
                <template #default="{ row }">
                  <p>原始版本 {{ row.originalVersion }} · 来源键 {{ row.sourceKey }} · 页起点 {{ row.after }}</p>
                  <p>页证明 {{ row.proof || '旧批待核' }}</p><p>发布摘要 {{ row.digest }}</p><p>采用记录 {{ row.origin }}</p>
                </template>
              </el-table-column>
              <el-table-column prop="row" label="来源行" />
              <el-table-column prop="standard" label="标准商品" />
              <el-table-column prop="mapping" label="映射版" />
              <el-table-column prop="unitVersion" label="单位版" />
              <el-table-column prop="quantity" label="标准数量" />
              <el-table-column prop="unit" label="单位" />
              <el-table-column label="采用回执" min-width="175"><template #default="{ row }">{{ row.disposition === 'Adopted' ? '已采用' : (row.disposition === 'Pending' ? '待核 · ' : '拒绝 · ') + row.reason }}</template></el-table-column>
            </el-table>
          </el-tab-pane>
          <el-tab-pane v-if="can('integration') && scope?.duty === 'owner'" label="权益联核" name="link">
            <el-alert type="info" title="隔离试算 · 仅登记待核明细，不扣减积分或返利" :closable="false" />
            <div class="bar">
              <el-input v-model="saleLine" placeholder="多行销售填原行号" @input="review = undefined" />
              <el-input v-model="sale" placeholder="销售原单号" @input="review = undefined" />
              <el-button type="primary" :loading="busy" :disabled="!sale" @click="reconcile(1)">核对退货</el-button>
            </div>
            <el-descriptions v-if="review" title="原单与退货" :column="3" border>
              <el-descriptions-item label="销售单">{{ review.sale }}</el-descriptions-item>
              <el-descriptions-item label="签收单">{{ review.receipt }}</el-descriptions-item>
              <el-descriptions-item label="原规则">{{ review.trial.rule }}</el-descriptions-item>
              <el-descriptions-item label="售出">{{ review.trial.sold }} 瓶</el-descriptions-item>
              <el-descriptions-item label="已退">{{ review.trial.returned }} 瓶</el-descriptions-item>
              <el-descriptions-item label="净售">{{ review.trial.remaining }} 瓶</el-descriptions-item>
              <el-descriptions-item label="原积分">{{ review.trial.state === 'MissingBasis' ? '待补依据' : review.trial.originalPoints }}</el-descriptions-item>
              <el-descriptions-item label="待核积分">{{ review.trial.state === 'MissingBasis' ? '待补依据' : review.trial.pointsNumerator + ' / ' + review.trial.denominator }}</el-descriptions-item>
              <el-descriptions-item label="已扣积分">{{ review.actualPointsDebit }}</el-descriptions-item>
              <el-descriptions-item label="待核返利（分）">{{ review.trial.state === 'MissingBasis' ? '待补依据' : review.trial.rebateNumerator + ' / ' + review.trial.denominator }}</el-descriptions-item>
              <el-descriptions-item label="按单 / 按瓶">{{ review.byOrder }} / {{ review.byPhysical }}</el-descriptions-item>
              <el-descriptions-item label="状态">{{ reviewLabel(review.trial.state) }}</el-descriptions-item>
            </el-descriptions>
            <template v-if="review">
              <el-table :data="review.rights" empty-text="原行暂无参与记录">
                <el-table-column prop="campaign" label="活动编号" />
                <el-table-column prop="version" label="参与版本" />
                <el-table-column prop="entry" label="参与回执" show-overflow-tooltip />
                <el-table-column prop="physical" label="实物摘要" show-overflow-tooltip />
                <el-table-column prop="outcome" label="抽奖结果" />
                <el-table-column prop="state" label="权益状态" />
                <el-table-column label="核对意见" min-width="190"><template #default="{ row }">{{ reviewLabel(row.reason) }}</template></el-table-column>
              </el-table>
              <el-button :disabled="busy || reviewPage === 1" @click="reconcile(reviewPage - 1)">上一页</el-button>
              <el-button :disabled="busy || !review.more" @click="reconcile(reviewPage + 1)">下一页</el-button>
            </template>
          </el-tab-pane>
        </el-tabs>
        <div v-if="tab !== 'orders' && tab !== 'party' && tab !== 'link' && tab !== 'feed'" class="bar">
          <el-input v-model="task" placeholder="盘点任务 ID" @keyup.enter="search" />
          <el-button type="primary" @click="search">查询任务</el-button>
          <el-button @click="$router.push('/marketing/stocktake')">进入盘点与期初预检</el-button>
        </div>
        <template v-if="tab === 'stock'">
          <div class="metrics">
            <div v-for="(value, title) in metrics" :key="title">
              <span>{{ title }}</span
              ><strong>{{ value }}</strong>
            </div>
          </div>
          <el-alert
            v-if="data?.posted"
            :type="balanced ? 'success' : 'warning'"
            :closable="false"
            :title="balanced ? '流水与逐瓶状态一致' : '待核对 · 请检查待消费原单和库存流水'"
            :description="
              '消费台账 · 在库 ' +
              data.posted.stock +
              ' 在途 ' +
              data.posted.transit +
              ' 净售 ' +
              data.posted.net +
              ' 开瓶 ' +
              data.posted.opened +
              ' 待同步 ' +
              data.posted.pending
            "
          />
          <el-checkbox v-model="transit">仅显示在途</el-checkbox>
          <el-table :data="data?.balances.filter((b) => !transit || b.state === 'transit')">
            <el-table-column prop="party" label="所属渠道" />
            <el-table-column prop="peer" label="收货方" />
            <el-table-column label="实物状态"
              ><template #default="{ row }">{{ labels[row.state] }}</template></el-table-column
            >
            <el-table-column prop="quantity" label="数量（瓶）" />
            <el-table-column label="末笔业务单"
              ><template #default="{ row }"
                ><el-button link type="primary" @click="detail(row.doc)">{{ row.doc }}</el-button></template
              ></el-table-column
            >
          </el-table>
        </template>
        <el-form v-if="tab === 'move'" label-position="top" class="form">
          <el-form-item label="动作"
            ><el-select v-model="move.kind" aria-label="动作"><el-option v-for="k in actions" :key="k" :label="labels[k]" :value="k" /></el-select
          ></el-form-item>
          <el-form-item label="核准版本"><el-input-number v-model="move.version" :min="1" aria-label="核准版本" /></el-form-item>
          <el-input v-model="move.doc" placeholder="本笔单号" />
          <el-input v-model="move.refDoc" placeholder="原单号（期初留空）" />
          <el-input v-if="move.kind === 'sale'" v-model="move.buyer" placeholder="购货人平台 ID（权益核对）" />
          <el-input v-model="move.party" placeholder="办理渠道编码" />
          <el-input v-model="move.peer" placeholder="对方编码（非收发留空）" />
          <el-input v-model="move.evidence" placeholder="办理凭据 TEST-REF-01" />
          <el-input v-model="codes" type="textarea" :rows="4" placeholder="逐行扫码或用英文逗号分隔，期初留空" />
          <el-button type="primary" :disabled="busy" @click="submitMove">确认{{ labels[move.kind] }}</el-button>
        </el-form>
        <template v-if="tab === 'trace'">
          <div class="bar">
            <el-select v-model="scan.source" aria-label="来源"
              ><el-option v-for="k in ['A05', 'ETS', 'NANDA']" :key="k" :label="k" :value="k"
            /></el-select>
            <el-input v-model="scan.alias" placeholder="样本码别名" />
            <el-select v-model="scan.unit" aria-label="包装"><el-option v-for="k in ['箱', '盒', '瓶', '盖', '历史活动码']" :key="k" :value="k" /></el-select>
            <el-button type="primary" @click="identify">识别包装</el-button>
          </div>
          <p>按盘点截止时间核对合成样本。历史识码只供核查，不能用于确认库存归属。</p>
          <el-alert
            v-if="recognized"
            type="success"
            :title="recognized.mask + ' · ' + recognized.product + ' / ' + recognized.batch + ' · ' + recognized.bottles + ' 瓶'"
            :description="[recognized.asOf, recognized.rule, recognized.relation, ...recognized.physicalRefs].join(' · ')"
          />
          <div v-if="can('note')" class="bar">
            <el-select v-model="reason" aria-label="核查结论"
              ><el-option v-for="k in ['冲突', '失效', '缺失', '已复核']" :key="k" :value="k"
            /></el-select>
            <el-input v-model="evidence" placeholder="核查凭据 TEST-REF-01" />
            <el-button @click="note">保存核查</el-button>
          </div>
        </template>
        <template v-if="tab === 'events'">
          <div class="bar"><el-input v-model="filter" placeholder="单号或渠道编码" /><el-button @click="search">查询流水</el-button></div>
          <template v-if="can('orders') && can('note') && (scope?.duty === 'owner' || scope?.duty === 'region')">
            <p>期初差异复核 · 以核准实盘为准，复核后不重复调整库存。</p>
            <div class="bar">
              <el-input v-model="original" :placeholder="scope.duty === 'owner' ? '期初事件号' : '调整申请单号'" />
              <el-input v-model="varianceProof" placeholder="差异凭据 TEST-REF-01" />
              <template v-if="scope.duty === 'owner'">
                <el-button :disabled="busy" @click="variance('request', '盘盈')">登记盘盈</el-button>
                <el-button :disabled="busy" @click="variance('request', '盘亏')">登记盘亏</el-button>
              </template>
              <template v-else>
                <el-button :disabled="busy" @click="variance('approve', '复核一致')">复核一致</el-button>
                <el-button :disabled="busy" @click="variance('reject', '依据不足')">依据不足，退回</el-button>
              </template>
            </div>
          </template>
          <el-table :data="data?.events">
            <el-table-column prop="utc" label="UTC 时间" width="245" />
            <el-table-column label="业务"
              ><template #default="{ row }">{{ labels[row.kind] }}</template></el-table-column
            >
            <el-table-column prop="party" label="渠道" /><el-table-column prop="peer" label="对方" />
            <el-table-column prop="quantity" label="数量" />
            <el-table-column prop="refDoc" label="关联单" />
            <el-table-column label="查看原单" min-width="190"
              ><template #default="{ row }"
                ><el-button link type="primary" @click="detail(row.doc)">{{ row.doc }}</el-button></template
              ></el-table-column
            >
          </el-table>
          <el-button
            :disabled="page === 1"
            @click="turn(-1)"
            >上一页</el-button
          >
          <el-button
            :disabled="data?.events.length !== 10"
            @click="turn(1)"
            >下一页</el-button
          >
        </template>
      </template>
      <el-dialog v-model="editing" title="维护渠道" width="560px">
        <el-form label-width="110px">
          <el-form-item label="编码"
            ><el-input v-model="party.code" :disabled="!!party.revision" placeholder="大写字母、数字或短横线"
          /></el-form-item>
          <el-form-item label="名称"><el-input v-model="party.name" placeholder="渠道名称" /></el-form-item>
          <el-form-item label="区域"><el-input v-model="party.region" placeholder="授权区域" /></el-form-item>
          <el-form-item label="负责人"><el-input v-model="party.managerId" placeholder="平台用户 ID" /></el-form-item>
          <el-form-item label="层级"
            ><el-radio-group v-model="party.tier"
              ><el-radio v-for="i in 3" :key="i" :value="i">{{ tiers[i] }}</el-radio></el-radio-group
            ></el-form-item
          >
          <el-form-item label="上级"><el-input v-model="party.parent" placeholder="上级渠道编码" /></el-form-item>
          <el-form-item label="有效期"
            ><el-date-picker v-model="party.starts" value-format="YYYY-MM-DD" /><el-date-picker v-model="party.ends" value-format="YYYY-MM-DD"
          /></el-form-item>
          <el-form-item label="启用"><el-switch v-model="party.enabled" aria-label="渠道启用" /></el-form-item>
        </el-form>
        <el-button type="primary" :loading="busy" @click="save">保存档案</el-button>
      </el-dialog>
      <el-drawer :model-value="!!entry" title="单据详情" @close="entry = undefined">
        <pre>{{ entry }}</pre>
      </el-drawer>
    </section>
  </div>
</template>
<script setup lang="ts" name="marketingChannel">
import { reviewLabel } from './mkt04'
import { ref, computed, watch, onMounted, onBeforeUnmount, onDeactivated } from 'vue'
import { ElMessage } from 'element-plus'
import { channel, type Party, type Adoption, type Review, type Entry, type Results, type Recognition, type Scope } from '/@/api/channel'
import { usePageLogin } from '/@/utils/pageLogin'
import { requestKey } from '../stocktake/model'
import { requestScope, OperationError } from '../stocktake/session'

import BatchReview from '../../data01/BatchReview.vue'
import OrderBook from './OrderBook.vue'

const tiers = ['', '总经销商', '分销商', '终端门店']
const labels: Record<string, string> = {
  opening: '候选期初',
  ship: '发货',
  receive: '签收',
  refuse: '拒收在途',
  back: '退回确认',
  reject: '拒收',
  reverse: '冲销在途',
  sale: '零售',
  return: '顾客退货',
  open: '开瓶',
  stock: '在库',
  transit: '在途',
  sold: '售出',
  opened: '已开瓶',
  save: '档案变更',
  note: '人工核查',
}
const blank = (): Party => ({
  code: '',
  name: '',
  tier: 1,
  parent: '',
  managerId: '',
  region: '',
  starts: '2026-01-01',
  ends: '2027-12-31',
  enabled: true,
  revision: 0,
})
const party = ref(blank()),
  editing = ref(false),
  busy = ref(false),
  tree = ref(false),
  transit = ref(false)
const task = ref(''),
  filter = ref(''),
  page = ref(1),
  tab = ref('party'),
  error = ref(''),
  codes = ref('')
const scope = ref<Scope>(),
  data = ref<Results>(),
  entry = ref<Entry>(),
  recognized = ref<Recognition>()
const scan = ref({ alias: '', source: 'A05', unit: '瓶' }),
  reason = ref('冲突'),
  evidence = ref('')
const fresh = () => ({ buyer: undefined as string | undefined, doc: '', kind: 'opening', refDoc: '', party: '', peer: '', version: 1, evidence: '' })
const move = ref(fresh())
let key = requestKey()
const current = usePageLogin(discard)
const session = requestScope(current)
const limited = computed(() => ['delegate', 'sales'].includes(scope.value?.duty || ''))
const actions = computed(() =>
  limited.value ? ['receive', 'reject', 'sale'] : ['opening', 'ship', 'receive', 'reject', 'reverse', 'sale', 'return', 'open']
)
const can = (action: string) => scope.value?.actions.includes(action)
const rows = computed(() => {
  const all = data.value?.parties || []
  function nested(p: Party): Party & { children: Party[] } {
    return { ...p, children: all.filter((c) => c.parent === p.code && c.tier > p.tier).map(nested) }
  }
  return tree.value ? all.filter((p) => !all.some((a) => a.code === p.parent)).map(nested) : all
})
function total(...states: string[]) {
  return data.value?.balances.filter((b) => states.includes(b.state)).reduce((n, b) => n + b.quantity, 0) ?? 0
}
const metrics = computed(() => ({
  '在库 · 瓶': total('stock'),
  在途: total('transit'),
  净售出: total('sold', 'opened'),
  其中已开瓶: total('opened'),
}))
const balanced = computed(() => {
  const a = data.value?.posted
  return (
    a &&
    !a.pending &&
    a.stock === total('stock') &&
    a.transit === total('transit') &&
    a.net === total('sold', 'opened') &&
    a.opened === total('opened')
  )
})
const batch = ref('')
const adoptions = ref<Adoption[]>([])
function adopt(more: boolean) {
  const last = more ? adoptions.value[0] : undefined
  const b = { after: last?.next ?? 0, revision: last?.revision, digest: last?.digest, identity: 'manager', subject: scope.value!.subjectId, expectedOrgId: org(), action: { op: 'adopt' as const, id: batch.value } }
  run(() => channel('adopt', b, key('adopt', b)), (rows) => {
    if (batch.value === b.action.id) adoptions.value = rows
  })
}
type FeedProps = InstanceType<typeof BatchReview>['$props']
type Version = Parameters<FeedProps['api']['read']>[0]
type Progress = Awaited<ReturnType<FeedProps['api']['status']>>
const selected = ref<Version['key']>()
const trace = ref('')
function clearBatch() {
  selected.value = undefined
  adoptions.value = []
  trace.value = ''
}
function queryBatch<T>(op: 'batch' | 'read' | 'results' | 'trace', id: string, after = 0, v?: Version) {
  const b = { after, revision: v?.revision, digest: v?.digest, identity: 'manager', subject: scope.value!.subjectId, expectedOrgId: org(), action: { op: op === 'read' ? 'page' as const : op, id } }
  return channel('batch', b, key('batch', b)) as Promise<T>
}
const feedApi: FeedProps['api'] = {
  status: (k) => queryBatch('batch', k.batch),
  step: () => Promise.reject(new Error('仅限中心任务')),
  read: (v, after) => queryBatch('read', v.key.batch, after, v),
  results: (v, after) => queryBatch('results', v.key.batch, after, v),
}
function inspectBatch() {
  const id = batch.value
  clearBatch()
  run(() => queryBatch<Progress>('batch', id), (s) => {
    if (id === batch.value) selected.value = s.version.key
  })
}
function inspectRow(v: Version, sequence: number) {
  trace.value = ''
  run(() => queryBatch<{ sourceKey: string; evidenceHash: string }>('trace', v.key.batch, sequence, v), (r) => {
    if (selected.value?.batch === v.key.batch) trace.value = r.sourceKey + ' · ' + r.evidenceHash
  })
}
const sale = ref(''), saleLine = ref(''), reviewPage = ref(1)
const review = ref<Review>()
function reconcile(page: number) {
  const b = { identity: 'manager', subject: scope.value!.subjectId, expectedOrgId: org(), sale: sale.value, line: saleLine.value, page, action: { op: 'returns' as const } }
  run(() => channel('execute', b, key('execute', b)), (r) => {
    if (sale.value === b.sale && saleLine.value === b.line) { review.value = r; reviewPage.value = page }
  })
}
function discard() {
  batch.value = ''
  clearBatch()
  original.value = varianceProof.value = ''
  saleLine.value = ''
  sale.value = ''
  review.value = undefined
  session.reset()
  key = requestKey()
  scope.value = undefined
  data.value = undefined
  entry.value = undefined
  recognized.value = undefined
  editing.value = false
  busy.value = false
  party.value = blank()
  move.value = fresh()
  codes.value = task.value = filter.value = evidence.value = scan.value.alias = ''
  error.value = '登录或授权已变化，请重新加载。'
}
async function run<T>(call: () => Promise<T>, done: (value: T) => void) {
  if (!current()) return
  const ticket = session.next()
  busy.value = true
  error.value = ''
  try {
    const result = await call()
    if (ticket.current()) done(result)
  } catch (e) {
    if (ticket.current()) {
      if (e instanceof OperationError && e.invalidate) discard()
      error.value = (e as Error).message
      ElMessage.error(error.value)
    }
  } finally {
    if (ticket.current()) busy.value = false
  }
}
const org = () => scope.value!.orgId
function refresh() {
  if (!scope.value)
    return run(
      () => channel('scope', undefined),
      (s) => {
        scope.value = s
        session.reset(s.orgId)
        if (limited.value) move.value.kind = 'receive'
        refresh()
      }
    )
  return run(
    () =>
      channel('page', { expectedOrgId: org(), filter: filter.value, taskId: tab.value === 'party' ? '' : task.value, page: page.value, size: 10 }),
    (r) => (data.value = r)
  )
}
function turn(delta: number) {
  page.value += delta
  refresh()
}
function search() {
  page.value = 1
  refresh()
}
function edit(row?: Party) {
  party.value = row ? { ...row } : blank()
  editing.value = true
}
function history(row: Party) {
  tab.value = 'events'
  filter.value = row.code
  task.value = ''
  search()
}
function detail(doc: string) {
  run(
    () => channel('detail', { expectedOrgId: org(), filter: doc }),
    (r) => (entry.value = r)
  )
}
function saved(r: { doc: string }) {
  editing.value = false
  ElMessage.success('已保存 ' + r.doc)
  refresh()
}
function save() {
  const b = { expectedOrgId: org(), party: party.value }
  run(() => channel('save', b, key('save', b)), saved)
}
function submitMove() {
  const b = { ...move.value, buyer: move.value.kind === 'sale' ? move.value.buyer || undefined : undefined, expectedOrgId: org(), taskId: task.value, aliases: codes.value ? codes.value.split(/[,\r\n]/) : [] }
  run(() => channel('move', b, key('move', b)), saved)
}
function scanBody() {
  return { ...scan.value, expectedOrgId: org(), taskId: task.value }
}
function identify() {
  recognized.value = undefined
  run(
    () => channel('trace', scanBody()),
    (r) => (recognized.value = r)
  )
}
const original = ref(''), varianceProof = ref('')
function variance(action: string, conclusion: string) {
  const b = {
    scan: { expectedOrgId: org(), taskId: task.value, alias: '', unit: '瓶', source: 'A05' },
    evidence: varianceProof.value, reason: conclusion, variance: { action, original: original.value },
  }
  run(() => channel('note', b, key('note', b)), saved)
}
function note() {
  const b = { scan: scanBody(), reason: reason.value, evidence: evidence.value }
  run(() => channel('note', b, key('note', b)), saved)
}
watch(
  [task, scan],
  () => {
    recognized.value = undefined
    data.value = undefined
    session.reset(scope.value?.orgId)
    busy.value = false
  },
  { deep: true, flush: 'sync' }
)
watch(
  tab,
  () => {
    filter.value = ''
    page.value = 1
    refresh()
  },
  { flush: 'sync' }
)
onMounted(refresh)
onBeforeUnmount(discard)
onDeactivated(discard)
</script>
<style scoped>
.channel {
  overflow: auto;
  padding: 24px;
  background: var(--el-bg-color);
  color: var(--el-text-color-primary);
}
header,
.bar,
.metrics {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
  margin-bottom: 18px;
}
header {
  justify-content: space-between;
}
h2 {
  margin-bottom: 6px;
  font-size: 21px;
}
header span,
p,
.metrics span {
  font-size: 13px;
  color: var(--el-text-color-secondary);
}
.bar .el-input,
.bar .el-select {
  width: 225px;
}
.metrics div {
  flex: 1;
  padding: 20px;
  border: 1px solid var(--el-border-color-light);
  border-radius: 8px;
}
.metrics strong {
  display: block;
  font-size: 26px;
  margin-top: 8px;
}
.form {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(240px, 1fr));
  gap: 16px;
  max-width: 820px;
}
.el-table,
.el-alert,
p {
  margin-bottom: 18px;
}
pre {
  white-space: pre-wrap;
  overflow-wrap: anywhere;
}
</style>
