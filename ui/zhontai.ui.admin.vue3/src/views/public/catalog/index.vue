<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view catalog">
      <header>
        <h2>商品与单位</h2>
        <span v-if="orgName" class="org"
          ><el-icon><OfficeBuilding /></el-icon>当前组织 · {{ orgName }}</span
        >
      </header>
      <div class="toolbar">
        <el-radio-group v-model="kind" :disabled="busy" aria-label="资料类型" @change="reset">
          <el-radio-button value="product">商品</el-radio-button>
          <el-radio-button value="unit">单位</el-radio-button>
        </el-radio-group>
        <form @submit.prevent="search">
          <el-input
            v-model="keyword"
            :disabled="busy"
            maxlength="60"
            clearable
            :placeholder="product ? '商品编码、名称或规格' : '单位编码或名称'"
            @clear="search"
          />
          <el-button native-type="submit" icon="ele-Search" :disabled="busy" :loading="loading">查询</el-button>
        </form>
        <el-button v-if="can('create') && canChoose" type="primary" icon="ele-Plus" :disabled="!ready" @click="open()">新增{{ label }}</el-button>
      </div>
      <el-alert v-if="failed" type="warning" :closable="false" :title="failure" show-icon />
      <el-alert v-if="togglePending" type="warning" :closable="false" title="启停结果尚未确认，请重新查询核对，或按原请求重试。" show-icon>
        <el-button class="retry-action" type="primary" :loading="saving" @click="retryToggle">重试原操作</el-button>
      </el-alert>
      <div class="grid">
        <el-table v-loading="loading || opening" :data="rows" height="100%" row-key="id" :empty-text="emptyText">
          <el-table-column prop="code" :label="label + '编码'" min-width="140" show-overflow-tooltip />
          <el-table-column prop="name" :label="label + '名称'" min-width="170" show-overflow-tooltip />
          <el-table-column v-if="product" prop="spec" label="规格" min-width="140" show-overflow-tooltip />
          <el-table-column v-if="product" prop="unitName" label="计量单位" min-width="110" show-overflow-tooltip />
          <el-table-column label="状态" width="100">
            <template #default="{ row }">
              <el-tag :type="row.enabled ? 'success' : 'info'" effect="light">{{ row.enabled ? '已启用' : '已停用' }}</el-tag>
            </template>
          </el-table-column>
          <el-table-column prop="revision" label="版本" width="80" />
          <el-table-column v-if="hasActions" label="操作" width="180" fixed="right">
            <template #default="{ row }">
              <el-button v-if="can('detail')" link type="primary" :disabled="!ready" @click="open(row, true)">详情</el-button>
              <el-button v-if="row.enabled && can('edit') && can('detail') && canChoose" link type="primary" :disabled="!ready" @click="open(row)"
                >编辑</el-button
              >
              <el-button
                v-if="can(row.enabled ? 'disable' : 'enable')"
                link
                :type="row.enabled ? 'danger' : 'primary'"
                :disabled="!ready"
                @click="toggle(row)"
              >
                {{ row.enabled ? '停用' : '启用' }}
              </el-button>
            </template>
          </el-table-column>
        </el-table>
      </div>
      <el-pagination
        :current-page="page"
        :disabled="!ready"
        :page-size="size"
        :total="total"
        :pager-count="5"
        layout="total, prev, pager, next"
        @current-change="changePage"
      />
    </div>
    <el-dialog
      :model-value="visible"
      :title="readOnly ? label + '详情' : (record ? '编辑' : '新增') + label"
      width="min(480px, 94vw)"
      :close-on-click-modal="false"
      :close-on-press-escape="!saving"
      :show-close="!saving"
      destroy-on-close
      @close="close"
    >
      <el-descriptions v-if="readOnly && record" border :column="1" label-width="110">
        <el-descriptions-item label="所属组织">{{ orgName }}</el-descriptions-item>
        <el-descriptions-item :label="label + '编码'">{{ record.code }}</el-descriptions-item>
        <el-descriptions-item :label="label + '名称'">{{ record.name }}</el-descriptions-item>
        <el-descriptions-item v-if="product" label="规格">{{ record.spec }}</el-descriptions-item>
        <el-descriptions-item v-if="product" label="计量单位">{{ record.unitName }}</el-descriptions-item>
        <el-descriptions-item label="状态">{{ record.enabled ? '已启用' : '已停用' }}</el-descriptions-item>
        <el-descriptions-item label="版本">{{ record.revision }}</el-descriptions-item>
      </el-descriptions>
      <el-form v-else-if="visible" label-position="top" :disabled="saving" @submit.prevent="save">
        <el-alert
          v-if="pending"
          type="warning"
          :closable="false"
          title="保存结果尚未确认。保持内容不变并再次保存可重试原请求，修改内容将作为新操作提交。"
        />
        <el-form-item :label="label + '编码'" required>
          <el-input v-model="draft.code" maxlength="32" placeholder="大写字母、数字、下划线或短横线" />
        </el-form-item>
        <el-form-item :label="label + '名称'" required>
          <el-input v-model="draft.name" maxlength="60" show-word-limit />
        </el-form-item>
        <template v-if="product">
          <el-form-item label="规格" required>
            <el-input v-model="draft.spec" maxlength="60" show-word-limit placeholder="填写完整规格，便于区分同名商品" />
          </el-form-item>
          <el-form-item label="计量单位" required>
            <el-select
              v-model="draft.unitId"
              filterable
              remote
              :remote-method="remoteUnits"
              :loading="unitLoading"
              placeholder="按单位编码或名称查找"
            >
              <template #empty>
                <p class="el-select-dropdown__empty">{{ unitFailed ? '单位读取失败，请重试' : '没有可选单位' }}</p>
              </template>
              <el-option v-if="selectedMissing" :value="record!.unitId!" :label="record!.unitName || '原单位'" disabled />
              <el-option v-for="unit in units" :key="unit.id" :value="unit.id" :label="unit.name + ' · ' + unit.code" />
              <template v-if="unitTotal > unitSize" #footer>
                <el-pagination
                  size="small"
                  :current-page="unitPage"
                  :total="unitTotal"
                  :page-size="unitSize"
                  layout="prev, pager, next"
                  @current-change="loadUnits"
                />
              </template>
            </el-select>
          </el-form-item>
        </template>
      </el-form>
      <template #footer>
        <el-button :disabled="saving" @click="close">{{ readOnly ? '关闭' : '取消' }}</el-button>
        <el-button v-if="!readOnly" :loading="saving" type="primary" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </section>
