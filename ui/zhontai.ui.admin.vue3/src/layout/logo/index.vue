<template>
  <button
    class="hw-logo"
    type="button"
    :class="{ mini }"
    :aria-label="brand(themeConfig.globalTitle)"
    :title="brand(themeConfig.globalTitle)"
    @click="toggle"
  >
    {{ mini ? '汉武' : t(brand(themeConfig.globalTitle)) }}
  </button>
</template>
<script setup lang="ts" name="layoutLogo">
import { useThemeConfig } from '/@/stores/themeConfig'
import { brand } from '../workspace'
import { t } from '/@/i18n'
const { themeConfig } = storeToRefs(useThemeConfig())
const mini = computed(() => themeConfig.value.isCollapse && themeConfig.value.layout !== 'classic' && !themeConfig.value.isMobile)
function toggle() {
  if (themeConfig.value.layout !== 'transverse') themeConfig.value.isCollapse = !themeConfig.value.isCollapse
}
</script>
<style scoped>
.hw-logo {
  flex: none;
  width: 220px;
  height: 50px;
  cursor: pointer;
  border: 0;
  background: transparent;
  font-family: inherit;
  font-weight: 700;
  font-size: 17px;
  letter-spacing: 0.5px;
  color: var(--next-bg-topBarColor);
  padding: 0 12px;
  white-space: nowrap;
  overflow: hidden;
  text-overflow: ellipsis;
}
.layout-aside .hw-logo {
  color: var(--next-bg-menuBarColor);
  height: 60px;
  border-bottom: 1px solid #8882;
}
.hw-logo.mini {
  width: 64px;
  font-size: 16px;
}
</style>
