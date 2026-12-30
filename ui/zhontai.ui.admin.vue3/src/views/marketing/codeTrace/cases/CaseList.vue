<template>
  <form class="ct-filter" autocomplete="off" @submit.prevent="search">
    <label
      >核查状态
      <el-select v-model="filters.state" style="width: 156px" clearable value-on-clear="" placeholder="全部状态">
        <el-option v-for="(name, key) in stages" :key="key" :value="key" :label="name" />
      </el-select>
    </label>
    <label>原工单编号<el-input v-model="filters.caseId" inputmode="numeric" maxlength="19" placeholder="输入工单编号" clearable /></label>
    <label>码标识<el-input v-model="filters.codeId" maxlength="64" placeholder="输入内部标识，勿填原码" clearable /></label>
    <el-button type="primary" icon="ele-Search" native-type="submit" :loading="state.busy">查询</el-button>
    <el-button @click="reset">重置</el-button>
  </form>
  <el-alert v-if="state.error" :title="state.error" type="error" :closable="false" show-icon />
  <section v-loading="state.busy" class="ct-cases">
    <div class="ct-bar line">
      <h3>
        异常工单 <span v-if="state.data" class="ct-muted">共 {{ state.data.total }} 条</span>
      </h3>
      <span class="ct-muted">按原单逐次补证，独立复核后保留历史结论</span>
    </div>
    <el-table
      :data="state.data?.items || []"
      :empty-text="state.busy ? '正在核对权限和记录' : state.error ? '未能读取记录' : '当前筛选条件下暂无异常工单'"
    >
      <el-table-column label="原工单 / 状态" min-width="190">
        <template #default="{ row }">
          <b>{{ row.caseId }}</b>
          <div class="sub">
            <el-tag :type="row.state === 'Closed' ? 'success' : 'warning'" size="small">{{ label(row.state) }}</el-tag> · 版本 {{ row.version }}
          </div>
        </template>
      </el-table-column>
      <el-table-column label="异常 / 来源" min-width="155">
        <template #default="{ row }">
          {{ label(row.originalStatus) }}
          <div class="sub">{{ row.sourceInstance || '归属待核' }}</div>
        </template>
      </el-table-column>
      <el-table-column label="码标识 / 实物" min-width="155">
        <template #default="{ row }">
          {{ row.codeId || '待核' }}
          <div class="sub">{{ row.physicalItemId || '实物待核' }}</div>
        </template>
      </el-table-column>
      <el-table-column label="原始原因" prop="reason" min-width="188" />
      <el-table-column label="最新结论 / 重验" min-width="145">
        <template #default="{ row }">
          {{ label(row.conclusion, '未裁决') }}
          <div class="sub">{{ label(row.recheckStatus) }}</div>
        </template>
      </el-table-column>
      <el-table-column label="更新于（北京时间）" min-width="172"
        ><template #default="{ row }">{{ stamp(row.updatedAt) }}</template></el-table-column
      >
      <el-table-column v-if="can(scope, 'Detail')" label="操作" fixed="right" width="105">
        <template #default="{ row }">
          <el-button type="primary" link data-testid="ct-detail" @click="sheet?.show(row.caseId)">查看工单</el-button>
        </template>
      </el-table-column>
    </el-table>
    <el-pagination
      v-if="state.data?.total"
      background
      :page-size="size"
      :current-page="page"
      layout="total,prev,pager,next"
      :total="state.data.total"
      @current-change="list"
    />
  </section>
  <CaseSheet ref="sheet" :scope="scope" @expire="$emit('expire')" @changed="list(page)" />
</template>
<script setup lang="ts">
import { ref, reactive, onMounted } from 'vue'
import type { TraceScope, CasePage, CaseFilter } from '/@/api/codeTrace/data-contracts'
import { traceApi } from '/@/api/codeTrace/client'
import { useRequest } from '../shared/requests'
import { can, label, stamp, stages } from '../shared/display'
import CaseSheet from './CaseSheet.vue'

const props = defineProps<{ scope: TraceScope }>()
const emit = defineEmits<{ expire: [] }>()
const { state, load } = useRequest<CasePage>(() => emit('expire'))
const filters = reactive({ state: '', caseId: '', codeId: '' })
const sheet = ref<InstanceType<typeof CaseSheet>>()
const page = ref(1)
const size = 15
let applied: CaseFilter
function list(next: number) {
  page.value = next
  const input = { ...applied, page: next, size }
  load(() => traceApi.list(input))
}
function search() {
  applied = {
    expectedOrgId: props.scope.orgId!,
    state: filters.state || undefined,
    caseId: filters.caseId.trim() || undefined,
    codeId: filters.codeId.trim() || undefined,
  }
  list(1)
}
function reset() {
  filters.state = filters.caseId = filters.codeId = ''
  search()
}
onMounted(search)
</script>
<style scoped lang="scss">
.line {
  border-top: 1px solid var(--ct-line);
  padding: 16px 0;
}
.sub {
  font-size: 12px;
  color: var(--el-text-color-secondary);
  margin-top: 5px;
}
.el-pagination {
  margin-top: 20px;
  justify-content: flex-end;
  overflow: auto;
}
</style>
