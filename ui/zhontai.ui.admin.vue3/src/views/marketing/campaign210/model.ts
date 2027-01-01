import type { CampaignPlan, DesignPrize } from '/@/api/marketing/campaign210'
export const titles = { Studio: '活动配置中心', Templates: '活动模板管理', History: '活动历史', Progress: '活动进程', Openings: '开瓶明细' }
export const plays: Record<string, string> = { cash: '开瓶红包', coupon: '奖券', bottle: '再来一瓶', combo: '标准组合' }
export const rewards: Record<string, string> = { cash: '红包', coupon: '奖券', bottle: '再来一瓶', physical: '实物', points: '积分', miss: '未中奖' }
export const steps = ['选模板', '定目标', '选商品', '定资格', '配奖励', '配渠道', '配页面', '试算试扫', '确认发布']
export const screens = ['活动首页', '中奖', '未中奖', '奖励发完', '活动暂停']
export const ops: Record<string, string> = {
  create: '新增',
  copy: '复制',
  save: '保存草稿',
  enable: '启用',
  disable: '停用',
  delete: '删除',
  calculate: '费用试算',
  simulate: '试扫',
  submit: '提交复核',
  approve: '审批通过',
  reject: '驳回',
  publish: '发布',
  pause: '暂停',
  resume: '恢复',
  terminate: '终止',
  settle: '核对结算',
  scan: '模拟参与',
  claim: '模拟领取',
  redeem: '模拟核销',
  pay: '模拟到账',
}
export const money = (v: number) => '¥' + (v / 100).toFixed(2)
export const date = (s: string) => (s ? new Date(s).toLocaleString('zh-CN', { timeZone: 'Asia/Shanghai' }) : '—')
export const clone = <T>(v: T): T => JSON.parse(JSON.stringify(v))
export const prize = (kind: string): DesignPrize => ({ kind, count: 1, priceCents: 0, value: 1 })
export function blank(play: string): CampaignPlan {
  return {
    name: '',
    play,
    intro: '',
    owner: '',
    start: '',
    end: '',
    region: '全部区域',
    shops: 1,
    target: 1,
    wins: 1,
    item: null,
    participant: '会员',
    grade: '普通',
    dealer: '全部经销商',
    shop: '全部门店',
    participationLimit: 1,
    winLimit: 1,
    claimLimit: 1,
    period: '活动期',
    legacy: false,
    history: '拒绝重复',
    pending: '待核阻断',
    abnormal: '拒绝',
    prizes: play === 'combo' ? [prize('cash'), prize('coupon')] : [prize(play)],
    miss: 0,
    cap: 0,
    budget: 0,
    offer: { type: '抵扣券', terms: '有效开瓶后使用', stores: '活动门店', days: 1, exchange: '同款' },
    channel: {
      dealer: 0,
      shop: 0,
      extra: 0,
      reverse: false,
      amount: 0,
      tier: '门店',
      condition: '有效参与',
      range: '活动范围',
      payer: '运营主体',
      budget: 0,
      product: '',
    },
    page: {
      title: '开瓶有喜，好礼相伴',
      intro: '开瓶扫码参与活动',
      rules: '每瓶仅可参与一次',
      button: '立即参与',
      reward: '单次至多中一项',
      material: 'poster',
      tips: ['欢迎参加', '恭喜中奖', '感谢参与', '本轮奖励已发完', '活动暂停中'],
      component: 'mobile.210.1',
    },
  }
}
