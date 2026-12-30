<template>
  <div class="split-line">
    <h3>奖池与结果位</h3>
    <el-button v-if="!readonly && c.pools.length < 2" icon="ele-Plus" plain type="primary" @click="addPool">新建奖池</el-button>
  </div>
  <article v-for="(p, i) in c.pools" :key="p.key" class="deck">
    <div class="split-line">
      <h4>{{ p.key === 'main' ? '主奖池' : '独立奖池' }}</h4>
      <el-button v-if="!readonly && p.key === 'extra'" type="danger" link @click="c.pools.splice(i, 1)">移除独立池</el-button>
    </div>
    <div class="field-grid">
      <el-form-item label="分配方式">
        <el-select v-model="p.mode" @change="resetMode(p)">
          <el-option label="按份数权重" value="weight" /><el-option label="独立概率" value="probability" />
        </el-select>
      </el-form-item>
      <el-form-item label="轮次"
        ><el-input-number v-model="p.rounds" :disabled="p.mode === 'probability'" :min="1" :precision="0" :value-on-clear="1"
      /></el-form-item>
      <el-form-item :label="p.mode === 'weight' ? '单轮结果位' : '总次数'"
        ><el-input-number v-model="p.slots" :min="1" :precision="0" :value-on-clear="1"
      /></el-form-item>
      <el-form-item label="未中奖名额"
        ><el-input-number v-model="p.missCount" :disabled="p.mode === 'probability'" :min="0" :precision="0" :value-on-clear="0"
      /></el-form-item>
      <el-form-item :label="p.mode === 'weight' ? '未中奖权重' : '未中奖概率（基点）'"
        ><el-input-number v-model="p.missValue" :min="0" :precision="0" :value-on-clear="0"
      /></el-form-item>
      <el-form-item label="首轮演示封存位"
        ><el-input-number v-model="p.sealedSlots" :disabled="p.mode === 'probability'" :min="0" :precision="0" :value-on-clear="0"
      /></el-form-item>
    </div>
    <el-checkbox v-model="p.continueOnExhaust" :disabled="p.mode === 'probability'">提前奖尽后续轮</el-checkbox>
    <p class="hint">{{ p.mode === 'weight' ? '未中奖与各档权重须和份数等比。' : '单轮计算，各档与未中奖概率合计 10,000 基点。' }}</p>
    <div v-for="(item, j) in p.prizes" :key="j" class="prize-row">
      <el-form-item :label="'奖项 ' + (j + 1)">
        <el-select v-model="item.kind">
          <el-option v-for="(label, key) in prizes" :key="key" :value="key" :label="label" :disabled="!c.components.includes(key)" />
        </el-select>
      </el-form-item>
      <el-form-item :label="p.mode === 'weight' ? '每轮份数' : '数量上限'"
        ><el-input-number v-model="item.count" :min="1" :precision="0" :value-on-clear="1" :controls="false"
      /></el-form-item>
      <el-form-item label="单价"><Amount v-model="item.priceCents" label="奖项单价" /></el-form-item>
      <el-form-item :label="p.mode === 'weight' ? '权重' : '概率（基点）'"
        ><el-input-number v-model="item.value" :min="0" :precision="0" :value-on-clear="0" :controls="false"
      /></el-form-item>
      <el-button v-if="!readonly" type="danger" link :disabled="p.prizes.length === 1" @click="p.prizes.splice(j, 1)">移除</el-button>
    </div>
    <el-button
      v-if="!readonly"
      type="primary"
      link
      icon="ele-Plus"
      @click="p.prizes.push({ kind: defaultPrize(), priceCents: 0, count: 1, value: 1 })"
      >增加奖项</el-button
    >
  </article>
  <h3>预算与合成批件</h3>
  <div class="field-grid">
    <el-form-item label="申请金额"><Amount v-model="c.requestedCents" label="申请金额" /></el-form-item>
    <el-form-item label="当前可用（合成余额）"><Amount v-model="c.availableCents" label="当前可用" /></el-form-item>
    <el-form-item label="费用率上限"><Amount v-model="c.feeBps" label="费用率上限" percent /></el-form-item>
    <el-form-item label="资金账户">
      <el-select v-model="c.account"><el-option label="账户甲" value="fund-a" /><el-option label="账户乙" value="fund-b" /></el-select>
    </el-form-item>
    <el-form-item label="支付商户">
      <el-select v-model="c.merchant"><el-option label="商户甲" value="merchant-a" /><el-option label="商户乙" value="merchant-b" /></el-select>
    </el-form-item>
    <el-form-item label="费用承担方">
      <el-select v-model="c.payer"><el-option label="主体甲" value="org-a" /><el-option label="主体乙" value="org-b" /></el-select>
    </el-form-item>
    <el-form-item label="申请依据">
      <el-select v-model="c.authorization" clearable value-on-clear="">
        <el-option label="TEST-15000" value="TEST-15000" /><el-option label="TEST-16000" value="TEST-16000" />
      </el-select>
    </el-form-item>
  </div>
  <p class="hint">合成批件仅适用于账户甲、商户甲与主体甲，金额或责任发生变化需重新核对。费用率填 0 时仅核固定预算。</p>
</template>

<script setup lang="ts">
import type { DesignConfig, Pool } from '/@/api/marketing/model'
import { prizes } from './display'
import Amount from './Amount.vue'
defineProps<{ readonly: boolean }>()
const c = defineModel<DesignConfig>({ required: true })
const defaultPrize = () => c.value.components.find((k) => k in prizes) ?? ''
function addPool() {
  c.value.pools.push({
    key: c.value.pools.some((p) => p.key === 'main') ? 'extra' : 'main',
    mode: 'weight',
    rounds: 1,
    slots: 1,
    sealedSlots: 0,
    continueOnExhaust: false,
    missCount: 0,
    missValue: 0,
    prizes: [{ kind: defaultPrize(), priceCents: 0, count: 1, value: 1 }],
  })
}
function resetMode(pool: Pool) {
  if (pool.mode === 'probability') Object.assign(pool, { rounds: 1, missCount: 0, sealedSlots: 0, continueOnExhaust: false })
}
</script>