</template>

<script setup lang="ts" name="public/catalog">
import { computed, h, onActivated, onBeforeUnmount, onDeactivated, onMounted, ref, shallowRef, watch } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { OfficeBuilding } from '@element-plus/icons-vue'
import { CatalogApi } from '/@/api/admin/Catalog'
import { useUserInfo } from '/@/stores/userInfo'
import { loginScope, onLoginChange } from '/@/utils/loginScope'
import { auth } from '/@/utils/authFunction'

type Row = NonNullable<Awaited<ReturnType<CatalogApi['detail']>>['data']>
type Draft = Required<Parameters<CatalogApi['create']>[0]>
type Target = Parameters<CatalogApi['disable']>[0]
type Command =
  | { action: 'create'; query: Parameters<CatalogApi['create']>[1]; body: Draft }
  | { action: 'edit'; query: Target; body: Draft }
  | { action: 'enable' | 'disable'; query: Target }
type Submission = { command: Command; key: string }
const api = new CatalogApi()
const session = useUserInfo()
const kind = ref<'product' | 'unit'>('product')
const product = computed(() => kind.value === 'product')
const label = computed(() => (product.value ? '商品' : '单位'))
const can = (action: string) => auth('api:admin:catalog:' + action)
const hasActions = computed(() => ['detail', 'enable', 'disable'].some(can))
const canChoose = computed(() => !product.value || can('options'))
const orgId = ref('')
const orgName = ref('')
const keyword = ref('')
const rows = ref<Row[]>([])
const size = 10
const page = ref(1)
const total = ref(0)
const loading = ref(false)
const failure = ref('')
const failed = computed(() => !!failure.value)
const opening = ref(false)
const saving = ref(false)
const pending = shallowRef<Submission>()
const togglePending = computed(() => pending.value?.command.action === 'enable' || pending.value?.command.action === 'disable')
const busy = computed(() => saving.value || opening.value)
const ready = computed(() => !busy.value && !loading.value && !failed.value && !togglePending.value && !!orgId.value && !!orgName.value)
const emptyText = computed(() => (failed.value ? '暂时无法查看资料' : keyword.value.trim() ? '没有匹配的' + label.value : '暂无' + label.value))

