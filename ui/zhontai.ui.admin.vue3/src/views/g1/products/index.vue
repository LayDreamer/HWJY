<template>
  <Panel
    title="南大来源商品"
    :busy="state.busy"
    :error="state.error"
    :total="state.data?.total"
    :page="page"
    :size="size"
    @flip="load"
    @search="load(1)"
  >
    <template #actions>
      <el-button v-auth="'api:admin:nanda:issues'" icon="ele-DocumentChecked" @click="issues?.open(source)">核查单</el-button>
      <SourceSwitch v-model="source" @update:model-value="reset" />
    </template>
    <template #filters>
      <el-input v-model="keyword" clearable placeholder="商品编码、名称或 ID" maxlength="100" />
      <el-input v-model="category" clearable placeholder="来源分类 ID" maxlength="32" />
      <el-select v-model="mapped" clearable placeholder="映射状态">
        <el-option label="已映射" :value="true" /><el-option label="未映射" :value="false" />
      </el-select>
      <el-button native-type="submit" type="primary" icon="ele-Search">查询</el-button>
      <el-button @click="reset">重置</el-button>
      <el-tag v-if="round" closable @close="reset">历史轮次 {{ round }} · 映射为当前状态</el-tag>
    </template>
    <el-table height="100%" :data="state.data?.items ?? []" empty-text="未找到匹配的已发布商品">
      <el-table-column label="来源 ID" prop="sourceId" width="90" fixed />
      <el-table-column label="商品名称 / 编码" min-width="205" fixed>
        <template #default="{ row }"
          >{{ text(row.name) }}<small class="g1-sub">{{ text(row.code) }}</small></template
        >
      </el-table-column>
      <el-table-column prop="category" label="分类" width="80" />
      <el-table-column label="规格" width="104">
        <template #default="{ row }">{{ field(row, 'spec', row.spec) }}</template>
      </el-table-column>
      <el-table-column label="包装比例" width="95"
        ><template #default="{ row }">{{ text(row.rate) }}</template></el-table-column
      >
      <el-table-column label="原始容量" min-width="103"
        ><template #default="{ row }">{{ text(row.pure) }}</template></el-table-column
      >
      <el-table-column label="删除 / 审核" width="106"
        ><template #default="{ row }">{{ text(row.deleted) }} / {{ text(row.checked) }}</template></el-table-column
      >
      <el-table-column label="来源更新时间" min-width="173"
        ><template #default="{ row }">{{ stamp(row.updated) }}</template></el-table-column
      >
      <el-table-column label="映射状态" width="102">
        <template #default="{ row }"
          ><el-tag :type="row.unifiedId ? 'success' : 'info'">{{ row.unifiedId ? '已映射' : '未映射' }}</el-tag></template
        >
      </el-table-column>
      <el-table-column label="核查提示" min-width="147">
        <template #default="{ row }"
          ><el-tooltip v-if="row.warnings?.length" :content="row.warnings.join('、')">
            <span>{{ row.warnings[0] }}{{ row.warnings.length > 1 ? ' +' + (row.warnings.length - 1) : '' }}</span> </el-tooltip
          ><span v-else>无提示</span></template
        >
      </el-table-column>
      <el-table-column label="操作" fixed="right" width="83">
        <template #default="{ row }"
          ><el-button v-auth="'api:admin:nanda:product'" type="primary" link @click="open(row.sourceId)">详情</el-button></template
        >
      </el-table-column>
    </el-table>
    <el-drawer v-model="show" title="来源商品详情" size="min(870px, 94vw)" destroy-on-close @closed="detail.clear">
      <div v-loading="detail.state.busy" class="g1-detail">
        <el-alert v-if="detail.state.error" :title="detail.state.error" type="error" />
        <template v-if="item">
          <el-descriptions :column="2" border>
            <el-descriptions-item label="商品">{{ item.name }}</el-descriptions-item>
            <el-descriptions-item label="原始编码">{{ field(item, 'pcode', item.code) }}</el-descriptions-item>
            <el-descriptions-item label="来源实例">{{ item.instance }}</el-descriptions-item>
            <el-descriptions-item label="企业">{{ item.company }}</el-descriptions-item>
            <el-descriptions-item label="来源对象 / 主键">{{ item.objectId }} / {{ item.sourceKey }}</el-descriptions-item>
            <el-descriptions-item label="分类 ID">{{ field(item, 'catgory_id', item.category) }}</el-descriptions-item>
            <el-descriptions-item label="规格 / 层级"
              >{{ field(item, 'spec', item.spec) }} / {{ field(item, 'pack_level', item.packLevel) }}</el-descriptions-item
            >
            <el-descriptions-item label="比例 / 容量"
              >{{ field(item, 'pack_rate', item.rate) }} / {{ field(item, 'pure', item.pure) }}</el-descriptions-item
            >
            <el-descriptions-item label="来源更新时间">{{ text(item.updated) }}</el-descriptions-item>
            <el-descriptions-item label="首次观察 UTC">{{ stamp(item.observed) }}</el-descriptions-item>
            <el-descriptions-item label="发布 / 原始版本">{{ item.version }} / {{ item.origin }}</el-descriptions-item>
            <el-descriptions-item label="观察行"
              >{{ item.observation }}
              <el-button v-if="can('raw')" link type="primary" @click="raw?.open(item)">原始字段</el-button>
            </el-descriptions-item>
            <el-descriptions-item label="当前统一商品" :span="2">
              <el-button v-if="item.unifiedId && can('detail')" link type="primary" @click="go(item.unifiedId)"
                >查看统一商品 #{{ item.unifiedId }}</el-button
              >
              <span v-else>{{ item.unifiedId ? '已映射' : '未映射' }}</span>
            </el-descriptions-item>
          </el-descriptions>
          <h3>来源核查</h3>
          <el-tag v-for="flag in item.warnings" :key="flag" type="warning" effect="plain">{{ flag }}</el-tag>
          <span v-if="!item.warnings?.length">无核查提示</span>
          <p v-for="issue in detail.state.data?.issues" :key="issue.id!" style="margin-top: 10px">
            <el-button v-auth="'api:admin:nanda:issue'" link type="primary" @click="issues?.open(source, issue.id)"
              >#{{ issue.id }} · {{ status(issue.state) }} · {{ issue.details }}</el-button
            >
          </p>
          <el-alert v-if="item.missingFields?.length" type="info" :closable="false" :title="'来源未提供字段 ' + item.missingFields.join('、')" />
          <MappingHistory :rows="detail.state.data?.history" />
        </template>
      </div>
    </el-drawer>
    <RawFields ref="raw" />
    <Issues ref="issues" @changed="refresh" />
  </Panel>
