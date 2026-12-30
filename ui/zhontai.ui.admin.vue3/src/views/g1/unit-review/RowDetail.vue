<template>
  <article class="ur-detail" v-loading="busy">
    <div class="line-title">
      <h3>{{ row.productName }} · {{ row.batchId }}</h3>
      <el-tag :type="tone(row.status)">{{ label(row.status) }}</el-tag>
      <span>版本 {{ row.version }}</span>
      <el-tag effect="plain" type="warning">合成样本</el-tag>
    </div>
    <div class="line-result">
      <div>
        <span>原始量 · {{ label(row.documentType) }}</span
        ><strong>{{ original(row) }}</strong>
      </div>
      <el-icon><ele-Right /></el-icon>
      <div>
        <span>标准量</span><strong :class="{ excluded: !comparable(row) }">{{ standard(row) }}</strong>
      </div>
      <p v-if="row.reason" class="excluded">{{ label(row.reason) }}<small>本行不参与可比汇总</small></p>
      <p v-else-if="row.factor && comparable(row)">
        1 {{ row.unit }} = {{ row.factor }} {{ row.standardUnit }}<small>{{ row.unitRuleVersion }}</small>
      </p>
    </div>
    <el-alert v-if="receipt" :title="receipt" type="success" show-icon :closable="false" />
    <el-tabs v-model="tab">
      <el-tab-pane label="核查与办理" name="process">
        <el-alert
          v-if="row.status === 'Closed'"
          type="warning"
          :closable="false"
          show-icon
          :title="row.disposal ? '已按处置证据关闭，原行保留' : '已模拟采用，仅供本机验证'"
        >
          关闭依据 {{ row.adoptionRef }} · {{ label(row.adoption) }} · 未写入下游业务系统
        </el-alert>
        <form v-else-if="operation" data-testid="command" @submit.prevent="save" autocomplete="off">
          <h4>
            {{ label(operation) }}<small>{{ hint }}</small>
          </h4>
          <el-radio-group v-if="choices.length" v-model="decision" :disabled="busy" aria-label="本次办理意见" @change="formError = ''">
            <el-radio v-for="choice in choices" :key="choice" :value="choice" :data-testid="'decision-' + choice">{{ label(choice) }}</el-radio>
          </el-radio-group>
          <div class="entry">
            <label v-if="decision === 'convert'"
              >每箱瓶数
              <el-input v-model="factor" data-testid="factor" inputmode="numeric" maxlength="4" placeholder="1 至 9999" :disabled="busy" />
            </label>
            <label v-if="choices.length" class="evidence"
              >证据引用
              <el-input v-model="evidence" data-testid="evidence" maxlength="48" placeholder="仅限 TEST- 开头的合成引用" :disabled="busy" />
            </label>
            <el-button type="primary" :loading="busy" native-type="submit" :data-testid="'submit-' + operation">{{ label(operation) }}</el-button>
          </div>
          <p v-if="formError" role="alert">{{ formError }}</p>
        </form>
        <el-alert
          v-else
          type="info"
          :closable="false"
          show-icon
          :title="row.status === 'Submitted' && row.ownProposal ? '已提交，须交由其他授权人员复核' : '当前账号可查看本行，暂无可执行操作'"
        />
        <h4>业务时点与换算依据</h4>
        <el-descriptions :column="2" border size="small">
          <el-descriptions-item label="来源实例">{{ row.sourceInstance }}</el-descriptions-item>
          <el-descriptions-item label="原行主键">{{ row.sourceKey }}</el-descriptions-item>
          <el-descriptions-item label="原商品编码">{{ field(row.productCode) }}</el-descriptions-item>
          <el-descriptions-item label="原规格">{{ field(row.spec) }}</el-descriptions-item>
          <el-descriptions-item label="业务发生">{{ field(row.occurredAt) }}</el-descriptions-item>
          <el-descriptions-item label="观察时点">{{ field(row.observedAt) }}</el-descriptions-item>
          <el-descriptions-item label="统一商品 ID">{{ field(row.productId) }}</el-descriptions-item>
          <el-descriptions-item label="映射版本">{{ field(row.mappingVersion) }}</el-descriptions-item>
          <el-descriptions-item label="规则版本">{{ field(row.unitRuleVersion) }}</el-descriptions-item>
          <el-descriptions-item label="换算依据">{{ field(row.basis) }}</el-descriptions-item>
          <el-descriptions-item label="有效期间" :span="2">
            <template v-if="row.validFrom && row.validUntil">{{ row.validFrom }}（含）至 {{ row.validUntil }}（不含）</template>
            <span v-else>无适用期间</span>
          </el-descriptions-item>
          <el-descriptions-item label="提议依据">{{ field(row.proposalRef) }}</el-descriptions-item>
          <el-descriptions-item label="处理建议">
            {{ row.disposal ? '合规处置' : row.proposedFactor ? '每箱 ' + row.proposedFactor + ' 瓶' : '—' }}
          </el-descriptions-item>
          <el-descriptions-item label="下游采用">{{ label(row.adoption) }}</el-descriptions-item>
          <el-descriptions-item label="关闭依据">{{ field(row.adoptionRef) }}</el-descriptions-item>
        </el-descriptions>
      </el-tab-pane>
      <el-tab-pane name="source">
        <template #label><span data-testid="provenance">来源凭据</span></template>
        <el-descriptions :column="2" border>
          <el-descriptions-item label="主体">{{ row.subjectId }}</el-descriptions-item>
          <el-descriptions-item label="组织">{{ row.orgId }}</el-descriptions-item>
          <el-descriptions-item label="来源实例">{{ row.sourceInstance }}</el-descriptions-item>
          <el-descriptions-item label="来源企业">{{ row.company }}</el-descriptions-item>
          <el-descriptions-item label="发布版本">{{ row.sourceVersion }}</el-descriptions-item>
          <el-descriptions-item label="源物理键">{{ row.sourceKey }}</el-descriptions-item>
          <el-descriptions-item label="来源商品键">{{ row.productKey }}</el-descriptions-item>
          <el-descriptions-item label="原商品编码">{{ field(row.productCode) }}</el-descriptions-item>
          <el-descriptions-item label="原规格">{{ field(row.spec) }}</el-descriptions-item>
          <el-descriptions-item label="批次">{{ row.batchId }}</el-descriptions-item>
          <el-descriptions-item label="原数量">{{ field(row.quantity) }}</el-descriptions-item>
          <el-descriptions-item label="原单位">{{ field(row.unit) }}</el-descriptions-item>
          <el-descriptions-item label="业务发生">{{ field(row.occurredAt) }}</el-descriptions-item>
          <el-descriptions-item label="观察时点">{{ field(row.observedAt) }}</el-descriptions-item>
          <el-descriptions-item label="单据类型">{{ label(row.documentType) }}</el-descriptions-item>
          <el-descriptions-item label="关联原单">{{ field(row.originalLine) }}</el-descriptions-item>
          <el-descriptions-item label="来源证据">{{ row.evidenceRef }}</el-descriptions-item>
          <el-descriptions-item label="核查行 ID">{{ row.id }}</el-descriptions-item>
        </el-descriptions>
      </el-tab-pane>
      <el-tab-pane name="history">
        <template #label
          ><span data-testid="history">变更历史（{{ history.length }}）</span></template
        >
        <el-empty v-if="!history.length" description="暂无版本记录" />
        <section class="revision" v-for="event in revisions" :key="event.version">
          <div class="line-title">
            <h4>版本 {{ event.version }} · {{ label(event.action) }}</h4>
            <el-tag v-if="event.decision" :type="event.decision === 'simulate' ? 'warning' : 'info'">{{ label(event.decision) }}</el-tag>
            <span>{{ event.at }}</span>
          </div>
          <div class="diff">
            <div v-for="(snapshot, i) in [event.before, event.after]" :key="i" :class="{ after: i === 1 }">
              <small>{{ i ? '变更后' : '变更前' }}</small>
              <template v-if="snapshot">
                <p>
                  {{ label(snapshot.status) }} · <b>{{ standard(snapshot) }}</b>
                </p>
                <p>映射 {{ label(snapshot.mappingVersion) }} · 规则 {{ label(snapshot.unitRuleVersion) }}</p>
                <p v-if="snapshot.reason" class="excluded">{{ label(snapshot.reason) }}</p>
                <p v-if="snapshot.proposedFactor">建议每箱 {{ snapshot.proposedFactor }} 瓶</p>
                <p v-if="snapshot.adoption">{{ label(snapshot.adoption) }} · {{ snapshot.adoptionRef }}</p>
              </template>
              <p v-else>无先前版本</p>
            </div>
          </div>
          <small>证据引用 {{ field(event.evidenceRef) }}</small>
        </section>
      </el-tab-pane>
    </el-tabs>
  </article>
