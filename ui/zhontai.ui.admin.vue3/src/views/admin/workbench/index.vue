<template>
  <div class="home-container layout-pd">
    <el-card shadow="never">
      <template #header>
        <div class="heading">
          <strong>{{ t('后台管理系统') }}</strong>
          <el-input v-if="pages.length" v-model.trim="query" clearable placeholder="搜索已授权功能" aria-label="搜索已授权功能" />
        </div>
      </template>
      <p v-if="!pages.length" class="home-welcome">{{ t('请从左侧菜单选择功能') }}</p>
      <template v-else>
        <section v-for="group in groups" :key="group.label">
          <h3>{{ group.label }}</h3>
          <div class="links">
            <router-link v-for="page in group.items" :key="page.path" :to="page.path">
              <span>{{ page.title }}</span
              ><span aria-hidden="true">→</span>
            </router-link>
          </div>
        </section>
        <el-empty v-if="!groups.length" description="未找到匹配的功能" />
      </template>
    </el-card>
  </div>
</template>
<script setup lang="ts" name="admin/workbench">
import { computed, ref } from 'vue'
import { useRoute } from 'vue-router'
import { t } from '/@/i18n'
import { useRoutesList } from '/@/stores/routesList'

interface Menu {
  path: string
  meta?: { title?: string; isDir?: boolean; isHide?: boolean; isLink?: string; isIframe?: boolean }
  children?: Menu[]
}
const route = useRoute()
const store = useRoutesList()
const query = ref('')
// The authenticated menu is the only source of destinations. Exclude redirects,
// hidden children, dynamic placeholders and external links.
const pages = computed(() => {
  const links = new Map<string, { path: string; title: string }>()
  function collect(nodes: Menu[]) {
    for (const item of nodes) {
      const { path, meta } = item
      if (!meta || meta.isHide || meta.isLink || meta.isIframe) continue
      if (item.children) collect(item.children)
      if (meta.isDir || !meta.title || !/^\/[a-z0-9][a-z0-9_/-]*$/i.test(path) || path === route.path) continue
      links.set(path, { path, title: meta.title })
    }
  }
  collect(store.routesList as unknown as Menu[])
  return Array.from(links.values())
})
const groups = computed(() => {
  const result = [
    { label: '业务办理', items: pages.value.filter((x) => /^\/(marketing|public|g1|g0|data01)\//.test(x.path)) },
    { label: '平台管理', items: pages.value.filter((x) => !/^\/(marketing|public|g1|g0|data01)\//.test(x.path)) },
  ]
  return result
    .map((g) => ({ ...g, items: g.items.filter((x) => x.title.toLowerCase().includes(query.value.toLowerCase())) }))
    .filter((g) => g.items.length)
})
</script>
<style scoped>
.heading,
.links a {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 12px;
}
.heading .el-input {
  max-width: 260px;
}
section + section {
  margin-top: 32px;
}
h3 {
  font-size: 15px;
  margin-bottom: 14px;
  color: var(--el-text-color-primary);
}
.links {
  display: grid;
  grid-template-columns: repeat(auto-fill, minmax(210px, 1fr));
  gap: 12px;
}
.links a {
  padding: 18px 16px;
  border-radius: 6px;
  color: var(--el-text-color-regular);
  border: 1px solid var(--el-border-color-lighter);
  background: var(--el-fill-color-lighter);
  text-decoration: none;
}
.links a:hover,
.links a:focus-visible {
  color: var(--el-color-primary);
  border-color: currentColor;
}
.links a span + span {
  color: var(--el-color-primary);
}
.home-welcome {
  margin: 0;
  color: var(--el-text-color-regular);
}
</style>
