<template>
  <section>
    <div class="split-line">
      <span>草稿版 V{{ data.revision }} · 组件 V1 · {{ data.config.identity === 'member' ? '会员' : '门店' }}</span>
      <el-radio-group :model-value="size" @change="$emit('resize', String($event))">
        <el-radio-button value="pc">电脑</el-radio-button><el-radio-button value="mobile">手机</el-radio-button>
      </el-radio-group>
    </div>
    <p class="hint">
      {{ data.until ? '授权人 ' + data.author + ' · 截止 ' + localTime(data.until) + '（北京时间）' : '本人预览 · ' + data.author }} ·
      全程使用合成样例
    </p>
    <div class="m02-demo">
      <article class="m02-screen" :class="{ mobile: size === 'mobile' }">
        <div class="m02-poster" :class="c.material">
          <small>演示预览 · V{{ data.revision }} · 组件 V1</small> <strong>{{ c.material ? materials[c.material] : '海报缺失' }}</strong
          >{{ data.name }}
        </div>
        <section>
          <h4>活动规则</h4>
          <p>北京时间 {{ c.start || '待补' }} 至 {{ c.end || '待补' }}，含起不含止。</p>
          <p>
            {{ c.identity === 'member' ? '会员' : '门店' }} · {{ c.period === 'day' ? '每日' : '整场' }}限参与 {{ c.participationLimit }} 次，限中
            {{ c.winLimit }} 次，限领 {{ c.claimLimit }} 次。
          </p>
          <p>领取时段 {{ c.claimStart || '待补' }} 至 {{ c.claimEnd || '待补' }}</p>
          <p v-if="c.redeemStore">{{ c.redeemStore === 'store-a' ? '甲店' : '乙店' }}核销 {{ c.redeemStart }} 至 {{ c.redeemEnd }}</p>
          <div v-for="p in c.pools" :key="p.key" class="demo-prizes">
            <h4>{{ p.key === 'main' ? '主奖池' : '独立奖池' }} · {{ p.rounds }} 轮</h4>
            <div v-for="(pr, j) in p.prizes" :key="j">{{ prizes[pr.kind] }} · {{ yuan(pr.priceCents) }} × {{ pr.count }} 份</div>
          </div>
        </section>
      </article>
      <aside>
        <h3>模拟试扫</h3>
        <p class="hint">仅核对命中条件，不参与开奖，不占用额度或次数。</p>
        <div class="actions">
          <el-select v-model="sample" style="width: 150px" @change="sampleChanged = true"
            ><el-option v-for="k in allowed" :key="k" :value="k" :label="samples[k] || k"
          /></el-select>
          <el-button type="primary" :disabled="!sample" @click="simulate">模拟试扫</el-button>
        </div>
        <div v-if="data.trial.groups.length && !sampleChanged">
          <div v-for="g in data.trial.groups" :key="g.index" class="deck">
            <el-tag :type="g.status === 'hit' ? 'success' : g.status === 'pending' ? 'warning' : 'info'">{{ outcomes[g.status] }}</el-tag>
            组 {{ g.index + 1 }} · {{ c.groups[g.index]?.batch }}
            <p>{{ g.reason }}</p>
            <small>{{ g.evidenceRef }}</small>
          </div>
        </div>
        <el-alert v-if="!data.trial.valid" title="本版尚有待补条件" type="warning" :closable="false" />
        <p v-for="(issue, i) in data.trial.issues" :key="i">{{ fieldName(issue.field) }} · {{ issue.reason }}</p>
        <h3>适用范围</h3>
        <p v-for="(g, i) in c.groups" :key="i">
          组 {{ i + 1 }} · {{ productName(g.product) }} · {{ g.batch }} · {{ g.roster || '未选清册' }} ·
          {{ g.requireSale ? '须可信售出' : '可独立参与' }}
        </p>
      </aside>
    </div>
  </section>
</template>
<script setup lang="ts">
import { computed, ref } from 'vue'
import type { Preview } from '/@/api/marketing/model'
import { samples, materials, prizes, productName, localTime, fieldName, yuan } from './display'
const props = defineProps<{ data: Preview; allowed: string[]; size: string }>()
const emit = defineEmits<{ resize: [size: string]; scan: [sample: string] }>()
const c = computed(() => props.data.config)
const outcomes = { hit: '命中', excluded: '排除', pending: '待核' }
const sample = ref(props.allowed[0] ?? '')
const sampleChanged = ref(false)
function simulate() {
  emit('scan', sample.value)
  sampleChanged.value = false
}
</script>
