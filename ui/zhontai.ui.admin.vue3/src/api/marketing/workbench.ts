import { CampaignDesignApi } from './CampaignDesign'
import type { Api } from './model'

type Envelope<T> = { success?: boolean; code?: string | null; msg?: string | null; data?: T }
const messages: Record<string, string> = {
  'M02.Stale': '版本已变化，请对照最新稿后重新编辑。',
  'M02.Conflict': '本次请求与原单冲突，请先回查原单。',
  'M02.Scope': '组织或授权已变化，请重新载入工作台。',
  'M02.Expired': '预览已到期或被撤销，请重新申请。',
  'M02.Invalid': '未通过校验，请检查所选条件。',
}
export class DesignFailure extends Error {
  constructor(
    public readonly code: string,
    msg?: string
  ) {
    super(messages[code] ?? msg ?? '请求失败，请确认登录与本机服务后重试。')
  }
}
function denied(result?: Envelope<unknown>, status?: number) {
  const code = [401, 403].includes(status ?? 0) ? 'M02.Scope' : [result?.code, result?.msg].join(' ').match(/M02\.[a-zA-Z]+/)?.[0]
  const message = result?.msg
  // Never surface transport errors, response bodies or the original draft.
  return new DesignFailure(code ?? 'Unavailable', message && /^[\u4e00-\u9fff。，、\s]{1,80}$/.test(message) ? message : undefined)
}

export function createApi() {
  const http = new CampaignDesignApi()
  let pending: { fingerprint: string; key: string } | undefined
  return async function call<K extends keyof Api>(action: K, input: Api[K][0], expectedOrgId?: string): Promise<Api[K][1]> {
    const scope = action === 'scope'
    if (!scope && !expectedOrgId) throw new DesignFailure('M02.Scope')
    // Freeze the original organisation and content before the asynchronous token refresh.
    const body = scope ? undefined : JSON.parse(JSON.stringify({ ...input, expectedOrgId }))
    const write = ['edit', 'review', 'authorize'].includes(action)
    if (write) {
      const fingerprint = JSON.stringify([action, body])
      if (pending?.fingerprint !== fingerprint) pending = { fingerprint, key: crypto.randomUUID() }
    }
    const ticket = write ? pending : undefined
    const options = { showErrorMessage: false }
    function request(route: keyof Api) {
      if (route === 'scope') return http.scope(options)
      if (route === 'edit' || route === 'review' || route === 'authorize') {
        if (!ticket) throw new DesignFailure('M02.Key')
        return http[route](body, { ...options, headers: { 'Idempotency-Key': ticket.key } })
      }
      return http[route](body, options)
    }
    const result = await request(action).catch((error) => {
      throw denied(error?.response?.data, error?.response?.status)
    })
    if (!result.success || result.data == null) throw denied(result)
    if (ticket && ticket === pending) pending = undefined
    return result.data as Api[K][1]
  }
}
