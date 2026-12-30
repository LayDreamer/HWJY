<template>
  <section v-if="task && plan && snapshot">
    <div class="title">
      <h3>{{ label(categories, plan.category) }} · {{ plan.warehouse }} / {{ plan.bin }} · {{ plan.productCode }} · {{ plan.batchId }}</h3>
      <el-tag :type="task.status === 'approved' ? 'success' : 'primary'">{{ label(statuses, task.status) }}</el-tag>
      <el-tag v-if="task.count?.total === 0" type="info">报零</el-tag>
    </div>
    <p>
      {{ plan.period }} {{ label(cycles, plan.cycle) }} · 范围 {{ plan.scopeVersion }} · 截止 {{ plan.cutoff?.replace('T', ' ') }} · 版本
      {{ task.version }}
    </p>
    <div class="summary">
      <div>
        截止账面<b>{{ snapshot.book ?? '待核' }}</b>
      </div>
      <div>
        初报<b>{{ first?.count?.total ?? '未报' }}</b>
      </div>
      <div>
        最新实盘<b>{{ task.count?.total ?? '未报' }}</b>
      </div>
      <div>
        账实差异<b :class="{ warning: task.count?.difference }">{{ task.count ? delta(task.count.difference) : '—' }}</b>
      </div>
      <div>
        核准数<b>{{ task.approved ?? '—' }}</b>
      </div>
    </div>
    <p>
      单位 {{ snapshot.standardUnit }} · {{ label(coverage, task.coverage) }}
      <template v-if="task.count"> · 逐码 {{ task.count.coded }} · 批次 {{ task.count.batch }} · 无码 {{ task.count.uncoded }}</template>
      <template v-if="task.approvedVersion != null"> · 核准版 {{ task.approvedVersion }}</template>
    </p>
    <el-alert v-if="activeAlerts.length" type="warning" :title="activeAlerts.join(' · ')" :closable="false" show-icon />
    <el-tabs v-model="tab">
      <el-tab-pane label="任务办理" name="operate">
        <el-alert v-if="history[0]?.action === 'return'" type="warning" :closable="false" :title="'退回原因 · ' + history[0].reason" />
        <CountEditor v-if="can('report')" :previous="latest?.lines ?? []" :busy="busy" @report="(body) => emit('report', body)" />
        <div v-if="decisions.length" class="review">
          <h3>核实盘点差异</h3>
          <p>
            上报原因 {{ latest?.reason || '未填' }} · 凭据
            {{ latest?.evidenceRef ? '已提供' : '缺失' }}。请在历史记录里核实清册和凭据，核准不会自动改账。
          </p>
          <el-form label-position="top" @submit.prevent>
            <el-form-item label="复核原因" required>
              <el-select v-model="reason" placeholder="请选择原因" aria-label="复核原因">
                <el-option v-for="text in reasons" :key="text" :value="text" />
              </el-select>
            </el-form-item>
            <el-form-item label="复核凭据引用" required>
              <el-input v-model.trim="evidence" autocomplete="off" placeholder="TEST-REF-02" maxlength="11" />
            </el-form-item>
          </el-form>
          <el-alert v-if="error" :title="error" type="error" :closable="false" />
          <el-button v-for="key in decisions" :key="key" :type="key === 'return' ? 'default' : 'primary'" :disabled="busy" @click="review(key)">
            {{ label(actions, key) }}
          </el-button>
        </div>
        <p v-if="!decisions.length && !can('report')">{{ instructions }}</p>
        <el-button v-if="can('precheck')" class="precheck" type="primary" :loading="busy" @click="emit('precheck')">{{
          lastCheck ? '重做期初预检' : '期初预检'
        }}</el-button>
      </el-tab-pane>
      <el-tab-pane label="三方对账与预检" name="compare">
        <table>
          <thead>
            <tr>
              <th>同范围来源</th>
              <th>可比量（{{ snapshot.standardUnit }}）</th>
              <th>与账面差异</th>
              <th>核对依据</th>
            </tr>
          </thead>
          <tbody>
            <tr>
              <td>财务账面</td>
              <td>{{ snapshot.book ?? '待核' }}</td>
              <td>基准</td>
              <td>{{ snapshot.authority }} · {{ snapshot.sourceVersion }}</td>
            </tr>
            <tr>
              <td>南大存量</td>
              <td>{{ snapshot.nanda ?? '待核' }}</td>
              <td>{{ delta(check?.nandaGap) }}</td>
              <td>截止存量</td>
            </tr>
            <tr>
              <td>ETS 码数据</td>
              <td>{{ snapshot.etsComparable ?? '待核' }}</td>
              <td>{{ delta(check?.etsGap) }}</td>
              <td>原始 {{ snapshot.etsCodes ?? '—' }} 码，仅供核对</td>
            </tr>
          </tbody>
        </table>
        <p>
          截止后收 {{ snapshot.received }}，发 {{ snapshot.shipped }}。后续只读核对数 <strong>{{ check?.afterCutoff ?? '待核' }}</strong
          >。实盘与核准数另列，不改变账面。
        </p>
        <h3>{{ plan.cycle === 'first' ? '期初预检' : '常态盘点交接' }}</h3>
        <p v-if="plan.cycle !== 'first'">保留本期核对记录，差异待责任方核实交接，不重导期初。</p>
        <template v-else>
          <p v-if="lastCheck">预检版 {{ lastCheck.version }} · {{ lastCheck.at }} · 批次 {{ lastCheck.batchKey?.slice(0, 12) || '—' }}…</p>
          <p v-else>尚未生成预检记录。以下为当前条件检查。</p>
          <el-alert
            v-if="recent?.eligible"
            type="success"
            :closable="false"
            show-icon
            :title="lastCheck ? '样本可交接 · 核准 ' + task.approved + ' ' + snapshot.standardUnit + ' · 未过账' : '满足样本预检条件，尚未交接'"
          />
          <el-alert v-else type="warning" title="该行暂不可交接" :closable="false" show-icon />
          <ul>
            <li v-for="item in recent?.errors" :key="item">{{ item }}</li>
          </ul>
        </template>
        <el-descriptions title="快照依据" border :column="2" size="small">
          <el-descriptions-item label="原商品编码">{{ facts.productCode }}</el-descriptions-item>
          <el-descriptions-item label="来源行">{{ facts.sourceRow }}</el-descriptions-item>
          <el-descriptions-item label="映射版本">{{ facts.mappingVersion }}</el-descriptions-item>
          <el-descriptions-item label="账面凭据">{{ snapshot.evidenceRef ? '已提供' : '缺失' }}</el-descriptions-item>
          <el-descriptions-item label="本地核实状态">{{ facts.localStatus }}</el-descriptions-item>
          <el-descriptions-item label="上游采用状态">{{ facts.adoption }}</el-descriptions-item>
          <el-descriptions-item label="单位版本">{{ snapshot.unitRuleVersion }}</el-descriptions-item>
          <el-descriptions-item label="关系版本">{{ snapshot.relationVersion }}</el-descriptions-item>
          <el-descriptions-item label="权益">{{ snapshot.rightsCleared ? '已核清' : '待核' }}</el-descriptions-item>
          <el-descriptions-item label="归属">{{ snapshot.ownershipClear ? '已核清' : '待核' }}</el-descriptions-item>
          <el-descriptions-item label="样本有效期" :span="2">{{ snapshot.validFrom }} 至 {{ snapshot.validUntil }}（不含）</el-descriptions-item>
        </el-descriptions>
        <details>
          <summary>查看范围标识与来源引用</summary>
          <p v-if="lastCheck">完整批次 {{ lastCheck.batchKey }}</p>
          <p>责任 {{ task.responsibility }} · 账套 {{ snapshot.ledger }} · 来源实例 {{ snapshot.sourceInstance }}</p>
          <p>商品 {{ snapshot.productId }} · 原键 {{ snapshot.sourceKey }} · 范围 {{ snapshot.scopeKey }}</p>
          <p>建单凭据 {{ plan.evidenceRef }} · 账面凭据 {{ snapshot.evidenceRef || '缺失' }}</p>
        </details>
      </el-tab-pane>
      <el-tab-pane :label="'历史记录（' + history.length + '）'" name="history">
        <p class="history-source">
          建单快照 · 原商品编码 {{ facts.productCode }} · 来源行 {{ facts.sourceRow }} · 映射版本 {{ facts.mappingVersion }}
          · 批次 {{ plan.batchId }} · 单位版本 {{ snapshot.unitRuleVersion }}
        </p>
        <el-collapse>
          <el-collapse-item v-for="row in history" :key="row.version" :name="row.version">
            <template #title>
              <strong>V{{ row.version }} · {{ label(actions, row.action) }}</strong>
              <span class="history">{{ label(roles, row.duty) }} · {{ label(statuses, row.status) }} · {{ row.at }}</span>
              <b v-if="row.count">实盘 {{ row.count.total }}</b>
            </template>
            <p>原因 {{ row.reason || '—' }} · 凭据 {{ row.evidenceRef || '未提供' }} · 照片 {{ row.photoRef || '未提供' }}</p>
            <p v-if="row.check && row.action === 'precheck'">
              {{ row.check.eligible ? '样本可交接' : '暂不可交接' }} · {{ row.batchKey }} · {{ row.check.errors?.join(' · ') }}
            </p>
            <p v-if="row.count">
              逐码 {{ row.count.coded }} · 批次 {{ row.count.batch }} · 无码 {{ row.count.uncoded }} · 差异 {{ delta(row.count.difference) }}
            </p>
            <el-table v-if="row.lines?.length" :data="row.lines" size="small" max-height="260">
              <el-table-column type="index" label="行" width="60" />
              <el-table-column label="方式"
                ><template #default="cell">{{ label(modes, cell.row.mode) }}</template></el-table-column
              >
              <el-table-column prop="quantity" label="数量" />
              <el-table-column prop="unit" label="单位" />
              <el-table-column prop="code" label="样本别名" />
            </el-table>
          </el-collapse-item>
        </el-collapse>
      </el-tab-pane>
    </el-tabs>
  </section>
