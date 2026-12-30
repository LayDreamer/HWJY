// Compile-only contract checks. No requests are executed.
import type { StocktakeApi } from './Stocktake'
import type { CountResult } from './data-contracts'

export function verifyStocktakeContract(api: StocktakeApi, count: CountResult) {
  const options = { headers: { 'Idempotency-Key': '01234567-89ab-cdef-8123-456789abcdef' } }
  const expectedOrgId = '850802000000000001'
  const original = { id: '9007199254740993', expectedOrgId, version: 2 }
  const report = { ...original, lines: [{ mode: 'batch', unit: '瓶', quantity: 0 }], reason: '复点', evidenceRef: 'TEST-REF-01' }
  const correction: boolean | undefined = count.isCorrection
  void api.create({ expectedOrgId, plan: { productCode: '00017' } }, options)
  void api.report(report, options)
  void api.review({ ...original, decision: 'return' }, options)
  void api.precheck(original, options)
  // @ts-expect-error Creating a sheet requires an idempotency header.
  void api.create({ expectedOrgId })
  // @ts-expect-error The request header is a UUID string.
  void api.report(report, { headers: { 'Idempotency-Key': 1 } })
  // @ts-expect-error Missing header cannot advance approval.
  void api.review(original, { headers: {} })
  // @ts-expect-error Precheck creates a receipt and also requires a key.
  void api.precheck(original)
  // @ts-expect-error A missing quantity must never become zero.
  void api.report({ ...report, lines: [{ mode: 'batch', unit: '瓶' }] }, options)
  // @ts-expect-error The wire format for long IDs is text.
  void api.detail({ expectedOrgId, id: 7 })
  return correction
}
