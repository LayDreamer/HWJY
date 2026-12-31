<script setup lang="ts">
import { computed, onBeforeUnmount, onDeactivated, onMounted, ref, watch } from 'vue'
import { ElMessage } from 'element-plus'
import { loginScope, onLoginChange } from '/@/utils/loginScope'
import { useUserInfo } from '/@/stores/userInfo'
import { execute, options, read, type Option, type Request } from '/@/api/workspace'
import type { Input, Result, Row } from '../engagement/session'
import { OperationError } from '../stocktake/session'

defineOptions({ name: 'marketingWorkspace' })
const user = useUserInfo()
const roles: Record<string, string> = {
  member: '我的会员',
  dealer: '经销商',
  manager: '运营管理',
  editor: '活动编辑',
  reviewer: '审批发布',
  store: '门店核销',
}
const labels: Record<string, string> = {
  members: '会员档案',
  bindings: '身份关联',
  templates: '活动模板',
  designs: '活动管理',
  campaigns: '已发布活动',
  entries: '参与记录',
  wins: '中奖记录',
  rights: '权益明细',
  redeemed: '核销记录',
  audit: '操作与异常',
  differences: '对账差异',
  wallets: '账户余额',
  ledger: '账户流水',
  notices: '我的通知',
  id: '编号',
  member: '会员编号',
  app: '关联来源',
  source: '登记来源',
  registered: '登记时间',
  grade: '等级',
  active: '有效',
  name: '名称',
  version: '版本',
  status: '状态',
  starts: '开始时间',
  ends: '结束时间',
  quota: '份数',
  cents: '面值（分）',
  budget: '预算（分）',
  phase: '发布状态',
  campaign: '活动编号',
  day: '业务日',
  outcome: '结果',
  state: '权益状态',
  kind: '类型',
  claimed: '领取时间',
  claimEnd: '领取截止',
  redeemEnd: '核销截止',
  voucher: '核销凭证',
  trace: '追踪号',
  op: '操作',
  target: '对象',
  at_utc: '记录时间',
  ref: '关联编号',
  owner: '归属',
  available: '可用',
  frozen: '冻结',
  points: '积分',
  rebate: '返利',
  stock: '余量',
  remaining: '可用预算（分）',
  held: '占用（分）',
  spent: '已用（分）',
}
const words: Record<string, string> = {
  approved: '已通过',
  pending: '待审批',
  draft: '草稿',
  live: '进行中',
  ended: '已结束',
  scheduled: '未开始',
  paused: '已暂停',
  base: '基础',
  platform: '平台账号',
  coupon: '券',
  Won: '中奖',
  Miss: '未中',
  won: '待领取',
  claimed: '已领取',
  redeemed: '已核销',
  true: '是',
  false: '否',
  wallet: '账户',
  budget: '预算',
  delivery: '消息投递',
}
const receipts: Record<string, string> = {
  create: '模板已建立',
  save: '草稿已保存',
  copy: '活动已建立，请编辑并保存',
  submit: '已提交审批',
  approve: '审核已通过',
  reject: '已退回',
  Published: '已发布',
  Scheduled: '已定时',
  Registered: '已登记并关联',
  Matched: '已登记',
  Bound: '已关联',
  Unbound: '已解除关联',
  Won: '已中奖，请领取权益',
  Miss: '未中奖',
  Claimed: '已领取',
  redeemed: '已核销',
}
const columns: Record<string, string> = {
  members: 'id source grade registered active',
  bindings: 'member app active',
  templates: 'name status version starts ends quota cents',
  designs: 'name status version starts ends quota cents',
  campaigns: 'name id phase version',
  entries: 'id campaign member day outcome',
  wins: 'id member campaign day cents state',
  rights: 'id member kind cents state claimEnd redeemEnd',
  redeemed: 'id member campaign state cents',
  notices: 'name outcome state claimEnd',
  wallets: 'owner available frozen rebate',
  ledger: 'owner points frozen rebate',
  audit: 'op status target at_utc trace',
  differences: 'kind ref',
}
const history = ['entries', 'wins', 'rights', 'redeemed']
const sections: Record<string, string[]> = {
  member: ['members', 'bindings', 'campaigns', 'notices', ...history, 'audit'],
  manager: ['members', 'bindings', ...history, 'campaigns', 'wallets', 'ledger', 'audit', 'differences'],
  editor: ['templates', 'designs', 'campaigns', 'audit'],
  reviewer: ['templates', 'designs', 'campaigns', 'audit'],
  store: ['audit'],
  dealer: ['wallets', 'ledger', 'audit'],
}
const choices = ref<Option[]>([])
const selected = ref(0)
const scope = computed(() => choices.value[selected.value])
const memberDetail = computed(() => (identity.value === 'manager' && applied.value && tab.value === 'members' ? data.value?.members[0] : undefined))
const identity = computed(() => scope.value?.identity)
const can = (op: string) => scope.value?.actions.includes(op)
const page = ref(1),
  tab = ref(''),
  filter = ref(''),
  applied = ref(''),
  busy = ref(false),
  error = ref('')
