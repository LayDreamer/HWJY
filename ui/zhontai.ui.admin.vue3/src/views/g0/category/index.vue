<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view category">
      <header>
        <h2>商品分类 <el-tag type="info">G0 验证</el-tag></h2>
        <el-button v-auth="'api:admin:category:add'" type="primary" icon="ele-Plus" @click="open()">新增分类</el-button>
      </header>
      <el-form inline @submit.prevent="search">
        <el-form-item label="分类">
          <el-input v-model="keyword" clearable maxlength="60" placeholder="编码或名称" @clear="search" />
        </el-form-item>
        <el-button native-type="submit" type="primary" plain icon="ele-Search">查询</el-button>
      </el-form>
      <el-table v-loading="loading" :data="rows" row-key="id" stripe empty-text="暂无匹配的分类" height="100%">
        <el-table-column prop="code" label="分类编码" min-width="140" />
        <el-table-column prop="name" label="分类名称" min-width="180" show-overflow-tooltip />
        <el-table-column label="状态" width="120">
          <template #default="{ row }"
            ><el-tag :type="row.enabled ? 'success' : 'info'">{{ row.enabled ? '启用' : '已停用' }}</el-tag></template
          >
        </el-table-column>
        <el-table-column prop="revision" label="版本" width="90" />
        <el-table-column label="操作" width="245" fixed="right">
          <template #default="{ row }">
            <el-button v-auth="'api:admin:category:get'" link type="primary" @click="open(row, true)">详情</el-button>
            <el-button v-if="row.enabled" v-auth="'api:admin:category:update'" link type="primary" @click="open(row)">修改</el-button>
            <el-button v-if="row.enabled" v-auth="'api:admin:category:disable'" link type="danger" :disabled="saving" @click="disable(row)"
              >停用</el-button
            >
          </template>
        </el-table-column>
      </el-table>
      <el-pagination v-model:current-page="page" :page-size="10" :total="total" layout="total, prev, pager, next" @current-change="load" />
    </div>
    <el-dialog v-model="visible" :title="readOnly ? '分类详情' : edit.id ? '修改分类' : '新增分类'" width="460px" :close-on-click-modal="false">
      <el-form label-position="top" @submit.prevent="save">
        <el-form-item label="分类编码" required>
          <el-input v-model="edit.code" :readonly="readOnly" maxlength="32" placeholder="大写字母、数字、下划线或短横线" />
        </el-form-item>
        <el-form-item label="分类名称" required>
          <el-input v-model="edit.name" :readonly="readOnly" maxlength="60" show-word-limit />
        </el-form-item>
      </el-form>
      <template #footer>
        <el-button @click="visible = false">{{ readOnly ? '关闭' : '取消' }}</el-button>
        <el-button v-if="!readOnly" :loading="saving" type="primary" @click="save">保存</el-button>
      </template>
    </el-dialog>
  </section>
</template>

<script setup lang="ts" name="g0/category">
import { onMounted, ref } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { CategoryApi } from '/@/api/admin/Category'
import type { CategoryRow } from '/@/api/admin/data-contracts'

const api = new CategoryApi()
const rows = ref<CategoryRow[]>([])
const edit = ref({ id: '', code: '', name: '', revision: 0 })
const keyword = ref('')
const page = ref(1)
const total = ref(0)
const visible = ref(false)
const readOnly = ref(false)
const loading = ref(false)
const saving = ref(false)
let requestKey = ''
let queryNumber = 0
async function load() {
  const current = ++queryNumber
  loading.value = true
  try {
    const result = await api.getPage({ page: page.value, size: 10, keyword: keyword.value.trim() })
    if (current === queryNumber && result.success) {
      rows.value = result.data?.items ?? []
      total.value = Number(result.data?.total ?? 0)
    }
  } finally {
    if (current === queryNumber) loading.value = false
  }
}
function search() {
  page.value = 1
  load()
}
async function open(row?: CategoryRow, detail = false) {
  const data = row?.id ? (await api.get({ id: row.id })).data : undefined
  if (row && !data) return
  edit.value = { id: data?.id ?? '', code: data?.code ?? '', name: data?.name ?? '', revision: data?.revision ?? 0 }
  requestKey = crypto.randomUUID()
  readOnly.value = detail
  visible.value = true
}
async function save() {
  if (saving.value || readOnly.value) return
  const { id, code, name, revision } = edit.value
  if (!/^[A-Z0-9_-]{1,32}$/.test(code) || !name.trim()) return ElMessage.warning('请填写有效编码和分类名称')
  saving.value = true
  try {
    const options = { headers: { 'Idempotency-Key': requestKey } }
    const result = id ? await api.update({ code, name }, { id, revision }, options) : await api.add({ code, name }, options)
    if (result.success) {
      visible.value = false
      if (!id) page.value = 1
      await load()
    }
  } finally {
    saving.value = false
  }
}
async function disable(row: CategoryRow) {
  if (!row.id || saving.value) return
  if (!(await ElMessageBox.confirm('停用后将无法再修改该分类。', '确认停用', { confirmButtonText: '确认停用' }).catch(() => false))) return
  saving.value = true
  try {
    const result = await api.disable({ id: row.id, revision: row.revision }, { headers: { 'Idempotency-Key': crypto.randomUUID() } })
    if (result.success) await load()
  } finally {
    saving.value = false
  }
}
onMounted(load)
</script>

<style scoped>
.category {
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 22px;
}
header {
  display: flex;
  align-items: center;
  justify-content: space-between;
}
h2 {
  display: flex;
  gap: 12px;
  align-items: center;
  font-size: 18px;
  color: var(--el-text-color-primary);
}
.el-pagination {
  justify-content: flex-end;
}
.el-form-item {
  margin-bottom: 0;
}
.el-dialog .el-form-item {
  margin-bottom: 18px;
}
</style>
