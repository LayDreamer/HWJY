<template>
  <el-drawer v-model="visible" title="来源观察行 · 字段核验" append-to-body size="min(660px, 94vw)" @closed="clear">
    <div v-loading="state.busy" class="g1-detail">
      <el-alert v-if="state.error" :title="state.error" type="error" />
      <el-table v-else :data="state.data ?? []" border empty-text="未取得可用的观察行">
        <el-table-column label="字段" prop="name" min-width="120" />
        <el-table-column label="原始类型" prop="type" min-width="125" />
        <el-table-column label="状态" prop="state" width="106" />
        <el-table-column label="原值" min-width="142"
          ><template #default="{ row }"
            ><code style="white-space: pre-wrap">{{ row.value }}</code></template
          ></el-table-column
        >
      </el-table>
    </div>
  </el-drawer>
</template>
<script setup lang="ts">
import { ref } from 'vue'
import type { FieldValue, ProductRow, Issue } from '/@/api/g1/data-contracts'
import { api, useQuery } from './requests'
const visible = ref(false)
const { state, request, clear } = useQuery<FieldValue[]>()
function open(row: ProductRow | Issue) {
  visible.value = true
  request(() => api.raw({ source: row.source!, version: row.version!, observation: row.observation! }))
}
defineExpose({ open })
</script>