</template>

<script setup lang="ts">
import { computed, ref } from 'vue'
import type { ReviewCommand, ReviewEvent, ReviewRow } from '/@/api/unit-review/data-contracts'
import { allowed, command, comparable, decisions, field, label, original, standard, type Operation, tone } from './review'

const props = defineProps<{ row: ReviewRow; history: ReviewEvent[]; actions: string[]; expectedOrgId: string; busy: boolean; receipt: string }>()
const emit = defineEmits<{ submit: [value: { operation: Operation; body: ReviewCommand }] }>()
const operation = computed(() => allowed(props.row, props.actions))
const choices = computed(() => (operation.value ? decisions(props.row, operation.value) : []))
const decision = ref(operation.value === 'review' ? '' : choices.value[0] || '')
const evidence = ref('')
const factor = ref('')
const formError = ref('')
const tab = ref('process')
const revisions = computed(() => [...props.history].sort((a, b) => (b.version ?? 0) - (a.version ?? 0)))
const hint = computed(() => {
  switch (operation.value) {
    case 'propose':
      return decision.value === 'convert' ? '仅为本行补充试算依据，提交后由另一人复核' : '保留原值与异常，提交处置建议后须异人复核'
    case 'review':
      return props.row.disposal ? '请核实处置建议及证据' : '请核实每箱 ' + props.row.proposedFactor + ' 瓶的建议及证据'
    case 'queue':
      return '只将当前版本的原行列入待重处理'
    case 'replay':
      return '只重算该原行，保留历史版本，不影响库存与账款'
    case 'adopt':
      return props.row.disposal ? '仅在核对处置证据后关闭，不计入可比汇总' : '仅模拟下游采用，不触发实际业务'
    default:
      return ''
  }
})
function save() {
  if (!operation.value || props.busy) return
  formError.value = ''
  try {
    const body = command(props.row, props.expectedOrgId, operation.value, decision.value, evidence.value, factor.value)
    emit('submit', { operation: operation.value, body })
  } catch (err) {
    formError.value = err instanceof Error ? err.message : '请核对输入'
  }
}
</script>