let active = true
const owner = loginScope()
function currentPage() {
  if (!active) return false
  if (owner && owner === loginScope()) return true
  invalidate(signedOut)
  return false
}
const unsubscribe = onLoginChange(currentPage)
let querySequence = 0
let closeConfirmation: (() => void) | undefined
const changedOrg = '当前组织已变更，原组织资料已清空，请重新查询。'
const signedOut = '登录已失效，请重新登录。'

function denied(error: unknown) {
  const result = error as { code?: string; response?: { status: number; data?: { code?: string } } }
  const code = result?.response?.data?.code ?? result?.code
  if (result?.response?.status === 401 || code === 'P0.Unauthorized') return 'session'
  if (code === 'Pub.Scope') return 'scope'
  if (result?.response?.status === 403 || code === 'P0.Forbidden') return 'permission'
}

// 一次列表查询对应一个页面版本。详情、候选、写入和确认框只能更新同一版本的页面。
function clearPage() {
  ++querySequence
  closeConfirmation?.()
  closeConfirmation = undefined
  close()
  loading.value = opening.value = saving.value = false
  orgName.value = ''
  rows.value = []
  return querySequence
}
function invalidate(reason = '资料加载失败，请检查当前组织及访问权限后重新查询。') {
  clearPage()
  orgId.value = ''
  keyword.value = ''
  total.value = 0
  page.value = 1
  failure.value = reason
}

async function goTo(next: number) {
  if (!currentPage()) return
  const sequence = clearPage()
  const query = { kind: kind.value, page: next, size, keyword: keyword.value.trim() }
  loading.value = true
  failure.value = ''
  try {
    const scope = await api.scope()
    if (!currentPage() || sequence !== querySequence) return
    if (!scope.success || typeof scope.data?.orgId !== 'string' || !scope.data.orgId || !scope.data.orgName) return
    if (orgId.value && orgId.value !== scope.data.orgId) return invalidate(changedOrg)
    orgId.value = scope.data.orgId
    const result = await api.page({ ...query, expectedOrgId: orgId.value })
    if (!currentPage() || !result.success || !result.data || sequence !== querySequence) return
    orgName.value = scope.data.orgName
    rows.value = result.data.items
    total.value = Number(result.data.total)
    page.value = next
  } catch {
    // 统一请求层处理登录失效及网络提示，页面清空上次范围的数据。
  } finally {
    if (sequence === querySequence) {
      loading.value = false
      if (!orgName.value) invalidate()
    }
  }
}
function changePage(next: number) {
  if (ready.value && next !== page.value) return goTo(next)
}
function search() {
  return goTo(1)
}
function reset() {
  keyword.value = ''
  return search()
}

