<template>
  <div class="bar">
    <div>
      <b>{{ code || '新建' }} · {{ p.name || '未命名' }}</b>
      <small>{{ saved ? 'V' + saved.rev + ' · ' + saved.phase : '尚未保存' }} {{ dirty ? '· 有改动' : '' }}</small>
    </div>
    <div><el-button @click="back">返回列表</el-button><el-button type="primary" :loading="busy" @click="run(save)">保存草稿</el-button></div>
  </div>
  <div v-if="!template" class="box steps">
    <div v-for="name in ['选择营销对象', '配置活动政策', '预演与发布']" :key="name">{{ name }}</div>
    <button v-for="(name, i) in steps" :key="name" :class="{ active: i + 1 === step }" @click="move(i + 1)">
      <i>{{ i + 1 }}</i
      >{{ name }}
    </button>
  </div>
  <el-alert v-if="error" :title="error" type="error" @close="error = ''" />
  <div class="split">
    <div class="box">
      <div class="bar">
        <h3>{{ template ? '方案定义' : steps[step - 1] }}</h3>
        <el-tag>{{ template ? '不绑定投放库存' : '第 ' + step + ' 步 / 9' }}</el-tag>
      </div>
      <template v-if="template || step === 1">
        <div class="formgrid">
          <label>{{ template ? '模板' : '活动' }}编号<el-input v-model="code" :readonly="!!saved" :placeholder="template ? 'FA-' : 'HD-'" /></label>
          <label v-if="template"
            >玩法<el-select v-model="p.play" :disabled="!!saved" @change="changePlay"
              ><el-option v-for="(n, k) in plays" :key="k" :label="n" :value="k" /></el-select
          ></label>
        </div>
        <template v-if="!template">
          <p class="muted">选择已启用的模板。保存草稿后固定模板与版本。</p>
          <div class="tiles">
            <button v-for="t in choices" :key="t.id" :class="{ chosen: t.id === basis }" :disabled="!!saved" @click="choose(t)">
              <b>{{ plays[t.plan.play] }} · {{ t.plan.name }}</b>
              <p>{{ t.code }} V{{ t.rev }} · {{ t.plan.grade }}及以上</p>
              <small>{{ t.plan.intro }}</small>
            </button>
          </div>
          <el-empty v-if="!choices.length" description="请先在活动模板管理中创建并启用方案" />
        </template>
      </template>
      <Fields v-if="template || (step >= 2 && step <= 7)" v-model="p" :step="step" :template="template" :scope="scope" />
      <template v-if="!template && step >= 8">
        <el-alert type="info" :closable="false" title="试算与试扫只记录判断依据，不占用名额、库存和预算。" />
        <div v-if="step === 8" class="bar">
          <el-button type="primary" @click="run(() => test('calculate'))">费用试算</el-button>
          <el-select v-model="scenario"><el-option v-for="x in scope.scenarios" :key="x" :value="x" /></el-select>
          <el-button @click="run(() => test('simulate'))">试扫</el-button>
        </div>
        <div v-if="projection" class="metrics">
          <div v-for="(value, label) in indicators" :key="label">
            {{ label }}<b>{{ value }}</b>
          </div>
        </div>
        <p v-if="projection && !projection.issues.length" class="pass">已核对商品版本、区域、渠道、资格规则、单瓶上限及预算</p>
        <el-button v-for="issue in projection?.issues" :key="issue.reason" type="danger" text @click="move(Number(issue.field))"
          >{{ issue.reason }} · 返回第 {{ issue.field }} 步</el-button
        >
        <p v-if="!calculated || !simulated" class="muted">待完成 {{ calculated ? '' : '费用试算' }} {{ simulated ? '' : '有效码试扫' }}</p>
        <p v-for="event in trials.slice(0, 5)" :key="event.receipt.trace" class="result">
          {{ ops[event.op] }} {{ event.reason }} · {{ event.receipt.decision }} <small>{{ date(event.time) }}</small>
        </p>
        <template v-if="step === 9">
          <h4>{{ templateName }} V{{ basisRev }} · {{ saved?.phase }}</h4>
          <Summary :p="p" />
          <p class="muted">模拟发布须由其他人员复核和发布。超预算仅可进入预算复核。所有反向红包政策待确认。</p>
        </template>
      </template>
      <div v-if="!template" class="foot">
        <el-button :disabled="step === 1" @click="move(step - 1)">上一步</el-button>
        <el-button v-if="step < 9" type="primary" @click="move(step + 1)">下一步 · {{ steps[step] }}</el-button>
        <el-button v-else type="primary" :loading="busy" @click="run(submit)">提交复核</el-button>
      </div>
    </div>
    <Phone :plan="p" />
  </div>
</template>
<script setup lang="ts">
import { ref, computed, onMounted } from 'vue'
import { ElMessage, ElMessageBox } from 'element-plus'
import {
  operations,
  type OpsScope,
  type CampaignRequest,
  type CampaignCard,
  type CampaignDetail,
  type CampaignEvent,
  type CampaignList,
  type CampaignResult,
} from '/@/api/marketing/campaign210'
import { blank, clone, steps, plays, money, date, ops } from './model'
import Fields from './Fields.vue'
import Summary from './Summary.vue'
import Phone from './Phone.vue'
const props = defineProps<{ template: boolean; scope: OpsScope; initial?: CampaignCard }>()
const emit = defineEmits<{ close: [] }>()
const api = operations(),
  org = props.scope.org
