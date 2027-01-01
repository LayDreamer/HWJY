<template>
  <section class="layout-padding">
    <main v-loading="loading" class="layout-padding-auto layout-padding-view campaign">
      <header class="bar">
        <div>
          <h2>{{ titles[mode] }}</h2>
          <span class="badge">本地隔离 · 仅模拟投放</span>
        </div>
        <div v-if="!editing">
          <el-button @click="refresh">刷新</el-button>
          <el-button v-if="can('edit') && design" type="primary" @click="edit()">＋ {{ template ? '新增模板' : '创建活动' }}</el-button>
        </div>
      </header>
      <el-alert v-if="error" type="error" :title="error" @close="error = ''" />
      <Wizard v-if="editing && scope" :scope="scope" :template="template" :initial="selected" @close="close" />
      <template v-else-if="scope">
        <div v-if="template" class="tiles four">
          <button v-for="(name, key) in plays" :key="key" :class="{ chosen: play === key }" @click="filterPlay(String(key))">
            <b>{{ name }}</b>
            <p>{{ descriptions[key] }}</p>
            <span v-if="rows.find((r) => r.card.plan.play === key)" @click.stop="preview(key)">效果预览 ↗</span>
          </button>
        </div>
        <div class="metrics">
          <div>
            {{ template ? '模板总数' : opening ? '有效开瓶' : '活动总数' }}<b>{{ total }}</b>
          </div>
          <template v-if="!opening"
            ><div v-for="(n, status) in counts" :key="status">
              {{ status }}<b>{{ n }}</b>
            </div></template
          >
          <template v-else
            ><div>去重口径<b>同一活动 · 同一实物一次</b></div>
            <div>数据范围<b>汉武活动 · 合成参与</b></div></template
          >
        </div>
        <div class="box">
          <div class="bar filters">
            <el-select v-if="template" v-model="area" clearable placeholder="全部区域" @change="reload"
              ><el-option v-for="region in new Set(scope.batches.map((b) => b.region))" :key="region" :value="region"
            /></el-select>
            <el-input v-model="search" clearable :placeholder="opening ? '活动名称、编号或参与编号' : '名称或编号'" @keyup.enter="reload" />
            <el-select v-model="state" clearable :placeholder="opening ? '奖励类型' : '全部状态'" @change="reload"
              ><el-option v-for="x in phases" :key="x" :value="x" :label="opening ? rewards[x] : x"
            /></el-select>
            <el-date-picker v-model="range" type="daterange" start-placeholder="起始日期" end-placeholder="结束日期" @change="reload" />
            <el-button type="primary" @click="reload">查询</el-button>
            <el-button @click="reset">重置</el-button>
          </div>
          <el-table v-if="opening" :data="facts" empty-text="暂无有效开瓶" stripe>
            <el-table-column label="参与 / 活动" min-width="175"
              ><template #default="{ row }"
                ><b>{{ row.fact }} · {{ row.name }}</b>
                <p>{{ row.code }} / V{{ row.revision }}</p></template
              ></el-table-column
            >
            <el-table-column label="商品 / 批次" min-width="155"
              ><template #default="{ row }"
                >{{ row.product }}
                <p>{{ row.spec }} · {{ row.batch }}</p></template
              ></el-table-column
            >
            <el-table-column label="码来源 / 实物" min-width="145"
              ><template #default="{ row }"
                >{{ row.source }} · {{ row.entry }}
                <p>{{ row.physical }} · {{ row.member }}</p></template
              ></el-table-column
            >
            <el-table-column label="经销商 / 门店" min-width="140"
              ><template #default="{ row }"
                >{{ row.dealer }}
                <p>{{ row.shop }}</p></template
              ></el-table-column
            >
            <el-table-column label="扫码时间 / 开瓶 / 参与" min-width="180"
              ><template #default="{ row }"
                >{{ date(row.time) }}
                <p>有效开瓶 · 已参与</p></template
              ></el-table-column
            >
            <el-table-column label="中奖 / 数量" min-width="120"
              ><template #default="{ row }"
                >{{ rewards[row.prize] }}
                <p v-if="row.prize !== 'miss'">估值 {{ money(row.cents) }} · 数量 {{ row.quantity }}</p></template
              ></el-table-column
            >
            <el-table-column label="领取 / 核销 / 到账" min-width="170"
              ><template #default="{ row }"
                >{{ flags(row) }}
                <p>{{ row.exception || '无异常' }}</p></template
              ></el-table-column
            >
            <el-table-column label="操作" fixed="right" width="118"
              ><template #default="{ row }"
                ><el-button link @click="inspect(row.id)">追溯</el-button>
                <el-button v-if="can('fulfill') && row.prize !== 'miss' && !row.paid" link type="primary" @click="fulfill(row)">{{
                  ops[nextOp(row)]
                }}</el-button></template
              ></el-table-column
            >
          </el-table>
          <el-table v-else :data="rows" empty-text="没有匹配的记录" stripe>
            <el-table-column :label="template ? '方案名称 / 版本' : '活动名称 / 编号'" min-width="190"
              ><template #default="{ row }"
                ><b>{{ row.card.plan.name }}</b>
                <p>{{ row.card.code }} · V{{ row.card.rev }}</p></template
              ></el-table-column
            >
            <el-table-column :label="template ? '玩法与奖项' : '活动模板'" min-width="130"
              ><template #default="{ row }"
                >{{ plays[row.card.plan.play] }}
                <p>{{ template ? rewardText(row.card) : row.card.templateName + ' V' + row.card.templateRev }}</p></template
              ></el-table-column
            >
            <template v-if="template">
              <el-table-column label="适用条件" min-width="180"
                ><template #default="{ row }"
                  >{{ row.card.plan.region }} · {{ row.card.plan.grade }}及以上
                  <p>{{ row.card.plan.intro }}</p></template
                ></el-table-column
              >
              <el-table-column label="引用 / 最近使用" min-width="140"
                ><template #default="{ row }"
                  >{{ row.card.uses }} 场
                  <p>{{ date(row.card.lastUse) }}</p></template
                ></el-table-column
              ></template
            >
            <template v-else>
              <el-table-column label="运营主体 / 覆盖门店" min-width="150"
                ><template #default="{ row }"
                  >汉武营销中台
                  <p>{{ row.card.plan.shop }}</p></template
                ></el-table-column
              >
              <el-table-column label="参与 / 中奖" min-width="104"
                ><template #default="{ row }">{{ row.totals.participants }} / {{ row.totals.awards }}</template></el-table-column
              >
              <el-table-column v-if="progress" label="领取 / 核销 / 到账" min-width="145"
                ><template #default="{ row }"
                  >{{ row.totals.claims }} / {{ row.totals.redeemed }} / {{ row.totals.paid }}
                  <p>异常 {{ row.totals.exceptions }}</p></template
                ></el-table-column
              >
              <el-table-column v-if="progress" label="占用 / 可用" min-width="144"
                ><template #default="{ row }"
                  >{{ money(row.totals.occupied) }} / {{ money(row.totals.balance) }}
                  <p>剩余 {{ row.totals.remaining }} 个结果位</p>
                  <p>到账 {{ money(row.totals.disbursed) }}</p></template
                ></el-table-column
              >
              <el-table-column v-if="!progress" label="活动周期" min-width="160"
                ><template #default="{ row }"
                  >{{ row.card.plan.start }}
                  <p>{{ row.card.plan.end }}</p></template
                ></el-table-column
              >
              <el-table-column v-if="mode === 'History'" label="创建 / 复核 / 发布" min-width="152"
                ><template #default="{ row }">{{ actors(row.card) }}</template></el-table-column
              >
            </template>
            <el-table-column label="状态" width="102"
              ><template #default="{ row }"
                ><el-tag :type="['已启用', '执行中'].includes(row.card.phase) ? 'success' : 'info'">{{ row.card.phase }}</el-tag></template
              ></el-table-column
            >
            <el-table-column label="操作" fixed="right" min-width="196"
              ><template #default="{ row }">
                <el-button link type="primary" @click="inspect(row.card.id)">详情</el-button>
                <el-button v-if="editable(row.card)" link @click="edit(row.card)">编辑</el-button>
                <el-button v-for="op in actions(row.card)" :key="op" type="primary" link @click="operate(row.card, op)">{{ ops[op] }}</el-button>
              </template></el-table-column
            >
          </el-table>
          <el-pagination v-model:current-page="page" :page-size="10" layout="total, prev, pager, next" :total="total" @current-change="refresh" />
        </div>
      </template>
      <el-drawer v-model="drawer" size="min(1000px,95vw)" :title="detail?.row.card.plan.name + ' · 配置与追溯'" destroy-on-close>
        <div v-if="detail" class="split">
          <div>
            <h3>{{ detail.row.card.code }} · {{ detail.row.card.phase }}</h3>
            <p v-if="detail.row.card.template">{{ detail.row.card.templateName }} · 冻结引用 V{{ detail.row.card.templateRev }}</p>
            <p>创建 / 复核 / 发布 {{ actors(detail.row.card) }}</p>
            <p v-if="detail.references.length">引用活动 {{ detail.references.join('、') }}</p>
            <el-select v-model="version"
              ><el-option v-for="(_, i) in detail.versions" :key="i" :label="'配置版本 V' + (i + 1)" :value="i"
            /></el-select>
            <Summary :p="detail.versions[version]" />
            <p>
              参与 {{ detail.row.totals.participants }} · 中奖 {{ detail.row.totals.awards }} · 占用 {{ money(detail.row.totals.occupied) }} ·
              已模拟到账 {{ money(detail.row.totals.disbursed) }}
            </p>
            <p v-if="related.length">参与及奖励 {{ relatedSummary() }}</p>
            <p v-for="f in related.filter((f) => f.exception)" :key="f.fact">{{ f.fact }} · {{ f.exception }}</p>
            <h4>审批及操作记录</h4>
            <el-timeline
              ><el-timeline-item v-for="ev in detail.events" :key="ev.receipt.trace" :timestamp="date(ev.time)">
                <b>{{ ops[ev.op] }} · V{{ ev.revision }}</b> {{ ev.before }} → {{ ev.after }}
                <p>{{ ev.actor }} · {{ ev.reason }} {{ ev.receipt.decision }}</p>
                <small>{{ ev.receipt.trace }}</small>
              </el-timeline-item></el-timeline
            >
          </div>
          <Phone :plan="detail.versions[version]" />
        </div>
      </el-drawer>
      <el-dialog v-model="scanVisible" title="模拟参与 · 仅合成实物" width="450px">
        <div class="formgrid">
          <label
            >合成会员<el-select v-model="member"
              ><el-option v-for="m in scope?.members" :key="m.id" :value="m.id" :label="m.id + ' · ' + m.grade" /></el-select
          ></label>
          <label
            >扫码入口<el-select v-model="entry"><el-option label="瓶盖" value="cap" /><el-option label="瓶身" value="body" /></el-select
          ></label>
          <label class="wide">合成实物编号<el-input v-model="ticket" placeholder="输入本批次测试实物编号" /></label>
        </div>
        <template #footer><el-button type="primary" :loading="loading" @click="enter">确认模拟参与</el-button></template>
      </el-dialog>
    </main>
  </section>
