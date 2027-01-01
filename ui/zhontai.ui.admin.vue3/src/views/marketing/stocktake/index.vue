<template>
  <CatalogSelection v-if="selectionOnly" />
  <section v-else class="layout-padding">
    <div class="layout-padding-auto layout-padding-view stocktake">
      <header>
        <div>
          <h2>盘点与对账 <el-tag effect="plain" type="info" size="small">本机样本</el-tag></h2>
          <p v-if="scope">{{ label(roles, scope.duty) }} · {{ result?.total ?? '—' }} 项任务 · 仅核对及预检，不改库存</p>
        </div>
        <div>
          <el-button v-if="scope?.actions?.includes('page')" :disabled="busy || !result?.items?.length" icon="ele-Download" @click="download"
            >导出本页差异</el-button
          >
          <el-button :disabled="busy" icon="ele-Refresh" @click="reload">重新加载</el-button>
          <el-button v-if="scope?.actions?.includes('create')" type="primary" :disabled="busy" icon="ele-Plus" @click="create">新建任务</el-button>
        </div>
      </header>
      <el-alert v-if="failure && !drawer" :title="failure" type="error" show-icon :closable="false" />
      <div v-if="scope" class="metrics">
        <button v-for="(title, key) in coverage" :key="key" :class="{ selected: status === key }" :disabled="busy" @click="filter(key)">
          <span>{{ title }}</span
          ><b>{{ result?.coverage?.[key] ?? '—' }}</b>
        </button>
      </div>
      <el-form v-if="scope" class="search" @submit.prevent="search">
        <el-input
          v-model.trim="keyword"
          maxlength="32"
          clearable
          placeholder="搜索仓库、商品或批次"
          prefix-icon="ele-Search"
          aria-label="搜索任务"
          @clear="search"
        />
        <el-select v-model="status" clearable placeholder="全部状态" aria-label="筛选状态" @change="search">
          <el-option v-for="(title, key) in { ...statuses, ...coverage }" :key="key" :value="key" :label="title" />
        </el-select>
        <el-button type="primary" plain native-type="submit" :disabled="busy">查询</el-button>
        <el-button :disabled="busy" @click="resetSearch">重置</el-button>
      </el-form>
      <el-table
        v-loading="busy && !drawer"
        :data="result?.items ?? []"
        row-key="id"
        height="100%"
        :empty-text="failure ? '暂无法显示盘点清册' : '当前范围暂无匹配任务'"
      >
        <el-table-column label="期间 / 周期" min-width="112">
          <template #default="{ row }"
            ><strong>{{ row.plan?.period }}</strong
            ><small>{{ label(cycles, row.plan?.cycle) }} · {{ row.plan?.scopeVersion }}</small></template
          >
        </el-table-column>
        <el-table-column label="范围 / 仓位" min-width="122">
          <template #default="{ row }"
            >{{ label(categories, row.plan?.category) }}<small>{{ row.plan?.warehouse }} / {{ row.plan?.bin }}</small></template
          >
        </el-table-column>
        <el-table-column label="商品 / 批次" min-width="110">
          <template #default="{ row }"
            >{{ row.plan?.productCode }}<small>{{ row.plan?.batchId }}</small></template
          >
        </el-table-column>
        <el-table-column label="账面（瓶）" min-width="104" align="right">
          <template #default="{ row }"
            >{{ row.snapshot?.book ?? '待核'
            }}<small>{{ row.snapshot?.authority === 'PENDING' ? '来源待核' : row.snapshot?.authority }}</small></template
          >
        </el-table-column>
        <el-table-column label="实盘" min-width="80" align="right">
          <template #default="{ row }">{{ row.count?.total ?? '未报' }}<small v-if="row.count?.total === 0">报零</small></template>
        </el-table-column>
        <el-table-column label="差异" min-width="80" align="right">
          <template #default="{ row }"
            ><span :class="{ warning: row.count?.difference }">{{ row.count ? delta(row.count.difference) : '—' }}</span></template
          >
        </el-table-column>
        <el-table-column label="核准" min-width="80" align="right">
          <template #default="{ row }">{{ row.approved ?? '—' }}</template>
        </el-table-column>
        <el-table-column label="状态" min-width="104" align="center">
          <template #default="{ row }"
            ><el-tag :type="tone(row.status)" effect="light" size="small">{{ label(statuses, row.status) }}</el-tag></template
          >
        </el-table-column>
        <el-table-column label="覆盖" min-width="90">
          <template #default="{ row }">{{ label(coverage, row.coverage) }}</template>
        </el-table-column>
        <el-table-column label="操作" fixed="right" width="96">
          <template #default="{ row }">
            <el-button v-if="row.actions?.includes('detail')" link type="primary" :disabled="busy" @click="open(row.id)">查看详情</el-button>
          </template>
        </el-table-column>
      </el-table>
      <el-pagination
        v-if="scope && result"
        :current-page="page"
        :page-size="size"
        layout="total,prev,pager,next"
        :total="result?.total ?? 0"
        :disabled="busy"
        @current-change="go"
      />
    </div>
    <el-drawer
      v-model="drawer"
      :title="creating ? '新建盘点任务' : '盘点详情'"
      size="min(920px, 96vw)"
      :close-on-click-modal="false"
      :close-on-press-escape="!busy"
      :show-close="!busy"
      destroy-on-close
      @close="close"
    >
      <el-alert v-if="failure" class="fault" type="error" :title="failure" show-icon :closable="false" />
      <div v-if="retry" class="retry">
        <span>请按原内容重试，系统将核对原回执。</span>
        <el-button type="primary" :disabled="busy" @click="retry()">原请求重试</el-button>
      </div>
      <fieldset v-loading="busy" :disabled="busy || !!retry" :inert="busy || !!retry">
        <PlanEditor v-if="creating" :busy="busy" @create="savePlan" />
        <TaskDetail
          v-else-if="detail"
          :key="detail.task?.id + '-' + detail.task?.version"
          :detail="detail"
          :busy="busy"
          :show-check="showCheck"
          @report="saveReport"
          @review="saveReview"
          @precheck="saveCheck"
        />
        <el-skeleton v-else-if="busy" animated :rows="8" />
      </fieldset>
    </el-drawer>
  </section>
