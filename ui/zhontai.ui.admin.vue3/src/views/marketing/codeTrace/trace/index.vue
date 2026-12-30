<template>
  <Workspace title="双码追溯" permission="Resolve" v-slot="{ scope, expire }">
    <TraceReader :scope="scope" @expire="expire" />
  </Workspace>
</template>
<script setup lang="ts" name="marketing/codeTrace/trace">
import Workspace from '../shared/Workspace.vue'
import TraceReader from './TraceReader.vue'
</script>
