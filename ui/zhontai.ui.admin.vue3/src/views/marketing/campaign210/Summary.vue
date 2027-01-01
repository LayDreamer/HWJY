<template>
  <el-descriptions :column="1" border size="small" label-width="102">
    <el-descriptions-item label="目标"
      >{{ p.name }} · {{ p.intro }} · {{ p.owner }}<br />{{ p.start }} — {{ p.end }}<br />{{ p.shops }} 家 / {{ p.target }} 次 /
      {{ p.wins }} 份</el-descriptions-item
    >
    <el-descriptions-item v-if="p.item" label="商品"
      >{{ p.item.name }} {{ p.item.spec }} · {{ p.item.product }} / {{ p.item.batch }} · {{ p.item.quantity }}{{ p.item.unit }}</el-descriptions-item
    >
    <el-descriptions-item label="参与资格"
      >{{ p.region }} / {{ p.dealer }} / {{ p.shop }} · {{ p.grade }}及以上 · {{ p.period }}参与 {{ p.participationLimit }} / 中奖 {{ p.winLimit }} /
      领取 {{ p.claimLimit }} · 旧码{{ p.legacy ? '须核准' : '禁用' }}</el-descriptions-item
    >
    <el-descriptions-item label="奖池"
      >{{ plays[p.play] }} · {{ planRewards(p) }} · 未中 {{ p.miss }}<br />{{ p.offer.terms }} · {{ p.offer.stores }} ·
      {{ p.offer.days }} 天</el-descriptions-item
    >
    <el-descriptions-item label="预算">{{ money(p.budget) }} · 单瓶上限 {{ money(p.cap) }}</el-descriptions-item>
    <el-descriptions-item label="渠道（待确认）"
      >{{ p.channel.payer }} / {{ p.channel.condition }} · 经销商 {{ money(p.channel.dealer) }} · 门店 {{ money(p.channel.shop) }} · 激励
      {{ money(p.channel.extra) }} · 反向红包 {{ p.channel.reverse ? money(p.channel.amount) : '关闭' }} · 预算
      {{ money(p.channel.budget) }}</el-descriptions-item
    >
    <el-descriptions-item label="页面">{{ p.page.title }} · {{ p.page.material }} / {{ p.page.component }}</el-descriptions-item>
  </el-descriptions>
</template>
<script setup lang="ts">
import type { CampaignPlan } from '/@/api/marketing/campaign210'
import { money, rewards, plays } from './model'
defineProps<{ p: CampaignPlan }>()
const planRewards = (p: CampaignPlan) => p.prizes.map((a) => rewards[a.kind] + ' ' + money(a.priceCents) + ' × ' + a.count).join('，')
</script>
