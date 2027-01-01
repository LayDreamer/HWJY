<template>
  <div class="formgrid">
    <template v-if="step === 2 || template">
      <label>{{ template ? '模板' : '活动' }}名称<el-input v-model="p.name" maxlength="80" placeholder="输入名称" /></label>
      <label>适用区域<el-input v-model="p.region" /></label>
      <label class="wide">说明与投放条件<el-input v-model="p.intro" maxlength="500" /></label>
      <template v-if="!template">
        <label v-for="(name, key) in dates" :key="key"
          >{{ name }} · 北京时间<el-date-picker v-model="p[key]" type="datetime" value-format="YYYY-MM-DD HH:mm:ss" :clearable="false"
        /></label>
        <label>业务责任人<el-input v-model="p.owner" /></label>
        <label v-for="(name, key) in goals" :key="key">{{ name }}<el-input-number v-model="p[key]" :min="1" :precision="0" /></label> </template
    ></template>
    <template v-if="step === 3">
      <div class="wide bar">
        <el-input v-model="keyword" clearable maxlength="60" placeholder="查询商品名称、编码或规格" @keyup.enter="search" /><el-button
          :loading="loading"
          @click="search"
          >查询商品</el-button
        >
      </div>
      <el-alert v-if="message" class="wide" :closable="false" :title="message" type="warning" />
      <div class="wide tiles">
        <button v-for="row in products" :key="row.id" :class="{ chosen: p.item?.product === row.id }" @click="select(row.id)">
          <b>{{ row.name }}</b>
          <p>{{ row.spec }} · {{ row.unitName }}</p>
          <small>{{ row.id }} · V{{ row.revision }}</small>
        </button>
      </div>
      <template v-if="p.item">
        <strong class="wide">{{ p.item.name }} · {{ p.item.spec }} · {{ p.item.unit }} · V{{ p.item.revision }} · {{ p.item.product }}</strong>
        <label
          >核准批次<el-select :model-value="allocation ? keyOf(allocation) : undefined" placeholder="无可靠凭据" @change="pick"
            ><el-option
              v-for="b in batches"
              :key="keyOf(b)"
              :label="[b.batch, b.region, b.dealer, b.shop].join(' · ')"
              :value="keyOf(b)" /></el-select
        ></label>
        <label>待投放瓶数<el-input-number v-model="p.item.quantity" :disabled="!allocation" :min="1" :precision="0" /></label>
        <el-alert
          class="wide"
          :closable="false"
          :type="allocation && capacity >= p.item.quantity && capacity > 0 ? 'info' : 'warning'"
          :title="
            allocation
              ? '合成凭据可再投 ' + capacity + ' 瓶 · ' + allocation.region + ' / ' + allocation.dealer + ' / ' + allocation.shop
              : p.item.unit !== '瓶'
                ? '待核 · 缺少包装换算和核准批次，可保存草稿，禁止投放'
                : '缺少核准批次或可投放数量，仅可保存待核草稿'
          "
        /> </template
    ></template>
    <template v-if="step === 4 || template">
      <h4 class="wide">会员资格与限次</h4>
      <label>参与主体<el-input v-model="p.participant" readonly /></label>
      <label
        >最低等级<el-select v-model="p.grade"><el-option v-for="g in grades" :key="g" :value="g" /></el-select
      ></label>
      <label v-for="(name, key) in eligibility" :key="key">{{ name }}<el-input v-model="p[key]" /></label>
      <label v-for="(name, key) in limits" :key="key">{{ name }}<el-input-number v-model="p[key]" :precision="0" :min="1" /></label>
      <label
        >限制周期<el-select v-model="p.period"><el-option value="活动期" /><el-option value="每日" /></el-select
      ></label>
      <label>允许已核准旧码 <el-switch v-model="p.legacy" /></label>
      <p class="wide muted">历史参与 · {{ p.history }} 未结权益 · {{ p.pending }} 异常码 · {{ p.abnormal }}</p>
    </template>
    <template v-if="step === 5 || template">
      <h4 class="wide">共享奖池 · 单次最多中一项</h4>
      <div v-for="(a, index) in p.prizes" :key="index" class="wide prize">
        <label
          >奖励类型<el-select v-model="a.kind"
            ><el-option v-for="(n, k) in rewards" :key="k" :value="k" :label="n" :disabled="k === 'miss'" /></el-select
        ></label>
        <label>份数<el-input-number v-model="a.count" :controls="false" :min="1" :precision="0" /></label>
        <label>单价 / 估值（分）<el-input-number v-model="a.priceCents" :controls="false" :min="0" :precision="0" /></label>
        <label>每份数量<el-input-number v-model="a.value" :controls="false" :min="1" :precision="0" /></label>
        <el-button text :disabled="p.prizes.length === 1" @click="p.prizes.splice(index, 1)">移除</el-button>
      </div>
      <el-button class="wide" :disabled="p.prizes.length >= 5" @click="p.prizes.push(prize('physical'))">＋ 添加奖项</el-button>
      <label v-for="(name, key) in budgets" :key="key">{{ name }}<el-input-number v-model="p[key]" :min="0" :precision="0" /></label>
      <label>有效期（天）<el-input-number v-model="p.offer.days" :min="1" :precision="0" /></label>
      <label>适用或兑换门店<el-input v-model="p.offer.stores" /></label>
      <label>使用条件<el-input v-model="p.offer.terms" /></label>
      <label v-if="p.prizes.some((a) => a.kind === 'coupon')">券种<el-input v-model="p.offer.type" /></label>
      <label v-if="p.prizes.some((a) => a.kind === 'bottle')">兑换商品<el-input v-model="p.offer.exchange" readonly /></label>
    </template>
    <template v-if="step === 6">
      <el-alert class="wide" title="渠道政策待确认 · 仅做独立试算，不计费或发奖" :closable="false" />
      <label v-for="(name, key) in costs" :key="key">{{ name }}（分）<el-input-number v-model="p.channel[key]" :min="0" :precision="0" /></label>
      <label v-for="(name, key) in terms" :key="key">{{ name }}<el-input v-model="p.channel[key]" /></label>
      <label>反向红包 <el-switch v-model="p.channel.reverse" /></label>
      <template v-if="p.channel.reverse">
        <label>参与产品<el-input :model-value="p.item?.name" readonly /></label>
        <label
          >奖励层级<el-select v-model="p.channel.tier"><el-option value="门店" /><el-option value="经销商" /></el-select
        ></label>
        <label>反向红包（分）<el-input-number v-model="p.channel.amount" :min="1" :precision="0" /></label> </template
    ></template>
    <template v-if="step === 7">
      <label v-for="(name, key) in copy" :key="key">{{ name }}<el-input v-model="p.page[key]" maxlength="100" /></label>
      <label
        >素材<el-select v-model="p.page.material"><el-option label="朱红海报" value="poster" /><el-option label="青绿卡面" value="card" /></el-select
      ></label>
      <label v-for="(n, i) in screens" :key="n">{{ n }}提示<el-input v-model="p.page.tips[i]" maxlength="60" /></label>
    </template>
  </div>
