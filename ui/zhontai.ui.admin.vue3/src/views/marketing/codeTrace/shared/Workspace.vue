<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view ct-workspace">
      <header class="ct-bar">
        <div class="ct-row">
          <el-icon class="ct-symbol" :size="20"><ele-FullScreen v-if="permission === 'Resolve'" /><ele-Tickets v-else /></el-icon>
          <h2>{{ title }}</h2>
          <el-tag type="warning" effect="plain" size="small">隔离样本</el-tag>
        </div>
        <div class="ct-row">
          <span v-if="scope" class="ct-muted">主体 {{ shortId(scope.subjectId) }} · 组织 {{ shortId(scope.orgId) }}</span>
          <el-button icon="ele-Refresh" size="small" :loading="state.busy" @click="refresh">刷新范围</el-button>
        </div>
      </header>
      <main v-loading="state.busy" class="ct-main">
        <el-alert v-if="state.error" type="error" :title="state.error" :closable="false" show-icon />
        <el-alert
          v-else-if="!state.busy && !allowed"
          type="warning"
          :title="warning || '没有当前组织下的页面权限，请联系管理员复核授权。'"
          :closable="false"
          show-icon
        />
        <slot v-else-if="scope && allowed" :scope="scope" :expire="expire" />
      </main>
    </div>
  </section>
</template>
<script setup lang="ts">
import { computed, ref, onMounted, onActivated, onDeactivated } from 'vue'
import { traceApi } from '/@/api/codeTrace/client'
import { useRequest } from './requests'
import { shortId } from './display'
import type { TraceScope } from '/@/api/codeTrace/data-contracts'
const props = defineProps<{ title: string; permission: 'Resolve' | 'List' }>()
const { state, load, clear } = useRequest<TraceScope>(expire)
const scope = computed(() => state.data)
const allowed = computed(
  () =>
    scope.value?.orgId && scope.value?.subjectId && scope.value?.actions?.some((action) => action.toLowerCase() === props.permission.toLowerCase())
)
const warning = ref('')
let active = false
function expire() {
  clear()
  warning.value = '会话、权限或组织已变化，已清空本页。请刷新范围。'
}
function refresh() {
  warning.value = ''
  load(traceApi.scope)
}
function activate() {
  if (active) return
  active = true
  refresh()
}
onMounted(activate)
onActivated(activate)
onDeactivated(() => {
  active = false
})
</script>
<style lang="scss">
.ct-workspace,
.ct-sheet {
  --ct-line: var(--el-border-color-lighter);
  --ct-wash: var(--el-fill-color-light);
  --ct-accent: var(--el-color-primary);
  color: var(--el-text-color-primary);
  font-size: 14px;
  line-height: 1.55;
  font-variant-numeric: tabular-nums;
  overflow-wrap: anywhere;
  .ct-row,
  .ct-bar {
    display: flex;
    align-items: center;
    gap: 10px;
    flex-wrap: wrap;
    .el-button {
      margin: 0;
    }
  }
  .ct-bar {
    justify-content: space-between;
  }
  .ct-muted {
    color: var(--el-text-color-secondary);
    font-size: 13px;
  }
  h2 {
    font-size: 19px;
    font-weight: 600;
  }
  h3 {
    font-size: 16px;
    font-weight: 600;
  }
  .ct-filter {
    display: flex;
    align-items: end;
    flex-wrap: wrap;
    gap: 12px;
    margin-bottom: 18px;
    label {
      display: grid;
      gap: 6px;
      color: var(--el-text-color-regular);
      font-size: 13px;
    }
    .el-button {
      margin: 0;
    }
  }
  .ct-fields {
    display: grid;
    grid-template-columns: repeat(auto-fit, minmax(168px, 1fr));
    gap: 14px;
    dt {
      color: var(--el-text-color-secondary);
      font-size: 12px;
    }
    dd {
      margin: 2px 0 0;
      font-weight: 500;
    }
  }
  .el-table {
    --el-table-header-bg-color: var(--ct-wash);
    --el-table-header-text-color: var(--el-text-color-regular);
  }
  .el-alert {
    margin-bottom: 14px;
  }
}
.ct-workspace {
  display: flex;
  flex-direction: column;
  > header {
    padding: 14px 22px;
    border-bottom: 1px solid var(--ct-line);
    .ct-symbol {
      color: var(--ct-accent);
    }
  }
  > .ct-main {
    flex: 1;
    min-height: 0;
    padding: 20px 22px;
    overflow: auto;
  }
}
</style>
