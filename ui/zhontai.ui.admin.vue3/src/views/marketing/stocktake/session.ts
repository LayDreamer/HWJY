type Result<T> = { success?: boolean; data?: T | null; code?: string | null; msg?: string | null; traceId?: string | null }

export class OperationError extends Error {
  constructor(
    message: string,
    readonly invalidate = false,
    readonly uncertain = false
  ) {
    super(message)
  }
}

// No raw response bodies, credentials, URLs or browser exceptions are echoed.
export async function unwrap<T>(request: Promise<Result<T>>): Promise<T> {
  let value: Result<T>
  try {
    value = await request
  } catch (failure) {
    const response = (failure as { response?: { status?: number; data?: Result<T> } })?.response
    const status = response?.status
    if (status === 401 || status === 403 || status === 404)
      throw new OperationError(
        response?.data?.code === 'ST.Expired' ? '委托已失效，须重新授权。' : '登录、授权或原单状态已变化，请重新加载授权范围。',
        true
      )
    if (!response?.data || typeof response.data?.code !== 'string' || !response.data.code.startsWith('ST.')) {
      if (status && [400, 409, 422].includes(status)) throw new OperationError('提交失败，请核对单据与必填字段。')
      throw new OperationError('连接中断，未能确认结果。', false, true)
    }
    value = { ...response.data, success: false }
  }
  if (!value.success || value.data == null) {
    if (typeof value.code !== 'string' || !value.code.startsWith('ST.')) throw new OperationError('操作未完成，请重新加载并核对当前权限。', true)
    const message = (value.msg || '请核对输入字段').replace(/lines\[(\d+)\]/g, (_, i) => '第 ' + (Number(i) + 1) + ' 行')
    const invalidate =
      /^(Scope|Expired|Version|Stale|Authority|Upstream|Denied|Permission|Missing|Frozen|Review|Self|NotFound|Forbidden|Scope_Changed|Conflict|Access|State|Org|Unauthorized)$/i.test(
        value.code.slice(3)
      ) || /授权|组织|失效|撤权|登录|无权|版本已|刷新|重新加载|范围不一致/.test(message)
    const uncertain = value.code === 'ST.Busy' || value.code === 'ST.Unavailable'
    const trace = value.traceId && /^[A-Za-z0-9:-]{1,80}$/.test(value.traceId) ? ' · ' + value.traceId : ''
    throw new OperationError(message + '（' + value.code + '）' + trace, invalidate, uncertain)
  }
  return value.data
}

// Capture both the original organization and a new ticket for every action.
// Closing a drawer, leaving the route or changing account cancels old UI results.
export function requestScope(currentLogin: () => boolean) {
  let ticket = 0
  let activeOrg = ''
  return {
    reset(org = '') {
      ticket++
      activeOrg = org
    },
    next() {
      const sequence = ++ticket
      return { expectedOrgId: activeOrg, current: () => sequence === ticket && currentLogin() }
    },
  }
}
