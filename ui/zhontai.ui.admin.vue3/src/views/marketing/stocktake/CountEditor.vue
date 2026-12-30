<template>
  <el-form label-position="top" @submit.prevent="save">
    <div class="heading">
      <strong>{{ previous.length ? '补报 · 提交完整清册' : '初报清册' }}</strong>
      <el-checkbox v-if="previous.length" v-model="relabel" @change="reason = relabel ? '补码' : ''">仅补码，保持总量</el-checkbox>
    </div>
    <p>逐码使用样本别名，箱、盒、瓶按实物核对。报零请明确填写 0，空白视为未填。首盘、差异、补报请附凭据，有差异或补正时请选择原因。</p>
    <div class="sheet">
      <div class="line columns"><span>行</span><span>方式</span><span>样本码别名</span><span>数量</span><span>单位</span></div>
      <div v-for="(line, index) in lines" :key="index" class="line">
        <span>{{ index + 1 }}</span>
        <el-select v-model="line.mode" :aria-label="'第' + (index + 1) + '行方式'" @change="changeMode(line)">
          <el-option v-for="(text, key) in modes" :key="key" :label="text" :value="key" />
        </el-select>
        <el-input
          v-if="line.mode === 'code'"
          v-model.trim="line.code"
          :aria-label="'第' + (index + 1) + '行样本码别名'"
          :placeholder="example(line.unit)"
          maxlength="12"
          autocomplete="off"
        />
        <span v-else>—</span>
        <el-input-number
          v-model="line.quantity"
          :aria-label="'第' + (index + 1) + '行数量'"
          :controls="false"
          :disabled="line.mode === 'code'"
          placeholder="填写数量"
        />
        <el-select v-model="line.unit" :aria-label="'第' + (index + 1) + '行单位'">
          <el-option v-for="unit in ['瓶', '盒', '箱']" :key="unit" :value="unit" />
        </el-select>
        <el-button link type="danger" :disabled="lines.length === 1" @click="lines.splice(index, 1)">删除</el-button>
      </div>
    </div>
    <div class="heading">
      <el-button icon="ele-Plus" :disabled="lines.length >= 200" @click="lines.push(blankLine())">增加一行</el-button>
      <span>{{ lines.length }} / 200 行</span>
    </div>
    <div class="references">
      <el-form-item label="上报凭据引用">
        <el-input v-model.trim="evidenceRef" autocomplete="off" maxlength="11" placeholder="TEST-REF-01" />
      </el-form-item>
      <el-form-item label="补充照片引用（选填）">
        <el-input v-model.trim="photoRef" autocomplete="off" maxlength="13" placeholder="TEST-PHOTO-01" />
      </el-form-item>
      <el-form-item label="上报原因">
        <el-select v-model="reason" clearable :disabled="relabel" placeholder="有差异请选原因" aria-label="上报原因">
          <el-option v-for="text in reasons" :key="text" :value="text" />
        </el-select>
      </el-form-item>
    </div>
    <el-alert v-if="error" type="error" :title="error" :closable="false" />
    <el-button type="primary" :loading="busy" native-type="submit">{{ relabel ? '提交补码' : previous.length ? '提交补报' : '提交上报' }}</el-button>
  </el-form>
</template>
<script setup lang="ts">
import { ref } from 'vue'
import type { CountLine, ReportInput } from '/@/api/stocktake/data-contracts'
import { type DraftLine, blankLine, modes, reasons, validateEvidence, validateLines } from './model'

const props = defineProps<{ previous: CountLine[]; busy: boolean }>()
const emit = defineEmits<{ report: [body: ReportInput] }>()
const lines = ref<DraftLine[]>(props.previous.length ? props.previous.map((line) => ({ ...line })) : [blankLine()])
const evidenceRef = ref('')
const photoRef = ref('')
const reason = ref('')
const relabel = ref(false)
const error = ref('')

function example(unit?: string | null) {
  return unit === '箱' ? 'BOX-01' : unit === '盒' ? 'PACK-01' : 'BOT-01'
}
function changeMode(line: DraftLine) {
  line.code = undefined
  line.quantity = line.mode === 'code' ? 1 : undefined
}
function save() {
  error.value = validateLines(lines.value)
  if (!error.value && evidenceRef.value) error.value = validateEvidence(evidenceRef.value)
  if (!error.value && photoRef.value && !/^TEST-PHOTO-(0[1-9]|[1-9]\d)$/.test(photoRef.value)) error.value = '照片仅接受 TEST-PHOTO-01 至 99 样本引用'
  if (!error.value)
    emit('report', {
      lines: lines.value.map((line) => ({ ...line, quantity: line.quantity! })),
      evidenceRef: evidenceRef.value,
      photoRef: photoRef.value || null,
      reason: reason.value,
      relabel: relabel.value,
    })
}
</script>
<style scoped>
.heading {
  display: flex;
  align-items: center;
  justify-content: space-between;
  margin: 10px 0;
}
p,
.heading span {
  color: var(--el-text-color-secondary);
  line-height: 1.6;
}
.sheet {
  overflow: auto;
  max-height: 320px;
  margin-top: 8px;
}
.line {
  display: grid;
  grid-template-columns: 32px 1fr 1.5fr 1fr 80px 48px;
  min-width: 550px;
  gap: 8px;
  align-items: center;
  padding: 5px;
}
.line .el-input-number {
  width: 100%;
}
.columns {
  position: sticky;
  top: 0;
  z-index: 1;
  color: var(--el-text-color-secondary);
  background: var(--el-fill-color-light);
}
.references {
  display: grid;
  grid-template-columns: repeat(auto-fit, minmax(min(180px, 100%), 1fr));
  gap: 0 14px;
  margin-top: 18px;
}
.el-alert {
  margin-bottom: 12px;
}
</style>