</template>
<script setup lang="ts" name="marketingStocktake">
import { onActivated, onBeforeUnmount, onDeactivated, onMounted, ref, shallowRef } from 'vue'
import { ElMessage } from 'element-plus'
import { StocktakeApi } from '/@/api/stocktake/Stocktake'
import type { DetailView, PageView, Plan, Receipt, ReportInput, ReviewInput, ScopeView } from '/@/api/stocktake/data-contracts'
import { usePageLogin } from '/@/utils/pageLogin'
import { categories, coverage, cycles, delta, differenceReport, label, requestKey, roles, statuses } from './model'
import { OperationError, requestScope, unwrap } from './session'
import PlanEditor from './PlanEditor.vue'
import TaskDetail from './TaskDetail.vue'

import { useRoute } from 'vue-router'
import CatalogSelection from './CatalogSelection.vue'
const selectionOnly = useRoute().path === '/platform/nd/selection'
const api = new StocktakeApi()
const options = { showErrorMessage: false }
const currentLogin = usePageLogin(sessionChanged)
const session = requestScope(currentLogin)
const scope = shallowRef<ScopeView>()
const result = shallowRef<PageView>()
const detail = shallowRef<DetailView>()
const failure = ref('')
const busy = ref(false)
const drawer = ref(false)
const creating = ref(false)
const showCheck = ref(false)
const retry = shallowRef<() => void>()
const page = ref(1)
const keyword = ref('')
const status = ref('')
const size = 15
let writeKey = requestKey()
let active = false

function tone(state: string) {
  if (state === 'approved') return 'success'
  if (state === 'unreported') return 'info'
  if (state === 'returned') return 'warning'
  return 'primary'
}

