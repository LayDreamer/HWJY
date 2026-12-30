<template>
  <form class="ct-filter" autocomplete="off" @submit.prevent="resolve">
    <label class="raw-field">
      扫描或输入原码
      <el-input
        v-model="raw"
        data-testid="ct-raw"
        type="password"
        autocomplete="off"
        placeholder="保留大小写、前导零和原字符"
        maxlength="256"
        clearable
        prefix-icon="ele-FullScreen"
        :disabled="busy"
      />
    </label>
    <label
      >业务发生时间（北京时间）
      <el-date-picker
        v-model="occurred"
        data-testid="ct-at"
        type="datetime"
        format="YYYY-MM-DD HH:mm:ss"
        value-format="YYYY-MM-DDTHH:mm:ss"
        :clearable="false"
        :disabled="busy"
      />
    </label>
    <el-button
      type="primary"
      native-type="submit"
      icon="ele-Search"
      data-testid="ct-resolve"
      :loading="query.state.busy"
      :disabled="busy || !raw || !occurred"
      >识码查询</el-button
    >
    <el-button :disabled="busy" @click="reset">重置</el-button>
  </form>
  <el-alert v-if="query.state.error" type="error" show-icon :closable="false" :title="query.state.error" />
  <section v-loading="query.state.busy" class="ct-content">
    <div v-if="!result && !query.state.error && !query.state.busy" class="lookup-empty">
      <el-icon :size="37"><ele-FullScreen /></el-icon>
      <h3>输入原码，核对实物和包装变更</h3>
      <p>同时检索 ETS 与南大历史码。查询后自动清空输入，结果仅显示内部标识。</p>
      <p>识别结果不代表参与、中奖、售出、出库或核销资格。</p>
    </div>
    <template v-if="result">
      <div class="identification" :class="{ blocked: result.status !== 'Identified' }">
        <div class="ct-bar">
          <div class="ct-row">
            <el-tag size="large" :type="result.status === 'Identified' ? 'success' : 'warning'">{{ label(result.status) }}</el-tag>
            <h3>{{ result.productName || result.codeType || '待确认归属' }}</h3>
            <span>{{ result.reason }}</span>
          </div>
          <el-button v-if="linkedCase && can(scope, 'Detail')" type="primary" plain @click="sheet?.show(linkedCase)">查看关联工单</el-button>
          <el-button
            v-else-if="result.probeId && can(scope, 'open') && can(scope, 'Detail')"
            type="primary"
            data-testid="ct-open"
            icon="ele-Tickets"
            :loading="opening.state.busy"
            @click="start"
            >发起核查</el-button
          >
        </div>
        <p class="ct-muted">查询快照仅供追溯。身份识别不授予参与、中奖、出库或核销资格。</p>
        <p v-if="changed" class="ct-muted">核查单已更新。请重新输入原码，获取最新映射和限制。</p>
        <el-alert v-if="opening.state.error" :title="opening.state.error" type="error" :closable="false" />
        <dl v-if="result.codeId" class="ct-fields">
          <div>
            <dt>{{ result.codeType }} · 码标识</dt>
            <dd>{{ result.codeId }}</dd>
          </div>
          <div>
            <dt>实物标识</dt>
            <dd>{{ result.physicalItemId || '待核' }}</dd>
          </div>
          <div>
            <dt>商品标识 / 原商品编码</dt>
            <dd>{{ result.productId || '未映射' }} / {{ result.productCode || '—' }}</dd>
          </div>
          <div>
            <dt>批次</dt>
            <dd>{{ result.batchId || '—' }}</dd>
          </div>
          <div>
            <dt>来源实例 / 码域</dt>
            <dd>{{ result.sourceInstance }} / {{ result.domain }}</dd>
          </div>
          <div>
            <dt>来源凭据</dt>
            <dd>
              <el-button v-if="result.evidenceRef" link type="primary" @click="locate(result.evidenceRef)">{{ result.evidenceRef }}</el-button>
              <span v-else>待补证</span>
            </dd>
          </div>
        </dl>
        <div v-if="result.activityRef" class="ct-row historic">
          <span>历史活动</span><el-button type="primary" link @click="locate(result.activityRef)">{{ result.activityRef }}</el-button>
          <span>{{ result.activityStatus }}</span
          ><span class="ct-muted">仅回查原凭据</span>
        </div>
      </div>
      <template v-if="result.codeId">
        <div class="graphs">
          <TreePanel title="业务发生时" :graph="result.historical" :hit="result.codeId" :selected="selected" @select="pick" />
          <TreePanel title="当前包装" :graph="result.current" :hit="result.codeId" :selected="selected" current @select="pick" />
        </div>
        <div class="ct-bar relations">
          <div class="ct-row">
            <h3>关系明细</h3>
            <el-tag v-if="node" closable @close="selected = ''">{{ selected }} · 实物 {{ node.physicalItemId || '待核' }}</el-tag>
            <el-button v-if="node?.evidenceRef" link type="primary" @click="locate(node.evidenceRef)">节点凭据</el-button>
            <span v-if="!selected" class="ct-muted">选择图中节点可筛选关联明细</span>
          </div>
          <div class="ct-row">
            <el-select v-model="period" style="width: 120px" aria-label="关系时点" placeholder="全部时点" :empty-values="[null, undefined]">
              <el-option label="全部时点" value="" /><el-option label="发生时" value="发生时" /><el-option label="当前" value="当前" />
            </el-select>
            <el-select v-model="status" style="width: 120px" aria-label="关系状态" placeholder="全部状态" :empty-values="[null, undefined]">
              <el-option label="全部状态" value="" />
              <el-option v-for="key in ['Active', 'Removed', 'Revoked', 'Future']" :key="key" :label="label(key)" :value="key" />
            </el-select>
          </div>
        </div>
        <el-table :data="edges" empty-text="当前节点与筛选条件下暂无关系明细" max-height="380" size="small">
          <el-table-column label="时点 / 版本" min-width="145"
            ><template #default="{ row }">{{ row.period }} · {{ row.version }}</template></el-table-column
          >
          <el-table-column label="上游" prop="parentCodeId" min-width="100" />
          <el-table-column label="关系" prop="relationType" min-width="96" />
          <el-table-column label="下游" prop="childCodeId" min-width="100" />
          <el-table-column label="状态" width="86"
            ><template #default="{ row }">
              <el-tag size="small" :type="row.status === 'Active' ? 'success' : 'info'">{{ label(row.status) }}</el-tag>
            </template></el-table-column
          >
          <el-table-column label="生效至失效（北京时间，不含终点）" min-width="235"
            ><template #default="{ row }">
              {{ stamp(row.validFrom) }} 至 {{ row.validUntil ? stamp(row.validUntil) : '持续有效' }}
            </template></el-table-column
          >
          <el-table-column label="原凭据" min-width="128"
            ><template #default="{ row }">
              <el-button v-if="row.evidenceRef" link type="primary" @click="locate(row.evidenceRef, row)">{{ row.evidenceRef }}</el-button>
              <span v-else>待补证</span>
            </template></el-table-column
          >
        </el-table>
      </template>
    </template>
  </section>
  <el-drawer v-model="evidenceVisible" title="证据定位" size="min(475px,96vw)" destroy-on-close append-to-body>
    <div v-if="result" class="ct-sheet">
      <el-descriptions :column="1" border>
        <el-descriptions-item label="受限引用">{{ evidence }}</el-descriptions-item>
        <el-descriptions-item label="来源实例">{{ result.sourceInstance }}</el-descriptions-item>
        <el-descriptions-item label="识别原行键">{{ result.sourceKey }}</el-descriptions-item>
        <el-descriptions-item label="来源版本">{{ result.sourceVersion }}</el-descriptions-item>
        <el-descriptions-item label="观察时间">{{ stamp(result.observedAt) }}</el-descriptions-item>
        <el-descriptions-item label="业务时间">{{ stamp(result.occurredAt) }}</el-descriptions-item>
        <el-descriptions-item label="商品映射版本">{{ result.mappingVersion || '未映射' }}</el-descriptions-item>
        <el-descriptions-item v-if="evidenceEdge" label="包装变更">
          {{ evidenceEdge.parentCodeId }} → {{ evidenceEdge.childCodeId }} · {{ label(evidenceEdge.status) }} · {{ evidenceEdge.version }}
        </el-descriptions-item>
        <el-descriptions-item v-if="result.activityRef" label="历史活动">{{ result.activityRef }} · {{ result.activityStatus }}</el-descriptions-item>
      </el-descriptions>
      <p class="ct-muted">以上为获准的样本定位信息，时间均为北京时间。旧系统原文与交易凭据未开放。</p>
    </div>
  </el-drawer>
  <CaseSheet ref="sheet" :scope="scope" @expire="$emit('expire')" @changed="changed = true" />