</template>
<script setup lang="ts">
import { computed, ref } from 'vue'
import type { DetailView, ReviewInput, ReportInput } from '/@/api/stocktake/data-contracts'
import { label, categories, cycles, modes, actions, statuses, roles, reasons, coverage, delta, sourceFacts, validateEvidence } from './model'
import CountEditor from './CountEditor.vue'

const props = defineProps<{ detail: DetailView; busy: boolean; showCheck: boolean }>()
const emit = defineEmits<{ report: [input: ReportInput]; review: [input: ReviewInput]; precheck: [] }>()
const tab = ref(props.showCheck ? 'compare' : 'operate')
const task = computed(() => props.detail.task)
const plan = computed(() => task.value?.plan)
const snapshot = computed(() => task.value?.snapshot)
const facts = computed(() => sourceFacts(plan.value, snapshot.value))
const check = computed(() => task.value?.comparison)
const history = computed(() => [...(props.detail.history ?? [])].sort((a, b) => (b.version ?? 0) - (a.version ?? 0)))
const reports = computed(() => history.value.filter((row) => row.action === 'report' || row.action === 'relabel'))
const first = computed(() => reports.value.at(-1))
const latest = computed(() => reports.value[0])
const lastCheck = computed(() => history.value.find((row) => row.action === 'precheck' && row.check && row.version === task.value?.version))
const recent = computed(() => lastCheck.value?.check ?? check.value)
const activeAlerts = computed(() => Array.from(new Set([...(snapshot.value?.alerts ?? []), ...(task.value?.count?.alerts ?? [])])))
const can = (action: string) => task.value?.actions?.includes(action)
const decisions = computed(() => ['finance', 'approve', 'return'].filter(can))
const instructions = computed(() => {
  if (task.value?.status === 'approved')
    return plan.value?.cycle === 'first' ? '首盘核准快照已冻结，可在三方对账与预检中核对交接条件。' : '常态盘点已核准，差异保留待交接。'
  if (task.value?.status === 'accepted') return '已受理，等待财务核差。'
  if (task.value?.status === 'checked') return '已核差，等待区域独立复核。'
  return '当前账号无此任务的办理权限。请由责任人或有效受托人上报。'
})
const reason = ref('')
const evidence = ref('')
const error = ref('')
function review(decision: string) {
  error.value = !reason.value ? '请选择复核原因' : validateEvidence(evidence.value)
  if (!error.value && can(decision)) emit('review', { decision, reason: reason.value, evidenceRef: evidence.value })
}
</script>
<style scoped>
.title {
  display: flex;
  align-items: center;
  flex-wrap: wrap;
  gap: 8px;
}
h3 {
  font-size: 16px;
  color: var(--el-text-color-primary);
}
p {
  color: var(--el-text-color-regular);
  line-height: 1.75;
  margin: 10px 0;
  overflow-wrap: anywhere;
}
.summary {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(100px, 1fr));
  background: var(--el-fill-color-light);
  padding: 14px;
  gap: 12px;
  border-radius: 6px;
  color: var(--el-text-color-secondary);
  font-size: 13px;
}
.summary b {
  display: block;
  margin-top: 6px;
  color: var(--el-text-color-primary);
  font-size: 20px;
  font-variant-numeric: tabular-nums;
}
.summary .warning {
  color: var(--el-color-warning-dark-2);
}
.review {
  margin-top: 20px;
}
.precheck {
  margin-top: 16px;
}
.review .el-form {
  display: grid;
  gap: 16px;
  grid-template-columns: 1fr 1fr;
}
.el-alert {
  margin: 12px 0;
}
table {
  width: 100%;
  text-align: left;
  border-collapse: collapse;
}
th,
td {
  padding: 10px;
  border-bottom: 1px solid var(--el-border-color-lighter);
}
th {
  background: var(--el-fill-color-light);
}
li {
  margin: 6px 0 6px 20px;
  list-style: disc;
}
details,
.el-descriptions {
  margin-top: 18px;
}
summary {
  cursor: pointer;
  color: var(--el-color-primary);
}
.history {
  margin: 0 12px;
  color: var(--el-text-color-secondary);
}
</style>
