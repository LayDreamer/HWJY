<template>
  <section class="order-book" v-loading="busy">
    <el-alert type="info" :closable="false" title="本机核验 · 只生成候选期初与待核权益。拒收后仍在途，确认退回才回库。" />
    <el-form v-if="scope.duty === 'owner' && scope.actions.includes('move')" label-position="top" @submit.prevent>
      <div class="fields">
        <el-form-item label="业务动作">
          <el-select v-model="kind" aria-label="订单动作">
            <el-option v-for="(label, value) in actions" :key="value" :value="value" :label="label" />
          </el-select>
        </el-form-item>
        <el-form-item label="订单编号"><el-input v-model="doc" placeholder="新订单号" /></el-form-item>
        <el-form-item label="办理方"><el-input v-model="party" placeholder="渠道编码" /></el-form-item>
        <el-form-item v-if="transfer" label="对方"><el-input v-model="peer" placeholder="交接渠道" /></el-form-item>
        <el-form-item v-if="kind === 'sale'" label="购货人"><el-input v-model="buyer" placeholder="平台用户编号" /></el-form-item>
        <el-form-item label="凭据"><el-input v-model="evidence" placeholder="核验凭据" /></el-form-item>
      </div>
      <div class="line" v-for="(row, n) in lines" :key="n">
        <el-input v-model="row.line" placeholder="行号" />
        <el-input v-model="row.taskId" placeholder="核准任务 ID" />
        <el-input-number v-model="row.version" :min="1" :precision="0" aria-label="行核准版" controls-position="right" />
        <template v-if="kind !== 'opening'">
          <el-input v-model="row.refOrder" placeholder="原订单" />
          <el-input v-model="row.refLine" placeholder="原行" />
          <el-input v-model="row.codes" placeholder="实物码，逗号分隔" />
        </template>
        <el-button link type="danger" :disabled="lines.length === 1" @click="lines.splice(n, 1)">删除行</el-button>
      </div>
      <div class="tools">
        <el-button :disabled="lines.length >= 50" @click="lines.push(draft(String(++seq)))">添加明细</el-button>
        <el-button type="primary" @click="submit">提交{{ actions[kind] }}</el-button>
        <span>每行使用一个核准任务，同一商品的不同批次分行提交。</span>
      </div>
    </el-form>
    <div class="tools">
      <el-input v-model="order" clearable placeholder="单号及其后续单据" @keyup.enter="query(1)" />
      <el-input v-model="lineFilter" clearable placeholder="指定行号" @keyup.enter="query(1)" />
      <el-input v-model="product" clearable placeholder="指定商品编码" @keyup.enter="query(1)" />
      <el-input v-model="bottle" clearable placeholder="完整实物摘要" @keyup.enter="query(1)" />
      <el-button type="primary" plain @click="query(1)">查询原单行</el-button>
    </div>
    <div class="tools">
      <el-radio-group v-model="mode" :disabled="!order || busy" @change="query(1)">
        <el-radio-button value="">仅核对</el-radio-button>
        <el-radio-button value="order">按单试算</el-radio-button>
        <el-radio-button value="line">按行试算</el-radio-button>
        <el-radio-button value="bottle">按瓶试算</el-radio-button>
      </el-radio-group>
      <span v-if="preview">原售可用 {{ preview.eligibleLines }} 行 · {{ preview.eligibleBottles }} 瓶 ·
        {{ preview.estimate == null ? '未选规则' : '试算 ' + preview.estimate + ' 次' }} · 待核，不发放。未投影、退回再售与已开瓶不计入。</span>
    </div>
    <el-table :data="rows" row-key="doc" empty-text="暂无匹配的订单行" stripe>
      <el-table-column type="expand">
        <template #default="{ row }">
          <div class="proof">
            <p>事件 {{ row.doc }} · 经办 {{ row.actor }} · {{ row.at }}</p>
            <p>经销商 {{ row.dealer }} · 门店 {{ row.store }} · 凭据 {{ row.evidence }} · 标准商品 {{ row.standardId }} · 映射 {{ row.mapping }}</p>
            <p v-if="row.trial">未退未开 {{ row.available }} 瓶 · {{ reviewLabel(row.reviewReason) }}</p>
            <p>任务 {{ row.taskId }} · 核准版 {{ row.version }} · 仓位 {{ row.warehouse }} / {{ row.bin }} · 包装 {{ row.packaging }} · 单位 {{ row.unitRule }}</p>
            <p v-if="row.trial">
              {{ row.trial.claimed ? '已领取' : '未领取' }} · 已使用 {{ row.trial.used }} 积分 · 
              已退 {{ row.trial.returned }} / {{ row.trial.denominator }} 瓶，已投影 {{ row.trial.postedReturns }} 瓶 · 
              积分 {{ row.trial.pointsNumerator }} / {{ row.trial.denominator }}，返利 {{ row.trial.rebateNumerator }} / {{ row.trial.denominator }} 分 · 
              {{ row.trial.residual ? '尾差待核' : '' }} · 实际扣减 {{ row.trial.actualDebit }}
            </p>
            <el-button v-for="value in row.physical" :key="value" link type="primary" :title="value" @click="trace(value)">
              追溯 {{ value.slice(0, 12) }}
            </el-button>
          </div>
        </template>
      </el-table-column>
      <el-table-column label="单号 / 行" min-width="140"><template #default="{ row }">{{ row.order }} / {{ row.line }}</template></el-table-column>
      <el-table-column label="动作" width="105"><template #default="{ row }">{{ actions[row.kind] }}</template></el-table-column>
      <el-table-column label="商品与批次" min-width="148"><template #default="{ row }">{{ row.product }} · {{ row.batch }}</template></el-table-column>
      <el-table-column label="原单行" min-width="115">
        <template #default="{ row }">
          <el-button v-if="row.refOrder" link type="primary" @click="origin(row.refOrder)">{{ row.refOrder }} / {{ row.refLine }}</el-button>
          <span v-else>核准实盘</span>
        </template>
      </el-table-column>
      <el-table-column prop="party" label="办理方" />
      <el-table-column prop="peer" label="对方" />
      <el-table-column label="实物"><template #default="{ row }">{{ row.physical.length }} {{ row.unit }}</template></el-table-column>
      <el-table-column label="销售时规则与试算" min-width="170">
        <template #default="{ row }"><el-tag v-if="row.trial" type="warning">{{ row.trial.rule }} · {{ states[row.trial.state] }}</el-tag></template>
      </el-table-column>
    </el-table>
    <el-pagination :current-page="page" :page-size="10" :total="count" layout="total, prev, pager, next" @current-change="query" />
  </section>
