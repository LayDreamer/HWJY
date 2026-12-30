<template>
  <el-drawer v-model="visible" append-to-body size="min(875px, 97vw)" title="核查单详情" destroy-on-close :before-close="beforeClose">
    <template #header>
      <div class="ct-sheet">
        <div class="ct-row">
          <h2>核查单 {{ caseId }}</h2>
          <el-tag v-if="item" :type="item.state === 'Closed' ? 'success' : 'warning'">{{ label(item.state) }}</el-tag>
          <el-button link icon="ele-Refresh" type="primary" :disabled="busy" @click="reload">刷新原单</el-button>
        </div>
      </div>
    </template>
    <section v-loading="detail.state.busy" class="ct-sheet">
      <el-alert v-if="detail.state.error" type="error" :closable="false" :title="detail.state.error" />
      <div v-if="item" class="sheet">
        <div class="summary">
          <div class="ct-bar">
            <h3>最新结论 · {{ label(item.conclusion, '尚未裁决') }}</h3>
            <span class="ct-muted">版本 {{ item.version }} · 更新于 {{ stamp(item.updatedAt) }}</span>
          </div>
          <p>
            <b>{{ label(item.originalStatus) }}</b> · {{ item.reason }}
          </p>
          <dl class="ct-fields">
            <div>
              <dt>码标识 / 实物</dt>
              <dd>{{ item.codeId || '待核' }} / {{ item.physicalItemId || '待核' }}</dd>
            </div>
            <div>
              <dt>来源实例</dt>
              <dd>{{ item.sourceInstance || '归属待核' }}</dd>
            </div>
            <div>
              <dt>业务时间（北京时间）</dt>
              <dd>{{ stamp(item.occurredAt) }}</dd>
            </div>
            <div v-if="item.appealId">
              <dt>关联异议单</dt>
              <dd>{{ item.appealId }}</dd>
            </div>
          </dl>
        </div>
        <dl class="ct-fields progress">
          <div>
            <dt>本轮核查意见</dt>
            <dd>{{ label(item.decision, '待提交') }}</dd>
          </div>
          <div>
            <dt>商品映射</dt>
            <dd>{{ label(item.mappingStatus) }}</dd>
          </div>
          <div>
            <dt>业务重验</dt>
            <dd>{{ label(item.recheckStatus) }}</dd>
          </div>
          <div>
            <dt>原单更正</dt>
            <dd>{{ label(item.correctionStatus) }}</dd>
          </div>
        </dl>
        <p class="ct-muted">参与、出库与盘点由各自业务岗核验。本单不补发奖励、不扣库存，也不解除其他冻结。</p>
        <p v-if="receipt" class="receipt" role="status">已收到回执 {{ receipt }}，下方以原单最新进度为准。</p>
        <section class="handling">
          <h3>办理工单</h3>
          <p v-if="stale" class="ct-muted">请刷新原单，重新核对当时结论和待办。</p>
          <p v-else-if="!actions.length" class="ct-muted">
            {{
              item.state === 'Reviewing'
                ? '等待其他有权人员独立复核。本轮提报、补证及核查人员不能自审。'
                : '当前岗位无本阶段办理权限，可查看下方历史。'
            }}
          </p>
          <div v-else class="ct-row">
            <el-button
              v-for="name in actions"
              :key="name"
              :data-testid="'ct-action-' + name"
              :disabled="busy"
              :type="action === name ? 'primary' : 'default'"
              @click="choose(name)"
              >{{ label(name) }}</el-button
            >
          </div>
          <form v-if="action && !stale" autocomplete="off" @submit.prevent="execute">
            <p>{{ hints[action] }}</p>
            <el-radio-group v-if="action === 'submit'" v-model="decision" :disabled="busy">
              <el-radio value="Propose">建议修正</el-radio>
              <el-radio value="Restrict">维持限制</el-radio>
            </el-radio-group>
            <div v-if="requiresEvidence">
              <el-input
                v-model="evidence"
                data-testid="ct-evidence"
                type="password"
                autocomplete="off"
                placeholder="输入新的样本凭证引用"
                maxlength="21"
                :disabled="busy"
                style="max-width: 355px"
                clearable
              />
              <span v-if="evidence && !validEvidence(action, evidence)" class="format-error">请核对凭证引用格式</span>
            </div>
            <div class="ct-row confirm">
              <el-button type="primary" data-testid="ct-confirm" native-type="submit" :disabled="!ready" :loading="update.state.busy"
                >确认{{ label(action) }}</el-button
              >
              <el-button :disabled="busy" @click="choose('')">取消</el-button>
            </div>
          </form>
          <el-alert v-if="update.state.error" :title="update.state.error" type="error" :closable="false" />
        </section>
        <section>
          <div class="ct-bar">
            <h3>原单历史 · {{ entries.length }} 次记录</h3>
            <span class="ct-muted">最新在前 · 展开核对映射和回执</span>
          </div>
          <ol class="history">
            <li v-for="entry in entries" :key="entry.version!">
              <details>
                <summary>
                  <b>{{ label(entry.action) }}</b> · {{ entry.actorLabel }} · {{ stamp(entry.at) }}
                  <span class="ct-muted"> 版本 {{ entry.version }} · {{ label(entry.state) }}</span>
                  <span v-if="entry.evidenceRef"> · {{ entry.evidenceRef }}</span>
                </summary>
                <dl class="ct-fields">
                  <div>
                    <dt>当时意见 / 结论</dt>
                    <dd>{{ label(entry.decision) }} / {{ label(entry.conclusion) }}</dd>
                  </div>
                  <div>
                    <dt>商品 / 映射版本</dt>
                    <dd>{{ entry.productId || '—' }} / {{ entry.mappingVersion || '—' }}</dd>
                  </div>
                  <div>
                    <dt>关系版本</dt>
                    <dd>{{ entry.relationVersion || '—' }}</dd>
                  </div>
                  <div>
                    <dt>异议单</dt>
                    <dd>{{ entry.appealId || '首轮' }}</dd>
                  </div>
                  <div>
                    <dt>映射 / 重验 / 更正</dt>
                    <dd>{{ label(entry.mappingStatus) }} / {{ label(entry.recheckStatus) }} / {{ label(entry.correctionStatus) }}</dd>
                  </div>
                  <div>
                    <dt>回执编号</dt>
                    <dd>{{ entry.receiptId }}</dd>
                  </div>
                </dl>
              </details>
            </li>
          </ol>
        </section>
      </div>
    </section>
  </el-drawer>
