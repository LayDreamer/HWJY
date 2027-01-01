<template>
  <section class="hw-page">
    <header>
      <h1>{{ title }}</h1>
      <slot name="identity" />
      <div v-if="$slots.actions" class="actions"><slot name="actions" /></div>
    </header>
    <div v-if="$slots.filters" class="surface"><slot name="filters" /></div>
    <div v-if="$slots.toolbar" class="toolbar"><slot name="toolbar" /></div>
    <el-skeleton v-if="state === 'loading'" animated :rows="5" class="surface" aria-busy="true" />
    <el-result
      v-else-if="state === 'error' || state === 'denied'"
      :icon="state === 'error' ? 'error' : 'warning'"
      :title="message || (state === 'error' ? '请求失败' : '无权查看此内容')"
      class="surface"
    >
      <template #extra><el-button v-if="state === 'error'" @click="emit('retry')">重试</el-button></template>
    </el-result>
    <el-empty v-else-if="state === 'empty'" :description="message || '暂无数据'" class="surface"><slot name="empty" /></el-empty>
    <slot v-else />
    <div v-if="$slots.pagination" class="pagination"><slot name="pagination" /></div>
    <footer v-if="source || updatedAt">
      <span v-if="source">数据来源 · {{ source }}</span
      ><span v-if="updatedAt">更新于 {{ updatedAt }}</span>
    </footer>
  </section>
</template>
<script setup lang="ts">
import '/@/theme/hanwu.scss'
defineProps<{ title: string; state?: 'ready' | 'loading' | 'error' | 'empty' | 'denied'; message?: string; source?: string; updatedAt?: string }>()
const emit = defineEmits<{ retry: [] }>()
</script>
<style scoped>
.hw-page {
  min-width: 0;
  display: flex;
  flex-direction: column;
  gap: var(--hw-gap);
  padding: var(--hw-padding);
  background: var(--hw-bg);
  color: var(--hw-ink);
  font-size: var(--hw-size);
  line-height: var(--hw-leading);
}
header,
.actions,
.toolbar,
.pagination,
footer {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
}
.actions {
  margin-left: auto;
}
h1 {
  font-size: var(--hw-heading);
  font-weight: 700;
}
.surface {
  padding: 16px;
  background: var(--hw-panel);
  border: 1px solid var(--hw-line);
  border-radius: var(--hw-radius);
}
.pagination {
  justify-content: flex-end;
  overflow: auto;
}
footer {
  color: var(--hw-muted);
  font-size: var(--hw-caption);
}
</style>
