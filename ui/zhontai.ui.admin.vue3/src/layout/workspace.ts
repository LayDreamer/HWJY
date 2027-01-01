import { computed, inject, provide, shallowRef, watch, type InjectionKey, type ShallowRef } from 'vue'
import { AuthApi } from '/@/api/admin/Auth'
import type { AuthUserProfileOutput } from '/@/api/admin/data-contracts'
import { loginScope } from '/@/utils/loginScope'
import { useUserInfo } from '/@/stores/userInfo'
import { useRoutesList } from '/@/stores/routesList'
import { navigation, type MenuNode } from './navigation'

export const environment =
  import.meta.env.VITE_HWJY_DEMO === 'synthetic-v1'
    ? 'LOCAL-DEMO · 本地模拟环境'
    : import.meta.env.DEV
      ? '开发环境'
      : import.meta.env.MODE === 'production'
        ? 'PC 管理平台'
        : import.meta.env.MODE
const identity: InjectionKey<ShallowRef<AuthUserProfileOutput>> = Symbol('profile')
// The shared session store keeps only the nickname. Read the existing profile once per shell.
export function provideProfile() {
  const store = useUserInfo()
  const profile = shallowRef<AuthUserProfileOutput>({})
  provide(identity, profile)
  watch(
    () => store.userInfos.token,
    async (token, _, cleanup) => {
      const owner = loginScope()
      let active = true
      cleanup(() => {
        active = false
      })
      profile.value = {}
      if (!token || !owner) return
      const result = await new AuthApi().getUserProfile({ showErrorMessage: false }).catch(() => undefined)
      if (active && owner === loginScope() && result?.success && result.data) profile.value = result.data
    },
    { immediate: true }
  )
}
export function useWorkspace() {
  const profile = inject(identity, shallowRef<AuthUserProfileOutput>({}))
  const store = useUserInfo()
  const routes = useRoutesList()
  const pages = computed(() => navigation(routes.routesList as MenuNode[]).pages)
  const user = computed(() => store.userInfos.userName)
  const organization = computed(() => profile.value.deptName || profile.value.corpName)
  const position = computed(() => profile.value.position || store.userInfos.roles?.join('、'))
  const context = computed(() => [organization.value, position.value].filter(Boolean).join(' · '))
  return { pages, user, organization, position, context }
}

// Preserve the legacy settings migration contract and custom installation names.
export function brand(title: string) {
  return title === '后台管理系统' ? '汉武数智运营平台' : title
}
