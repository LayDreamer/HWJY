<template>
  <section class="layout-padding">
    <div class="layout-padding-auto layout-padding-view ur-panel">
      <header class="ur-head">
        <div class="ur-title">
          <h2>商品规格与单位核查</h2>
          <el-tag type="warning" effect="plain">本机试算 · 合成数据</el-tag>
          <span v-if="scope">{{ scope.orgName }}</span>
        </div>
        <div>
          <el-button data-testid="refresh" icon="ele-Refresh" :disabled="busy" @click="refresh">刷新</el-button>
          <el-button
            v-if="actions.includes('import') && scope?.orgId"
            type="primary"
            data-testid="import"
            icon="ele-Upload"
            :disabled="busy"
            @click="submit({ operation: 'import', body: { expectedOrgId: scope.orgId } })"
            >导入样本</el-button
          >
        </div>
      </header>
      <el-alert v-if="error" type="error" :closable="false" show-icon :title="error">
        <el-button v-if="canRetry" :disabled="busy" data-testid="retry" type="primary" @click="retry">重试原请求</el-button>
        <el-button :disabled="busy" @click="refresh">重新查询</el-button>
      </el-alert>
      <section v-else class="ur-results" v-loading="busy" aria-label="核查结果">
        <div class="ur-stats" v-if="board">
          <div>
            <span>筛选结果</span><strong>{{ board.total }}</strong
            >行
          </div>
          <div>
            <span>可比</span><strong class="ur-ok">{{ board.comparable }}</strong
            >行
          </div>
          <div>
            <span>不可比</span><strong class="ur-warn">{{ board.incomparable }}</strong
            >行
          </div>
          <el-button text type="primary" :disabled="!board.totals?.length" data-testid="totals" @click="totals = !totals">
            {{ totals ? '收起汇总' : '查看可比汇总' }}<el-icon class="ur-arrow"><ele-ArrowUp v-if="totals" /><ele-ArrowDown v-else /></el-icon>
          </el-button>
        </div>
        <div v-if="totals && board?.totals?.length" class="ur-totals">
          <p>仅汇总本次筛选内可比较的标准量，按来源实例、统一商品及标准单位分列。</p>
          <el-table :data="board.totals" max-height="185" size="small">
            <el-table-column label="来源实例" prop="sourceInstance" />
            <el-table-column label="统一商品 ID" prop="productId" />
            <el-table-column label="标准数量" prop="standardQuantity" align="right" />
            <el-table-column label="标准单位" prop="standardUnit" align="center" />
          </el-table>
        </div>
        <div v-if="scope" class="ur-filters">
          <el-select value-on-clear="" v-model="source" data-testid="source" aria-label="来源实例" placeholder="全部来源" clearable :disabled="busy" @change="filter">
            <el-option v-for="s in board?.sources" :key="s" :label="s" :value="s" />
          </el-select>
          <el-select
            v-model="batch"
            value-on-clear=""
            data-testid="batch"
            aria-label="批次"
            placeholder="全部批次"
            clearable
            filterable
            :disabled="busy"
            @change="filter"
          >
            <el-option v-for="s in board?.batches" :key="s" :label="s" :value="s" />
          </el-select>
          <el-select
            v-model="reason"
            value-on-clear=""
            data-testid="reason"
            aria-label="核查原因"
            placeholder="全部核查原因"
            clearable
            :disabled="busy"
            @change="filter"
          >
            <el-option v-for="s in board?.reasons" :key="s" :label="label(s)" :value="s" />
          </el-select>
          <el-button :disabled="busy" @click="reset">重置</el-button>
          <span class="ur-note" aria-live="polite">{{ receipt || '按业务发生时点核对，试算不入账' }}</span>
        </div>
        <div class="ur-table">
          <el-table v-if="board" :data="board.items ?? []" row-key="id" height="100%">
            <template #empty>
              <span v-if="batch || source || reason">当前筛选没有匹配的原行，请调整条件</span>
              <span v-else>{{ actions.includes('import') ? '尚无核查记录，请导入合成样本' : '当前授权范围暂无核查记录' }}</span>
            </template>
            <el-table-column label="商品 / 原规格" min-width="165">
              <template #default="{ row }"
                ><b>{{ row.productName }}</b
                ><small>{{ row.productCode }} · {{ row.spec || '缺规格' }}</small></template
              >
            </el-table-column>
            <el-table-column label="批次 / 业务时间" min-width="155">
              <template #default="{ row }"
                >{{ row.batchId }}<small>{{ timestamp(row.occurredAt) }}</small></template
              >
            </el-table-column>
            <el-table-column label="来源 / 原行" min-width="115">
              <template #default="{ row }"
                >{{ row.sourceInstance }}<small>{{ row.sourceKey }}</small></template
              >
            </el-table-column>
            <el-table-column label="原始量" align="right" min-width="96">
              <template #default="{ row }"
                >{{ original(row) }}<small>{{ label(row.documentType) }}</small></template
              >
            </el-table-column>
            <el-table-column label="标准量" align="right" min-width="100">
              <template #default="{ row }"
                ><b :class="comparable(row) ? 'ur-ok' : 'ur-na'">{{ standard(row) }}</b></template
              >
            </el-table-column>
            <el-table-column label="换算规则 / 核查原因" min-width="162">
              <template #default="{ row }">
                <span :class="{ 'ur-warn': !!row.reason }">{{ label(row.reason || row.unitRuleVersion) }}</span>
                <small v-if="row.factor && comparable(row)">1 {{ row.unit }} = {{ row.factor }} {{ row.standardUnit }}</small>
              </template>
            </el-table-column>
            <el-table-column label="状态" min-width="110">
              <template #default="{ row }">
                <el-tag size="small" :type="tone(row.status)">{{ label(row.status) }}</el-tag>
                <small v-if="row.adoption">{{ label(row.adoption) }}</small>
              </template>
            </el-table-column>
            <el-table-column v-if="actions.includes('detail')" label="操作" fixed="right" width="88" align="center">
              <template #default="{ row }">
                <el-button link type="primary" :disabled="busy" :data-testid="'detail-' + row.batchId" @click="open(row.id)">查看详情</el-button>
              </template>
            </el-table-column>
          </el-table>
        </div>
        <el-pagination
          v-if="board?.total"
          background
          :disabled="busy"
          :current-page="page"
          :page-size="size"
          :total="board.total"
          layout="total, prev, pager, next"
          @current-change="query"
        />
      </section>
      <el-drawer
        :model-value="!!detail"
        title="原行核查"
        size="min(820px, 96vw)"
        destroy-on-close
        :close-on-click-modal="false"
        :close-on-press-escape="!busy"
        :show-close="!busy"
        @update:model-value="detail = undefined"
      >
        <RowDetail
          v-if="detail?.row && scope?.orgId"
          :key="detail.row.id + '/' + detail.row.version"
          :row="detail.row"
          :history="detail.history ?? []"
          :actions="actions"
          :expected-org-id="scope.orgId"
          :busy="busy"
          :receipt="receipt"
          @submit="submit"
        />
      </el-drawer>
    </div>
  </section>
