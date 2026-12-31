export type Row = Record<string, string | number | boolean | null>
export interface Reply {
  code: string
  id: string
  version: number
  detail: string
}
export interface Input {
  op: string
  id?: string
  version?: number
  name?: string
  value?: string
  units?: number
  bonus?: number
  budget?: number
  rate?: number
  limit?: number
  miss?: number
  start?: string
  end?: string
  period?: string
  level?: string
  store?: string
}
export interface Result {
  actor: string
  role: string
  owner: string
  members: Row[]
  notices: Row[]
  bindings: Row[]
  designs: Row[]
  campaigns: Row[]
  entries: Row[]
  policies: Row[]
  wallets: Row[]
  ledger: Row[]
  audit: Row[]
  differences: Row[]
}
export class Session {
  private epoch = 0
  private token = ''
  private prior?: { body: string; key: string }
  reset() {
    this.epoch++
    this.prior = undefined
    const old = this.token
    this.token = ''
    if (old) void fetch('/logout', { method: 'POST', headers: { Authorization: 'Bearer ' + old } }).catch(() => {})
  }
  async login(name: string, proof: string) {
    this.reset()
    const current = this.epoch
    const r = await fetch('/session/' + name, { method: 'POST', headers: { 'X-Lab': proof } })
    if (!r.ok) throw Error('无法建立隔离会话')
    const jwt = (await r.json()).jwt
    if (current !== this.epoch) return false
    this.token = jwt
    return true
  }
  async send<T>(path: string, payload: Input | { member: string; page: number }): Promise<T | undefined> {
    const current = this.epoch
    const body = JSON.stringify(payload)
    const key = this.prior?.body === body ? this.prior.key : crypto.randomUUID()
    if (path === 'execute') this.prior = { body, key }
    const response = await fetch('/api/desk/' + path, {
      method: 'POST',
      headers: { Authorization: 'Bearer ' + this.token, 'Content-Type': 'application/json', 'Idempotency-Key': key },
      body,
    })
    if (current !== this.epoch) return
    if ([401, 403].includes(response.status)) {
      this.reset()
      throw Error('会话失效或无权访问')
    }
    const data = await response.json()
    if (current !== this.epoch) return
    if (!response.ok) throw Error(data.code + ' · ' + response.headers.get('x-trace-id'))
    if (path === 'execute') this.prior = undefined
    return data
  }
}