const visible = ref(false)
const readOnly = ref(false)
const record = ref<Row>()
const blank = (): Draft => ({ code: '', name: '', spec: '', unitId: null })
const draft = ref<Draft>(blank())
const units = ref<Row[]>([])
const unitSize = 20
const unitPage = ref(1)
const unitTotal = ref(0)
const unitLoading = ref(false)
const unitFailed = ref(false)
const selectedMissing = computed(() => record.value?.unitId && !units.value.some((unit) => unit.id === record.value?.unitId))
let unitKeyword = ''
let unitSequence = 0
async function loadUnits(next: number) {
  if (!currentPage() || !visible.value || readOnly.value || !product.value || !orgId.value || saving.value) return
  const current = querySequence
  const sequence = ++unitSequence
  unitLoading.value = true
  unitFailed.value = false
  units.value = []
  try {
    const result = await api.options({ expectedOrgId: orgId.value, kind: 'unit', page: next, size: unitSize, keyword: unitKeyword })
    if (currentPage() && current === querySequence && denied(result)) return invalidate()
    if (sequence !== unitSequence) return
    if (!result.success || !result.data) {
      unitFailed.value = true
      return
    }
    units.value = result.data.items
    unitPage.value = next
    unitTotal.value = Number(result.data.total)
  } catch (error) {
    if (currentPage() && current === querySequence && denied(error)) return invalidate()
    if (sequence === unitSequence) unitFailed.value = true
  } finally {
    if (sequence === unitSequence) unitLoading.value = false
  }
}
function findUnits(value: string) {
  if (!visible.value) return
  unitKeyword = value.trim()
  return loadUnits(1)
}
// 下拉框销毁后仍可能收到防抖回调，不允许把旧搜索词带入新的表单。
const remoteUnits = computed(() => {
  const form = draft.value
  return (value: string) => {
    if (form === draft.value) return findUnits(value)
  }
})
function close() {
  ++unitSequence
  visible.value = false
  readOnly.value = false
  record.value = undefined
  draft.value = blank()
  pending.value = undefined
  unitKeyword = ''
  unitPage.value = 1
  unitLoading.value = unitFailed.value = false
  units.value = []
  unitTotal.value = 0
}
async function open(row?: Row, detail = false) {
  if (!currentPage() || !ready.value) return
  const current = querySequence
  close()
  opening.value = true
  try {
    let data: Row | undefined
    if (row) {
      const response = await api.detail({ expectedOrgId: orgId.value, kind: kind.value, id: row.id })
      if (!currentPage() || current !== querySequence) return
      if (denied(response)) return invalidate()
      if (!response.success || !response.data) return await goTo(page.value)
      data = response.data
    }
    record.value = data
    draft.value = data ? { code: data.code, name: data.name, spec: data.spec, unitId: data.unitId } : blank()
    readOnly.value = detail
    visible.value = true
  } catch (error) {
    if (!currentPage() || current !== querySequence) return
    if (denied(error)) return invalidate()
    await goTo(page.value)
  } finally {
    if (current === querySequence) opening.value = false
  }
}

function dispatch({ command, key }: Submission) {
  const params = { headers: { 'Idempotency-Key': key } }
  switch (command.action) {
    case 'create':
      return api.create(command.body, command.query, params)
    case 'edit':
      return api.edit(command.body, command.query, params)
    default:
      return api[command.action](command.query, params)
  }
}

// 拒绝后仅复查组织以便提示，不自动读取新组织的档案或重发旧命令。
async function rejectWrite(reason: NonNullable<ReturnType<typeof denied>>) {
  const previousOrg = orgId.value
  invalidate(reason === 'session' ? signedOut : undefined)
  if (reason !== 'scope') return
  const current = querySequence
  try {
    const scope = await api.scope({ showErrorMessage: false })
    if (currentPage() && current === querySequence && scope.success && scope.data?.orgId && scope.data.orgId !== previousOrg)
      failure.value = changedOrg
  } catch {
    // 保持清空状态，等待用户重新查询。
  }
}

async function submit(request: Submission) {
  const { command } = request
  if (!currentPage() || saving.value || !orgId.value || command.query.expectedOrgId !== orgId.value) return
  const current = querySequence
  saving.value = true
  try {
    const result = await dispatch(request)
    if (!currentPage() || current !== querySequence) return
    const refusal = denied(result)
    if (refusal) return await rejectWrite(refusal)
    pending.value = undefined
    const toggling = command.action === 'enable' || command.action === 'disable'
    if (!result.success) {
      if (toggling || result.code === 'Pub.Stale' || result.code === 'Pub.Missing') await goTo(page.value)
      return
    }
    ElMessage.success(command.action === 'enable' ? '启用成功' : command.action === 'disable' ? '停用成功' : '保存成功')
    if (command.action === 'create') await reset()
    else await goTo(page.value)
  } catch (error) {
    if (!currentPage() || current !== querySequence) return
    const refusal = denied(error)
    if (refusal) return await rejectWrite(refusal)
    // 网络中断或服务端结果未知，保留含组织、操作、版本和正文的原始请求，仅允许手动重试。
    pending.value = request
  } finally {
    if (current === querySequence) saving.value = false
  }
}

