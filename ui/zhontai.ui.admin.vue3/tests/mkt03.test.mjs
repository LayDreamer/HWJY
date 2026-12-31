import assert from 'node:assert/strict'
import test from 'node:test'
import { draft, prepare } from '../src/views/marketing/channel/orders.ts'

const line = { ...draft('L1'), taskId: '999999999999999993', version: 4, refOrder: 'S01', refLine: 'L3', codes: 'BOT-01，BOT-02' }
test('订单行保留长任务号、原单行和完整逐瓶码', () => {
  const rows = prepare('return', [line, { ...line, line: 'L2', taskId: '999999999999999994', refLine: 'L4' }])
  assert.equal(rows[0].taskId, line.taskId)
  assert.equal(rows[1].refLine, 'L4')
  assert.deepEqual(rows[0].aliases, ['BOT-01', 'BOT-02'])
})
test('重复行、重复实物、缺失原行拒绝提交', () => {
  assert.throws(() => prepare('return', [line, line]))
  assert.throws(() => prepare('return', [{ ...line, codes: 'BOT-01 BOT-01' }]))
  assert.throws(() => prepare('sale', [{ ...line, refLine: '' }]))
})
test('候选期初只从盘点任务读取，忽略先前录入的原单与瓶码', () => {
  assert.deepEqual(prepare('opening', [line])[0], { taskId: line.taskId, version: 4, line: 'L1', refOrder: '', refLine: '', aliases: [] })
})
