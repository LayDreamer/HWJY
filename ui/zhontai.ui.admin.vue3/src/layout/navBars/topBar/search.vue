<template>
  <el-dialog v-model="open" :title="t('菜单搜索')" width="min(580px,94vw)" append-to-body destroy-on-close @opened="input?.focus()">
    <div class="hw-finder">
      <el-input
        ref="input"
        v-model="query"
        clearable
        prefix-icon="ele-Search"
        :placeholder="t('菜单搜索：支持中文、路由路径')"
        @keydown.enter.prevent="choose(results[0])"
      />
      <div class="matches">
        <button v-for="item in results" :key="item.path" type="button" @click="choose(item)">
          <SvgIcon :name="item.icon" /><span>{{ t(item.title) }}</span
          ><small>{{ item.domain }} {{ item.section }}</small>
        </button>
        <el-empty v-if="!results.length" :image-size="62" description="未找到匹配的功能" />
      </div>
    </div>
  </el-dialog>
</template>
<script setup lang="ts" name="layoutBreadcrumbSearch">
import { useWorkspace } from '../../workspace'
import { matching, type Entry } from '../../navigation'
import { t } from '/@/i18n'
const { pages } = useWorkspace()
const router = useRouter()
const open = ref(false)
const input = useTemplateRef('input')
const query = ref('')
const results = computed(() => matching(pages.value, query.value, t))
function choose(item?: Entry) {
  if (item && pages.value.some((p) => p.path === item.path)) {
    open.value = false
    router.push(item.path)
  }
}
defineExpose({
  openSearch() {
    query.value = ''
    open.value = true
  },
})
</script>
<style scoped>
.matches {
  overflow: auto;
  max-height: 48vh;
  margin-top: 12px;
}
.matches button {
  display: flex;
  align-items: center;
  gap: 10px;
  width: 100%;
  min-height: 44px;
  background: none;
  border: 0;
  text-align: left;
  padding: 8px 12px;
  color: var(--el-text-color-primary);
  cursor: pointer;
  font-size: 14px;
}
.matches button:hover,
.matches button:focus-visible {
  background: var(--el-fill-color-light);
  outline: 1px solid var(--el-color-primary);
  outline-offset: -1px;
}
.matches small {
  margin-left: auto;
  color: var(--el-text-color-regular);
}
</style>
