<template>
  <Panel
    title="采集任务管理"
    :busy="state.busy"
    :error="state.error"
    :total="state.data?.total"
    :page="page"
    :size="size"
    @flip="load"
    @search="load(1)"
  >
    <template #actions><SourceSwitch v-model="source" @update:model-value="load(1)" /></template>
    <template #filters>
      <el-button type="primary" icon="ele-Refresh" native-type="submit">刷新任务</el-button>
      <span class="g1-sub">南大 · 运行时间为 UTC，详情可查历史批次与发布组合</span>
    </template>
    <el-table :data="state.data?.items ?? []" height="100%" empty-text="该来源暂无采集任务" class="g1-num">
      <el-table-column label="任务 / 调度键" width="156" fixed>
        <template #default="{ row }"
          ><b>#{{ row.id }} · {{ row.table }}</b
          ><small class="g1-sub">{{ row.schedule }}</small></template
        >
      </el-table-column>
      <el-table-column label="来源实例" prop="instance" min-width="145" />
      <el-table-column label="状态" min-width="96">
        <template #default="{ row }"
          ><el-tag :type="row.state === 'Published' ? 'success' : row.failure ? 'danger' : 'warning'">{{ status(row.state) }}</el-tag
          ><small class="g1-sub">第 {{ row.attempt }} 次</small></template
        >
      </el-table-column>
      <el-table-column label="读取 / 暂存 / 发布" min-width="150">
        <template #default="{ row }"
          >{{ row.rows }} / {{ row.staged }} / {{ row.published }}<small class="g1-sub">{{ row.batches }} 批</small></template
        >
      </el-table-column>
      <el-table-column label="新增 / 变化 / 缺失" min-width="146">
        <template #default="{ row }">{{ row.added }} / {{ row.changed }} / {{ row.absent }}</template>
      </el-table-column>
      <el-table-column label="开始 / 结束时间" min-width="176">
        <template #default="{ row }"
          >{{ stamp(row.started) }}<small class="g1-sub">{{ stamp(row.ended) }}</small></template
        >
      </el-table-column>
      <el-table-column label="耗时（秒）" width="102"
        ><template #default="{ row }">{{ row.seconds?.toFixed(3) ?? '—' }}</template></el-table-column
      >
      <el-table-column label="治理" width="94"
        ><template #default="{ row }">{{ status(row.governance) }}</template></el-table-column
      >
      <el-table-column label="失败原因" min-width="117"
        ><template #default="{ row }">{{ text(row.failure) }}</template></el-table-column
      >
      <el-table-column label="操作" width="110" fixed="right">
        <template #default="{ row }"
          ><el-button v-auth="'api:admin:nanda:run'" link type="primary" @click="open(row)">批次与版本</el-button></template
        >
      </el-table-column>
    </el-table>
    <el-drawer v-model="show" title="采集任务详情" size="min(820px, 94vw)" destroy-on-close @closed="detail.clear">
      <div v-loading="detail.state.busy" class="g1-detail">
        <el-alert v-if="detail.state.error" :title="detail.state.error" type="error" />
        <template v-if="run">
          <el-descriptions border :column="2">
            <el-descriptions-item label="任务">#{{ run.id }} · {{ run.table }}</el-descriptions-item>
            <el-descriptions-item label="来源">南大 / {{ run.instance }}</el-descriptions-item>
            <el-descriptions-item label="轮次 / 发布序号">{{ run.round }} / {{ text(run.sequence) }}</el-descriptions-item>
            <el-descriptions-item label="配置版本">{{ run.profileVersion }}</el-descriptions-item>
            <el-descriptions-item label="范围">{{ run.scope }}</el-descriptions-item>
            <el-descriptions-item label="当前检查点">{{ text(run.checkpoint) }}</el-descriptions-item>
            <el-descriptions-item label="基线 / 上次版本">{{ text(run.baseline) }} / {{ text(run.previous) }}</el-descriptions-item>
            <el-descriptions-item label="发布 UTC">{{ stamp(run.publishedAt) }}</el-descriptions-item>
            <el-descriptions-item label="治理">{{ status(run.governance) }} · {{ detail.state.data?.issueCount }} 条核查</el-descriptions-item>
            <el-descriptions-item label="失败原因">{{ text(run.failure) }}</el-descriptions-item>
            <el-descriptions-item label="结构摘要" :span="2"
              ><code class="g1-digest">{{ run.schema }}</code></el-descriptions-item
            >
            <el-descriptions-item label="内容摘要" :span="2"
              ><code class="g1-digest">{{ text(run.digest) }}</code></el-descriptions-item
            >
          </el-descriptions>
          <h3>批次记录</h3>
          <el-table :data="detail.state.data?.batches ?? []" empty-text="暂无暂存记录">
            <el-table-column prop="attempt" label="尝试" width="66" /><el-table-column prop="sequence" label="批次" width="66" />
            <el-table-column prop="rows" label="行数" width="70" />
            <el-table-column label="状态" width="100"
              ><template #default="{ row }">{{ status(row.state) }}</template></el-table-column
            >
            <el-table-column label="暂存时间 UTC" min-width="175"
              ><template #default="{ row }">{{ stamp(row.at) }}</template></el-table-column
            >
            <el-table-column label="摘要" prop="digest" min-width="125" show-overflow-tooltip />
          </el-table>
          <h3>本轮完整发布组合</h3>
          <el-tag v-for="(version, table) in detail.state.data?.inputs" :key="table" effect="plain">{{ table }} · {{ version }}</el-tag>
          <span v-if="!run.publishedAt">本轮尚未发布</span>
          <p v-if="run.publishedAt" style="margin-top: 18px">
            <el-button v-if="source === 'activity' && can('trace')" type="primary" plain @click="go('trace')">查看本轮业务追溯</el-button>
            <el-button v-if="can('products')" @click="go('products')">查看本轮商品</el-button>
          </p>
        </template>
      </div>
    </el-drawer>
  </Panel>
</template>
<script setup lang="ts" name="g1/runs">
import { computed, ref, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import type { PageRunInfo, RunDetails, RunInfo } from '/@/api/g1/data-contracts'
import Panel from '../shared/Panel.vue'
import SourceSwitch from '../shared/SourceSwitch.vue'
import { api, can, pagePath, useQuery } from '../shared/requests'
import { status, stamp, text } from '../shared/display'

const router = useRouter()
const source = ref(can('product-scope') ? 'product' : 'activity')
const { state, request } = useQuery<PageRunInfo>()
const detail = useQuery<RunDetails>()
const run = computed(() => detail.state.data?.run)
const page = ref(1)
const size = 20
const show = ref(false)
function load(next: number) {
  page.value = next
  request(() => api.runs({ source: source.value, page: next, size }))
}
function open(row: RunInfo) {
  show.value = true
  detail.request(() => api.run({ source: source.value, id: row.id! }))
}
function go(name: string) {
  show.value = false
  router.push({ path: pagePath(name), query: { source: source.value, round: run.value?.round } })
}
onMounted(() => load(1))
</script>
