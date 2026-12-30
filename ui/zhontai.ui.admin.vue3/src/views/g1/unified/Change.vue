<template>
  <el-dialog v-model="show" :title="unbind ? '解除本机测试映射' : '建立或改绑本机测试映射'" width="min(610px, 94vw)" destroy-on-close append-to-body>
    <el-alert type="warning" :closable="false" title="两批脱敏样本没有正式对应关系。此操作只记录本机技术关联。" />
    <el-form label-position="top" style="margin-top: 18px">
      <el-form-item v-for="src in sources" :key="src" :label="sourceTitle(src)">
        <el-select
          v-if="!unbind"
          v-model="keys[src]"
          filterable
          remote
          clearable
          reserve-keyword
          :remote-method="(keyword: string) => search(src, keyword)"
          :placeholder="'输入' + sourceTitle(src) + '编码、名称或 ID（最多显示 30 项）'"
          :loading="options[src].state.busy"
        >
          <el-option
            v-for="p in options[src].state.data?.items"
            :key="p.sourceKey!"
            :value="p.sourceKey!"
            :label="'#' + p.sourceId + ' · ' + p.name + (p.unifiedId ? '（当前统一商品 #' + p.unifiedId + '）' : '')"
          />
        </el-select>
        <span v-else>{{ keys[src] }}</span>
        <span v-if="options[src].state.error">{{ options[src].state.error }}</span>
      </el-form-item>
      <el-form-item label="统一商品编码">
        <el-input v-model="code" :disabled="locked" maxlength="48" placeholder="大写字母、数字、下划线及短横线" />
      </el-form-item>
      <el-form-item label="统一商品名称"><el-input v-model="name" :disabled="locked" maxlength="100" /></el-form-item>
      <el-form-item label="本次测试依据"><el-input v-model="basis" placeholder="请填写本机核验依据，无需填写原码" maxlength="128" /></el-form-item>
      <el-checkbox v-model="confirm">已核对两个来源，确认按清单 V{{ revision }} 执行本次操作</el-checkbox>
    </el-form>
    <el-alert v-if="state.error" :title="state.error" type="error" />
    <template #footer>
      <el-button @click="show = false">取消</el-button>
      <el-button type="primary" :disabled="!ready" :loading="state.busy" @click="submit">{{ unbind ? '确认解除' : '确认映射' }}</el-button>
    </template>
  </el-dialog>
</template>
<script setup lang="ts">
import { ref, computed, reactive } from 'vue'
import { ElMessage } from 'element-plus'
import type { PageProductRow, ProductRow, Revision, UnifiedRow } from '/@/api/g1/data-contracts'
import { api, useCommand, useQuery } from '../shared/requests'
import { sourceTitle } from '../shared/display'

const sources = ['product', 'activity'] as const
type Source = (typeof sources)[number]
const keys = reactive({ product: '', activity: '' })
const options = { product: useQuery<PageProductRow>(), activity: useQuery<PageProductRow>() }
const emit = defineEmits<{ changed: [id: string] }>()
const { state, request, clear } = useQuery<Revision>()
const command = useCommand()
const show = ref(false)
const unbind = ref(false)
const confirm = ref(false)
const locked = ref(false)
const code = ref('')
const name = ref('')
const basis = ref('')
const revision = ref('')
const ready = computed(
  () =>
    confirm.value &&
    keys.product &&
    keys.activity &&
    /^[A-Z0-9_-]{1,48}$/.test(code.value) &&
    name.value.trim() &&
    basis.value.trim() &&
    revision.value
)
function search(src: Source, keyword: string) {
  options[src].request(() => api.products({ source: src, keyword, size: 30 }))
}
function open(version: string, product?: UnifiedRow, pair?: Pick<ProductRow, 'source' | 'sourceKey'>[]) {
  clear()
  show.value = true
  confirm.value = false
  revision.value = version
  locked.value = !!product
  unbind.value = !!pair
  code.value = product?.code ?? ''
  name.value = product?.name ?? ''
  basis.value = ''
  for (const src of sources) {
    keys[src] = pair?.find((p) => p.source === src)?.sourceKey ?? ''
    if (!pair) search(src, '')
  }
}
async function submit() {
  if (!ready.value) return
  const input = {
    productKey: keys.product,
    activityKey: keys.activity,
    code: code.value,
    name: name.value.trim(),
    basis: basis.value.trim(),
    action: unbind.value ? 'unbind' : 'bind',
    expectedRevision: revision.value,
  }
  await request(() => api.change(input, command(input)))
  if (!state.data?.productId) return
  show.value = false
  if (state.data.recoveryPending) ElMessage.warning('映射已生效，治理待恢复。请勿重复提交')
  else ElMessage.success('已记录测试映射清单 V' + state.data.version)
  emit('changed', state.data.productId)
}
defineExpose({ open })
</script>
