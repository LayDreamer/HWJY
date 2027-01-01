<template>
  <div class="layout-navbars-breadcrumb-index" :class="setBreadcrumbStyle">
    <Logo v-if="setIsShowLogo" />
    <Breadcrumb />
    <Horizontal :menuList="state.menuList" v-if="isLayoutTransverse" />
    <User />
  </div>
</template>

<script setup lang="ts" name="layoutBreadcrumbIndex">
import { navigation, branchFor } from '../../navigation'
import { useRoutesList } from '/@/stores/routesList'
import { useThemeConfig } from '/@/stores/themeConfig'
import mittBus from '/@/utils/mitt'

// 引入组件
const Breadcrumb = defineAsyncComponent(() => import('/@/layout/navBars/topBar/breadcrumb.vue'))
const User = defineAsyncComponent(() => import('/@/layout/navBars/topBar/user.vue'))
const Logo = defineAsyncComponent(() => import('/@/layout/logo/index.vue'))
const Horizontal = defineAsyncComponent(() => import('/@/layout/navMenu/horizontal.vue'))

// 定义变量内容
const stores = useRoutesList()
const storesThemeConfig = useThemeConfig()
const { themeConfig } = storeToRefs(storesThemeConfig)
const { routesList } = storeToRefs(stores)
const route = useRoute()
const state = reactive({
  menuList: [] as RouteItems,
})

const setBreadcrumbStyle = computed(() => {
  const { topBar } = themeConfig.value
  const bgTheme = ['#FFFFFF', '#FFF', '#fff', '#ffffff']
  return [bgTheme.includes(topBar) ? '' : 'layout-navbars-breadcrumb-index-no-bb']
})

// 设置 logo 显示/隐藏
const setIsShowLogo = computed(() => {
  let { isShowLogo, layout } = themeConfig.value
  return (isShowLogo && layout === 'classic') || (isShowLogo && layout === 'transverse')
})
// 设置是否显示横向导航菜单
const isLayoutTransverse = computed(() => {
  let { layout, isClassicSplitMenu } = themeConfig.value
  return layout === 'transverse' || (isClassicSplitMenu && layout === 'classic')
})
const setFilterRoutes = () => {
  const tree = navigation(routesList.value).tree as RouteItems
  state.menuList = tree
  if (themeConfig.value.layout === 'classic' && themeConfig.value.isClassicSplitMenu) {
    const item = branchFor(tree, route.path)
    mittBus.emit('setSendClassicChildren', { item, children: item?.children || [] })
  }
}
watch(routesList, setFilterRoutes)
// 页面加载时
onMounted(() => {
  setFilterRoutes()
  mittBus.on('getBreadcrumbIndexSetFilterRoutes', setFilterRoutes)
})
// 页面卸载时
onUnmounted(() => {
  mittBus.off('getBreadcrumbIndexSetFilterRoutes', setFilterRoutes)
})
</script>

<style scoped lang="scss">
.layout-navbars-breadcrumb-index {
  height: 50px;
  display: flex;
  align-items: center;
  background: var(--next-bg-topBar);
  border-bottom: 1px solid var(--next-border-color-light);
}
.layout-navbars-breadcrumb-index-no-bb {
  border-bottom-width: 0px;
}
</style>
