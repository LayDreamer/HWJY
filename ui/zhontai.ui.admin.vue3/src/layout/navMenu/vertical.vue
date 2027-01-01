<template>
  <el-menu
    router
    :default-active="state.defaultActive"
    background-color="transparent"
    :collapse="state.isCollapse"
    :unique-opened="getThemeConfig.isUniqueOpened"
    :collapse-transition="false"
    :class="[menuSize, { 'hw-rail': themeConfig.menuBar === '#212534' }]"
  >
    <template v-for="val in menuLists">
      <el-sub-menu :index="val.path" v-if="val.children && val.children.length > 0" :key="val.path">
        <template #title>
          <SvgIcon :name="val.meta.icon" />
          <el-text truncated :title="$t(val.meta.title)">{{ $t(val.meta.title) }}</el-text>
        </template>
        <SubItem :chil="val.children" />
      </el-sub-menu>
      <template v-else>
        <el-menu-item :index="val.path" :key="val.path">
          <SvgIcon :name="val.meta.icon" />
          <template #title v-if="!val.meta.isLink || (val.meta.isLink && val.meta.isIframe)">
            <el-text truncated :title="$t(val.meta.title)">{{ $t(val.meta.title) }}</el-text>
          </template>
          <template #title v-else>
            <a class="w100" @click.prevent="onALinkClick(val)">{{ $t(val.meta.title) }}</a>
          </template>
        </el-menu-item>
      </template>
    </template>
  </el-menu>
</template>

<script setup lang="ts" name="navMenuVertical">
import { RouteRecordRaw } from 'vue-router'
import { storeToRefs } from 'pinia'
import { useThemeConfig } from '/@/stores/themeConfig'
import { navigation, type MenuNode } from '../navigation'
import other from '/@/utils/other'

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
  defaultActive: route.meta.isDynamic ? route.meta.isDynamicPath : route.path,
  isCollapse: false,
})

const menuSize = computed(() => {
  return 'el-menu--' + themeConfig.value.globalComponentSize
})

// 获取父级菜单数据
const menuLists = computed(() => {
  const { layout, isClassicSplitMenu } = themeConfig.value
  if (layout === 'defaults' || (layout === 'classic' && !isClassicSplitMenu)) return navigation(props.menuList as MenuNode[]).tree as RouteItems
  return props.menuList as RouteItems
})
// 获取布局配置信息
const getThemeConfig = computed(() => {
  return themeConfig.value
})
// 菜单高亮（详情时，父级高亮）
const setParentHighlight = (currentRoute: RouteToFrom) => {
  const { path, meta } = currentRoute
  const pathSplit = meta?.isDynamic ? meta.isDynamicPath!.split('/') : path!.split('/')
  if (pathSplit.length >= 4 && meta?.isHide) return pathSplit.splice(0, 3).join('/')
  else return path
}
// 打开外部链接
const onALinkClick = (val: RouteItem) => {
  other.handleOpenLink(val)
}
// 页面加载时
onMounted(() => {
  state.defaultActive = setParentHighlight(route)
})
// 路由更新时
onBeforeRouteUpdate((to) => {
  state.defaultActive = setParentHighlight(to)
  const clientWidth = document.body.clientWidth
  if (clientWidth < 1000) themeConfig.value.isCollapse = false
})
// 设置菜单的收起/展开
watch(
  () => themeConfig.value.isCollapse,
  (isCollapse) => {
    document.body.clientWidth <= 1000 ? (state.isCollapse = false) : (state.isCollapse = isCollapse)
  },
  {
    immediate: true,
  }
)
</script>

<style scoped lang="scss">
.hw-rail {
  --el-menu-active-color: #fff;
  --el-menu-text-color: #dde1ee;
  --next-bg-menuBarColor: #dde1ee;
  --next-bg-menuBarActiveColor: #33394a;
  padding-block: 10px;
  :deep(.el-text) {
    color: inherit;
    font-size: 14px;
  }
  :deep(.el-menu-item.is-active) {
    --next-bg-menuBarActiveColor: var(--el-color-primary);
    color: white;
    font-weight: 600;
  }
  :deep(.el-sub-menu__title) {
    font-weight: 600;
  }
  &:not(.el-menu--collapse) {
    :deep(.el-sub-menu__title),
    :deep(.el-menu-item) {
      margin: 2px 8px;
      border-radius: 7px;
      padding-left: 14px;
    }
    :deep(.el-menu--inline .el-menu-item),
    :deep(.el-menu--inline .el-sub-menu__title) {
      padding-left: 30px;
    }
    :deep(.el-menu--inline .el-menu--inline .el-menu-item) {
      padding-left: 42px;
    }
    :deep(.el-sub-menu__title .el-text) {
      max-width: 132px;
    }
  }
}
</style>
