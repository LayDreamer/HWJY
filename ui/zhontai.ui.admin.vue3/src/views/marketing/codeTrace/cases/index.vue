<template>
  <Workspace title="异常码核查" permission="List" v-slot="{ scope, expire }">
    <CaseList :scope="scope" @expire="expire" />
  </Workspace>
</template>
<script setup lang="ts" name="marketing/codeTrace/cases">
import Workspace from '../shared/Workspace.vue'
import CaseList from './CaseList.vue'
</script>