</template>
<script setup lang="ts">
import { computed, ref, onDeactivated, watch } from 'vue'
import type { TraceScope, TraceNode, TraceResult, TraceEdge, TraceGraph, CaseDetail, CaseCommand } from '/@/api/codeTrace/data-contracts'
import { traceApi } from '/@/api/codeTrace/client'
import { useRequest, commandKey } from '../shared/requests'
import { can, label, stamp, linked } from '../shared/display'
import TreePanel from './TreePanel.vue'
import CaseSheet from '../cases/CaseSheet.vue'
const props = defineProps<{ scope: TraceScope }>()
const emit = defineEmits<{ expire: [] }>()
const startTime = '2025-06-01T12:00:00'
const raw = ref('')
const changed = ref(false)
const occurred = ref(startTime)
const query = useRequest<TraceResult>(() => emit('expire'))
const opening = useRequest<CaseDetail>(() => emit('expire'))
const result = computed(() => query.state.data)
const busy = computed(() => query.state.busy || opening.state.busy)
const linkedCase = computed(() => opening.state.data?.row?.caseId)
const key = commandKey()
const sheet = ref<InstanceType<typeof CaseSheet>>()
const selected = ref('')
const period = ref('')
const status = ref('')
const evidence = ref('')
const evidenceVisible = ref(false)
type LocatedEdge = TraceEdge & { version?: string | null; period: string }
const evidenceEdge = ref<LocatedEdge>()
const node = computed(() =>
  [...(result.value?.historical?.nodes ?? []), ...(result.value?.current?.nodes ?? [])].find((n) => n.codeId === selected.value)
)
function pick(target: TraceNode) {
  selected.value = selected.value === target.codeId ? '' : target.codeId || ''
  period.value = status.value = ''
}
function locate(reference: string, edge?: LocatedEdge) {
  evidenceEdge.value = edge
  evidence.value = reference
  evidenceVisible.value = true
}
function at(graph: TraceGraph | undefined, name: string): LocatedEdge[] {
  return linked(graph, selected.value).map((edge) => ({ ...edge, period: name, version: graph?.relationVersion }))
}
const edges = computed(() =>
  [...at(result.value?.historical, '发生时'), ...at(result.value?.current, '当前')].filter(
    (edge) => (!period.value || edge.period === period.value) && (!status.value || edge.status === status.value)
  )
)