</template>

<script setup lang="ts" name="g1/unit-review">
import { ref, onActivated, onBeforeUnmount, onDeactivated, onMounted } from 'vue'
import { usePageLogin } from '/@/utils/pageLogin'
import { loginScope } from '/@/utils/loginScope'
import { comparable, label, original, standard, timestamp, tone } from './review'
import { reviewSession } from './session'
import RowDetail from './RowDetail.vue'

const {
  scope,
  board,
  detail,
  busy,
  error,
  receipt,
  actions,
  page,
  size,
  source,
  reason,
  batch,
  canRetry,
  retry,
  start,
  invalidate,
  query,
  open,
  resetFilters,
  submit,
} = reviewSession(loginScope)
const totals = ref(false)
const currentLogin = usePageLogin(() => {
  totals.value = false
  invalidate('登录或权限已变化，请重新打开页面。')
})
function refresh() {
  if (!currentLogin()) return
  totals.value = false
  return start()
}
function filter() {
  totals.value = false
  return query(1)
}
function reset() {
  resetFilters()
  return filter()
}
let active = false
function activate() {
  if (active) return
  active = true
  refresh()
}
function deactivate() {
  active = false
  invalidate()
}
onMounted(activate)
onActivated(activate)
onDeactivated(deactivate)
onBeforeUnmount(deactivate)
</script>

