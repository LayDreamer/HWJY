<template>
  <section class="batch-review" aria-label="采集批次治理" v-loading="busy">
    <header>
      <div><small>数据治理 / 采集与采用</small><h2>{{ batch.source }} · 批次 {{ batch.batch }}</h2></div>
      <el-button :disabled="busy" @click="refresh()">刷新</el-button>
    </header>
    <p>实例 {{ batch.instance }} · 企业 {{ batch.company }} · 消费者 {{ batch.consumer }}</p>
    <el-alert v-if="error" type="error" :title="error" :closable="false" />
    <template v-if="status">
      <div class="stats">
        <div><small>发布总数</small><strong>{{ status.version.total }}</strong></div>
        <div><small>已治理</small><strong>{{ status.governed }}</strong></div>
        <div><small>已回执（含待处理）</small><strong>{{ status.acknowledged }}</strong></div>
      </div>
      <p>治理版本 {{ status.version.revision }} · 发布摘要 <code>{{ status.version.digest }}</code></p>
      <el-progress :percentage="status.complete ? 100 : Math.floor(100 * status.governed / Math.max(status.version.total, 1))" />
      <el-alert v-if="!status.complete" title="批次尚未完成，结果暂不可见" type="warning" :closable="false" />
      <el-button v-if="!status.complete && canRun" type="primary" :disabled="busy" @click="advance">续办下一页</el-button>
      <template v-if="status.complete">
        <el-table :data="rows" row-key="sequence" empty-text="本批次没有记录">
          <el-table-column prop="sequence" label="序号" width="85" />
          <el-table-column prop="object" label="来源对象" min-width="130" />
          <el-table-column prop="fact.sourceKey" label="原始键" show-overflow-tooltip />
          <el-table-column prop="fact.code" label="商品原码" show-overflow-tooltip />
          <el-table-column prop="fact.standard" label="标准对象" />
          <el-table-column prop="fact.mapping" label="映射版本" />
          <el-table-column label="标准数量" min-width="110"><template #default="{ row }">{{ row.fact.quantity ?? '—' }} {{ row.fact.unit }}</template></el-table-column>
          <el-table-column prop="fact.unitVersion" label="换算版本" />
          <el-table-column label="采用结果"><template #default="{ row }">{{ labels[row.decision] || '待回执' }}</template></el-table-column>
          <el-table-column label="处理原因" min-width="165"><template #default="{ row }">{{ row.reason || row.fact.reason || '—' }}</template></el-table-column>
          <el-table-column label="核对"><template #default="{ row }">
            <el-button link type="primary" @click="emit('inspect', status!.version, row.sequence)">查证据</el-button>
          </template></el-table-column>
        </el-table>
        <footer>
          <el-button :disabled="offset === 0 || busy" @click="refresh(offset - size)">上一页</el-button>
          <span>{{ rows.length ? offset + 1 : 0 }} – {{ offset + rows.length }} / {{ status.version.total }}</span>
          <el-button :disabled="offset + rows.length >= status.version.total || busy" @click="refresh(offset + size)">下一页</el-button>
        </footer>
      </template>
    </template>
  </section>
</template>
<script setup lang="ts">
import { ref, watch } from 'vue'
type Key = { source: string; instance: string; company: number; batch: string; consumer: string; projected?: boolean }
type Version = { key: Key; revision: string; digest: string; total: number }
type Status = { version: Version; complete: boolean; governed: number; acknowledged: number }
type Line = { sequence: number; object: string; fact: { sourceKey: string; mapping?: string; standard?: string; reason?: string } }
type Result = { sequence: number; decision: string; reason?: string }
const props = defineProps<{
  batch: Key
  sessionVersion: string
  canRun: boolean
  api: {
    status: (key: Key) => Promise<Status>
    step: (key: Key) => Promise<Status>
    read: (v: Version, after: number, size: number) => Promise<{ items: Line[] }>
    results: (v: Version, after: number, size: number) => Promise<Result[]>
  }
}>()
const emit = defineEmits<{ inspect: [version: Version, sequence: number] }>()
const labels: Record<string, string> = { Adopted: '已采用', Rejected: '拒绝', Pending: '待处理' }
const size = 50
const offset = ref(0)
const status = ref<Status>()
const rows = ref<(Line & Partial<Result>)[]>([])
const busy = ref(false)
const error = ref('')
let serial = 0
async function refresh(after = 0, step = false) {
  const request = ++serial
  const old = status.value?.version
  status.value = undefined
  rows.value = []
  busy.value = true
  error.value = ''
  try {
    const current = await (step ? props.api.step(props.batch) : props.api.status(props.batch))
    if (serial !== request) return
    const v = current.version
    if (v.digest !== old?.digest || v.revision !== old?.revision) after = 0
    if (current.complete) {
      const [page, decisions] = await Promise.all([props.api.read(v, after, size), props.api.results(v, after, size)])
      if (serial !== request) return
      const bySequence = new Map(decisions.map(d => [d.sequence, d]))
      if (page.items.length !== Math.min(size, v.total - after) || page.items.some((item, i) => item.sequence !== after + i + 1) ||
        decisions.length !== bySequence.size || decisions.some((d, i) => d.sequence !== after + i + 1 || d.sequence > after + page.items.length))
        throw Error('分页或回执异常')
      rows.value = page.items.map(line => ({ ...line, ...bySequence.get(line.sequence) }))
    }
    status.value = current
    offset.value = after
  } catch {
    if (serial === request) error.value = '读取失败或授权已变化，请核对范围后刷新。'
  } finally {
    if (serial === request) busy.value = false
  }
}
function advance() { if (props.canRun && !busy.value) void refresh(0, true) }
watch(() => [props.batch, props.sessionVersion], () => refresh(), { deep: true, immediate: true })
</script>
<style scoped>
.batch-review { padding: 24px; background: var(--el-bg-color); color: var(--el-text-color-primary); }
header, footer, .stats { display: flex; align-items: center; gap: 16px; justify-content: space-between; flex-wrap: wrap; }
h2 { margin: 6px 0; }
.stats > div { background: var(--el-fill-color-light); padding: 16px; border-radius: 8px; flex: 1; min-width: 140px; }
strong { display: block; font-size: 26px; margin-top: 8px; font-variant-numeric: tabular-nums; }
small, p { color: var(--el-text-color-secondary); overflow-wrap: anywhere; }
.el-progress, .el-alert, footer { margin: 18px 0; }
</style>