function clearResponse() {
  changed.value = false
  opening.clear()
  query.clear()
  evidenceVisible.value = false
  evidenceEdge.value = undefined
  evidence.value = selected.value = period.value = status.value = ''
}
function reset() {
  raw.value = ''
  occurred.value = startTime
  clearResponse()
}
function resolve() {
  if (busy.value || !raw.value || !occurred.value) return
  clearResponse()
  const input = { expectedOrgId: props.scope.orgId!, rawCode: raw.value, occurredAt: occurred.value + '+08:00' }
  raw.value = ''
  query.load(() => traceApi.resolve(input))
}
async function start() {
  if (busy.value || !result.value?.probeId || !can(props.scope, 'open') || !can(props.scope, 'Detail')) return
  const input: CaseCommand = { expectedOrgId: props.scope.orgId!, action: 'open', probeId: result.value.probeId }
  const created = await opening.load(() => traceApi.execute(input, key(input)))
  if (created?.row?.caseId) sheet.value?.show(created.row.caseId, created.receiptId)
}
// Do not allow a previous lookup to open a case after a new scan or a time change.
watch(occurred, clearResponse, { flush: 'sync' })
watch(
  raw,
  (value) => {
    if (value && result.value) clearResponse()
  },
  { flush: 'sync' }
)
onDeactivated(reset)
</script>
<style scoped lang="scss">
html.dark .ct-content {
  --ct-accent: #c7bcff;
  :deep(.el-button--primary.is-link) {
    --el-button-text-color: var(--ct-accent);
    --el-button-hover-link-text-color: #ebe6ff;
    color: var(--ct-accent);
    &:hover,
    &:focus-visible {
      color: #ebe6ff;
      text-decoration: underline;
    }
  }
  :deep(.el-tag--primary) {
    --el-tag-text-color: #ded8ff;
    --el-tag-bg-color: #342c57;
    --el-tag-border-color: #635391;
  }
  :deep(.ct-graph button[aria-pressed='true']) {
    color: #eeeaff;
    border-color: #9983ed;
    background: #302853;
  }
}
.raw-field {
  flex: 1 1 240px;
  max-width: 450px;
}
.ct-content {
  min-height: 200px;
}
.lookup-empty {
  text-align: center;
  padding: 68px 18px;
  background: var(--ct-wash);
  border-radius: 9px;
  color: var(--el-text-color-secondary);
  .el-icon {
    color: var(--ct-accent);
  }
  h3 {
    margin: 12px 0;
    color: var(--el-text-color-primary);
  }
  p {
    margin: 4px 0;
    font-size: 13px;
  }
}
.identification {
  margin-bottom: 16px;
  padding: 14px 18px;
  border: 1px solid var(--ct-line);
  border-left: 4px solid var(--el-color-success);
  border-radius: 6px;
  &.blocked {
    border-left-color: var(--el-color-warning);
  }
  p {
    margin: 5px 0 0;
  }
  dl {
    margin-top: 14px;
  }
  .historic {
    margin-top: 12px;
  }
}
.graphs {
  display: grid;
  grid-template-columns: repeat(2, minmax(0, 1fr));
  gap: 14px;
}
@media (max-width: 900px) {
  .graphs {
    grid-template-columns: 1fr;
  }
}
.relations {
  margin: 18px 0 12px;
}
</style>
