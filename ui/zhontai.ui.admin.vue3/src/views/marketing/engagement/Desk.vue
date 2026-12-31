<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import { Session, type Input, type Reply, type Result, type Row } from './session'
const session = new Session()
const names: Record<string, string> = {
  manager: '运营主管',
  editor: '活动编辑',
  reviewer: '审批发布',
  alice: '会员 · 林',
  bob: '会员 · 夏',
  dealer: '经销商',
  channel: '渠道专员',
  store: '核销门店',
}
const labels: Record<string, string> = {
  members: '会员档案',
  notices: '活动通知',
  bindings: '身份关联',
  designs: '设计与版本',
  campaigns: '发布与预算',
  entries: '参与及权益',
  policies: '等级与激励规则',
  wallets: '积分账户',
  ledger: '积分及返利流水',
  audit: '操作与异常',
  differences: '对账差异',
}
const fields: Record<string, string> = {
  id: '编号',
  receipt: '回执对象',
  changeNote: '变更详情',
  source: '来源',
  registered: '注册时间 UTC',
  active: '有效',
  grade: '等级',
  member: '会员编号',
  app: '身份来源',
  kind: '类型',
  name: '名称',
  version: '版本',
  status: '状态',
  operation: '动作',
  prize: '奖品',
  quota: '总份数',
  cents: '单位分',
  maxUses: '次数上限',
  misses: '未中奖份数',
  period: '周期',
  starts: '开始',
  ends: '结束',
  currentVersion: '当前版本',
  phase: '阶段',
  budget: '批准额 / 分',
  held: '预占 / 分',
  spent: '已兑 / 分',
  remaining: '可用 / 分',
  stock: '余量',
  campaign: '活动',
  day: '参与日期',
  outcome: '结果',
  state: '权益状态',
  voucher: '核销凭证',
  evidence: '事实依据',
  claimEnd: '领取截止',
  redeemEnd: '核销截止',
  code: '规则',
  effective: '生效 UTC',
  criterion: '条件',
  points: '积分',
  bps: '返利基点',
  owner: '主体',
  available: '可用',
  frozen: '冻结',
  redeemed: '已兑付',
  rebate: '返利 / 分',
  origin: '原单',
  step: '流水类型',
  basis: '计算依据',
  at_utc: '记录时间 UTC',
  trace: '追踪号',
  op: '操作',
  target: '对象',
  actor: '经办人',
  ref: '差异对象',
}
const verbs: Record<string, string> = {
  register: '登记会员',
  bind: '绑定',
  unbind: '解绑',
  level: '配置等级',
  grade: '调整等级',
  enable: '启用',
  disable: '停用',
  rule: '配置返利积分',
  estimate: '试算返利',
  credit: '按原单累计',
  reverse: '退货冲销',
  freeze: '申请兑付',
  release: '退回冻结',
  settle: '确认兑付',
  create: '新建模板',
  copy: '复制为活动',
  duplicate: '复制模板',
  save: '保存配置',
  trial: '预算试算',
  submit: '提交审核',
  approve: '审核通过',
  reject: '退回修改',
  revise: '发起修订',
  publish: '发布',
  pause: '暂停',
  resume: '恢复',
  end: '结束',
  scan: '扫码参与',
  claim: '领取权益',
  redeem: '核销',
  query: '原单查单',
  void: '撤销权益',
}
const menus: Record<string, string[]> = {
  manager: ['members', 'bindings', 'entries', 'policies', 'wallets', 'ledger', 'differences', 'audit'],
  member: ['notices', 'members', 'bindings', 'campaigns', 'entries', 'wallets', 'ledger', 'audit'],
  editor: ['designs', 'campaigns', 'audit'],
  reviewer: ['designs', 'campaigns', 'audit'],
  channel: ['policies', 'ledger', 'wallets', 'audit'],
  dealer: ['wallets', 'ledger', 'audit'],
  store: ['audit'],
}
const ops: Record<string, string[]> = {
  manager: ['level', 'grade', 'enable', 'disable', 'rule', 'query', 'void', 'reverse', 'release', 'settle'],
  member: ['register', 'bind', 'unbind', 'scan', 'claim', 'freeze'],
  editor: ['trial', 'create', 'duplicate', 'copy', 'save', 'revise', 'submit'],
  reviewer: ['approve', 'reject', 'publish', 'pause', 'resume', 'end'],
  store: ['redeem'],
  dealer: ['freeze'],
  channel: ['estimate', 'credit'],
}
const data = ref<Result>(),
  result = ref<Reply>(),
  tab = ref(''),
  search = ref(''),
  busy = ref(false),
  message = ref(''),
  account = ref('manager'),
  proof = ref(''),
  page = ref(1)
