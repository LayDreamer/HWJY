export function orderFilter(order: string, line: string, product: string, bottle: string, mode: string) {
  if (!order && (line || mode)) throw new Error('请先指定销售单号')
  if (bottle && !/^[a-f0-9]{64}$/i.test(bottle)) throw new Error('请输入完整的实物摘要')
  return { order, line, product, bottle: bottle.toUpperCase(), mode }
}

const reasons: Record<string, string> = {
  Observed: '未退', ResaleReview: '退回再售待核', QueryOriginal: '外部结果未知，先查原单', OpenedReview: '开瓶待核', RedeemedReview: '已核销待核',
  ReceivedReview: '已到账待核', ClaimedReview: '已领取待核', FrozenReview: '冻结待核', Voided: '已失效',
  QualificationLost: '资格失效', MissingBasis: '缺少依据', BalanceReview: '余额不足待核', DeliveryPending: '等待投影',
}
export const reviewLabel = (reason: string) => reasons[reason] ?? '待人工核实'
