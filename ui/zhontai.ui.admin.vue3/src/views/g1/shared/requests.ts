import { shallowReactive, onBeforeUnmount, onDeactivated } from 'vue'
import { NandaApi } from '/@/api/g1/Nanda'
import { auth } from '/@/utils/authFunction'

export const api = new NandaApi()
export const can = (action: string) => auth('api:admin:nanda:' + action)
export const pagePath = (name: string) => {
  if (import.meta.env.VITE_HWJY_DEMO === 'synthetic-v1') {
    return name === 'unified' ? '/data01/unified' : '/g1/' + name
  }
  return '/platform/system/g1-' + name
}

type Result<T> = { success?: boolean; data?: T | null; msg?: string | null }

// Clear previous results while refreshing, including after permission changes and route switches.
export function useQuery<T>() {
  const state = shallowReactive({ busy: false, error: '', data: undefined as T | undefined })
  let serial = 0
  function clear() {
    ++serial
    state.busy = false
    state.data = undefined
    state.error = ''
  }
  async function request(load: () => Promise<Result<T>>) {
    clear()
    const ticket = serial
    state.busy = true
    try {
      const result = await load()
      if (ticket !== serial) return
      if (result.success && result.data != null) state.data = result.data
      else state.error = result.msg || '暂无访问权限或记录不可用'
    } catch (err) {
      if (ticket !== serial) return
      const code = (err as { response?: { status?: number } })?.response?.status
      state.error = code === 403 ? '无本组织或来源的操作权限' : '请求失败，请检查登录状态与本机服务'
    } finally {
      if (ticket === serial) state.busy = false
    }
  }
  onBeforeUnmount(clear)
  onDeactivated(clear)
  return { state, request, clear }
}

export function useCommand() {
  const last = { body: '', key: '' }
  return (input: unknown) => {
    const body = JSON.stringify(input)
    if (body !== last.body) Object.assign(last, { body, key: crypto.randomUUID() })
    return { headers: { 'Idempotency-Key': last.key } }
  }
}
