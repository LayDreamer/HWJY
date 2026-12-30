<template>
  <Panel
    title="统一商品管理"
    :busy="state.busy"
    :error="state.error"
    :total="state.data?.total"
    :page="page"
    :size="size"
    @flip="load"
    @search="load(1)"
  >
    <template #actions>
      <el-button v-if="can('change') && state.data" type="primary" icon="ele-Plus" @click="change?.open(revision)">新增测试映射</el-button>
    </template>
    <template #filters>
      <el-button icon="ele-Refresh" native-type="submit">刷新</el-button>
      <span v-if="state.data" class="g1-sub">清单 V{{ revision }} · 仅展示有明确测试依据的统一商品，来源身份独立保留</span>
    </template>
    <el-table :data="state.data?.items ?? []" height="100%" empty-text="暂无统一商品，需先确认测试映射">
      <el-table-column label="ID" prop="id" width="80" />
      <el-table-column label="商品编码" prop="code" min-width="145" />
      <el-table-column label="商品名称" prop="name" min-width="180" />
      <el-table-column label="分类" prop="category" min-width="115" />
      <el-table-column label="单位" prop="unit" width="96" />
      <el-table-column label="当前映射数" prop="sources" width="108" />
      <el-table-column label="状态" width="102"
        ><template #default="{ row }"
          ><el-tag type="warning">{{ status(row.status) }}</el-tag></template
        ></el-table-column
      >
      <el-table-column label="操作" width="170" fixed="right">
        <template #default="{ row }">
          <el-button v-auth="'api:admin:nanda:detail'" link type="primary" @click="open(row.id)">映射详情</el-button>
          <el-button v-auth="'api:admin:nanda:change'" link type="primary" @click="change?.open(row.revision, row)">映射</el-button>
        </template>
      </el-table-column>
    </el-table>
    <el-drawer v-model="show" title="统一商品与来源映射" size="min(920px, 96vw)" destroy-on-close @closed="detail.clear">
      <div class="g1-detail" v-loading="detail.state.busy">
        <el-alert v-if="detail.state.error" :title="detail.state.error" type="error" />
        <template v-if="item?.product">
          <el-descriptions border :column="2">
            <el-descriptions-item label="统一商品">{{ item.product.name }}</el-descriptions-item>
            <el-descriptions-item label="编码">{{ item.product.code }}</el-descriptions-item>
            <el-descriptions-item label="分类 / 单位">{{ item.product.category }} / {{ item.product.unit }}</el-descriptions-item>
            <el-descriptions-item label="当前清单">V{{ item.product.revision }} · {{ status(item.product.status) }}</el-descriptions-item>
          </el-descriptions>
          <h3>当前来源</h3>
          <el-table :data="item.sources ?? []" empty-text="当前无有效来源">
            <el-table-column prop="instance" label="来源实例" min-width="145" />
            <el-table-column prop="sourceId" label="来源 ID" width="102" />
            <el-table-column prop="name" label="来源商品" min-width="158" />
            <el-table-column label="发布 / 原始版本" min-width="133"
              ><template #default="{ row }">{{ row.version }} / {{ row.origin }}</template></el-table-column
            >
            <el-table-column label="追溯" width="104"
              ><template #default="{ row }">
                <el-button v-auth="'api:admin:nanda:product'" type="primary" link @click="go('products', { source: row.source, id: row.sourceId })"
                  >来源详情</el-button
                >
              </template></el-table-column
            >
          </el-table>
          <el-button
            v-if="can('change') && canUnbind"
            type="danger"
            link
            style="margin-top: 10px"
            @click="change?.open(item.product.revision!, item.product, activePair)"
            >解除测试映射</el-button
          >
          <h3>关联业务</h3>
          <el-button
            v-for="line in item.outbound"
            :key="line.link! + '/' + line.line"
            type="primary"
            plain
            @click="go('trace', { activity: line.activity!, sheet: line.sheet!, round: line.round! })"
          >
            活动 {{ line.activity }} · 出库单 {{ line.sheet }} · {{ line.units?.length }} 盒，查看业务追溯
          </el-button>
          <span v-if="!item.outbound?.length">当前未关联出库与活动</span>
          <el-pagination
            v-if="(item.outboundTotal ?? 0) > 20"
            layout="total,prev,pager,next"
            :current-page="detailPage"
            :total="item.outboundTotal"
            :page-size="20"
            @current-change="open(item.product!.id!, $event)"
          />
          <MappingHistory :rows="item.history" />
        </template>
      </div>
    </el-drawer>
    <Change ref="change" @changed="changed" />
  </Panel>
</template>
<script setup lang="ts" name="g1/unified">
import { computed, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { PageUnifiedRow, UnifiedDetails } from '/@/api/g1/data-contracts'
import { can, api, pagePath, useQuery } from '../shared/requests'
import { status } from '../shared/display'
import Panel from '../shared/Panel.vue'
import MappingHistory from '../shared/MappingHistory.vue'
import Change from './Change.vue'
const { state, request } = useQuery<PageUnifiedRow>()
const detail = useQuery<UnifiedDetails>()
const route = useRoute()
const router = useRouter()
const page = ref(1)
const size = 20
const show = ref(false)
const change = ref<InstanceType<typeof Change>>()
const item = computed(() => detail.state.data)
const revision = computed(() => state.data?.items?.[0]?.revision ?? '0')
const activePair = computed(() => item.value?.history?.filter((p) => !p.until) ?? [])
const canUnbind = computed(() => activePair.value.length === 2 && new Set(activePair.value.map((p) => p.source)).size === 2)
function load(next: number) {
  page.value = next
  request(() => api.unified({ page: next, size }))
}
const detailPage = ref(1)
function open(id: string, index = 1) {
  detailPage.value = index
  show.value = true
  detail.request(() => api.detail({ id, page: index, size: 20 }))
}
function go(name: string, query: Record<string, string>) {
  show.value = false
  router.push({ path: pagePath(name), query })
}
function changed(id: string) {
  load(1)
  open(id)
}
watch(
  () => route.fullPath,
  () => {
    if (route.path !== pagePath('unified')) return
    load(1)
    if (route.query.id) open(String(route.query.id))
  },
  { immediate: true }
)
</script>
