import { shallowReactive, onBeforeUnmount, onDeactivated } from 'vue'
import { usePageLogin } from '/@/utils/pageLogin'
import type { Reply } from '/@/api/codeTrace/client'
import type { CaseCommand } from '/@/api/codeTrace/data-contracts'

const failures: Record<string, string> = {
  'CT.Scope': '登录、权限或所属组织已经变化，请重新获取范围。',
  'CT.Stale': '版本已变化，请刷新记录并核对最新结论。',
  'CT.Conflict': '提交与现有记录冲突，请刷新核查单后重试。',
  'CT.Input': '请核对输入格式及所选操作。',
  'CT.Unavailable': '暂时无法核验，请稍后重试，必要时凭追踪号查询。',
  'CT.Page': '请检查页码和每页数量。',
  'CT.Probe': '识别快照已过期或不可用于开单，请重新识别。',
  'CT.Pending': '没有可采纳的上游修正回执，原限制继续生效。',
  'CT.Key': '本次请求标识不可用，请刷新工单。',
  'CT.Evidence': '凭据引用与所选操作不符，请核对样本凭证。',
  'CT.Duplicate': '这份证据已使用，请补充新的凭证。',
  'CT.SelfReview': '本轮提报、补证和核查人员不能参与独立复核。',
  'CT.State': '当前状态已不支持此操作，请刷新原单。',
  'CT.Decision': '请为本轮核查选择建议修正或维持限制。',
  'CT.Action': '当前版本不支持此操作，请刷新原单。',
}

export const accessError = 'CT.Scope'

export function useRequest<T>(expire?: () => void) {
  const state = shallowReactive({ data: undefined as T | undefined, error: '', busy: false, code: '' })
  let turn = 0
  const currentLogin = usePageLogin(() => {
    clear()
    expire?.()
  })
  function clear() {
    turn++
    state.data = undefined
    state.error = state.code = ''
    state.busy = false
  }
  function fail(reply: Reply<T> | undefined, status: number) {
    const value = reply?.code || ''
    const code =
      status === 403 && value === 'CT.SelfReview' ? value : [401, 403].includes(status) ? accessError : Object.hasOwn(failures, value) ? value : ''
    const id = reply?.traceId ?? ''
    const hint = status ? '请求未完成，请刷新记录或稍后重试。' : '连接中断，请核对网络后重试。'
    // Never surface raw server exception messages, submitted data or user identifiers.
    state.error = (failures[code] || hint) + (/^[0-9a-f:-]{8,64}$/i.test(id) ? ' 追踪号 ' + id : '')
    state.code = code
    if (code === accessError) expire?.()
  }
  async function load(run: () => Promise<Reply<T>>) {
    if (!currentLogin()) return
    clear()
    const current = turn
    state.busy = true
    try {
      const reply = await run()
      if (turn !== current || !currentLogin()) return
      if (reply.success && reply.data != null) return (state.data = reply.data)
      fail(reply, 200)
    } catch (error) {
      if (turn !== current || !currentLogin()) return
      const response = (error as { response?: { status?: number; data?: Reply<T> } })?.response
      fail(response?.data, response?.status ?? 0)
    } finally {
      if (turn === current) state.busy = false
    }
  }
  onBeforeUnmount(clear)
  onDeactivated(clear)
  return { state, load, clear }
}

// Only case references, action, version and the current page scope participate. Raw codes never enter this cache.
export function commandKey() {
  let previous: string | undefined
  let key = ''
  return (input: CaseCommand) => {
    const body = JSON.stringify(input)
    if (body !== previous) {
      previous = body
      key = crypto.randomUUID()
    }
    return key
  }
}