</template>
<script setup lang="ts" name="g1/products">
import { ref, computed, watch } from 'vue'
import { useRouter, useRoute } from 'vue-router'
import type { PageProductRow, ProductDetails, ProductRow } from '/@/api/g1/data-contracts'
import Panel from '../shared/Panel.vue'
import SourceSwitch from '../shared/SourceSwitch.vue'
import RawFields from '../shared/RawFields.vue'
import MappingHistory from '../shared/MappingHistory.vue'
import Issues from './Issues.vue'
import { api, can, pagePath, useQuery } from '../shared/requests'
import { stamp, status, text } from '../shared/display'

const route = useRoute()
const router = useRouter()
const source = ref('product')
const keyword = ref('')
const category = ref('')
const mapped = ref<boolean>()
const round = ref('')
const page = ref(1)
const size = 20
const show = ref(false)
const { state, request } = useQuery<PageProductRow>()
const detail = useQuery<ProductDetails>()
const item = computed(() => detail.state.data?.product)
const raw = ref<InstanceType<typeof RawFields>>()
const issues = ref<InstanceType<typeof Issues>>()
function field(row: ProductRow, name: string, value?: string | null) {
  return row.missingFields?.includes(name) ? '未提供' : value === '' ? '空字符串' : value == null ? 'SQL NULL' : value
}
function load(next: number) {
  page.value = next
  request(() =>
    api.products({
      source: source.value,
      keyword: keyword.value.trim(),
      category: category.value.trim(),
      mapped: mapped.value,
      page: next,
      size,
      round: round.value || undefined,
    })
  )
}
function reset() {
  keyword.value = category.value = round.value = ''
  mapped.value = undefined
  load(1)
}
function open(id: string) {
  show.value = true
  detail.request(() => api.product({ source: source.value, id, round: round.value || undefined }))
}
function refresh() {
  if (show.value && item.value?.sourceId) open(item.value.sourceId)
}
function go(id: string) {
  show.value = false
  router.push({ path: pagePath('unified'), query: { id } })
}
watch(
  () => route.fullPath,
  () => {
    if (route.path !== pagePath('products')) return
    source.value = route.query.source === 'activity' ? 'activity' : 'product'
    round.value = String(route.query.round ?? '')
    keyword.value = String(route.query.id ?? '')
    load(1)
    if (keyword.value) open(keyword.value)
  },
  { immediate: true }
)
</script>