<style scoped lang="scss">
.ur-detail {
  font-size: 14px;
  line-height: 1.65;
  color: var(--el-text-color-regular);
  font-variant-numeric: tabular-nums;
  padding: 0 8px 16px;
  overflow-wrap: anywhere;
  h3,
  h4,
  strong {
    color: var(--el-text-color-primary);
    font-weight: 600;
  }
  h3 {
    font-size: 17px;
  }
  h4 {
    margin: 12px 0 8px;
    font-size: 15px;
  }
  .line-title,
  .line-result,
  .entry {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 10px;
  }
  .line-title > span:not(.el-tag),
  small {
    color: var(--el-text-color-secondary);
    font-size: 13px;
    font-weight: 400;
  }
  .line-result {
    padding: 14px 20px;
    border-radius: 8px;
    margin: 12px 0;
    background: var(--el-fill-color-lighter);
    gap: 24px;
    .el-icon {
      font-size: 23px;
      color: var(--el-text-color-secondary);
    }
    strong,
    small {
      display: block;
    }
    strong {
      font-size: 22px;
    }
    p {
      margin-left: auto;
    }
  }
  .excluded {
    color: var(--el-color-warning-dark-2);
  }
  form {
    border: 1px solid var(--el-border-color-lighter);
    border-radius: 6px;
    padding: 14px 16px;
    h4 {
      margin: 0;
    }
    h4 small {
      margin-left: 12px;
    }
    p {
      color: var(--el-color-danger);
      margin-top: 8px;
    }
  }
  .entry {
    align-items: flex-end;
    margin-top: 8px;
    label {
      width: 125px;
      font-size: 13px;
      display: flex;
      flex-direction: column;
      gap: 4px;
    }
    .evidence {
      flex: 1;
      min-width: 210px;
    }
  }
  .revision {
    padding: 10px 0;
    border-bottom: 1px solid var(--el-border-color-light);
    h4 {
      margin: 0;
    }
  }
  .diff {
    display: grid;
    grid-template-columns: repeat(2, minmax(0, 1fr));
    gap: 10px;
    margin: 8px 0;
    > div {
      border-radius: 5px;
      background: var(--el-fill-color-lighter);
      padding: 10px 14px;
    }
    .after {
      background: var(--el-color-primary-light-9);
    }
  }
  @media (max-width: 600px) {
    .diff {
      grid-template-columns: 1fr;
    }
    .line-result {
      gap: 12px;
      p {
        width: 100%;
      }
    }
    .entry .evidence {
      min-width: 100%;
    }
  }
}
</style>