function discard(message = '') {
  session.reset()
  busy.value = false
  drawer.value = false
  creating.value = false
  scope.value = undefined
  result.value = undefined
  detail.value = undefined
  retry.value = undefined
  failure.value = message
  keyword.value = ''
  status.value = ''
  page.value = 1
  writeKey = requestKey()
}
function issue(error: unknown, replay?: () => void) {
  if (!(error instanceof OperationError) || error.invalidate) {
    discard(error instanceof OperationError ? error.message : '无法核实当前授权，请重新加载。')
    return
  }
  if (!replay) {
    discard(error.message)
    return
  }
  failure.value = error.message
  if (error.uncertain) retry.value = replay
}

async function reload() {
  if (!currentLogin()) return
  discard()
  const ticket = session.next()
  busy.value = true
  try {
    const grant = await unwrap(api.scope(options))
    if (!ticket.current()) return
    if (!grant.orgId || !grant.subjectId || !grant.actions?.includes('page')) return discard('缺少任务查询权限，请核实组织与身份。')
    scope.value = grant
    session.reset(grant.orgId)
    await load()
  } catch (error) {
    if (ticket.current()) issue(error)
  }
}

function pageInput(expectedOrgId: string) {
  return { expectedOrgId, page: page.value, size, status: status.value || null, keyword: keyword.value || null }
}

async function download() {
  if (!currentLogin()) return
  if (busy.value || drawer.value || !result.value?.items?.length || !scope.value?.actions?.includes('page')) return
  const ticket = session.next()
  const shown = result.value
  busy.value = true
  try {
    const fresh = await unwrap(api.page(pageInput(ticket.expectedOrgId), options))
    if (!ticket.current()) return
    const rows = differenceReport(shown, fresh)
    const link = document.createElement('a')
    link.href = URL.createObjectURL(new Blob([JSON.stringify(rows, null, 2)], { type: 'application/json;charset=utf-8' }))
    link.download = '盘点差异-本机样本-第' + page.value + '页.json'
    try {
      link.click()
    } finally {
      setTimeout(() => URL.revokeObjectURL(link.href), 1000)
    }
  } catch (error) {
    if (ticket.current()) issue(error instanceof OperationError ? error : new OperationError('任务清册有变化。请重新加载后核对并导出。', true))
  } finally {
    if (ticket.current()) busy.value = false
  }
}
async function load() {
  if (!currentLogin()) return
  if (!scope.value) return
  const ticket = session.next()
  result.value = undefined
  failure.value = ''
  busy.value = true
  try {
    const data = await unwrap(api.page(pageInput(ticket.expectedOrgId), options))
    if (ticket.current()) result.value = data
  } catch (error) {
    if (ticket.current()) issue(error)
  } finally {
    if (ticket.current()) busy.value = false
  }
}
function go(index: number) {
  if (drawer.value) return
  page.value = index
  load()
}
function search() {
  go(1)
}
function filter(key: string) {
  status.value = status.value === key ? '' : key
  search()
}
function resetSearch() {
  status.value = ''
  keyword.value = ''
  search()
}
function create() {
  if (!currentLogin()) return
  if (busy.value || !scope.value?.actions?.includes('create')) return
  creating.value = true
  drawer.value = true
}
function close() {
  if (!scope.value) return
  detail.value = undefined
  creating.value = false
  retry.value = undefined
  writeKey = requestKey()
  load()
}
async function open(id: string, compare = false) {
  if (!currentLogin()) return
  if (!id || !scope.value) return
  const ticket = session.next()
  failure.value = ''
  detail.value = undefined
  creating.value = false
  drawer.value = true
  busy.value = true
  showCheck.value = compare
  try {
    const data = await unwrap(api.detail({ id, expectedOrgId: ticket.expectedOrgId }, options))
    if (!ticket.current()) return
    if (data.task?.id !== id || !data.task?.version) return discard('原单不可用，请重新加载。')
    detail.value = data
  } catch (error) {
    if (ticket.current()) issue(error)
  } finally {
    if (ticket.current()) busy.value = false
  }
}

