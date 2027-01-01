<template>
  <aside class="preview">
    <div class="bar">
      <b>手机预览</b
      ><el-select v-model="screen" style="width: 136px"><el-option v-for="(name, i) in screens" :key="name" :value="i" :label="name" /></el-select>
    </div>
    <div class="device">
      <div class="canvas" :class="plan.page.material">
        <div class="topline">09:30 <i></i> 5G</div>
        <small>汉 武 酒 业 · 效 果 预 览</small>
        <h2>{{ plan.page.title }}</h2>
        <p>{{ plan.page.intro }}</p>
        <div class="sun"><div class="bottle">汉武</div></div>
        <div class="paper">
          <b>{{ plan.page.tips[screen] }}</b>
          <h3>{{ phoneReward(plan) }}</h3>
          <p>{{ plan.page.reward }}</p>
          <p>{{ plan.page.rules }}</p>
          <strong>{{ screen > 2 ? screens[screen] : plan.page.button }}</strong>
        </div>
        <small>{{ plan.start.slice(0, 10) }} — {{ plan.end.slice(0, 10) }}</small>
      </div>
    </div>
    <p class="muted">390 × 782 · {{ plan.page.component }} · 仅预览</p>
  </aside>
</template>
<script setup lang="ts">
import { ref } from 'vue'
import type { CampaignPlan } from '/@/api/marketing/campaign210'
import { screens, money, rewards } from './model'
defineProps<{ plan: CampaignPlan }>()
const screen = ref(0)
const phoneReward = (plan: CampaignPlan) =>
  plan.prizes.map((x) => rewards[x.kind] + ' ' + (x.kind === 'points' ? x.value + ' 分' : money(x.priceCents))).join(' / ')
</script>
<style scoped>
.preview {
  align-self: start;
  text-align: center;
}
.device {
  margin: 18px auto;
  width: 268px;
  height: 519px;
  overflow: hidden;
  border: 8px solid #232e42;
  border-radius: 32px;
  box-shadow: 0 10px 24px #29150e1c;
}
.canvas {
  box-sizing: border-box;
  width: 390px;
  height: 782px;
  transform: scale(0.645);
  transform-origin: left top;
  color: #fff2cf;
  background: radial-gradient(ellipse at right, #da4a24, #9b1817 75%);
  padding: 14px 22px;
  overflow: auto;
  overflow-wrap: anywhere;
}
.canvas.card {
  background: linear-gradient(140deg, #193646, #17746e);
}
.topline {
  display: flex;
  justify-content: space-between;
  margin-bottom: 42px;
  font-weight: bold;
}
.topline i {
  background: #192131;
  width: 90px;
  border-radius: 20px;
  height: 20px;
}
.canvas h2 {
  font: 700 32px/1.45 serif;
  margin: 16px 0 10px;
  color: #ffe5af;
}
.canvas p {
  font-size: 18px;
  margin: 8px 0;
  line-height: 1.5;
}
.sun {
  width: 206px;
  height: 165px;
  background: linear-gradient(#ffdc94, #f59a54);
  margin: 40px auto -12px;
  border-radius: 110px 110px 0 0;
  display: grid;
  place-items: end center;
}
.bottle {
  background: linear-gradient(90deg, #f9ba54, #ffefd4, #edb65c);
  width: 84px;
  height: 148px;
  clip-path: polygon(32% 0, 68% 0, 68% 28%, 100% 42%, 100% 100%, 0 100%, 0 42%, 32% 28%);
  color: #aa251f;
  font: bold 24px serif;
  padding-top: 87px;
}
.paper {
  position: relative;
  background: #fff4da;
  color: #912322;
  padding: 24px 18px;
  border: 3px solid #ebb76a;
  border-radius: 20px;
  margin-bottom: 20px;
  font-size: 20px;
}
.paper h3 {
  margin: 14px 0;
  color: #b4232c;
  font-size: 28px;
}
.paper strong {
  display: block;
  margin-top: 18px;
  padding: 14px;
  background: #b4232c;
  color: white;
  border-radius: 30px;
}
</style>
