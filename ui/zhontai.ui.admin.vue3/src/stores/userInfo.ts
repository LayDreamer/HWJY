import { AuthApi } from '/@/api/admin/Auth'
import { debounce } from 'lodash-es'
import { Local } from '/@/utils/storage'
import { useThemeConfig } from '/@/stores/themeConfig'
import Watermark from '/@/utils/watermark'
import { TokenInfo } from '/@/api/admin/data-contracts'
import router from '/@/router'
import modal from '/@/globalProperties/modal'

import { adminTokenInfoKey, loginScope, principal } from '/@/utils/loginScope'

export const adminTokenKey = 'admin-token'
export { adminTokenInfoKey }

/**
 * 用户信息
 * @methods setUserInfos 设置用户信息
 */
export const useUserInfo = defineStore('userInfo', {
  state: (): UserInfosState => ({
    userInfos: {
      token: Local.get(adminTokenKey) || '',
      userName: '',
      photo: '',
      time: 0,
      roles: [],
      authBtnList: [],
      showLoginDialog: false, // 控制登录弹窗的显示
    },
  }),
  actions: {
    async setUserInfos() {
      const owner = loginScope()
      const userInfos = <UserInfos>await this.getUserInfo().catch(() => {})
      if (owner && owner === loginScope()) {
        // Replace arrays atomically. Deep merging preserves revoked grants at the previous array tail.
        Object.assign(this.userInfos, userInfos, { roles: userInfos?.roles ?? [], authBtnList: userInfos?.authBtnList ?? [] })
      }
    },
    setUserName(userName: string) {
      this.userInfos.userName = userName
    },
    setPhoto(photo: string) {
      this.userInfos.photo = photo
    },
    setToken(token: string) {
      this.userInfos.token = token
      Local.set(adminTokenKey, token)
    },
    setTokenInfo(tokenInfo: TokenInfo | undefined, renewing?: string) {
      if (!tokenInfo?.accessToken) return this.removeTokenInfo()
      const previous = this.getTokenInfo()
      if (renewing && (previous?.accessToken !== renewing || principal(renewing) !== principal(tokenInfo.accessToken))) {
        throw new Error('登录状态已变化')
      }
      const loginBatch = (renewing && previous?.loginBatch) || crypto.randomUUID()
      Local.set(adminTokenInfoKey, { ...tokenInfo, loginBatch })
      if (!renewing) this.userInfos.authBtnList = []
      this.userInfos.token = tokenInfo.accessToken
    },
    getToken() {
      const tokenInfo = this.getTokenInfo()
      this.userInfos.token = tokenInfo?.accessToken as string
      return tokenInfo?.accessToken
    },
    getTokenInfo() {
      const tokenInfo = Local.get(adminTokenInfoKey) as (TokenInfo & { loginBatch?: string }) | undefined
      return tokenInfo
    },
    removeTokenInfo() {
      Local.remove(adminTokenInfoKey)
      this.userInfos.authBtnList = []
      this.userInfos.token = ''
    },
    async logout() {
      const tokenInfo = this.getTokenInfo()
      // Invalidate in-flight refreshes immediately, even when clear() is debounced.
      this.removeTokenInfo()
      this.clear()
      if (tokenInfo?.refreshToken) {
        await new AuthApi().logout({ refreshToken: tokenInfo.refreshToken }, { login: false, showErrorMessage: false })
      }
    },
    // 使用 debounce 包装 clear 方法，防止重复调用
    clear: debounce(
      function (this: any) {
        this.removeTokenInfo()
        modal.closeLoading()
        const route = router.currentRoute.value
        if (route.path === '/login') {
          return
        }
        router.replace({
          path: `/login`,
          query: { redirect: route.path, params: JSON.stringify(route.query ? route.query : route.params) },
        })
      },
      300,
      { leading: true, trailing: false }
    ),
    // 显示登录弹窗
    showLogin() {
      this.userInfos.showLoginDialog = true
    },
    // 隐藏登录弹窗
    hideLogin() {
      this.userInfos.showLoginDialog = false
    },
    //查询用户信息
    async getUserInfo() {
      try {
        const owner = loginScope()
        const profile = await new AuthApi().getUserProfile().catch(() => {})
        if (!owner || owner !== loginScope()) return
        const permissions = await new AuthApi().getUserPermissions().catch(() => {})

        if (owner !== loginScope()) return
        const userInfos = {} as any
        const user = profile?.data
        if (profile?.success) {
          userInfos.userName = user?.nickName || user?.name
          userInfos.photo = user?.avatar ? user?.avatar : ''
          userInfos.time = new Date().getTime()
          userInfos.roles = []
        }

        if (permissions?.success) {
          userInfos.authBtnList = permissions.data?.permissions
        }

        // 水印文案
        const storesThemeConfig = useThemeConfig()
        if (storesThemeConfig.themeConfig.isWatermark) {
          storesThemeConfig.themeConfig.watermarkText =
            !user?.watermarkText || ['中台Admin', 'Zhontai Admin'].includes(user.watermarkText) ? '后台管理系统' : user.watermarkText
          Watermark.set(storesThemeConfig.themeConfig.watermarkText)
          Local.remove('themeConfig')
          Local.set('themeConfig', storesThemeConfig.themeConfig)
        } else {
          Watermark.del()
        }

        return userInfos
      } catch (err) {
        console.error('获取用户信息失败:', err)
        throw err
      }
    },
  },
})
