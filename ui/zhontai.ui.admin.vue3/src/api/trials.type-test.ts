// Compile-only checks against the generated transport, never invoked from the UI.
import type { CodeTraceApi } from './codeTrace/CodeTrace'
import type { UnitReviewApi } from './unit-review/UnitReview'

export function verifyTrialTypes(trace: CodeTraceApi, units: UnitReviewApi) {
  const request = { expectedOrgId: '9007199254740993' }
  const options = { headers: { 'Idempotency-Key': '13fe09f0-2fae-4693-85f3-f0dfa444b93c' } }
  void trace.identify({ ...request, scene: 'M08' })
  void trace.execute(request, options)
  // @ts-expect-error A new command must bind its request key.
  void trace.execute(request)
  // @ts-expect-error Long identifiers must remain strings.
  void trace.identify({ expectedOrgId: 123 })
  void units.import(request, options)
  void units.propose(request, options)
  // @ts-expect-error A review cannot rely on default options.
  void units.review(request)
  // @ts-expect-error The key is a UUID string.
  void units.queue(request, { headers: { 'Idempotency-Key': 3 } })
  // @ts-expect-error An empty map cannot bind a receipt.
  void units.adopt(request, { headers: {} })
  // @ts-expect-error Replay must have a key too.
  void units.replay(request)
}
