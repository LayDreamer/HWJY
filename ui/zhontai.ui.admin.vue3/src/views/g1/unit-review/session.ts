import { computed, ref, shallowRef } from 'vue'
import { UnitReviewApi } from '/@/api/unit-review/UnitReview'
import type { ReviewBoard, ReviewCommand, ReviewDetail, ReviewReceipt, ReviewScope } from '/@/api/unit-review/data-contracts'
import { failure, label, type Operation } from './review'

type Envelope<T> = { success?: boolean; code?: string | null; data?: T | null }
type Mutation = { operation: Operation; body: ReviewCommand } | { operation: 'import'; body: { expectedOrgId: string } }
type Attempt = Mutation & { key: string; subjectId: string }
const quiet = { showErrorMessage: false }
const changed = '登录状态已变化，请重新获取授权范围'

export function reviewSession(readSession: () => string | undefined, api = new UnitReviewApi()) {
  const scope = shallowRef<ReviewScope>()
  const board = shallowRef<ReviewBoard>()
  const detail = shallowRef<ReviewDetail>()
  const busy = ref(false)
  const error = ref('')
  const receipt = ref('')
  const pending = shallowRef<Attempt>()
  const page = ref(1)
  const size = 15
  const batch = ref('')
  const source = ref('')
  const reason = ref('')
  const actions = computed(() => scope.value?.actions ?? [])
  let serial = 0
  let session: string | undefined

  function clearResults() {
    board.value = detail.value = scope.value = undefined
    receipt.value = ''
  }
  function resetFilters() {
    batch.value = source.value = reason.value = ''
    page.value = 1
  }
  function invalidate(message = '') {
    ++serial
    busy.value = false
    session = pending.value = undefined
    error.value = message
    clearResults()
    resetFilters()
  }
  function sessionChanged() {
    if (session && session !== readSession()) invalidate(changed)
  }
  function failed(code?: string | null, uncertain = false) {
    if (pending.value && (uncertain || code === 'A04.Unavailable')) {
      clearResults()
      error.value = '未确认提交结果，可用原请求重试，或重新查询后核对版本。'
      return
    }
    const saved = receipt.value && code !== 'A04.Scope'
    invalidate((saved ? '已收到成功回执，重新查询失败。' : '') + failure(code))
  }
  function check(ticket: number) {
    if (ticket !== serial) return false
    if (!session || readSession() !== session) {
      invalidate(changed)
      return false
    }
    return true
  }

  // Scope, board, detail and write recovery share one generation. No callback can restore older data.
  async function run(work: (ticket: number) => Promise<void>) {
    const ticket = ++serial
    if (!check(ticket)) return
    error.value = ''
    busy.value = true
    try {
      await work(ticket)
    } catch (e) {
      if (!check(ticket)) return
      const response = (e as { response?: { status?: number; data?: { code?: string } } })?.response
      const code = response?.data?.code
      const denied = response?.status === 401 || response?.status === 403
      failed(denied ? 'A04.Scope' : code, !code && (!response || (response.status ?? 0) >= 500))
    } finally {
      if (ticket === serial) busy.value = false
    }
  }

  async function result<T>(ticket: number, request: Promise<Envelope<T>>): Promise<T | undefined> {
    const result = await request
    if (!check(ticket)) return
    if (result?.success !== true || result.data == null) {
      failed(result?.code)
      return
    }
    return result.data
  }

  async function rows(ticket: number) {
    const expectedOrgId = scope.value?.orgId
    if (!expectedOrgId || !actions.value.includes('board')) return invalidate(failure('A04.Scope'))
    board.value = undefined
    const request = {
      expectedOrgId,
      batchId: batch.value || undefined,
      sourceInstance: source.value || undefined,
      reason: reason.value || undefined,
      page: page.value,
      size,
    }
    const data = await result<ReviewBoard>(ticket, api.board(request, quiet))
    if (!data || !check(ticket)) return
    if (data.items?.some((r) => r.orgId !== expectedOrgId || r.subjectId !== scope.value?.subjectId)) return invalidate(failure('A04.Scope'))
    board.value = data
  }

  async function line(ticket: number, id: string) {
    const expectedOrgId = scope.value?.orgId
    if (!expectedOrgId || !actions.value.includes('detail')) return invalidate(failure('A04.Scope'))
    const data = await result<ReviewDetail>(ticket, api.detail({ expectedOrgId, id }, quiet))
    if (!data || !check(ticket)) return
    const sameLine = (item: ReviewDetail['row']) => item?.id === id && item.orgId === expectedOrgId && item.subjectId === scope.value?.subjectId
    if (!sameLine(data.row) || data.history?.some((event) => !sameLine(event.after) || (event.before && !sameLine(event.before))))
      return invalidate(failure('A04.Scope'))
    detail.value = data
  }

  async function start() {
    if (pending.value && busy.value) return
    invalidate()
    session = readSession()
    await run(async (ticket) => {
      const data = await result<ReviewScope>(ticket, api.scope(quiet))
      if (!data || !check(ticket)) return
      if (!data.orgId || !data.subjectId) return invalidate(failure('A04.Scope'))
      scope.value = data
      await rows(ticket)
    })
  }
  async function query(next = 1) {
    if (pending.value) return
    page.value = next
    receipt.value = ''
    detail.value = undefined
    await run(rows)
  }
  async function open(id: string) {
    if (!id || pending.value) return
    detail.value = undefined
    receipt.value = ''
    await run((ticket) => line(ticket, id))
  }

  // A lost response retains only the original in-memory command, including its org, row version and key.
  async function dispatch(attempt: Attempt) {
    if (busy.value) return
    pending.value = attempt
    receipt.value = ''
    await run(async (ticket) => {
      if (!scope.value) {
        const data = await result<ReviewScope>(ticket, api.scope(quiet))
        if (!data || !check(ticket)) return
        if (data.subjectId !== attempt.subjectId || data.orgId !== attempt.body.expectedOrgId || !data.actions?.includes(attempt.operation))
          return invalidate(failure('A04.Scope'))
        scope.value = data
      }
      const options = { ...quiet, headers: { 'Idempotency-Key': attempt.key } }
      const request = attempt.operation === 'import' ? api.import(attempt.body, options) : api[attempt.operation](attempt.body, options)
      const response = await result<ReviewReceipt>(ticket, request)
      if (!response || !check(ticket)) return
      pending.value = undefined
      receipt.value = label(attempt.operation) + '成功，影响 ' + response.affected + ' 行'
      if (attempt.operation === 'import') resetFilters()
      await rows(ticket)
      if (attempt.operation !== 'import' && check(ticket)) await line(ticket, attempt.body.id!)
    })
  }
  async function submit(change: Mutation) {
    if (busy.value || pending.value) return
    if (!scope.value?.subjectId || change.body.expectedOrgId !== scope.value.orgId || !actions.value.includes(change.operation))
      return invalidate(failure('A04.Scope'))
    if (change.operation !== 'import' && (change.body.id !== detail.value?.row?.id || change.body.expectedVersion !== detail.value?.row?.version))
      return invalidate(failure('A04.Stale'))
    await dispatch({ ...change, key: crypto.randomUUID(), subjectId: scope.value.subjectId })
  }

  return {
    scope,
    board,
    detail,
    busy,
    error,
    receipt,
    actions,
    page,
    size,
    source,
    reason,
    batch,
    canRetry: computed(() => !!pending.value && !busy.value),
    retry: () => pending.value && dispatch(pending.value),
    sessionChanged,
    start,
    invalidate,
    query,
    open,
    resetFilters,
    submit,
  }
}