</template>
<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import { usePageLogin } from '/@/utils/pageLogin'
import {
  operations,
  type OpsScope,
  type CampaignCard,
  type CampaignList,
  type CampaignRow,
  type CampaignDetail,
  type OpeningList,
  type CampaignFact,
  type CampaignResult,
  type CampaignRequest,
} from '/@/api/marketing/campaign210'
import { titles, ops, money, date, plays, rewards } from './model'
import Wizard from './Wizard.vue'
import Phone from './Phone.vue'
import Summary from './Summary.vue'
const props = defineProps<{ mode: keyof typeof titles }>()
const template = props.mode === 'Templates',
  design = template || props.mode === 'Studio',
  opening = props.mode === 'Openings',
  progress = props.mode === 'Progress'
const descriptions: Record<string, string> = {
  cash: '固定金额 · 按份投放',
  coupon: '限期使用 · 指定门店',
  bottle: '同款兑换 · 到店领取',
  combo: '红包和券共池 · 单次一项',
}
const phases = opening
  ? Object.keys(rewards)
  : template
    ? ['草稿', '已启用', '已停用', '已删除']
    : ['草稿', '待审批', '预算复核', '已驳回', '待发布', '待生效', '执行中', '已暂停', '已终止', '已结束', '待结算', '已结算']
