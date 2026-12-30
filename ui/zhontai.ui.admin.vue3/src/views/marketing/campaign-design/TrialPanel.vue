<template>
  <section>
    <div class="split-line">
      <h3>预算试算 <small>合成数据 · 人民币</small></h3>
      <el-tag :type="trial.valid ? 'success' : 'warning'">{{ trial.valid ? '校验通过' : trial.issues.length + ' 项待补正' }}</el-tag>
    </div>
    <div class="metrics">
      <div v-for="([label, amount], i) in totals" :key="label" :class="{ risk: i === 3 && amount > 0 }">
        {{ label }}<strong>{{ yuan(amount) }}</strong>
      </div>
    </div>
    <div class="budget-list">
      <div v-for="([label, amount], i) in expenses" :key="label">
        <span>{{ label }}</span
        ><b :class="{ risk: i >= 5 ? amount > 0 : i === 4 && amount < 0 }">{{ yuan(amount) }}</b>
      </div>
    </div>
    <h3>覆盖数量</h3>
    <div class="metrics coverage">
      <div v-for="[label, value] in counts" :key="label">
        {{ label }}<strong>{{ value == null ? '待核' : value.toLocaleString() }}</strong>
      </div>
    </div>
    <p class="hint">
      未中奖名额 {{ b.missCount }} · 本期已用 {{ b.used }} 次。奖池按参与次数计数。缺少逐件去重清册时，实物数量待核，可保障数量按 0 展示。
    </p>
    <template v-if="trial.issues.length">
      <h3>待补正字段</h3>
      <div v-for="(issue, i) in trial.issues" :key="i" class="issue-row">
        <el-button link type="primary" @click="$emit('jump', stepFor(issue.field))">{{ fieldName(issue.field) }}</el-button>
        <span>{{ issue.reason }}</span>
      </div>
    </template>
  </section>
</template>
<script setup lang="ts">
import { computed } from 'vue'
import type { TrialResult } from '/@/api/marketing/model'
import { fieldName, stepFor, yuan } from './display'
const props = defineProps<{ trial: TrialResult }>()
defineEmits<{ jump: [step: number] }>()
const b = computed(() => props.trial.budget)
type Metrics = [string, number][]
const totals = computed<Metrics>(() => [
  ['当前可用', b.value.availableCents],
  ['原申请', b.value.requestedCents],
  ['费用上限', b.value.totalCents],
  ['余额缺口', b.value.gapCents],
])
const expenses = computed<Metrics>(() => [
  ['奖池费用', b.value.prizeCents],
  ['终端激励', b.value.channelCents],
  ['期望费用', b.value.expectedCents],
  ['政策上限', b.value.policyCents],
  ['试算余量', b.value.remainingCents],
  ['政策缺口', b.value.policyGapCents],
  ['申请额度缺口', b.value.allocationGapCents],
])
const counts = computed<[string, number | null | undefined][]>(() => [
  ['参与目标', b.value.targetCount],
  ['奖池名额', b.value.poolSlots],
  ['中奖名额', b.value.prizeSlots],
  ['理论覆盖上限', b.value.theoreticalCount],
  ['当前可办次数', b.value.currentCount],
  ['去重实物数量', b.value.distinctItems],
  ['可保障数量', b.value.guaranteedCount],
])
</script>
