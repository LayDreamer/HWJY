<template>
  <el-input-number v-model="number" :min="0" :max="21474836.47" :precision="2" :step="1" :controls="false" :value-on-clear="0" :aria-label="label">
    <template #suffix>{{ percent ? '%' : '元' }}</template>
  </el-input-number>
</template>
<script setup lang="ts">
import { computed } from 'vue'
defineProps<{ label: string; percent?: boolean }>()
const value = defineModel<number>({ required: true })
const number = computed({
  get: () => value.value / 100,
  set: (next: number | undefined) => {
    value.value = Math.round((next ?? 0) * 100)
  },
})
</script>