const data = ref<Result>()
const editing = ref(false),
  form = ref<Input>({ op: '' }),
  sale = ref(''),
  saleLine = ref(''),
  bottle = ref(''),
  entry = ref(''),
  voucher = ref('')
const pending = ref<{ body: Request; key: string }>()
const rows = computed<Partial<Record<string, Row[]>>>(() => {
  const d = data.value
  if (!d) return {}
  const designs = d.designs.filter((x) => Number(x.currentVersion) === 1)
  return {
    members: d.members,
    bindings: d.bindings,
    campaigns: d.campaigns,
    notices: d.notices,
    entries: d.entries,
    audit: d.audit,
    differences: d.differences,
    wallets: d.wallets,
    ledger: d.ledger,
    templates: designs.filter((x) => x.kind === 'template'),
    designs: designs.filter((x) => x.kind === 'campaign'),
    wins: d.entries.filter((x) => x.outcome === 'Won'),
    rights: d.entries.filter((x) => x.state),
    redeemed: d.entries.filter((x) => x.state === 'redeemed'),
  }
})
function display(value: unknown) {
  return words[String(value)] ?? String(value ?? '—')
}
let epoch = 0
let owner = ''
function sameLogin() {
  if (owner && owner === loginScope()) return true
  discard()
  error.value = '登录身份已变化，请重新加载授权。'
  return false
}
const unsubscribe = onLoginChange(() => {
  if (owner) sameLogin()
})
function reset() {
  epoch++
  data.value = undefined
  pending.value = undefined
  error.value = ''
  busy.value = false
  editing.value = false
  form.value = { op: '' }
  page.value = 1
  applied.value = filter.value = sale.value = saleLine.value = bottle.value = entry.value = voucher.value = ''
}
function discard() {
  owner = ''
  reset()
  choices.value = []
  selected.value = 0
  tab.value = ''
}
function failure(e: unknown) {
  if (e instanceof OperationError && e.invalidate) discard()
  error.value = e instanceof OperationError ? e.message : '业务暂不可用，请重新核对授权。'
}
async function reload() {
  discard()
  owner = loginScope()
  if (!sameLogin()) return
  const stamp = epoch
  busy.value = true
  try {
    const list = await options()
    if (epoch !== stamp || !sameLogin()) return
    choices.value = list
    await choose(0)
  } catch (e) {
    if (epoch === stamp) failure(e)
  } finally {
    if (epoch === stamp) busy.value = false
  }
}
function choose(i: number) {
  reset()
  selected.value = i
  tab.value = sections[identity.value][0]
  return refresh()
}
function request(action: Input): Request {
  const { org, subject, identity } = scope.value
  return { expectedOrgId: org, subject, identity, action }
}
async function refresh() {
  if (!sameLogin()) return
  const stamp = ++epoch
  busy.value = true
  data.value = undefined
  error.value = ''
  try {
    const result = await read({ ...request({ op: can('mine') ? 'mine' : 'desk' }), member: applied.value, page: page.value })
    if (epoch === stamp && sameLogin()) data.value = result
  } catch (e) {
    if (epoch === stamp) failure(e)
  } finally {
    if (epoch === stamp) busy.value = false
  }
}
function search(value: string) {
  filter.value = applied.value = value.trim()
  page.value = 1
  if (value && ['audit', 'differences', 'campaigns'].includes(tab.value)) tab.value = 'members'
  void refresh()
}
function turnPage(delta: number) {
  page.value += delta
  void refresh()
}
function changeTab(name: string | number) {
  tab.value = String(name)
  page.value = 1
  void refresh()
}
function version(row: Row) {
  return { id: String(row.id), version: Number(row.version) }
}
function open(row?: Row, copy = false) {
  form.value = {
    op: copy ? 'copy' : row ? 'save' : 'create',
    ...(row ? version(row) : {}),
    name: copy ? '' : String(row?.name ?? ''),
    value: copy ? 'campaign' : 'coupon',
    store: scope.value.shop,
    budget: Number(row?.budget) || 1500000,
    level: String(row?.grade || 'base'),
    period: String(row?.period || 'campaign'),
    units: Number(row?.quota ?? 1),
    rate: Number(row?.cents ?? 500),
    miss: Number(row?.misses ?? 0),
    limit: Number(row?.maxUses ?? 1),
    start: String(row?.starts ?? ''),
    end: String(row?.ends ?? ''),
  }
  editing.value = true
}
async function send(action?: Input) {
  if (busy.value || !sameLogin()) return
  if (action) {
    if (pending.value) return
    const body = request({ ...action })
    if (action.op === 'scan') {
      body.sale = sale.value
      body.line = saleLine.value
      body.bottle = bottle.value
    }
    pending.value = { body, key: crypto.randomUUID() }
  }
  if (!pending.value) return
  busy.value = true
  error.value = ''
  const stamp = ++epoch
  try {
    const receipt = await execute(pending.value.body, pending.value.key)
    if (stamp !== epoch || !sameLogin()) return
    pending.value = undefined
    if (!receipts[receipt.code]) {
      error.value = '未办理（' + receipt.code + '），请核对版本、身份或业务条件。'
      return
    }
    editing.value = false
    ElMessage.success(receipts[receipt.code])
    if (receipt.code === 'copy') tab.value = 'designs'
    if (receipt.code === 'Claimed') tab.value = 'rights'
    if (receipt.code === 'Won') tab.value = 'wins'
    entry.value = voucher.value = bottle.value = ''
    page.value = 1
    await refresh()
  } catch (e) {
    if (stamp !== epoch || !sameLogin()) return
    if (e instanceof OperationError && !e.uncertain) pending.value = undefined
    failure(e)
  } finally {
    if (epoch === stamp) busy.value = false
  }
}
watch(
  () => user.userInfos.token,
  (token) => {
    if (!token) discard()
    else if (owner) sameLogin()
  },
  { flush: 'sync' }
)
onMounted(reload)
onBeforeUnmount(() => {
  unsubscribe()
  discard()
})
onDeactivated(discard)
</script>
<template>
  <div class="layout-padding">
    <section class="layout-padding-auto workspace">
      <header>
        <div>
          <h2>会员与活动</h2>
          <small>组织 {{ scope?.org || '—' }} · 合成券验证 · 财务规则待核</small>
        </div>
        <div class="tools">
          <el-select v-if="choices.length" :model-value="selected" :disabled="busy || !!pending" aria-label="选择主体及身份" @change="choose">
            <el-option v-for="(item, i) in choices" :key="i" :value="i" :label="item.subject + ' · ' + roles[item.identity] + ' / ' + item.shop" />
          </el-select>
          <el-button :disabled="busy || !!pending" @click="reload">重载授权</el-button>
        </div>
      </header>
      <el-alert v-if="error" :title="error" type="error" :closable="false" />
      <el-button v-if="pending && !busy" @click="send()">按原键重试</el-button>
      <template v-if="scope">
        <div v-if="identity === 'manager' && !['audit', 'differences', 'campaigns'].includes(tab)" class="tools">
          <el-input v-model="filter" placeholder="输入完整会员编号" clearable maxlength="40" @keyup.enter="search(filter)" />
          <el-button :disabled="busy" @click="search(filter)">查询</el-button><el-button text @click="search('')">全部会员</el-button>
          <el-tag v-if="applied" closable @close="search('')">当前会员 {{ applied }}</el-tag>
        </div>
        <div v-if="can('redeem')" class="tools">
          <el-input v-model.trim="entry" placeholder="中奖记录编号" /><el-input v-model.trim="voucher" placeholder="会员核销凭证" show-password />
          <el-button type="primary" :disabled="!entry || !voucher || !!pending" @click="send({ op: 'redeem', id: entry, value: voucher })"
            >核销</el-button
          >
        </div>
        <el-descriptions v-if="memberDetail" class="detail" title="会员详情" border :column="2">
          <el-descriptions-item label="会员编号">{{ memberDetail.id }}</el-descriptions-item>
          <el-descriptions-item label="登记时间">{{ memberDetail.registered }}</el-descriptions-item>
          <el-descriptions-item label="等级">{{ display(memberDetail.grade) }}</el-descriptions-item>
          <el-descriptions-item label="有效关联">{{
            data?.bindings
              .filter((row) => row.active)
              .map((row) => display(row.app))
              .join('、') || '暂无'
          }}</el-descriptions-item>
        </el-descriptions>
        <el-tabs :model-value="tab" @update:model-value="changeTab">
          <el-tab-pane v-for="name in sections[identity]" :key="name" :name="name" :disabled="busy || !!pending" :label="labels[name]" />
        </el-tabs>
        <div class="tools">
          <small v-if="identity === 'manager' && ['audit', 'differences', 'campaigns'].includes(tab)">当前主体全部记录，不受会员筛选影响</small>
          <el-button
            v-if="can('register') && tab === 'members' && page === 1 && data && !data.members.length"
            type="primary"
            @click="send({ op: 'register' })"
            >登记并关联本人</el-button
          >
          <el-button v-if="can('create') && tab === 'templates'" type="primary" @click="open()">新建模板</el-button>
          <template v-if="tab === 'campaigns' && can('scan')"
            ><el-input v-model.trim="sale" placeholder="销售原单号" /><el-input v-model.trim="saleLine" placeholder="多行销售行号（单行留空）" /><el-input v-model.trim="bottle" placeholder="实物凭据（64 位）"
          /></template>
          <span v-if="tab === 'differences'">核对账户、活动预算和消息投递。差异仅供复核。</span>
          <el-button :disabled="busy" @click="refresh">刷新记录</el-button>
        </div>
        <el-table v-loading="busy" :data="rows[tab] || []" empty-text="本页暂无记录" stripe>
          <el-table-column
            v-for="field in columns[tab]?.split(' ')"
            :key="field"
            :label="labels[field]"
            :min-width="['id', 'member', 'starts', 'ends', 'registered', 'at_utc', 'trace'].includes(field) ? 190 : 105"
          >
            <template #default="{ row }">{{ display(row[field]) }}</template>
          </el-table-column>
          <el-table-column v-if="identity === 'member' && tab === 'rights'" label="本人核销凭证" min-width="220" prop="voucher" />
          <el-table-column
            v-if="
              ['templates', 'designs'].includes(tab) ||
              (tab === 'members' && identity === 'manager') ||
              (tab === 'bindings' && (can('bind') || can('unbind'))) ||
              (tab === 'campaigns' && can('scan')) ||
              (tab === 'wins' && can('claim'))
            "
            label="办理"
            fixed="right"
            min-width="185"
          >
            <template #default="{ row }">
              <template v-if="tab === 'members' && identity === 'manager'"
                ><el-button link type="primary" @click="search(row.id)">查看详情</el-button></template
              >
              <template v-if="tab === 'bindings' && can(row.active ? 'unbind' : 'bind')"
                ><el-button link type="primary" @click="send({ op: row.active ? 'unbind' : 'bind', id: row.member })">{{
                  row.active ? '解除关联' : '关联本人'
                }}</el-button></template
              >
              <template v-if="tab === 'templates' || tab === 'designs'">
                <el-button v-if="can('copy') && tab === 'templates' && row.status === 'approved'" link type="primary" @click="open(row, true)"
                  >创建活动</el-button
                >
                <span v-if="row.status === 'draft' && !row.starts">请补齐时间</span>
                <el-button v-if="can('save') && row.status === 'draft'" link type="primary" @click="open(row)">编辑</el-button>
                <el-button
                  v-if="can('submit') && row.status === 'draft' && row.starts && row.ends"
                  link
                  type="primary"
                  @click="send({ op: 'submit', ...version(row) })"
                  >提交审批</el-button
                >
                <el-button v-if="can('approve') && row.status === 'pending'" link type="primary" @click="send({ op: 'approve', ...version(row) })"
                  >审核通过</el-button
                >
                <el-button v-if="can('reject') && row.status === 'pending'" link @click="send({ op: 'reject', ...version(row) })">退回</el-button>
                <el-button
                  v-if="can('publish') && row.status === 'approved' && tab === 'designs'"
                  link
                  type="primary"
                  @click="send({ op: 'publish', ...version(row) })"
                  >发布活动</el-button
                >
              </template>
              <el-button
                v-if="tab === 'campaigns' && can('scan')"
                link
                type="primary"
                :disabled="!sale || bottle.length !== 64"
                @click="send({ op: 'scan', ...version(row), value: sale })"
                >参加活动</el-button
              >
              <el-button v-if="tab === 'wins' && can('claim') && row.state === 'won'" link type="primary" @click="send({ op: 'claim', id: row.id })"
                >领取权益</el-button
              >
            </template></el-table-column
          ></el-table
        >
        <footer>
          第 {{ page }} 页 · 每页读取最多 50 条原始记录，按当前分类显示
          <el-button :disabled="busy || page === 1" @click="turnPage(-1)">上一页</el-button>
          <el-button :disabled="busy || page >= 1000" @click="turnPage(1)">下一页</el-button>
        </footer>
      </template>
      <el-dialog
        v-model="editing"
        :title="form.op === 'create' ? '新建模板' : form.op === 'copy' ? '创建活动' : '编辑草稿'"
        width="min(560px,95vw)"
        destroy-on-close
      >
        <el-form label-width="112px">
          <el-alert v-if="form.op === 'copy'" title="创建后请重新设置活动起止时间，保存后再提交审批。" type="info" :closable="false" />
          <el-form-item label="名称"><el-input v-model.trim="form.name" maxlength="36" placeholder="名称" /></el-form-item>
          <template v-if="form.op !== 'copy'">
            <el-form-item label="开始时间"
              ><el-date-picker v-model="form.start" type="datetime" placeholder="北京时间起" value-format="YYYY-MM-DD HH:mm:ss"
            /></el-form-item>
            <el-form-item label="结束时间"
              ><el-date-picker v-model="form.end" type="datetime" placeholder="北京时间止" value-format="YYYY-MM-DD HH:mm:ss"
            /></el-form-item>
            <el-form-item label="合成券数量"><el-input-number v-model="form.units" :min="1" :max="10000" /></el-form-item>
            <el-form-item label="面值（分）"><el-input-number v-model="form.rate" :min="1" :max="1500000" /></el-form-item>
            <el-form-item label="未中奖份数"><el-input-number v-model="form.miss" :min="0" :max="10000" /></el-form-item>
            <el-form-item label="参与上限"><el-input-number v-model="form.limit" :min="1" :max="10000" /></el-form-item>
            <small>仅限当前门店 {{ scope?.shop }} · 测试预算 {{ form.budget }} 分 · {{ display(form.level) }}等级</small>
          </template></el-form
        >
        <el-alert v-if="error" :title="error" type="error" :closable="false" />
        <template #footer
          ><el-button @click="editing = false">取消</el-button
          ><el-button
            type="primary"
            :loading="busy"
            :disabled="!form.name || !!pending || (form.op !== 'copy' && (!form.start || !form.end))"
            @click="send(form)"
            >保存</el-button
          ></template
        >
      </el-dialog>
    </section>
  </div>
</template>
<style scoped>
.workspace {
  padding: 22px;
  overflow: auto;
  background: var(--el-bg-color);
  color: var(--el-text-color-primary);
}
header,
footer,
.tools {
  display: flex;
  align-items: center;
  gap: 12px;
  flex-wrap: wrap;
  margin-bottom: 16px;
}
header {
  justify-content: space-between;
  border-bottom: 1px solid var(--el-border-color-lighter);
}
header h2 {
  font-size: 21px;
  font-weight: 600;
  margin: 0 0 6px;
}
header > div {
  margin-bottom: 16px;
}
small,
footer {
  color: var(--el-text-color-secondary);
  font-size: 13px;
}
.tools .el-select {
  width: 264px;
}
.tools .el-input {
  width: 255px;
}
footer {
  justify-content: flex-end;
  margin-top: 20px;
}
</style>
