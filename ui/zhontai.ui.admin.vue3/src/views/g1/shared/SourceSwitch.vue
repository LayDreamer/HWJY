<template>
  <el-radio-group v-model="source" aria-label="模拟来源">
    <el-radio-button v-for="id in sources" :key="id" :value="id">{{ sourceTitle(id) }}</el-radio-button>
  </el-radio-group>
</template>
<script setup lang="ts">
import { can } from './requests'
import { sourceTitle } from './display'
const source = defineModel<string>({ required: true })
const sources = ['product', 'activity'].filter((id) => can(id + '-scope'))
</script>
