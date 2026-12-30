<template>
  <h3>映射历史</h3>
  <el-table :data="rows ?? []" empty-text="暂无映射" border>
    <el-table-column label="来源 / 主键" min-width="132">
      <template #default="{ row }"
        >{{ sourceTitle(row.source) }}<small class="g1-sub">{{ row.sourceKey }}</small></template
      >
    </el-table-column>
    <el-table-column label="统一商品 / 版本" min-width="128">
      <template #default="{ row }"
        >#{{ row.unifiedId }} · V{{ row.revision }}<small class="g1-sub">发布 {{ row.version }} · 观察 {{ row.observation }}</small></template
      >
    </el-table-column>
    <el-table-column label="生效至失效（UTC，含起不含止）" min-width="222">
      <template #default="{ row }"
        >{{ row.from }}<small class="g1-sub">{{ row.until || '当前有效' }}</small></template
      >
    </el-table-column>
    <el-table-column label="测试依据 / 操作人" min-width="165">
      <template #default="{ row }"
        >{{ row.basis }}<small class="g1-sub">{{ row.approvedBy }}</small></template
      >
    </el-table-column>
  </el-table>
</template>
<script setup lang="ts">
import type { MappingRow } from '/@/api/g1/data-contracts'
import { sourceTitle } from './display'
defineProps<{ rows?: MappingRow[] | null }>()
</script>
