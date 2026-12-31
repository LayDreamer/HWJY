import test from 'node:test'
import assert from 'node:assert/strict'
import { orderFilter, reviewLabel } from '../src/views/marketing/channel/mkt04.ts'

test('Mkt04 长单号、商品前导零及完整瓶摘要', () => {
  const query = orderFilter('900719925474099398', '01', '00017', 'a'.repeat(64), '')
  assert.equal(query.order, '900719925474099398')
  assert.equal(query.product, '00017')
  assert.equal(query.bottle, 'A'.repeat(64))
  assert.equal(query.mode, '')
})
test('Mkt04 拒绝无原单试算与截短瓶号', () => {
  assert.throws(() => orderFilter('', '', '', '', 'line'))
  assert.throws(() => orderFilter('A', '', '', 'ABC', ''))
})
test('Mkt04 未知结果只能查单，领取和核销分开', () => {
  assert.match(reviewLabel('QueryOriginal'), /查原单/)
  assert.notEqual(reviewLabel('ClaimedReview'), reviewLabel('RedeemedReview'))
  assert.equal(reviewLabel('unexpected'), '待人工核实')
})
