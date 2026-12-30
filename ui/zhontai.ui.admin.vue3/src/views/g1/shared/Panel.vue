<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view g1-panel">
      <header class="g1-head">
        <div>
          <h2>{{ title }}</h2>
          <el-tag effect="plain" type="warning" size="small">{{ localMock ? '本机 Mock' : '采集证据 · 不入账' }}</el-tag>
        </div>
        <div><slot name="actions" /></div>
      </header>
      <form class="g1-filters" @submit.prevent="$emit('search')"><slot name="filters" /></form>
      <el-alert v-if="error" type="error" show-icon :closable="false" :title="error" />
      <main v-else v-loading="busy" class="g1-body"><slot /></main>
      <el-pagination
        v-if="!error && total"
        background
        :current-page="page"
        :page-size="size"
        :total="total"
        layout="total, prev, pager, next, jumper"
        @current-change="$emit('flip', $event)"
      />
    </div>
  </section>
</template>

<script setup lang="ts">
const localMock = import.meta.env.VITE_G1_LOCAL_MOCK === 'true'
defineProps<{ title: string; busy: boolean; error: string; total?: number; page: number; size: number }>()
defineEmits<{ search: []; flip: [page: number] }>()
</script>

<style lang="scss">
.g1-panel {
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 20px 24px;
  color: var(--el-text-color-primary);
  .g1-head,
  .g1-head > div,
  .g1-filters {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 10px;
  }
  .g1-head {
    justify-content: space-between;
  }
  h2 {
    font-size: 19px;
    font-weight: 600;
  }
  .g1-filters {
    .el-input {
      width: 180px;
    }
    .el-select {
      width: 145px;
    }
    .el-button {
      margin: 0;
    }
  }
  .g1-body {
    flex: 1;
    min-height: 0;
    overflow: auto;
  }
  .el-pagination {
    justify-content: flex-end;
    overflow: auto;
  }
  .el-table {
    --el-table-header-bg-color: var(--el-fill-color-light);
    --el-table-header-text-color: var(--el-text-color-primary);
  }
  .g1-num {
    font-variant-numeric: tabular-nums;
  }
}
.g1-detail {
  padding: 0 18px 20px;
  color: var(--el-text-color-regular);
  font-size: 14px;
  h3 {
    margin: 22px 0 10px;
    font-weight: 600;
    font-size: 15px;
    color: var(--el-text-color-primary);
  }
  .el-tag {
    margin: 3px;
  }
  .el-descriptions__content {
    overflow-wrap: anywhere;
  }
  .el-alert {
    margin: 12px 0;
  }
  .el-empty {
    padding: 20px 0;
  }
  .el-pagination {
    margin-top: 12px;
  }
}
.g1-sub {
  display: block;
  color: var(--el-text-color-secondary);
  font-size: 12px;
  line-height: 1.65;
  overflow-wrap: anywhere;
}
.g1-digest {
  font: 12px/1.5 monospace;
  overflow-wrap: anywhere;
}
</style>
