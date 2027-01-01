<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view pick">
      <div class="label">营销管理 / 盘点与对账</div>
      <h2>盘点选品</h2>
      <p>按当前组织的可用商品确定盘点范围。仅预览，不创建任务或库存。</p>
      <el-form label-position="top">
        <el-form-item label="业务商品">
          <el-select
            v-model="chosen"
            filterable
            remote
            clearable
            :remote-method="search"
            :loading="loading"
            placeholder="搜索标准编码、名称或规格"
            @change="choose"
            @visible-change="opened"
          >
            <el-option v-for="item in items" :key="item.id" :value="item.id" :label="item.name"
              ><span>{{ item.name }}</span
              ><small>{{ item.spec }} / {{ item.unitName }}</small></el-option
            >
          </el-select>
        </el-form-item></el-form
      >
      <el-alert v-if="error" type="warning" title="商品或组织范围已变化，请重新查询" :closable="false" />
      <el-descriptions v-if="selected" title="已选商品" border :column="2">
        <el-descriptions-item label="标准商品">{{ selected.name }}</el-descriptions-item>
        <el-descriptions-item label="标准 ID">{{ selected.id }}</el-descriptions-item>
        <el-descriptions-item label="规格">{{ selected.spec }}</el-descriptions-item>
        <el-descriptions-item label="基础单位">{{ selected.unitName }}</el-descriptions-item>
        <el-descriptions-item label="统一编码">{{ selected.code }}</el-descriptions-item>
        <el-descriptions-item label="当前组织">{{ orgName }}</el-descriptions-item>
      </el-descriptions>
      <el-empty v-else description="选择商品后查看标准档案" />
    </div>
  </section>
</template>
<script setup lang="ts">
import { ref, onMounted, onBeforeUnmount } from 'vue'
import { CatalogApi } from '/@/api/admin/Catalog'
import { loginScope, onLoginChange } from '/@/utils/loginScope'
const api = new CatalogApi()
type Row = NonNullable<Awaited<ReturnType<typeof api.options>>['data']>['items'][number]
const chosen = ref(''),
  items = ref<Row[]>([]),
  selected = ref<Row>(),
  loading = ref(false),
  error = ref(false),
  orgName = ref('')
const owner = loginScope()
let org = '',
  seq = 0
function reset() {
  seq++
  selected.value = undefined
  items.value = []
  chosen.value = ''
  error.value = true
  loading.value = false
}
const off = onLoginChange(() => {
  if (loginScope() !== owner) reset()
})
onBeforeUnmount(() => {
  off()
  reset()
})
async function search(keyword: string) {
  const n = ++seq
  loading.value = true
  try {
    const s = await api.scope()
    if (n !== seq) return
    if (!s.success || !s.data?.orgId || (org && s.data.orgId !== org) || owner !== loginScope()) return reset()
    org = s.data.orgId
    orgName.value = s.data.orgName
    const result = await api.options({ kind: 'product', expectedOrgId: org, keyword, page: 1, size: 50 })
    if (n !== seq) return
    if (!result.success || !result.data || owner !== loginScope()) return reset()
    items.value = result.data.items
    error.value = false
  } catch {
    if (n === seq) reset()
  } finally {
    if (n === seq) loading.value = false
  }
}
async function choose(id: string) {
  selected.value = undefined
  const n = ++seq
  loading.value = false
  if (!id) return
  const option = items.value.find((i) => i.id === id)
  if (!option) return reset()
  try {
    const detail = await api.detail({ kind: 'product', expectedOrgId: org, id })
    if (n !== seq) return
    if (!detail.success || !detail.data?.enabled || detail.data.id !== id || detail.data.revision !== option.revision || owner !== loginScope()) return reset()
    const result = await api.options({ kind: 'product', expectedOrgId: org, keyword: detail.data.code, page: 1, size: 100 })
    if (n !== seq) return
    const row = result.data?.items.find((i) => i.id === id && i.enabled && i.revision === option.revision)
    if (!result.success || !row || owner !== loginScope()) return reset()
    selected.value = row
  } catch {
    if (n === seq) reset()
  }
}
function opened(open: boolean) {
  if (open) search('')
}
onMounted(() => search(''))
</script>
<style scoped>
.pick {
  padding: 32px;
  overflow: auto;
}
.label,
p,
small {
  color: var(--el-text-color-regular);
}
h2 {
  margin: 12px 0;
}
p {
  margin-bottom: 32px;
}
.el-form {
  max-width: 620px;
  margin-bottom: 36px;
}
small {
  float: right;
  margin-left: 25px;
}
</style>
