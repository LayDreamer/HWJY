<template>
  <article class="ct-graph">
    <header>
      <div class="ct-bar">
        <h3>{{ title }}</h3>
        <el-tag :type="current ? 'success' : 'info'" effect="plain" size="small">{{ graph?.relationVersion || '无发布版本' }}</el-tag>
      </div>
      <div class="ct-bar ct-muted">
        <span>{{ stamp(graph?.at) }}</span>
        <span>包装根 {{ graph?.rootCodeId || '待核' }}</span>
      </div>
    </header>
    <p v-if="graph?.status && graph.status !== 'Identified'" class="issue">{{ label(graph.status) }} · {{ graph.reason }}</p>
    <p v-if="!rows.length" class="ct-muted blank">暂无可展示的包装节点</p>
    <section v-else class="branch" :aria-label="title">
      <button
        v-for="{ node, depth, edge } in rows"
        :key="node.codeId!"
        type="button"
        :aria-pressed="selected === node.codeId"
        :style="{ '--level': Math.min(depth, 8) }"
        @click="$emit('select', node)"
      >
        <span v-if="depth" class="elbow" />
        <el-icon :size="16"><ele-Box v-if="node.codeType === '箱' || node.codeType === '盒'" /><ele-PriceTag v-else /></el-icon>
        <b>{{ node.codeType }}</b>
        <span>{{ node.codeId }}</span>
        <el-tag v-if="node.codeId === hit" size="small">命中</el-tag>
        <small v-if="edge">{{ label(edge.relationType) }}</small>
      </button>
    </section>
  </article>
</template>
<script setup lang="ts">
import { computed } from 'vue'
import type { TraceGraph, TraceNode } from '/@/api/codeTrace/data-contracts'
import { graphRows, label, stamp } from '../shared/display'
const props = defineProps<{ graph?: TraceGraph; title: string; selected: string; hit?: string | null; current?: boolean }>()
defineEmits<{ select: [node: TraceNode] }>()
const rows = computed(() => graphRows(props.graph))
</script>
<style scoped lang="scss">
.ct-graph {
  min-width: 0;
  border: 1px solid var(--ct-line);
  border-radius: 7px;
  overflow: hidden;
  header {
    background: var(--ct-wash);
    padding: 12px 15px;
    border-bottom: 1px solid var(--ct-line);
    .ct-muted {
      margin-top: 3px;
      font-size: 12px;
    }
  }
  .issue {
    color: var(--el-color-warning-dark-2);
    margin: 10px 15px;
  }
  .blank {
    text-align: center;
    padding: 25px 0;
  }
  .branch {
    padding: 10px 14px;
    max-height: 310px;
    overflow: auto;
  }
  button {
    --offset: calc(var(--level) * 18px);
    display: flex;
    align-items: center;
    gap: 7px;
    position: relative;
    margin-left: var(--offset);
    padding: 7px 9px;
    min-height: 36px;
    width: calc(100% - var(--offset));
    background: transparent;
    border: 1px solid transparent;
    border-radius: 5px;
    color: var(--el-text-color-regular);
    cursor: pointer;
    font: inherit;
    font-size: 13px;
    white-space: nowrap;
    .el-icon {
      color: var(--ct-accent);
    }
    small {
      margin-left: auto;
      color: var(--el-text-color-secondary);
      font-size: 12px;
    }
    &:hover {
      background: var(--ct-wash);
    }
    &[aria-pressed='true'] {
      background: var(--el-color-primary-light-9);
      color: var(--ct-accent);
      border-color: var(--el-color-primary-light-5);
    }
  }
  .elbow {
    position: absolute;
    left: -10px;
    top: -10px;
    height: calc(50% + 10px);
    width: 9px;
    border: solid var(--el-border-color);
    border-width: 0 0 1px 1px;
    border-radius: 0 0 0 3px;
  }
}
</style>
