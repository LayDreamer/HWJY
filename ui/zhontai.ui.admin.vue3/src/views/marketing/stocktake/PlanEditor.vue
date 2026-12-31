<template>
  <el-form label-position="top" @submit.prevent="save">
    <div class="grid">
      <el-form-item label="盘点周期" required>
        <el-radio-group v-model="plan.cycle">
          <el-radio-button v-for="(title, key) in cycles" :key="key" :value="key">{{ title }}</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item label="业务对象" required>
        <el-select v-model="plan.category" aria-label="业务对象">
          <el-option v-for="(title, key) in categories" :key="key" :label="title" :value="key" />
        </el-select>
      </el-form-item>
      <template v-if="plan.category === 'channel1'">
        <el-form-item label="总经销商"><el-input v-model="plan.dealer" placeholder="绑定总经销商编码" /></el-form-item>
        <el-form-item label="指定门店"><el-input v-model="plan.shop" placeholder="绑定门店编码" /></el-form-item>
      </template>
      <el-form-item label="盘点期间" required>
        <el-date-picker v-model="plan.period" type="month" value-format="YYYY-MM" :clearable="false" aria-label="盘点期间" @change="syncCutoff" />
      </el-form-item>
      <el-form-item label="截止点（北京时间）" required>
        <el-date-picker v-model="localCutoff" type="datetime" value-format="YYYY-MM-DDTHH:mm:ss" :clearable="false" aria-label="截止点" />
      </el-form-item>
      <el-form-item label="仓库 · 隔离样本" required>
        <el-select v-model="plan.warehouse" aria-label="仓库">
          <el-option v-for="(title, key) in warehouses" :key="key" :label="key + ' · ' + title" :value="key" />
        </el-select>
      </el-form-item>
      <el-form-item label="库位" required>
        <el-radio-group v-model="plan.bin">
          <el-radio-button value="B01">B01</el-radio-button><el-radio-button value="B02">B02</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item label="原商品编码" required>
        <el-radio-group v-model="plan.productCode">
          <el-radio-button value="00017">00017</el-radio-button><el-radio-button value="00018">00018</el-radio-button>
        </el-radio-group>
      </el-form-item>
      <el-form-item label="批次" required>
        <el-select v-model="plan.batchId" aria-label="批次">
          <el-option v-for="batch in ['OLD-01', 'NEW-01', 'NO-RULE']" :key="batch" :value="batch" />
        </el-select>
      </el-form-item>
      <el-form-item label="范围版本" required>
        <el-input v-model.trim="plan.scopeVersion" maxlength="16" placeholder="V1" />
      </el-form-item>
      <el-form-item label="建单凭据引用" required>
        <el-input v-model.trim="plan.evidenceRef" maxlength="11" placeholder="TEST-REF-01" autocomplete="off" />
      </el-form-item>
    </div>
    <p>系统按当前授权确定责任主体，并按账套、业务对象及期间锁定账面来源。一个任务对应一个仓品批。</p>
    <el-alert v-if="error" type="error" :title="error" :closable="false" />
    <el-button type="primary" native-type="submit" :loading="busy">创建任务</el-button>
  </el-form>
</template>
<script setup lang="ts">
import { computed, reactive, ref } from 'vue'
import dayjs from 'dayjs'
import type { Plan } from '/@/api/stocktake/data-contracts'
import { categories, cycles, defaultPlan, warehouses, validatePlan } from './model'

defineProps<{ busy: boolean }>()
const emit = defineEmits<{ create: [plan: Plan] }>()
const plan = reactive(defaultPlan())
const error = ref('')
const localCutoff = computed({
  get: () => plan.cutoff?.slice(0, 19) ?? '',
  set: (value: string) => {
    plan.cutoff = value + '+08:00'
  },
})
function syncCutoff() {
  plan.cutoff = dayjs(plan.period + '-01')
    .endOf('month')
    .format('YYYY-MM-DDTHH:mm:ss[+08:00]')
}
function save() {
  error.value = validatePlan(plan)
  if (!error.value) emit('create', { ...plan })
}
</script>
<style scoped>
.grid {
  display: grid;
  gap: 0 20px;
  grid-template-columns: repeat(auto-fit, minmax(min(260px, 100%), 1fr));
}
.grid :deep(.el-date-editor.el-input) {
  width: 100%;
}
p {
  color: var(--el-text-color-secondary);
  line-height: 1.7;
  margin: 0 0 14px;
}
.el-button {
  margin-top: 12px;
}
</style>