</template>
<script setup lang="ts">
import { ref, computed, onDeactivated } from 'vue'
import { traceApi } from '/@/api/codeTrace/client'
import type { TraceScope, CaseCommand, CaseDetail } from '/@/api/codeTrace/data-contracts'
import { useRequest, commandKey } from '../shared/requests'
import { label, stamp, available, validEvidence, can } from '../shared/display'

const props = defineProps<{ scope: TraceScope }>()
const emit = defineEmits<{ expire: []; changed: [] }>()
const detail = useRequest<CaseDetail>(() => emit('expire'))
const update = useRequest<CaseDetail>(() => emit('expire'))
const visible = ref(false)
const item = computed(() => detail.state.data?.row)
const entries = computed(() => [...(detail.state.data?.entries ?? [])].reverse())
const actions = computed(() => available(props.scope, item.value))
const caseId = ref('')
const receipt = ref('')
const action = ref('')
const decision = ref('')
const evidence = ref('')
const key = commandKey()
const busy = computed(() => detail.state.busy || update.state.busy)
const stale = computed(() => ['CT.Stale', 'CT.Conflict', 'CT.State', 'CT.SelfReview'].includes(update.state.code))
const requiresEvidence = computed(() => ['supplement', 'appeal', 'correct', 'adopt'].includes(action.value))
const ready = computed(
  () =>
    !busy.value &&
    !stale.value &&
    !!item.value?.version &&
    actions.value.includes(action.value) &&
    validEvidence(action.value, evidence.value) &&
    (action.value !== 'submit' || !!decision.value)
)
const hints: Record<string, string> = {
  supplement: '沿原单追加记录。使用 TEST-REF- 加 2 至 12 位大写字母或数字，仅填样本引用。',
  appeal: '保留已结结论，凭新证据发起关联复核。使用 TEST-REF- 加 2 至 12 位大写字母或数字。',
  submit: '请选择核查意见，交由独立复核人裁决。',
  return: '退回原提报人补充证据，原有凭据继续保留。',
  review: '确认同意本轮核查意见。修正建议须等待上游回执。',
  adopt: '核对上游样本回执 TEST-ADOPT-01。仅在上游已采用时登记映射修正。',
  recheck: '重新核对已发布的身份和映射，重验失败则继续挂单。',
  correct: '核对样本更正回执 TEST-CORRECT-01，仅登记结果，不修改原交易。',
}
function choose(next: string) {
  update.clear()
  evidence.value = decision.value = ''
  action.value = next
}
function reload() {
  if (!visible.value || !caseId.value || update.state.busy) return
  choose('')
  const input = { expectedOrgId: props.scope.orgId!, caseId: caseId.value }
  detail.load(() => traceApi.detail(input))
}
function show(id: string, confirmation?: string | null) {
  if (!id || !can(props.scope, 'Detail') || update.state.busy) return
  receipt.value = confirmation || ''
  caseId.value = id
  visible.value = true
  reload()
}
function close() {
  visible.value = false
  detail.clear()
  choose('')
  receipt.value = caseId.value = ''
}
function beforeClose(done: () => void) {
  if (update.state.busy) return
  close()
  done()
}
async function execute() {
  const row = item.value
  if (!ready.value || !visible.value || !row?.caseId || row.caseId !== caseId.value) return
  const input: CaseCommand = {
    expectedOrgId: props.scope.orgId!,
    caseId: row.caseId,
    expectedVersion: row.version,
    action: action.value,
    evidenceRef: evidence.value || undefined,
    decision: decision.value || undefined,
  }
  receipt.value = ''
  const result = await update.load(() => traceApi.execute(input, key(input)))
  if (!result || !visible.value) return
  // Replays may return a historical receipt. Always reload the authorised current case.
  receipt.value = result.receiptId || ''
  reload()
  emit('changed')
}
onDeactivated(close)
defineExpose({ show })
</script>
<style scoped lang="scss">
.sheet {
  display: grid;
  gap: 14px;
}
.summary {
  border: 1px solid var(--ct-line);
  background: var(--ct-wash);
  border-radius: 7px;
  padding: 14px 17px;
  p {
    margin: 10px 0;
  }
}
.progress {
  gap: 10px;
}
.receipt {
  color: var(--el-color-success-dark-2);
  font-size: 13px;
}
.handling {
  padding: 14px 0;
  border-block: 1px solid var(--ct-line);
  h3 {
    margin-bottom: 10px;
  }
  form {
    background: var(--el-color-primary-light-9);
    border-radius: 6px;
    padding: 12px 14px;
    margin-top: 10px;
  }
  form p {
    margin: 0 0 8px;
  }
  .confirm,
  .el-alert {
    margin: 12px 0 0;
  }
  .format-error {
    color: var(--el-color-danger);
    padding-left: 10px;
    font-size: 13px;
  }
}
.history {
  padding: 0 0 0 13px;
  margin-top: 10px;
  li {
    position: relative;
    padding: 7px 0 7px 18px;
    border-left: 1px solid var(--el-border-color);
    list-style: none;
  }
  li::before {
    content: '';
    position: absolute;
    left: -5px;
    top: 14px;
    width: 9px;
    height: 9px;
    border-radius: 50%;
    background: var(--el-border-color);
  }
  li:first-child::before {
    background: var(--ct-accent);
  }
  summary {
    cursor: pointer;
  }
  dl {
    margin-top: 10px;
    padding: 10px;
    background: var(--ct-wash);
    font-size: 13px;
  }
}
</style>
