<template>
  <Panel
    title="南大业务追溯"
    :busy="state.busy"
    :error="state.error"
    :total="state.data?.total"
    :page="page"
    :size="size"
    @search="load(1)"
    @flip="load"
  >
    <template #actions><span class="g1-sub">{{round?'按轮次调度时映射':'当前有效映射'}} · 样本零点按自然日显示</span></template>
    <template #filters>
      <el-input v-model="activity" placeholder="活动 ID" clearable inputmode="numeric" maxlength="19" />
      <el-input v-model="product" placeholder="商品 ID 或名称" clearable maxlength="100" />
      <el-input v-model="sheet" placeholder="出库单 ID" clearable inputmode="numeric" maxlength="19" />
      <el-input v-model="code" placeholder="获准模拟码（精确）" type="password" autocomplete="off" clearable maxlength="200" />
      <el-button type="primary" native-type="submit" icon="ele-Search">查询</el-button>
      <el-button @click="reset">重置</el-button>
      <el-tag v-if="round" closable @close="reset">轮次 {{ round }}</el-tag>
    </template>
    <div class="trace">
      <el-alert v-for="alert in state.data?.alerts" :key="alert" type="warning" show-icon :closable="false" :title="alert" />
      <el-empty v-if="!state.busy && !state.data?.items?.length" description="未找到符合条件的完整业务链路" />
      <template v-else-if="summary">
        <div class="summary">
          <div>
            <small>出库明细数量</small><strong>{{ summary.quantity }}</strong
            ><small>{{ summary.heads }} 张出库单 · {{ summary.lines }} 条明细</small>
          </div>
          <div>
            <small>包装层级</small><strong>{{ summary.boxes }} 箱 / {{ summary.units }} 盒</strong><small>{{ summary.slots }} 个活动码位置</small>
          </div>
          <div>
            <small>关联扫码</small><strong>{{ summary.scans }}</strong
            ><small>按扫码事件去重</small>
          </div>
          <div>
            <small>同码中奖候选</small><strong>{{ summary.candidates }}</strong
            ><small>待核实到账及活动归属</small>
          </div>
          <div>
            <small>同时命中</small><strong>{{ summary.both }} 盒</strong><small>同码关联，未作逐笔认定</small>
          </div>
        </div>
        <article v-for="row in state.data?.items" :key="[row.round, row.link, row.line].join('-')">
          <header>
            <div class="identity">
              <el-tag effect="dark">活动 {{ row.activity }}</el-tag>
              <h3>{{ row.productName }}</h3>
              <span>{{ row.companyName }} · 企业 {{ row.company }}</span>
            </div>
            <el-button v-if="row.unifiedId && can('detail')" link type="primary" @click="open(row.unifiedId)"
              >当前统一商品 #{{ row.unifiedId }} ↗</el-button
            >
            <el-tag v-else type="info">独立来源</el-tag>
          </header>
          <div class="chain">
            <div>
              <small>来源商品</small><b>#{{ row.product }}</b
              ><small>更新 {{ sampleDate(row.productTime) }}</small>
            </div>
            <div>
              <small>生产包装任务</small><b>#{{ row.task }}</b
              ><small>包装 {{ sampleDate(row.packed) }}</small>
            </div>
            <div>
              <small>出库单 · {{ row.status }}</small
              ><b>#{{ row.sheet }}</b
              ><small>出库 {{ sampleDate(row.outAt) }}</small>
            </div>
            <div>
              <small>出库明细 · 数量 {{ row.quantity }}</small
              ><b>#{{ row.line }}</b
              ><small>{{ row.lineTime ? sampleDate(row.lineTime) : '明细时间为空' }}</small>
            </div>
            <div>
              <small>活动关联原行</small><b>#{{ row.link }}</b
              ><small>活动 {{ row.activity }} · 轮次 {{ row.round }}</small>
            </div>
          </div>
          <el-alert v-for="alert in row.alerts" :key="alert" :closable="false" type="warning" :title="alert" />
          <div class="box-heading">
            <el-icon :size="19"><ele-Box /></el-icon><b>{{ row.boxAlias }} · #{{ row.box }}</b>
            <span>{{ row.units?.length }} 个子包装</span>
            <small>活动码精确匹配，箱码、盒码与活动码均以别名显示</small>
          </div>
          <div class="tree">
            <div class="unit labels">
              <div>子包装 / 活动码位置</div>
              <div>扫码记录</div>
              <div>同企业同码中奖候选</div>
            </div>
            <div v-for="unit in row.units" :key="unit.id!" class="unit child" :class="{ matched: hit(unit).both }">
              <div class="code">
                <b>{{ unit.position }}</b>
                <div>
                  {{ unit.codeAlias }} · #{{ unit.id }}<small>{{ unit.slot }} · 父箱 #{{ unit.boxId }}</small>
                </div>
              </div>
              <div>
                <div v-for="scan in unit.scans" :key="scan.id!" class="event">
                  <el-tag size="small" :type="scan.win === '1' ? 'success' : 'info'">{{ scan.win === '1' ? '中奖扫码' : '扫码' }}</el-tag> #{{
                    scan.id
                  }}
                  · win {{ scan.win }}
                  <small
                    >{{ sampleDate(scan.time) }} · {{ fromOutbound(row.outAt, scan.time) }} · 活动 {{ scan.activity }} · 商品
                    {{ scan.product }}</small
                  >
                </div>
                <span v-if="!hit(unit).scans" class="none">本次查询未命中</span>
              </div>
              <div>
                <div v-for="winner in unit.winners" :key="winner.id!" class="event">
                  <el-tag size="small" :type="winner.eligible ? 'warning' : 'info'">{{ winner.eligible ? '中奖候选' : '保留原行，未计入' }}</el-tag>
                  #{{ winner.id }} · 类型 {{ winner.prizeType }} · 状态 {{ winner.status }} · 删除 {{ winner.deleted }}
                  <small>{{ sampleDate(winner.time) }} · {{ fromOutbound(row.outAt, winner.time) }} · 待核实到账及活动归属</small>
                </div>
                <span v-if="!unit.winners?.length" class="none">本次查询未命中</span>
              </div>
            </div>
          </div>
          <details>
            <summary>来源与发布版本 · 轮次 {{ row.round }} · 出库单创建于 {{ sampleDate(row.created) }}</summary>
            <el-tag v-for="(version, table) in row.inputs" :key="table" effect="plain">{{ table }} · {{ version }}</el-tag>
          </details>
        </article>
      </template>
    </div>
  </Panel>