</template>

<script setup lang="ts">
import { ElMessage } from 'element-plus'
import { computed, onMounted, ref, watch } from 'vue'
import { orderFilter, reviewLabel } from './mkt04'
import { channel, type Preview, type Scope, type OrderDetail } from '/@/api/channel'
import { OperationError } from '../stocktake/session'
import { requestKey } from '../stocktake/model'
import { actions, draft, prepare } from './orders'

const props = defineProps<{ scope: Scope }>()
const emit = defineEmits<{ invalidate: [] }>()
const states: Record<string, string> = { Observed: '未退', MissingBasis: '待补依据', BalanceReview: '余额待核', FrozenReview: '待核', DeliveryPending: '投递中' }
const kind = ref('opening'), doc = ref(''), party = ref(''), peer = ref(''), buyer = ref(''), evidence = ref('')
const transfer = computed(() => ['ship', 'receive', 'refuse', 'back', 'reverse'].includes(kind.value))
const page = ref(1), count = ref(0), busy = ref(false), order = ref(''), bottle = ref('')
const lineFilter = ref(''), product = ref(''), mode = ref('')
const preview = ref<Preview>()
watch(order, (value) => { if (!value) { lineFilter.value = mode.value = '' } }, { flush: 'sync' })
watch([order, lineFilter, product, bottle, mode], () => { preview.value = undefined }, { flush: 'sync' })
function resetFilter() {
  lineFilter.value = product.value = mode.value = ''
}
const rows = ref<OrderDetail[]>([]), lines = ref([draft('1')])
const key = requestKey()
let seq = 1
async function perform(action: () => Promise<void>) {
  if (busy.value) return
  busy.value = true
  try {
    await action()
  } catch (err) {
    if (err instanceof OperationError && err.invalidate) emit('invalidate')
    ElMessage.error((err as Error).message)
  } finally {
    busy.value = false
  }
}
async function load(n: number) {
  rows.value = []
  preview.value = undefined
  count.value = 0
  const filters = orderFilter(order.value, lineFilter.value, product.value, bottle.value, mode.value)
  const result = await channel('page', { expectedOrgId: props.scope.orgId, ...filters, page: n, size: 10, filter: '' })
  preview.value = result.preview
  rows.value = result.lines ?? []
  count.value = result.lineCount ?? 0
  page.value = n
}
const query = (n: number) => perform(() => load(n))
function origin(value: string) {
  resetFilter()
  order.value = value
  bottle.value = ''
  query(1)
}
function trace(value: string) {
  resetFilter()
  order.value = ''
  bottle.value = value
  query(1)
}
function submit() {
  perform(async () => {
    const body = {
      expectedOrgId: props.scope.orgId, doc: doc.value, kind: kind.value, party: party.value,
      peer: transfer.value ? peer.value : '', buyer: kind.value === 'sale' ? buyer.value : undefined,
      evidence: evidence.value, taskId: '', version: 0, aliases: [], refDoc: '', lines: prepare(kind.value, lines.value),
    }
    const result = await channel('move', body, key('move', body))
    ElMessage.success('已保存 ' + result.doc + '，共 ' + result.quantity + ' 瓶')
    resetFilter()
    order.value = result.doc
    bottle.value = ''
    doc.value = ''
    await load(1)
  })
}
onMounted(() => query(1))
</script>

<style scoped>
.order-book { display: grid; gap: 16px; min-width: 0; }
.fields, .tools, .line { display: flex; align-items: center; flex-wrap: wrap; gap: 10px; }
.fields > *, .tools .el-input { flex: 1 1 155px; max-width: 280px; }
.fields .el-select { width: 100%; }
.line { margin-bottom: 10px; }
.line > .el-input { flex: 1 1 100px; }
.line > .el-input:nth-child(2), .line > .el-input:last-of-type { flex-grow: 2; }
.line .el-input-number { width: 110px; }
.tools span, .proof { color: var(--el-text-color-secondary); font-size: 13px; }
.proof { padding: 8px 24px; line-height: 2; overflow-wrap: anywhere; }
</style>