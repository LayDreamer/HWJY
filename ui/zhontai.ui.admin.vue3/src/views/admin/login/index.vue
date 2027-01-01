<template>
  <main class="hw-login">
    <section class="hw-gate">
      <div class="landscape" aria-hidden="true"><strong>汉武酒业</strong><span>甘肃 · 酒泉</span></div>
      <div class="signin">
        <header>
          <strong>{{ t(brand(themeConfig.globalViceTitle)) }}</strong
          ><span>PC 管理平台</span>
        </header>
        <LoginForm />
        <footer>
          <span>{{ environment }}</span
          ><span>V{{ version }}</span>
        </footer>
      </div>
    </section>
    <div class="login-lang">
      <el-dropdown :show-timeout="70" :hide-timeout="50" trigger="click" @command="onLanguageChange">
        <button type="button" :aria-label="$t('语言切换')">
          <i class="iconfont icon-diqiu" :title="$t('语言切换')"></i>
        </button>
        <template #dropdown>
          <el-dropdown-menu>
            <el-dropdown-item command="zh-cn" :disabled="state.disabledI18n === 'zh-cn'">{{ t('简体中文') }}</el-dropdown-item>
            <el-dropdown-item command="en" :disabled="state.disabledI18n === 'en'">English</el-dropdown-item>
            <el-dropdown-item command="zh-tw" :disabled="state.disabledI18n === 'zh-tw'">{{ t('繁体中文') }}</el-dropdown-item>
          </el-dropdown-menu>
        </template>
      </el-dropdown>
    </div>
  </main>
</template>
<script setup lang="ts" name="loginIndex">
import { useThemeConfig } from '/@/stores/themeConfig'
import { NextLoading } from '/@/utils/loading'
import '/@/theme/hanwu.scss'
import { brand, environment } from '/@/layout/workspace'
import { t, locale } from '/@/i18n'
import { Local } from '/@/utils/storage'
import other from '/@/utils/other'

declare const __NEXT_VERSION__: string
const version = __NEXT_VERSION__
const LoginForm = defineAsyncComponent(() => import('./form.vue'))

// 定义变量内容
const storesThemeConfig = useThemeConfig()
const { themeConfig } = storeToRefs(storesThemeConfig)

const state = <any>reactive({
  isScreenfull: false,
  disabledI18n: 'zh-cn',
  disabledSize: 'large',
  unread: false,
})

// 语言切换
const onLanguageChange = (lang: string) => {
  Local.remove('themeConfig')
  themeConfig.value.globalI18n = lang
  Local.set('themeConfig', themeConfig.value)
  locale.value = lang
  other.useTitle()
  initI18nOrSize('globalI18n', 'disabledI18n')
}
// 初始化组件大小/i18n
const initI18nOrSize = (value: string, attr: string) => {
  state[attr] = Local.get('themeConfig')[value]
}

// 页面加载时
onMounted(() => {
  if (Local.get('themeConfig')) {
    initI18nOrSize('globalI18n', 'disabledI18n')
  }
  NextLoading.done()
})
</script>

<style scoped lang="scss">
.hw-login {
  height: 100dvh;
  overflow: auto;
  display: flex;
  padding: 54px 24px;
  background: #f4f2ef;
  color: var(--hw-ink);
  font-size: 14px;
}
.dark .hw-login {
  background: var(--hw-bg);
}
.hw-gate {
  width: min(1016px, 100%);
  display: grid;
  grid-template-columns: 1.045fr 1fr;
  min-height: min(606px, 82vh);
  margin: auto;
  overflow: hidden;
  border-radius: 20px;
  background: var(--hw-panel);
  box-shadow: 0 12px 46px #361e2817;
}
.landscape {
  display: flex;
  flex-direction: column;
  align-items: center;
  justify-content: flex-start;
  padding-top: 94px;
  color: #ffeabb;
  background:
    url('./frontier.svg') center bottom / 100% auto no-repeat,
    linear-gradient(160deg, #6b1026, #a32b36 58%, #64182c);
}
.landscape strong {
  font:
    700 clamp(38px, 4vw, 54px)/1.5 STSong,
    SimSun,
    serif;
  letter-spacing: 0.18em;
}
.landscape span {
  margin: 6px 0 0 44%;
  letter-spacing: 3px;
}
.landscape span:before {
  content: '';
  display: inline-block;
  width: 30px;
  border-top: 1px solid;
  vertical-align: middle;
  margin-right: 10px;
}
.signin {
  position: relative;
  display: flex;
  flex-direction: column;
  justify-content: center;
  padding: 48px clamp(34px, 4vw, 60px);
  min-width: 0;
}
header {
  display: flex;
  gap: 12px;
  align-items: center;
  flex-wrap: wrap;
  margin-bottom: 38px;
}
header strong {
  font-size: 21px;
}
header span {
  padding: 5px 8px;
  border-radius: 5px;
  font-size: 12px;
  background: var(--hw-soft);
  color: var(--hw-primary);
}
footer {
  display: flex;
  justify-content: space-between;
  font-size: 13px;
  color: var(--hw-muted);
  margin-top: 34px;
  padding-top: 18px;
  border-top: 1px solid var(--hw-line);
}
.login-lang {
  position: absolute;
  top: 8px;
  right: 16px;
}
.login-lang button {
  border: 0;
  background: transparent;
  color: var(--hw-muted);
  width: 40px;
  height: 40px;
  cursor: pointer;
}
.signin :deep(.login-form-box) {
  flex: none;
  padding: 0;
}
.signin :deep(.login-content-form .login-title) {
  text-align: left;
  font-size: 24px;
  font-weight: 600;
  letter-spacing: 0;
  margin-bottom: 24px;
  color: var(--hw-ink);
}
.signin :deep(.login-content-form .login-content-submit) {
  height: 46px;
  margin-top: 6px;
  font-weight: 600;
  border-radius: 7px;
}
.signin :deep(.el-input__wrapper) {
  min-height: 46px;
  border-radius: 7px;
}
.signin :deep(.login-other .el-link) {
  color: var(--hw-muted);
}
.signin :deep(.login-content-main-switch) {
  background: var(--el-color-primary);
}
@media (max-width: 880px) {
  .landscape {
    display: none;
  }
  .hw-gate {
    max-width: 500px;
    grid-template-columns: 1fr;
    min-height: 0;
  }
  .signin {
    padding: 42px 24px;
  }
  .hw-login {
    padding-inline: 12px;
  }
}
</style>