const form = reactive({
  id: '',
  version: 1,
  name: '春日礼遇',
  value: 'coupon',
  units: 1,
  bonus: 10,
  budget: 1500000,
  rate: 500,
  limit: 1,
  miss: 0,
  start: '2026-01-01 00:00:00',
  end: '2029-01-01 00:00:00',
  level: 'base',
  period: 'campaign',
  store: 'store-a',
})
const role = computed(() => data.value?.role || '')
const rows = computed<Row[]>(() =>
  ((data.value?.[tab.value as keyof Result] as Row[]) || []).filter((row) => Object.values(row).some((v) => String(v).includes(search.value)))
)
const columns = computed(() => Object.keys(rows.value[0] || {}))
const text: Record<string, string> = {
  Won: '中奖',
  Miss: '未中奖',
  Registered: '登记完成',
  Matched: '已有会员',
  Bound: '绑定成功',
  AlreadyBound: '已关联',
  BindingConflict: '身份冲突',
  Claimed: '已领取',
  Unknown: '结果未知，请按原单查单',
  Exhausted: '额度已用完',
  Limit: '达到次数上限',
  Denied: '无权操作',
  Duplicate: '原单已处理',
  Published: '已发布',
  Stale: '版本已变化',
  Valid: '试算通过',
  draft: '草稿',
  approved: '已审核',
  pending: '待审核',
  paused: '暂停',
  live: '进行中',
  ended: '已结束',
  scheduled: '待生效',
  redeemed: '已核销',
  won: '待领取',
  claimed: '已领取',
  confirmed: '确认到账',
  failed: '发放失败',
  unknown: '待查单',
  coupon: '奖券',
  physical: '实物兑换券',
  points: '积分兑换券',
  cash: '红包',
  bottle: '再来一瓶',
  template: '模板',
  campaign: '活动',
}
function display(v: unknown) {
  return text[String(v)] || verbs[String(v)] || String(v ?? '—')
}
let generation = 0
function clear() {
  generation++
  session.reset()
  data.value = undefined
  result.value = undefined
  message.value = ''
  search.value = ''
  form.id = ''
  proof.value = ''
  form.value = ''
  page.value = 1
  busy.value = false
}
async function perform(input?: Input, login = false) {
  if (busy.value) return
  const turn = ++generation
  busy.value = true
  message.value = ''
  try {
    if (login && !(await session.login(account.value, proof.value))) return
    if (input) {
      const answer = await session.send<Reply>('execute', input)
      if (turn !== generation || !answer) return
      result.value = answer
      if (answer.id) {
        form.id = answer.id
        form.version = answer.version
      }
    }
    const next = await session.send<Result>('read', { member: '', page: page.value })
    if (turn !== generation || !next) return
    data.value = next
    if (login) {
      tab.value = menus[next.role][0]
      form.value = next.role === 'member' ? 'mini' : next.role === 'editor' ? 'coupon' : next.role === 'manager' ? 'verified' : ''
      form.version = 0
    }
  } catch (error) {
    if (turn !== generation) return
    clear()
    message.value = String(error)
  } finally {
    if (turn === generation) busy.value = false
  }
}
function act(op: string) {
  const payload: Input = { ...form, op }
  if (op === 'create' || op === 'register' || op === 'trial') payload.id = ''
  if (op === 'level') {
    payload.rate = 0
    payload.units = 0
  }
  if (op === 'copy') payload.value = 'campaign'
  if (op === 'duplicate') {
    payload.op = 'copy'
    payload.value = 'template'
  }
  if (op === 'freeze') payload.id = data.value?.owner
  void perform(payload)
}
function select(row: Row) {
  form.id = String(row.id || row.member || row.origin || row.code || '')
  form.version = Number(row.version || 0)
  if (row.voucher) form.value = String(row.voucher)
  if (row.name) form.name = String(row.name)
  if (row.prize) {
    form.value = String(row.prize)
    form.units = Number(row.quota)
    form.rate = Number(row.cents)
    form.limit = Number(row.maxUses)
    form.start = String(row.starts)
    form.end = String(row.ends)
    form.level = String(row.grade)
    form.miss = Number(row.misses)
    form.period = String(row.period)
    form.bonus = Number(row.bonus) || 10
    form.budget = Number(row.budget)
  }
}
const changes = computed(() => {
  const history = data.value?.designs.filter((r) => r.id === form.id) || []
  const now = history.find((r) => r.version === form.version)
  const before = history.find((r) => r.version === form.version - 1)
  if (!now || !before) return ''
  return Object.keys(now)
    .filter((k) => !['version', 'currentVersion'].includes(k) && now[k] !== before[k])
    .map((k) => (fields[k] || k) + ' ' + display(before[k]) + ' → ' + display(now[k]))
    .join(' · ')
})
function flip(delta: number) {
  page.value += delta
  void perform()
}
function change(name: string) {
  tab.value = name
  search.value = ''
}
</script>
<template>
  <div class="desk">
    <header>
      <div class="logo">汉</div>
      <strong>汉武数智运营平台</strong><span>营销运营台</span><small>合成数据 · 隔离验证</small>
      <template v-if="data"
        ><span>{{ names[account] }}</span
        ><el-button text @click="clear">切换身份</el-button></template
      >
    </header>
    <main v-if="!data" class="login">
      <p>营销中台 / 会员与活动</p>
      <h1>选择本次业务身份</h1>
      <el-select v-model="account" :disabled="busy" aria-label="业务身份"
        ><el-option v-for="(label, k) in names" :key="k" :label="label" :value="k"
      /></el-select>
      <el-input v-model="proof" type="password" placeholder="本次隔离环境凭证" autocomplete="off" />
      <el-button type="primary" :loading="busy" @click="perform(undefined, true)">进入工作台</el-button>
      <p v-if="message">{{ message }}</p>
    </main>
    <main v-else>
      <nav>
        <button v-for="item in menus[role]" :key="item" :class="{ on: tab === item }" @click="change(item)">{{ labels[item] }}</button>
      </nav>
      <section>
        <div class="bar">
          <div>
            <p>营销中台 / {{ names[account] }}</p>
            <h1>{{ labels[tab] }}</h1>
          </div>
          <el-input v-model="search" clearable placeholder="按编号、名称或状态筛选本页" /><el-button :loading="busy" @click="perform()"
            >刷新</el-button
          >
        </div>
        <article>
          <div class="inputs">
            <label>对象编号 / 原单<el-input v-model="form.id" placeholder="点选下方记录带入" clearable /></label>
            <label v-if="!['store', 'dealer'].includes(role)">版本<el-input-number v-model="form.version" :min="0" :controls="false" /></label>
            <template v-if="role === 'editor'">
              <label v-if="form.value === 'points'">每券积分<el-input-number v-model="form.bonus" :min="1" :controls="false" /></label>
              <label
                >审批样本<el-select v-model="form.budget"
                  ><el-option :value="1500000" label="15,000 元" /><el-option :value="1600000" label="16,000 元" /></el-select
              ></label>
              <label>活动名称<el-input v-model="form.name" /></label>
              <label
                >奖品<el-select v-model="form.value"
                  ><el-option v-for="v in ['coupon', 'bottle', 'cash', 'physical', 'points']" :key="v" :value="v" :label="display(v)" /></el-select
              ></label>
              <label>未中奖份数<el-input-number v-model="form.miss" :min="0" :controls="false" /></label>
              <label>每人上限<el-input-number v-model="form.limit" :min="1" :controls="false" /></label>
              <label
                >适用等级<el-select v-model="form.level"><el-option v-for="v in ['base', 'silver', 'gold']" :key="v" :value="v" /></el-select
              ></label>
              <label
                >计次周期<el-select v-model="form.period"
                  ><el-option label="活动期" value="campaign" /><el-option label="每天" value="day" /></el-select
              ></label>
              <label>结束时间（北京）<el-input v-model="form.end" /></label>
            </template>
            <label v-else-if="['member', 'manager', 'store'].includes(role)"
              >{{ role === 'member' ? '身份票据 / 扫码回执' : role === 'manager' ? '资格条件 / 等级' : '券凭证' }}<el-input v-model="form.value"
            /></label>
            <label v-if="['editor', 'manager'].includes(role)">开始时间（北京）<el-input v-model="form.start" /></label>
            <label v-if="['editor', 'manager', 'member', 'dealer'].includes(role)"
              >{{ role === 'editor' ? '奖品份数' : '积分数量' }}<el-input-number v-model="form.units" :min="1" :controls="false"
            /></label>
            <label v-if="['editor', 'manager'].includes(role)"
              >{{ role === 'editor' ? '奖品单价（分）' : '返利基点' }}<el-input-number v-model="form.rate" :min="0" :controls="false"
            /></label>
          </div>
          <p v-if="role === 'editor'">A 区 · P17 / OLD-01 · 零售瓶装 · 门店 A · 复制后需重新保存配置</p>
          <p v-if="role === 'manager'">新规则从版本 0 开始。等级使用 silver 或 gold，条件 verified。激励使用 sale、receipt 或 count，条件 A-1。</p>
          <p v-if="role === 'member'">登记与关联可用 mini、official、legacy。选择活动后输入合成回执 cap-101 或 bottle-101。</p>
          <p v-if="tab === 'designs' && changes">与上一版本比较 · {{ changes }}</p>
          <div class="actions">
            <el-button v-for="op in ops[role]" :key="op" :disabled="busy" :type="op === ops[role][0] ? 'primary' : 'default'" @click="act(op)">{{
              verbs[op]
            }}</el-button>
          </div>
          <div v-if="result" role="status">{{ display(result.code) }} {{ result.detail }} {{ result.id }}</div>
        </article>
        <article class="records">
          <el-table :data="rows" stripe @row-click="select">
            <el-table-column
              v-for="k in columns"
              :key="k"
              :label="fields[k] || k"
              :min-width="['id', 'origin', 'trace', 'member', 'target', 'basis', 'voucher'].includes(k) ? 300 : 130"
              ><template #default="{ row }">{{ display(row[k]) }}</template></el-table-column
            >
            <template #empty>{{ tab === 'differences' ? '当前页无差异' : '当前页暂无匹配记录' }}</template></el-table
          >
          <footer>
            <span>第 {{ page }} 页 · {{ rows.length }} 条 点击记录带入编号与版本</span
            ><el-button :disabled="busy || page === 1" @click="flip(-1)">上一页</el-button
            ><el-button :disabled="busy || rows.length < 50" @click="flip(1)">下一页</el-button>
          </footer>
        </article>
      </section>
    </main>
  </div>
