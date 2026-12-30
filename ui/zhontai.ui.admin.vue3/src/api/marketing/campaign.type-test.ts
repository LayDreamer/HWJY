// Compile-only examples for vue-tsc. No test requests execute.
import type { CampaignDesignApi } from './CampaignDesign'

export function verifyCampaignContract(api: CampaignDesignApi) {
  const options = { headers: { 'Idempotency-Key': '01234567-89ab-cdef-8123-456789abcdef' } }
  const data = { expectedOrgId: '100', id: '9007199254740993', revision: 2 }
  void api.edit({ ...data, action: 'submit' }, options)
  void api.review({ ...data, action: 'approve' }, options)
  void api.authorize({ ...data, userId: '101', action: 'revoke' }, options)
  // @ts-expect-error Every edit requires a header.
  void api.edit({ ...data, action: 'submit' })
  // @ts-expect-error An empty header object cannot acknowledge review.
  void api.review({ ...data, action: 'approve' }, { headers: {} })
  // @ts-expect-error The authorization key must be a string.
  void api.authorize({ ...data, userId: '101', action: 'revoke' }, { headers: { 'Idempotency-Key': 5 } })
  // @ts-expect-error IDs must never cross the transport as numbers.
  void api.preview({ ...data, id: 901 })
  // @ts-expect-error Revision is an integer, not a string.
  void api.preview({ ...data, revision: '2' })
}
