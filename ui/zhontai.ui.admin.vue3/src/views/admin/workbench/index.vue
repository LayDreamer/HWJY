<template>
  <WorkspacePage class="home-container" title="我的工作" source="当前账号授权菜单">
    <template #identity
      ><span class="identity"
        >{{ user }}<template v-if="context"> / {{ context }}</template></span
      ></template
    >
    <template #actions>
      <el-input
        v-model="query"
        prefix-icon="ele-Search"
        clearable
        placeholder="搜索已授权功能"
        aria-label="搜索已授权功能"
        @keydown.enter.prevent="goFirst"
      />
    </template>
    <OverviewStrip caption="汉武酒业" :title="position || '工作首页'" :items="metrics"
      ><small>{{ environment }}</small></OverviewStrip
    >
    <div class="quick-title">
      <h2>常用事项</h2>
      <span>{{ date }}</span>
    </div>
    <div v-if="quick.length" class="quick">
      <router-link v-for="item in quick" :key="item.path" :to="item.path"
        ><i><SvgIcon :name="item.icon" :size="21" /></i>{{ t(item.title) }}</router-link
      >
    </div>
    <div v-if="groups.length" class="index-grid">
      <section v-for="group in groups" :key="group.label" class="group">
        <h2>
          {{ group.label }}<small>{{ group.items.length }} 项</small>
        </h2>
        <div class="links">
          <div v-for="item in group.items" :key="item.path" class="entry">
            <router-link :to="item.path" :title="[item.section, t(item.title)].filter(Boolean).join(' / ')">{{ t(item.title) }}</router-link>
            <button
              v-if="item.path !== route.path"
              :aria-label="(pins.includes(item.path) ? '移出常用' : '加入常用') + t(item.title)"
              :aria-pressed="pins.includes(item.path)"
              :title="pins.includes(item.path) ? '移出常用' : '加入常用'"
              @click="toggle(item.path)"
            >
              <el-icon><ele-StarFilled v-if="pins.includes(item.path)" /><ele-Star v-else /></el-icon>
            </button>
          </div>
        </div>
      </section>
    </div>
    <el-empty v-else :description="query ? '未找到匹配的功能' : '暂无可访问功能'" />
  </WorkspacePage>
</template>
<script setup lang="ts" name="admin/workbench">
import { computed, ref } from 'vue'
import { t } from '/@/i18n'
import WorkspacePage from '/@/components/hanwu/WorkspacePage.vue'
import OverviewStrip from '/@/components/hanwu/OverviewStrip.vue'
import { domains, matching } from '/@/layout/navigation'
import { environment, useWorkspace } from '/@/layout/workspace'
import { useUserInfo } from '/@/stores/userInfo'
import { Session } from '/@/utils/storage'
const { pages, user, position, context } = useWorkspace()
const route = useRoute()
const router = useRouter()
const store = useUserInfo()
const query = ref('')
const today = () => new Date().toLocaleDateString('zh-CN', { year: 'numeric', month: 'long', day: 'numeric', weekday: 'long' })
const date = ref(today())
const timer = window.setInterval(() => {
  date.value = today()
}, 60000)
onUnmounted(() => window.clearInterval(timer))
const pins = ref<string[]>([])
const key = computed(() => store.userInfos.token && store.getTokenInfo()?.loginBatch)
watch(
  key,
  (batch) => {
    const list = batch && Session.get('hw-favorites')
    pins.value = list?.batch === batch && Array.isArray(list?.paths) ? list.paths : []
    query.value = ''
  },
  { immediate: true }
)
function toggle(path: string) {
  const kept = pins.value.filter((p) => p !== path && pages.value.some((item) => item.path === p))
  pins.value = pins.value.includes(path) ? kept : [path, ...kept].slice(0, 6)
  if (key.value) Session.set('hw-favorites', { batch: key.value, paths: pins.value })
}
const filtered = computed(() => matching(pages.value, query.value, t))
const groups = computed(() =>
  domains.map((label) => ({ label, items: filtered.value.filter((item) => item.domain === label) })).filter((g) => g.items.length)
)
const quick = computed(() => {
  const list = filtered.value.filter((item) => item.path !== route.path)
  const rank = (path: string) => (pins.value.includes(path) ? pins.value.indexOf(path) : 6)
  return list.sort((a, b) => rank(a.path) - rank(b.path)).slice(0, 6)
})
const metrics = computed(() => [
  { label: '授权功能', value: pages.value.length, unit: '项' },
  ...['我的待办', '经营预警中心', '消息中心'].map((label) => ({
    label,
    hint: pages.value.some((p) => p.title === label) ? '可从下方索引进入' : '暂未接入',
  })),
])
function goFirst() {
  if (filtered.value.length) router.push(filtered.value[0].path)
}
</script>
<style scoped lang="scss">
.identity,
.quick-title span {
  color: var(--hw-muted);
}
.home-container :deep(.actions .el-input) {
  width: min(305px, 75vw);
  --el-input-height: var(--hw-field);
}
.quick-title,
h2 {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 10px;
}
h2 {
  font-size: 16px;
  font-weight: var(--hw-weight);
}
.quick-title span,
h2 small {
  font-size: 13px;
  font-weight: 400;
  color: var(--hw-muted);
}
h2 small {
  background: var(--hw-bg);
  padding: 1px 8px;
  border-radius: 5px;
}
.quick,
.index-grid,
.links {
  display: grid;
  gap: 12px;
}
.quick {
  grid-template-columns: repeat(6, minmax(0, 1fr));
}
.quick a,
.group {
  background: var(--hw-panel);
  border: 1px solid var(--hw-line);
  border-radius: var(--hw-radius);
}
a {
  color: inherit;
  text-decoration: none;
  overflow-wrap: anywhere;
}
.quick a {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: center;
  gap: 8px;
  padding: 15px 8px;
  text-align: center;
}
.quick i {
  width: 40px;
  height: 40px;
  border-radius: 9px;
  display: grid;
  place-items: center;
  color: var(--hw-primary);
  background: var(--hw-soft);
}
.quick a:hover {
  border-color: var(--hw-primary);
  color: var(--hw-primary);
}
.index-grid {
  grid-template-columns: repeat(2, minmax(0, 1fr));
  align-items: start;
}
.group {
  padding: 16px;
}
.links {
  margin-top: 12px;
  grid-template-columns: repeat(auto-fill, minmax(148px, 1fr));
  gap: 7px;
}
.entry {
  display: flex;
  align-items: center;
  background: var(--hw-bg);
  border-radius: 6px;
}
.entry a {
  padding: 10px 0 10px 12px;
  flex: 1;
}
.entry:hover,
.entry:focus-within,
.entry:has(.router-link-exact-active) {
  background: var(--hw-soft);
  color: var(--hw-primary);
}
.entry button {
  border: 0;
  background: none;
  color: var(--hw-muted);
  width: 34px;
  height: 40px;
  flex: none;
  cursor: pointer;
}
.entry button[aria-pressed='true'],
.entry button:hover {
  color: var(--hw-primary);
}
@media (max-width: 1170px) {
  .index-grid {
    grid-template-columns: 1fr;
  }
  .quick {
    grid-template-columns: repeat(3, minmax(0, 1fr));
  }
}
@media (max-width: 600px) {
  .quick {
    grid-template-columns: repeat(2, minmax(0, 1fr));
  }
}
</style>