</template>
<style scoped>
.desk {
  --el-color-primary: #086961;
  color: #162e37;
  background: #f1f5f6;
  min-height: 100vh;
  font:
    14px/1.5 'Microsoft Yahei',
    sans-serif;
}
header,
.bar,
.actions,
footer,
nav {
  display: flex;
  align-items: center;
  gap: 14px;
}
header {
  padding: 16px 4%;
  background: #132f39;
  color: white;
  letter-spacing: 0.5px;
}
header strong {
  font-size: 18px;
}
header small {
  margin-right: auto;
  background: #304c52;
  padding: 5px 12px;
  border-radius: 20px;
  color: #ffdc94;
}
header .el-button {
  color: white;
}
.logo {
  background: #cb9d58;
  padding: 2px 7px;
  font-size: 19px;
  font-weight: bold;
  border-radius: 6px;
}
main {
  width: 92%;
  max-width: 1560px;
  margin: auto;
}
nav {
  padding-top: 12px;
  overflow: auto;
  border-bottom: 1px solid #dae3e4;
}
nav button {
  white-space: nowrap;
  background: none;
  padding: 14px 10px;
  border: none;
  border-bottom: 3px solid transparent;
  color: #567078;
  cursor: pointer;
  font-size: 15px;
}
nav .on {
  border-color: #086961;
  color: #086961;
  font-weight: bold;
}
h1,
p {
  margin: 0;
}
h1 {
  font-size: 25px;
}
p,
footer {
  font-size: 13px;
  color: #58737e;
}
.bar {
  margin: 25px 0 18px;
}
.bar .el-input {
  margin-left: auto;
  width: 270px;
}
article,
.login {
  border: 1px solid #dee7e8;
  background: white;
  border-radius: 12px;
  padding: 21px;
  margin-bottom: 18px;
}
.inputs {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(150px, 1fr));
  gap: 14px;
  margin-bottom: 15px;
}
label:first-child {
  grid-column: span 2;
}
label {
  display: grid;
  gap: 6px;
  color: #4d646b;
  font-size: 13px;
}
.el-input-number {
  width: 100%;
}
.actions {
  gap: 8px;
  flex-wrap: wrap;
  margin-top: 16px;
}
.actions .el-button {
  margin: 0;
}
[role='status'] {
  padding: 12px;
  background: #e9f5f2;
  color: #136457;
  margin-top: 14px;
  border-radius: 5px;
  overflow-wrap: anywhere;
}
.records {
  padding: 8px 15px;
}
.el-table {
  cursor: pointer;
  --el-table-header-bg-color: #f1f6f6;
  --el-table-header-text-color: #425c64;
}
footer {
  padding: 14px 0;
}
footer span {
  margin-right: auto;
}
.login {
  max-width: 380px;
  display: grid;
  gap: 20px;
  margin: 10vh auto;
  padding: 38px;
}
@media (max-width: 780px) {
  header,
  .bar,
  footer {
    flex-wrap: wrap;
  }
  .inputs {
    grid-template-columns: 1fr 1fr;
  }
  .bar .el-input {
    margin-left: 0;
  }
  main {
    width: 94%;
  }
  .login {
    width: 78%;
    padding: 22px;
  }
}
</style>