<style scoped lang="scss">
.ur-panel {
  display: flex;
  flex-direction: column;
  gap: 16px;
  padding: 20px 22px;
  color: var(--el-text-color-primary);
  font-size: 14px;
  font-variant-numeric: tabular-nums;
  .ur-head,
  .ur-title,
  .ur-filters,
  .ur-stats {
    display: flex;
    align-items: center;
    flex-wrap: wrap;
    gap: 10px;
  }
  .ur-head {
    justify-content: space-between;
  }
  .ur-title > span:last-child,
  .ur-note {
    color: var(--el-text-color-secondary);
    font-size: 13px;
  }
  h2 {
    font-size: 19px;
    font-weight: 600;
  }
  .ur-results {
    display: flex;
    flex-direction: column;
    flex: 1;
    gap: 14px;
    min-height: 0;
    overflow: auto;
  }
  .ur-stats {
    background: var(--el-fill-color-lighter);
    border: 1px solid var(--el-border-color-lighter);
    border-radius: 7px;
    padding: 14px 18px;
    gap: 14px;
    > div {
      flex: 1;
      min-width: 118px;
      color: var(--el-text-color-secondary);
      font-size: 12px;
    }
    span {
      color: var(--el-text-color-regular);
      font-size: 14px;
    }
    strong {
      font-size: 24px;
      margin: 0 5px 0 12px;
      color: var(--el-text-color-primary);
      font-weight: 600;
    }
  }
  .ur-arrow {
    margin-left: 6px;
  }
  .ur-totals p {
    margin: 0 0 6px;
    font-size: 13px;
    color: var(--el-text-color-regular);
  }
  .ur-filters {
    .el-select {
      width: 155px;
    }
    .el-select:nth-child(3) {
      width: 226px;
    }
    .ur-note {
      margin-left: auto;
    }
  }
  :global(html.dark .ur-panel .el-button.is-link),
  :global(html.dark .ur-panel .el-button.is-text),
  :global(html.dark .ur-panel .el-tag--primary),
  :global(html.dark .ur-detail .el-tabs__item.is-active) {
    color: #b8b0ff;
  }
  .ur-table {
    flex: 1;
    min-height: 215px;
  }
  .el-table {
    --el-table-header-bg-color: var(--el-fill-color-light);
    --el-table-header-text-color: var(--el-text-color-regular);
    b {
      font-weight: 600;
    }
    small {
      display: block;
      color: var(--el-text-color-secondary);
      font-size: 12px;
      line-height: 1.6;
    }
  }
  .el-pagination {
    justify-content: flex-end;
  }
  .ur-stats .ur-ok,
  .ur-ok {
    color: var(--el-color-success-dark-2);
  }
  .ur-stats .ur-warn,
  .ur-warn {
    color: var(--el-color-warning-dark-2);
  }
  .ur-na {
    color: var(--el-text-color-secondary);
  }
  @media (max-width: 720px) {
    padding: 12px;
    .ur-stats {
      padding: 6px;
      strong {
        font-size: 18px;
      }
    }
    .ur-filters {
      .el-select,
      .el-select:nth-child(3) {
        width: calc(50% - 6px);
      }
    }
  }
}
</style>
