<template>
  <div class="el-menu-horizontal-warp">
    <el-menu v-if="split" :class="menuSize" :default-active="state.defaultActive" mode="horizontal" @select="selectGroup">
      <el-menu-item v-for="val in menuLists" :key="val.path" :index="val.path"
        ><SvgIcon :name="val.meta.icon" />{{ $t(val.meta.title) }}</el-menu-item
      >
    </el-menu>
    <el-menu v-else :class="menuSize" router :default-active="state.defaultActive" background-color="transparent" mode="horizontal">
      <template v-for="val in menuLists">
        <el-sub-menu :index="val.path" v-if="val.children && val.children.length > 0" :key="val.path">
          <template #title>
            <SvgIcon :name="val.meta.icon" />
            <span class="my-line-1">{{ $t(menuTitle(val)) }}</span>
          </template>
          <SubItem :chil="val.children" />
        </el-sub-menu>
        <template v-else>
          <el-menu-item :index="val.path" :key="val.path">
            <template #title v-if="!val.meta.isLink || (val.meta.isLink && val.meta.isIframe)">
              <SvgIcon :name="val.meta.icon" />
              {{ $t(menuTitle(val)) }}
            </template>
            <template #title v-else>
              <a class="w100" @click.prevent="other.handleOpenLink(val)">
                <SvgIcon :name="val.meta.icon" />
                {{ $t(menuTitle(val)) }}
              </a>
            </template>
          </el-menu-item>
        </template>
      </template>
    </el-menu>
  </div>
</template>

<script setup lang="ts" name="navMenuHorizontal">
import { useThemeConfig } from '/@/stores/themeConfig'
import { menuTitle, branchFor } from '../navigation'
import other from '/@/utils/other'
import mittBus from '/@/utils/mitt'
import { RouteRecordRaw } from 'vue-router'

// 引入组件
const SubItem = defineAsyncComponent(() => import('/@/layout/navMenu/subItem.vue'))

// 定义父组件传过来的值
const props = defineProps({
  // 菜单列表
  menuList: {
    type: Array<RouteRecordRaw>,
    default: () => [],
  },
})

// 定义变量内容

const storesThemeConfig = useThemeConfig()

const { themeConfig } = storeToRefs(storesThemeConfig)
const route = useRoute()
const state = reactive({
  defaultActive: '' as string | undefined,
})

const menuSize = computed(() => {
  return 'el-menu--' + themeConfig.value.globalComponentSize
})

// 获取父级菜单数据
const menuLists = computed(() => {
  return <RouteItems>props.menuList
})
const split = computed(() => themeConfig.value.layout === 'classic' && themeConfig.value.isClassicSplitMenu)
function selectGroup(path: string) {
  const item = branchFor(menuLists.value, path)
  if (!item) return
  state.defaultActive = item.path
  mittBus.emit('setSendClassicChildren', { item, children: item.children })
}
watch(
  [menuLists, () => route.path, split],
  () => {
    if (split.value) selectGroup(route.path)
    else state.defaultActive = route.meta.isDynamic && typeof route.meta.isDynamicPath === 'string' ? route.meta.isDynamicPath : route.path
  },
  { immediate: true }
)
</script>

<style scoped lang="scss">
.el-menu-horizontal-warp {
  --el-menu-active-color: var(--hw-primary);
  flex: 1;
  overflow: hidden;
  margin-right: 30px;
  :deep(.el-scrollbar__bar.is-vertical) {
    display: none;
  }
  :deep(a) {
    width: 100%;
  }
  .el-menu.el-menu--horizontal {
    --el-menu-active-color: var(--hw-primary);
    --next-bg-menuBarActiveColor: var(--hw-soft);
    display: flex;
    height: 100%;
    width: 100%;
    box-sizing: border-box;
  }
}
</style>