</template>
<script setup lang="ts">
import { ref, computed, onMounted, onBeforeUnmount, watch } from 'vue'
import { CatalogApi } from '/@/api/admin/Catalog'
import type { CampaignPlan, OpsScope } from '/@/api/marketing/campaign210'
import { prize, rewards, screens } from './model'
const props = defineProps<{ step: number; template: boolean; scope: OpsScope }>()
const p = defineModel<CampaignPlan>({ required: true })
const dates = { start: '开始', end: '结束' },
  goals = { shops: '目标门店', target: '目标参与', wins: '目标中奖' }
const eligibility = { dealer: '适用经销商', shop: '适用门店' }
const limits = { participationLimit: '参与上限', winLimit: '中奖上限', claimLimit: '领取上限' }
const budgets = { miss: '未中奖份数', cap: '单瓶上限（分）', budget: '总预算（分）' }
const costs = { dealer: '经销商奖励', shop: '门店奖励', extra: '渠道激励', budget: '渠道预算' }
const terms = { payer: '费用归属', condition: '生效条件', range: '渠道范围' }
const copy = { title: '活动标题', intro: '活动说明', rules: '参与规则', button: '按钮文案', reward: '奖励说明' }
const grades = computed(() => [...new Set(props.scope.members.map((x) => x.grade))])
const catalog = new CatalogApi()
const keyword = ref(''),
  message = ref('')