const scope = ref<OpsScope>(),
  loading = ref(false),
  error = ref(''),
  editing = ref(false),
  selected = ref<CampaignCard>(),
  drawer = ref(false)
const rows = ref<CampaignRow[]>([]),
  facts = ref<CampaignFact[]>([]),
  detail = ref<CampaignDetail>(),
  version = ref(0),
  related = ref<CampaignFact[]>([])
const counts = ref<Record<string, number>>({}),
  page = ref(1),
  total = ref(0),
  state = ref(''),
  play = ref(''),
  search = ref(''),
  range = ref<Date[]>()
const scanVisible = ref(false),
  entry = ref('cap'),
  ticket = ref(''),
  member = ref('')
const area = ref('')
const api = operations(),
  org = computed(() => scope.value?.org)
const current = usePageLogin(() => {
  scope.value = undefined
  editing.value = drawer.value = scanVisible.value = false
  error.value = '账号已变化，请刷新'
})
const can = (x: string) => scope.value?.actions.includes(x)
const actors = (c: CampaignCard) => [c.owner, c.reviewer, c.publisher].map((x) => (x ? '…' + x.slice(-5) : '—')).join(' / ')
const rewardText = (c: CampaignCard) => c.plan.prizes.map((a) => rewards[a.kind] + money(a.priceCents)).join(' / ')
function editable(c: CampaignCard) {
  return (
    design &&
    can('edit') &&
    scope.value?.actor === c.owner &&
    (template ? c.phase !== '已删除' : ['草稿', '待审批', '待发布', '预算复核', '已驳回'].includes(c.phase))
  )
}
function actions(c: CampaignCard) {
  const list: string[] = []
  const user = scope.value?.actor
  if (can('edit') && c.phase !== '已删除' && !progress) list.push('copy')
  if (template && editable(c)) {
    list.push(c.phase === '已启用' ? 'disable' : 'enable')
    if (!c.uses && c.phase !== '已启用') list.push('delete')
  }
  if (progress && user !== c.owner) {
    if (can('review') && c.phase === '待审批') list.push('approve', 'reject')
    if (can('review') && c.phase === '预算复核') list.push('reject')
    if (can('release') && user !== c.reviewer) {
      const choices: Record<string, string[]> = {
        待发布: ['publish'],
        待生效: ['terminate'],
        执行中: ['pause', 'terminate'],
        已暂停: ['resume', 'terminate'],
        已终止: ['settle'],
        已结束: ['settle'],
        待结算: ['settle'],
      }
      list.push(...(choices[c.phase] || []))
    }
  }
  if (progress && can('scan') && c.phase === '执行中') list.push('scan')
  return list
}
async function safely(fn: () => Promise<void>) {
  if (!current() || loading.value) return
  loading.value = true
  error.value = ''
  try {
    await fn()
    current()
  } catch (e) {
    if (e !== 'cancel' && e !== 'close') {
      error.value = e instanceof Error ? e.message : '授权或服务异常，请刷新重试'
      ElMessage.error(error.value)
    }
  } finally {
    loading.value = false
  }
}
async function load() {
  scope.value = await api<OpsScope>('scope')
  const q = {
    org: org.value,
    kind: template ? 'template' : 'campaign',
    page: page.value,
    size: 10,
    state: state.value || '',
    search: search.value,
    scenario: play.value,
    region: area.value || '',
    from: range.value?.[0]?.toISOString().slice(0, 19).replace('T', ' '),
    until: range.value?.[1] ? new Date(range.value[1].getTime() + 86400000).toISOString().slice(0, 19).replace('T', ' ') : undefined,
  }
  if (opening) {
    const data = await api<OpeningList>('facts', q)
    facts.value = data.rows
    total.value = data.total
  } else {
    const data = await api<CampaignList>('list', q)
    rows.value = data.rows
    counts.value = data.counts
    total.value = data.total
  }
}
const refresh = () => safely(load)
function filterPlay(key: string) {
  play.value = play.value === key ? '' : key
  reload()
}
function reload() {
  page.value = 1
  void refresh()
}
function reset() {
  area.value = ''
  search.value = state.value = play.value = ''
  range.value = undefined
  reload()
}
function edit(c?: CampaignCard) {
  selected.value = c
  editing.value = true
}
function close() {
  editing.value = false
  reset()
}
function preview(k: string) {
  const row = rows.value.find((r) => r.card.plan.play === k)
  if (row) inspect(row.card.id)
}
function inspect(id: string) {
  void safely(async () => {
    const d = await api<CampaignDetail>('detail', { org: org.value, id })
    related.value = can('facts') && d.row.card.kind === 'campaign' ? (await api<OpeningList>('facts', { org: org.value, id, size: 100 })).rows : []
    version.value = d.versions.length - 1
    detail.value = d
    drawer.value = true
  })
}
async function command(c: CampaignCard, action: string, op: string, extra: Partial<CampaignRequest> = {}) {
  if (!current()) return
  const r = await api<CampaignResult>(action, { org: org.value, id: c.id, stamp: c.stamp, product: c.plan.item?.product, op, ...extra })
  ElMessage.success(ops[op] + '成功 · ' + (r.fact || r.phase))
  scanVisible.value = false
  await load()
}
function operate(c: CampaignCard, op: string) {
  if (op === 'scan') {
    selected.value = c
    ticket.value = ''
    member.value = scope.value?.members[0]?.id || ''
    scanVisible.value = true
    return
  }
  void safely(async () => {
    const extra: Partial<CampaignRequest> = {}
    if (op === 'copy') extra.code = (await ElMessageBox.prompt('输入新编号', '复制' + c.code, { inputValue: template ? 'FA-' : 'HD-' })).value
    else if (['reject', 'pause', 'terminate'].includes(op))
      extra.reason = (await ElMessageBox.prompt('请输入原因', ops[op] + ' · ' + c.code, { inputPattern: /\S/ })).value
    else await ElMessageBox.confirm('确认' + ops[op] + '「' + c.plan.name + '」V' + c.rev + '？', '本机隔离操作')
    await command(c, ['approve', 'reject'].includes(op) ? 'review' : progress ? 'release' : 'edit', op, extra)
  })
}
function enter() {
  void safely(() => command(selected.value!, 'scan', 'scan', { ticket: entry.value + ':' + ticket.value.trim(), member: member.value }))
}
const nextOp = (f: CampaignFact) => (!f.claimed ? 'claim' : !f.redeemed ? 'redeem' : 'pay')
const flags = (f: CampaignFact) => (f.prize === 'miss' ? '不适用' : [f.claimed, f.redeemed, f.paid].map((x) => (x ? '是' : '否')).join(' / '))
function fulfill(f: CampaignFact) {
  void safely(async () => {
    await ElMessageBox.confirm('确认' + ops[nextOp(f)] + ' ' + f.fact + '？', '只记模拟状态')
    const d = await api<CampaignDetail>('detail', { org: org.value, id: f.id })
    await command(d.row.card, 'fulfill', nextOp(f), { fact: f.fact })
  })
}
onMounted(refresh)
const relatedSummary = () => related.value.map((f) => f.fact + ' ' + rewards[f.prize]).join('、')
</script>
<style lang="scss">
@use './studio';
</style>
