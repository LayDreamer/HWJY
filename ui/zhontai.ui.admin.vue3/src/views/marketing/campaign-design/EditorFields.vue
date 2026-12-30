<template>
  <el-form label-position="top" :disabled="readonly" @submit.prevent>
    <template v-if="step === 0">
      <h3>组件清单 <small>V1</small></h3>
      <p class="hint">选择本版要用的标准组件。定制部分交项目负责人评估，当前不可选。</p>
      <el-checkbox-group v-model="c.components" class="cap-grid">
        <el-checkbox v-for="cap in capabilities" :key="cap.key" :value="cap.key" :disabled="!cap.enabled" border>
          <b>{{ cap.label }}</b> <el-tag v-if="!cap.enabled" type="info" size="small">未开放</el-tag>
          <small>{{ cap.reason }}</small>
        </el-checkbox>
      </el-checkbox-group>
    </template>
    <template v-else-if="step === 1">
      <h3>活动目标</h3>
      <el-form-item label="名称"><el-input v-model="name" maxlength="40" show-word-limit placeholder="仅填写演示名称" /></el-form-item>
      <div class="field-grid">
        <el-form-item label="目标瓶数"><el-input-number v-model="c.targetCount" :min="0" :precision="0" :value-on-clear="0" /></el-form-item>
        <el-form-item label="计价单瓶"><Amount v-model="c.unitCents" label="计价单瓶" /></el-form-item>
      </div>
      <h3>活动时间</h3>
      <div class="field-grid">
        <el-form-item v-for="d in dates.activity" :key="d.key" :label="d.label">
          <el-date-picker v-model="c[d.key]" type="datetime" value-format="YYYY-MM-DD HH:mm:ss" value-on-clear="" placeholder="选择时刻" />
        </el-form-item>
      </div>
      <p class="hint">全部时段均按北京时间，包含开始时刻，截止时刻起不再有效。</p>
    </template>
    <template v-else-if="step === 2">
      <div class="split-line">
        <h3>商品与规则组</h3>
        <el-button v-if="!readonly" icon="ele-Plus" type="primary" plain :disabled="c.groups.length >= 32" @click="addGroup">新增规则组</el-button>
      </div>
      <p class="hint">商品代码 00017 仅用于合成样例。更换区域后请重选目标清册，并重新核对叠加授权。</p>
      <article v-for="(g, i) in c.groups" :key="i" class="deck">
        <div class="split-line">
          <h4>组 {{ i + 1 }}</h4>
          <el-button v-if="!readonly" type="danger" link :disabled="c.groups.length === 1" @click="c.groups.splice(i, 1)">移除本组</el-button>
        </div>
        <div class="field-grid">
          <el-form-item label="商品与规格"
            ><el-select v-model="g.product"><el-option v-for="k in ['P17', 'P18']" :key="k" :value="k" :label="productName(k)" /></el-select
          ></el-form-item>
          <el-form-item label="历史批次"
            ><el-select v-model="g.batch"><el-option label="旧批 OLD-01" value="OLD-01" /><el-option label="新批 NEW-01" value="NEW-01" /></el-select
          ></el-form-item>
          <el-form-item label="适用区域"
            ><el-select v-model="g.region" @change="changeRegion(g)"
              ><el-option label="甲区" value="A" /><el-option label="乙区" value="B" /></el-select
          ></el-form-item>
          <el-form-item label="目标清册"
            ><el-select v-model="g.roster" clearable value-on-clear=""
              ><el-option label="甲区 · A-v1" value="A-v1" /><el-option label="乙区 · B-v1" value="B-v1" /></el-select
          ></el-form-item>
          <el-form-item label="优先级"><el-input-number v-model="g.priority" :min="0" :precision="0" :value-on-clear="0" /></el-form-item>
          <el-form-item label="关联奖池"
            ><el-select v-model="g.pool"><el-option label="主奖池" value="main" /><el-option label="独立奖池" value="extra" /></el-select
          ></el-form-item>
          <el-form-item label="销售依据"
            ><el-select v-model="g.requireSale"
              ><el-option label="可独立参与" :value="false" /><el-option label="须有可信售出" :value="true" /></el-select
          ></el-form-item>
          <el-form-item label="组合关系"
            ><el-select v-model="g.stack" @change="g.stackApproval = ''"
              ><el-option label="互斥" :value="false" /><el-option label="申请叠加" :value="true" /></el-select
          ></el-form-item>
          <el-form-item v-if="g.stack" label="叠加授权"
            ><el-select v-model="g.stackApproval" clearable value-on-clear=""><el-option label="合成授权 STACK-01" value="STACK-01" /></el-select
          ></el-form-item>
        </div>
      </article>
    </template>
    <template v-else-if="step === 3">
      <h3>身份与限次</h3>
      <div class="field-grid">
        <el-form-item label="参与身份"
          ><el-select v-model="c.identity"><el-option label="会员" value="member" /><el-option label="门店" value="shop" /></el-select
        ></el-form-item>
        <el-form-item label="限次周期"
          ><el-select v-model="c.period"><el-option label="每日" value="day" /><el-option label="整场" value="campaign" /></el-select
        ></el-form-item>
      </div>
      <div class="field-grid">
        <el-form-item label="限参与"><el-input-number v-model="c.participationLimit" :min="0" :precision="0" :value-on-clear="0" /></el-form-item>
        <el-form-item label="限中奖"><el-input-number v-model="c.winLimit" :min="0" :precision="0" :value-on-clear="0" /></el-form-item>
        <el-form-item label="限领取"><el-input-number v-model="c.claimLimit" :min="0" :precision="0" :value-on-clear="0" /></el-form-item>
      </div>
      <h3>领取窗口</h3>
      <div class="field-grid">
        <el-form-item v-for="d in dates.claim" :key="d.key" :label="d.label"
          ><el-date-picker v-model="c[d.key]" type="datetime" value-format="YYYY-MM-DD HH:mm:ss" value-on-clear=""
        /></el-form-item>
      </div>
      <p class="hint">同活动修订将延续本期已用次数，合成试扫不会消耗次数。</p>
    </template>
    <RewardPools v-else-if="step === 4" v-model="c" :readonly="readonly" />
    <template v-else-if="step === 5">
      <h3>渠道与核销条件</h3>
      <div class="field-grid">
        <el-form-item label="渠道层级"
          ><el-select v-model="c.channel"><el-option label="零售" value="retail" /><el-option label="经销商" value="dealer" /></el-select
        ></el-form-item>
        <el-form-item label="终端独立激励（每瓶）"><Amount v-model="c.channelCents" label="终端独立激励" /></el-form-item>
        <el-form-item label="核销门店"
          ><el-select v-model="c.redeemStore"><el-option label="甲店" value="store-a" /><el-option label="乙店" value="store-b" /></el-select
        ></el-form-item>
      </div>
      <div class="field-grid">
        <el-form-item v-for="d in dates.redeem" :key="d.key" :label="d.label"
          ><el-date-picker v-model="c[d.key]" type="datetime" value-format="YYYY-MM-DD HH:mm:ss" value-on-clear=""
        /></el-form-item>
      </div>
      <el-checkbox v-model="c.allowReuse">原版券在有效期内撤核后允许复用</el-checkbox>
      <p class="hint">实物不适用此条款。仅检查候选配置，不在此办理核销。</p>
    </template>
    <template v-else-if="step === 6">
      <h3>预览素材</h3>
      <div class="field-grid">
        <el-form-item label="活动海报"
          ><el-select v-model="c.material" clearable value-on-clear=""
            ><el-option v-for="(label, key) in materials" :key="key" :label="label" :value="key" /></el-select
        ></el-form-item>
        <el-form-item label="素材截止"
          ><el-date-picker v-model="c.materialUntil" type="datetime" value-format="YYYY-MM-DD HH:mm:ss" value-on-clear=""
        /></el-form-item>
      </div>
      <div v-if="c.material" class="m02-poster" :class="c.material">
        <small>合成素材 · V1</small><strong>{{ materials[c.material] }}</strong
        >{{ name }}
      </div>
      <el-alert v-else type="warning" title="活动海报缺失，请选择有效素材。" :closable="false" />
    </template>
  </el-form>
</template>
<script setup lang="ts">
import type { Capability, DesignConfig, Group } from '/@/api/marketing/model'
import { materials, productName } from './display'
import Amount from './Amount.vue'
import RewardPools from './RewardPools.vue'
defineProps<{ step: number; readonly: boolean; capabilities: Capability[] }>()
const c = defineModel<DesignConfig>({ required: true })
const name = defineModel<string>('name', { required: true })
const dates = {
  activity: [
    { key: 'start', label: '开始' },
    { key: 'end', label: '截止' },
  ],
  claim: [
    { key: 'claimStart', label: '领取开始' },
    { key: 'claimEnd', label: '领取截止' },
  ],
  redeem: [
    { key: 'redeemStart', label: '核销开始' },
    { key: 'redeemEnd', label: '核销截止' },
  ],
} as const
function changeRegion(g: Group) {
  Object.assign(g, { roster: '', stackApproval: '' })
}
function addGroup() {
  c.value.groups.push({
    product: '',
    batch: '',
    region: '',
    roster: '',
    priority: 10,
    pool: 'main',
    stack: false,
    stackApproval: '',
    requireSale: false,
  })
}
</script>