</template>

<script setup lang="ts" name="g1/trace">
import { ref, computed, watch, onDeactivated } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import type { TracePage } from '/@/api/g1/data-contracts'
import { api, can, pagePath, useQuery } from '../shared/requests'
import { sampleDate, fromOutbound, hit } from '../shared/display'
import Panel from '../shared/Panel.vue'
const route = useRoute()
const router = useRouter()
const activity = ref('')
const product = ref('')
const sheet = ref('')
const code = ref('')
const round = ref('')
const page = ref(1)
const size = 10
const { state, request } = useQuery<TracePage>()
const summary = computed(() => state.data?.summary)
function open(id: string) {
  router.push({ path: pagePath('unified'), query: { id } })
}
function load(next: number) {
  page.value = next
  request(() =>
    api.trace({
      activity: activity.value.trim() || undefined,
      product: product.value.trim() || undefined,
      sheet: sheet.value.trim() || undefined,
      code: code.value || undefined,
      round: round.value || undefined,
      page: next,
      size,
    })
  )
}
function reset() {
  activity.value = product.value = sheet.value = code.value = round.value = ''
  load(1)
}
watch(
  () => route.fullPath,
  () => {
    if (route.path !== pagePath('trace')) return
    activity.value = String(route.query.activity ?? '')
    sheet.value = String(route.query.sheet ?? '')
    round.value = String(route.query.round ?? '')
    code.value = ''
    load(1)
  },
  { immediate: true }
)
onDeactivated(() => {
  code.value = ''
})
</script>

