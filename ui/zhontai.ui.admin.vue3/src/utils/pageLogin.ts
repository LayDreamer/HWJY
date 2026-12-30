import { onActivated, onBeforeUnmount, onDeactivated, watch } from 'vue'
import { loginScope, onLoginChange } from '/@/utils/loginScope'
import { useUserInfo } from '/@/stores/userInfo'

// Bind once, including before the first scope request. A refresh cannot rebind an old view.
// Storage notifications can arrive after an action, so check synchronously on dispatch and receipt too.
export function usePageLogin(invalidate: () => void) {
  const user = useUserInfo()
  const owner = loginScope()
  let active = true
  function current() {
    if (!active) return false
    if (owner && owner === loginScope()) return true
    invalidate()
    return false
  }
  const stop = onLoginChange(current)
  watch(() => user.userInfos.token, current, { flush: 'sync' })
  watch(() => JSON.stringify(user.userInfos.authBtnList), invalidate, { flush: 'sync' })
  onDeactivated(() => {
    active = false
  })
  onActivated(() => {
    active = true
    current()
  })
  onBeforeUnmount(() => {
    active = false
    stop()
  })
  return current
}