const products = ref<NonNullable<Awaited<ReturnType<CatalogApi['options']>>['data']>['items']>([])
type Batch = OpsScope['batches'][number]
const keyOf = (b: Batch) => JSON.stringify([b.product, b.batch, b.region, b.dealer, b.shop])
const batches = computed(() => props.scope.batches.filter((b) => p.value.item?.unit === '瓶' && b.product === p.value.item.product))
const allocation = computed(() =>
  batches.value.find((b) => b.batch === p.value.item?.batch && b.region === p.value.region && b.dealer === p.value.dealer && b.shop === p.value.shop)
)
const capacity = computed(() => (p.value.legacy ? allocation.value?.withLegacy : allocation.value?.available) ?? 0)
let request = 0
const loading = ref(false)
const query = () => ({ kind: 'product' as const, expectedOrgId: props.scope.org })
async function search() {
  const seq = ++request
  loading.value = true
  message.value = ''
  products.value = []
  try {
    const org = props.scope.org
    if ((await catalog.scope()).data?.orgId !== org) throw new Error()
    if (seq !== request) return
    const result = await catalog.options({ ...query(), page: 1, size: 100, keyword: keyword.value })
    if (seq !== request) return
    if (!result.success) throw new Error()
    products.value = result.data?.items || []
    if (!products.value.length) message.value = '没有匹配的商品'
  } catch {
    if (seq === request) message.value = '目录或组织授权不可用，请刷新重试'
  } finally {
    if (seq === request) loading.value = false
  }
}
function pick(key: string) {
  const b = batches.value.find((x) => keyOf(x) === key)
  if (!b || !p.value.item) return
  Object.assign(p.value, { region: b.region, dealer: b.dealer, shop: b.shop })
  Object.assign(p.value.item, { batch: b.batch, quantity: 1 })
}
function clearSelection() {
  p.value.item = null
  p.value.channel.product = ''
  p.value.shop = p.value.dealer = ''
}
async function select(id: string) {
  const seq = ++request
  const plan = p.value
  clearSelection()
  message.value = '正在核对目录版本…'
  try {
    const result = await catalog.detail({ ...query(), id })
    if (seq !== request || plan !== p.value) return
    const row = result.data
    if (!result.success || !row?.enabled || row.id !== id || !row.unitId || !row.unitName) throw new Error()
    p.value.item = {
      product: id,
      name: row.name,
      spec: row.spec,
      unitId: row.unitId,
      unit: row.unitName,
      revision: row.revision,
      quantity: 1,
      batch: '',
    }
    p.value.channel.product = id
    if (batches.value.length === 1) pick(keyOf(batches.value[0]))
    message.value = ''
  } catch {
    if (seq === request) message.value = '商品或授权已失效，请重新查询'
  }
}
onBeforeUnmount(() => {
  request++
})
watch(
  () => props.scope.org,
  () => {
    request++
    clearSelection()
    products.value = []
    if (props.step === 3) void search()
  }
)
onMounted(() => {
  if (props.step === 3) void search()
})
watch(
  () => props.step,
  (s) => {
    request++
    loading.value = false
    if (s === 3) void search()
  }
)
</script>