async function save() {
  if (!currentPage() || !ready.value || readOnly.value || !visible.value) return
  const body = {
    code: draft.value.code.trim(),
    name: draft.value.name.trim(),
    spec: product.value ? draft.value.spec.trim() : '',
    unitId: product.value ? draft.value.unitId : null,
  }
  if (!/^[A-Z0-9_-]{1,32}$/.test(body.code)) return ElMessage.warning('编码请使用大写字母、数字、下划线或短横线')
  if (!body.name) return ElMessage.warning('请填写' + label.value + '名称')
  if (product.value && (!body.spec || !body.unitId)) return ElMessage.warning('请填写规格并选择计量单位')
  const target = record.value
  const query = { expectedOrgId: orgId.value, kind: kind.value }
  const command: Command = target
    ? { action: 'edit', query: { ...query, id: target.id, revision: target.revision }, body }
    : { action: 'create', query, body }
  const original = pending.value
  const unchanged = original && JSON.stringify(original.command) === JSON.stringify(command)
  await submit(unchanged ? original : { command, key: crypto.randomUUID() })
}

async function toggle(row: Row) {
  if (!currentPage() || !ready.value) return
  const current = querySequence
  const action = row.enabled ? '停用' : '启用'
  const command: Command = {
    action: row.enabled ? 'disable' : 'enable',
    query: { expectedOrgId: orgId.value, kind: kind.value, id: row.id, revision: row.revision },
  }
  opening.value = true
  const confirmed = await ElMessageBox.confirm(
    ({ close }) => {
      if (current === querySequence) closeConfirmation = close
      return h('span', '确认' + action + label.value + '「' + row.name + '」(' + row.code + ')？')
    },
    '确认' + action,
    { confirmButtonText: '确认' + action, cancelButtonText: '取消', type: 'warning' }
  ).catch(() => false)
  if (!currentPage() || current !== querySequence) return
  closeConfirmation = undefined
  opening.value = false
  if (confirmed) await submit({ command, key: crypto.randomUUID() })
}
async function retryToggle() {
  if (togglePending.value && pending.value) await submit(pending.value)
}

function leave() {
  active = false
  invalidate('')
}
// 登录刷新失败时公共请求层可能在返回网络异常前清除会话。正常续期不影响当前操作。
watch(
  () => session.userInfos.token,
  (loggedIn) => {
    if (active && (!loggedIn || owner !== loginScope())) invalidate(signedOut)
  },
  { flush: 'sync' }
)
onMounted(search)
onDeactivated(leave)
onBeforeUnmount(() => {
  unsubscribe()
  leave()
})
onActivated(() => {
  if (active) return
  active = true
  return search()
})
</script>

<style scoped>
.catalog {
  display: flex;
  flex-direction: column;
  gap: 18px;
  padding: 22px;
  color: var(--el-text-color-primary);
}
header,
.toolbar,
form,
.org {
  display: flex;
  align-items: center;
  gap: 12px;
}
header,
.toolbar {
  flex-wrap: wrap;
}
header {
  padding-bottom: 16px;
  border-bottom: 1px solid var(--el-border-color-lighter);
}
h2 {
  font-size: 18px;
  font-weight: 600;
}
.org {
  gap: 6px;
  color: var(--el-text-color-regular);
  font-size: 13px;
}
form {
  width: min(380px, 100%);
  margin-right: auto;
}
.grid {
  flex: 1;
  min-height: 0;
}
.catalog > .el-pagination {
  align-self: flex-end;
}
@media (max-width: 740px) {
  .catalog {
    padding: 12px;
    gap: 12px;
    overflow: auto;
  }
  form {
    order: 1;
    width: 100%;
  }
  .toolbar {
    justify-content: space-between;
  }
  .grid {
    min-height: 210px;
  }
}
</style>
