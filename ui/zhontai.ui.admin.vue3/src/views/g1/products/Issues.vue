<template>
  <el-drawer v-model="show" title="来源核查单" size="min(870px, 96vw)" destroy-on-close @closed="clear">
    <div class="g1-detail" v-loading="state.busy">
      <el-alert v-if="state.error" type="error" :title="state.error" />
      <template v-else>
        <span class="g1-sub">{{ sourceTitle(source) }} · 按发现版本保留各次核查记录</span>
        <el-table :data="state.data?.items ?? []" empty-text="暂无核查单">
          <el-table-column label="编号" prop="id" width="78" />
          <el-table-column label="待核原因" prop="details" min-width="140" />
          <el-table-column label="发现 / 原始版本" min-width="148"
            ><template #default="{ row }">{{ row.version }} / {{ row.origin }}</template></el-table-column
          >
          <el-table-column label="观察行" prop="observation" width="94" />
          <el-table-column label="状态" width="96"
            ><template #default="{ row }">{{ status(row.state) }}</template></el-table-column
          >
          <el-table-column label="操作" width="100"
            ><template #default="{ row }">
              <el-button v-auth="'api:admin:nanda:issue'" type="primary" link @click="openIssue(row.id)">查看核查</el-button>
            </template></el-table-column
          >
        </el-table>
        <el-pagination
          :total="state.data?.total ?? 0"
          :current-page="page"
          :page-size="10"
          layout="total, prev, pager, next"
          @current-change="load"
        />
      </template>
    </div>
  </el-drawer>
  <el-drawer v-model="focus" title="核查详情" size="min(600px, 95vw)" append-to-body @closed="detail.clear">
    <div v-loading="detail.state.busy" class="g1-detail">
      <el-alert v-if="detail.state.error" type="error" :title="detail.state.error" />
      <template v-if="item">
        <el-descriptions :column="1" border>
          <el-descriptions-item label="核查单">#{{ item.id }} · {{ status(item.state) }}</el-descriptions-item>
          <el-descriptions-item label="来源">{{ sourceTitle(source) }} · 对象 {{ item.objectId }} · {{ item.sourceKey }}</el-descriptions-item>
          <el-descriptions-item label="发现版本 / 原始版本">{{ item.version }} / {{ item.origin }}</el-descriptions-item>
          <el-descriptions-item label="实际观察行"
            >{{ item.observation }}
            <el-button v-if="can('raw') && item.observation" link type="primary" @click="raw?.open(item)">回查原始字段</el-button>
          </el-descriptions-item>
          <el-descriptions-item label="待核原因">{{ item.details }}</el-descriptions-item>
          <el-descriptions-item v-if="item.handler" label="处理人 / 依据">{{ item.handler }} · {{ item.evidence }}</el-descriptions-item>
          <el-descriptions-item v-if="item.reviewer" label="复核人 / 依据">{{ item.reviewer }} · {{ item.reviewEvidence }}</el-descriptions-item>
        </el-descriptions>
        <template v-if="can('resolve') && item.state !== 'Reviewed'">
          <h3>{{ item.state === 'Pending' ? '记录处理依据' : '交由另一名授权人员复核' }}</h3>
          <el-input v-model="evidence" type="textarea" :rows="3" placeholder="限本机核验，请勿输入原码或个人信息" maxlength="128" show-word-limit />
          <el-alert v-if="action.state.error" :title="action.state.error" type="error" />
          <el-button style="margin-top: 16px" type="primary" :disabled="!evidence.trim()" :loading="action.state.busy" @click="resolve">
            {{ item.state === 'Pending' ? '提交处理记录' : '确认复核' }}
          </el-button>
        </template>
      </template>
    </div>
  </el-drawer>
  <RawFields ref="raw" />
</template>
<script setup lang="ts">
import { ref, computed } from 'vue'
import { ElMessage } from 'element-plus'
import type { Issue, PageIssue } from '/@/api/g1/data-contracts'
import { can, api, useQuery, useCommand } from '../shared/requests'
import { sourceTitle, status } from '../shared/display'
import RawFields from '../shared/RawFields.vue'
const emit = defineEmits<{ changed: [] }>()
const { state, request, clear } = useQuery<PageIssue>()
const action = useQuery<string>()
const options = useCommand()
const detail = useQuery<Issue>()
const item = computed(() => detail.state.data)
const raw = ref<InstanceType<typeof RawFields>>()
const show = ref(false)
const focus = ref(false)
const source = ref('')
const page = ref(1)
const evidence = ref('')
function load(next: number) {
  page.value = next
  request(() => api.issues({ source: source.value, page: next, size: 10 }))
}
function open(alias: string, id?: string | null) {
  source.value = alias
  if (id) return openIssue(id)
  show.value = true
  load(1)
}
function openIssue(id: string) {
  focus.value = true
  evidence.value = ''
  action.clear()
  detail.request(() => api.issue({ source: source.value, id }))
}
async function resolve() {
  const input = { id: item.value!.id!, action: item.value!.state === 'Pending' ? 'handle' : 'review', evidence: evidence.value.trim() }
  await action.request(() => api.resolve(input, options(input)))
  if (action.state.data) {
    ElMessage.success('核查记录已保存')
    openIssue(input.id)
    if (show.value) load(page.value)
    emit('changed')
  }
}
defineExpose({ open })
</script>