const saved = ref(props.initial),
  code = ref(props.initial?.code || ''),
  p = ref(clone(props.initial?.plan || blank('cash')))
const step = ref(1),
  basis = ref(props.initial?.template || ''),
  basisRev = ref(props.initial?.templateRev || 0),
  templateName = ref(props.initial?.templateName || '')
const choices = ref<CampaignCard[]>([]),
  busy = ref(false),
  error = ref(''),
  scenario = ref(props.scope.scenarios[0])
const trials = ref<CampaignEvent[]>([])
const dirty = computed(() => JSON.stringify(p.value) !== JSON.stringify(saved.value?.plan))
const calculated = computed(() => !dirty.value && trials.value.some((x) => x.op === 'calculate' && x.receipt.decision === '通过'))
const simulated = computed(() => !dirty.value && trials.value.some((x) => x.op === 'simulate' && x.receipt.decision === '通过'))
const projection = computed(() => (dirty.value ? null : trials.value[0]?.receipt.cost))
const indicators = computed(() => {
  const v = projection.value!
  return {
    最高奖额: money(v.unit),
    最大奖励支出: money(v.maximum),
    奖励预算: money(p.value.budget),
    剩余预算: money(v.balance),
    奖池份数: v.awards,
    总结果位: v.slots,
    渠道上限: money(v.channel),
    其中反向红包: money(v.reverse),
    凭据可投: v.available ?? '未知',
  }
})
async function run(fn: () => Promise<void>) {
  if (busy.value) return
  busy.value = true
  error.value = ''
  try {
    await fn()
  } catch (e) {
    if (e !== 'cancel' && e !== 'close') {
      error.value = e instanceof Error ? e.message : '操作未完成，请刷新重试'
      ElMessage.error(error.value)
    }
  } finally {
    busy.value = false
  }
}
function changePlay(play: string) {
  p.value.prizes = blank(play).prizes
}
function choose(t: CampaignCard) {
  basis.value = t.id
  basisRev.value = t.rev
  templateName.value = t.plan.name
  p.value = clone(t.plan)
}
async function load(id: string) {
  const d = await api<CampaignDetail>('detail', { org, id })
  saved.value = d.row.card
  p.value = clone(saved.value.plan)
  trials.value = d.events.filter((x) => x.revision === saved.value?.rev && ['simulate', 'calculate'].includes(x.op))
}
onMounted(() =>
  run(async () => {
    if (!props.template) {
      const res = await api<CampaignList>('list', { org, kind: 'template', state: '已启用', size: 100 })
      choices.value = res.rows.map((x) => x.card)
    }
    if (props.initial) await load(props.initial.id)
  })
)
function move(to: number) {
  error.value = ''
  if (to > step.value) {
    const v = p.value
    const checks = [
      basis.value && /^HD-[A-Z0-9-]{1,32}$/.test(code.value),
      v.name && v.owner && v.intro && v.region && v.start && v.start < v.end && v.wins <= v.target,
      v.item?.product,
      v.grade && v.dealer && v.shop,
      v.prizes.every((x) => x.priceCents > 0 && x.priceCents <= v.cap) && v.offer.terms,
      v.channel.payer && (!v.channel.reverse || v.channel.amount > 0),
      v.page.title && v.page.button && v.page.tips.every(Boolean),
      (calculated.value && simulated.value) || projection.value?.issues.some((x) => x.reason.includes('超预算')),
    ]
    const i = checks.slice(0, to - 1).findIndex((x) => !x)
    if (i >= 0) {
      step.value = i + 1
      error.value = [
        '请选择模板并填写 HD- 编号',
        '核对名称、说明、目标、责任人及起止时间',
        '请选择商品',
        '请补全参与范围',
        '请核对奖项金额和单瓶上限',
        '请核对费用归属和反向红包',
        '请补全页面文案',
        '先完成本版本试算和有效码试扫',
      ][i]
      return
    }
  }
  step.value = to
}
function base(): Partial<CampaignRequest> {
  return { org, id: saved.value?.id, stamp: saved.value?.stamp, product: p.value.item?.product }
}
async function save() {
  if (!props.template && !basis.value) throw new Error('请先选模板')
  if (!code.value || !p.value.name) throw new Error('请填写编号和名称')
  if (!dirty.value) return
  const r = await api<CampaignResult>('edit', {
    ...base(),
    kind: props.template ? 'template' : 'campaign',
    code: code.value,
    op: saved.value ? 'save' : 'create',
    plan: p.value,
    template: basis.value,
    templateRev: basisRev.value,
  })
  await load(r.id)
  ElMessage.success('已保存 V' + r.rev)
}
async function test(op: string) {
  await save()
  const r = await api<CampaignResult>('trial', { ...base(), op, scenario: scenario.value })
  await load(r.id)
  ElMessage.info(ops[op] + ' · ' + r.decision)
}
async function submit() {
  await ElMessageBox.confirm('提交当前版本复核？', '确认提交')
  await save()
  const result = await api<CampaignResult>('edit', { ...base(), op: 'submit' })
  ElMessage.success(result.phase)
  emit('close')
}
async function back() {
  if (dirty.value) await ElMessageBox.confirm('离开将放弃未保存内容。', '返回列表')
  emit('close')
}
</script>