type WriteOptions = { headers: { 'Idempotency-Key': string }; showErrorMessage: boolean }
type Send = (options: WriteOptions) => Promise<{ success?: boolean; data?: Receipt | null; msg?: string | null; code?: string | null }>
async function write(action: string, payload: unknown, send: Send) {
  if (!currentLogin()) return
  if (busy.value || !scope.value || !drawer.value) return
  const ticket = session.next()
  const config = { ...options, headers: { 'Idempotency-Key': writeKey(action, payload) } }
  busy.value = true
  failure.value = ''
  retry.value = undefined
  try {
    const receipt = await unwrap(send(config))
    if (!ticket.current()) return
    if (!receipt.id) return discard('未取得有效回执，请重新查询。')
    result.value = undefined
    if (action === 'create') {
      status.value = ''
      keyword.value = ''
      page.value = 1
    }
    ElMessage.success(action === 'precheck' ? '已取得预检记录，请核对交接条件' : '已保存 · ' + label(statuses, receipt.status))
    await open(receipt.id, action === 'precheck')
  } catch (error) {
    if (ticket.current()) issue(error, () => ticket.current() && write(action, payload, send))
  } finally {
    if (ticket.current()) busy.value = false
  }
}
function savePlan(plan: Plan) {
  const body = { expectedOrgId: scope.value?.orgId, plan }
  write('create', body, (config) => api.create(body, config))
}
function original() {
  return { expectedOrgId: scope.value?.orgId, id: detail.value?.task?.id, version: detail.value?.task?.version }
}
function saveReport(input: ReportInput) {
  const body = { ...input, ...original() }
  write('report', body, (config) => api.report(body, config))
}
function saveReview(input: ReviewInput) {
  const body = { ...input, ...original() }
  write('review', body, (config) => api.review(body, config))
}
function saveCheck() {
  const body = original()
  write('precheck', body, (config) => api.precheck(body, config))
}

function sessionChanged() {
  discard('登录状态已变化，请重新加载。')
}
function enter() {
  if (selectionOnly) return
  if (active) return
  active = true
  reload()
}
function leave() {
  active = false
  discard()
}
onMounted(enter)
onActivated(enter)
onDeactivated(leave)
onBeforeUnmount(leave)
</script>
<style scoped>
.fault {
  position: sticky;
  top: 0;
  z-index: 3;
}
.stocktake {
  display: flex;
  flex-direction: column;
  gap: 18px;
  padding: 22px;
  overflow: auto;
}
header,
h2,
.search,
.retry {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 12px;
}
header {
  justify-content: space-between;
}
h2 {
  font-size: 20px;
  color: var(--el-text-color-primary);
}
header p,
small {
  display: block;
  font-size: 13px;
  color: var(--el-text-color-secondary);
  margin-top: 4px;
}
.metrics {
  display: grid;
  grid-template-columns: repeat(6, minmax(82px, 1fr));
  gap: 10px;
}
.metrics button {
  border-radius: 6px;
  text-align: left;
  cursor: pointer;
  padding: 12px 16px;
  background: var(--el-fill-color-light);
  color: var(--el-text-color-regular);
  border: 1px solid transparent;
}
.metrics button:hover,
.metrics .selected {
  color: var(--el-color-primary);
  border-color: var(--el-color-primary-light-5);
  background: var(--el-color-primary-light-9);
}
.metrics b {
  display: block;
  margin-top: 6px;
  font-size: 22px;
  font-variant-numeric: tabular-nums;
}
.search .el-input {
  width: 260px;
}
.search .el-select {
  width: 152px;
}
.search .el-button {
  margin: 0;
}
.el-table {
  min-height: 200px;
  flex: 1;
  font-variant-numeric: tabular-nums;
}
.el-pagination {
  justify-content: flex-end;
}
.warning {
  color: var(--el-color-warning-dark-2);
  font-weight: 600;
}
fieldset {
  border: 0;
  padding: 20px 24px;
  min-width: 0;
}
.retry,
.el-alert {
  margin-bottom: 12px;
}
@media (max-width: 840px) {
  .metrics {
    grid-template-columns: repeat(3, 1fr);
  }
  .stocktake {
    padding: 12px;
    gap: 10px;
  }
}
</style>