<style scoped lang="scss">
.trace {
  font-size: 14px;
  color: var(--el-text-color-regular);
  --stroke: var(--el-border-color-lighter);
  small {
    font-size: 12px;
    display: block;
    color: var(--el-text-color-secondary);
    line-height: 1.75;
  }
  b,
  h3,
  strong {
    color: var(--el-text-color-primary);
  }
  .summary,
  .chain {
    display: grid;
    grid-template-columns: repeat(5, minmax(0, 1fr));
  }
  .summary {
    padding: 16px 0;
    border-radius: 8px;
    background: var(--el-fill-color-light);
    > div {
      padding: 0 20px;
      border-left: 1px solid var(--el-border-color);
    }
    > div:first-child {
      border: 0;
    }
    strong {
      display: block;
      font-weight: 600;
      font-size: 23px;
      line-height: 1.6;
    }
  }
  article {
    margin: 20px 0 8px;
    border: 1px solid var(--stroke);
    border-radius: 8px;
    padding: 18px 22px;
  }
  header,
  .identity,
  .box-heading,
  .code {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 12px;
  }
  header {
    justify-content: space-between;
    border-bottom: 1px solid var(--stroke);
    padding-bottom: 16px;
  }
  h3 {
    font-size: 17px;
  }
  .chain {
    gap: 20px;
    margin: 21px 0 23px;
  }
  .chain > div {
    position: relative;
  }
  .chain > div + div::before {
    content: '›';
    position: absolute;
    left: -20px;
    top: 16px;
    color: var(--el-border-color-darker);
    font-size: 21px;
  }
  .chain b {
    display: block;
    margin: 4px 0;
  }
  .box-heading {
    padding: 10px 14px;
    background: var(--el-color-primary-light-9);
    border-radius: 5px;
    color: var(--el-color-primary);
  }
  .box-heading small {
    margin-left: auto;
    color: var(--el-text-color-regular);
  }
  .tree {
    margin-left: 22px;
    padding-left: 22px;
    position: relative;
    overflow: auto;
  }
  .tree::before {
    content: '';
    position: absolute;
    left: 0;
    top: 0;
    bottom: 30px;
    border-left: 1px solid var(--el-border-color);
  }
  .unit {
    display: grid;
    grid-template-columns: 1fr 1.2fr 1.5fr;
    border-bottom: 1px solid var(--stroke);
    align-items: center;
    gap: 14px;
    padding: 10px 12px;
    min-width: 820px;
  }
  .labels,
  .none {
    color: var(--el-text-color-secondary);
    font-size: 13px;
  }
  .child {
    min-height: 60px;
    position: relative;
  }
  .child::before {
    content: '';
    position: absolute;
    left: -22px;
    top: 50%;
    width: 22px;
    border-top: 1px solid var(--el-border-color);
  }
  .code b {
    padding: 6px;
    border-radius: 4px;
    background: var(--el-fill-color-light);
    font-size: 13px;
  }
  .matched .code b {
    color: var(--el-color-success-dark-2);
    background: var(--el-color-success-light-9);
  }
  .event {
    font-size: 13px;
    line-height: 1.6;
  }
  .event + .event {
    margin-top: 8px;
  }
  details {
    margin-top: 16px;
    font-size: 13px;
  }
  summary {
    cursor: pointer;
    color: var(--el-color-primary);
  }
  details .el-tag {
    margin: 8px 6px 0 0;
  }
  @media (max-width: 1150px) {
    .summary,
    .chain {
      grid-template-columns: repeat(auto-fit, minmax(165px, 1fr));
      row-gap: 14px;
    }
  }
}
</style>
