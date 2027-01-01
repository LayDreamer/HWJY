<template>
  <section class="strip">
    <div class="banner">
      <small>{{ caption }}</small>
      <h2>{{ title }}</h2>
      <slot />
    </div>
    <div v-for="metric in items" :key="metric.label" class="metric">
      <span>{{ metric.label }}</span>
      <strong v-if="metric.value != null"
        >{{ metric.value }} <small>{{ metric.unit }}</small></strong
      >
      <small v-else>{{ metric.hint || '未接入' }}</small>
    </div>
  </section>
</template>
<script setup lang="ts">
defineProps<{
  title: string
  caption: string
  items: ReadonlyArray<{ label: string; value?: number | string | null; unit?: string; hint?: string }>
}>()
</script>
<style scoped>
.strip {
  display: grid;
  grid-template-columns: minmax(180px, 1.22fr) repeat(auto-fit, minmax(130px, 1fr));
  border: 1px solid var(--hw-line);
  background: var(--hw-panel);
  border-radius: var(--hw-radius);
  overflow: hidden;
}
.banner,
.metric {
  padding: 18px clamp(16px, 2vw, 32px);
  display: flex;
  flex-direction: column;
  justify-content: center;
  gap: 4px;
  overflow-wrap: anywhere;
}
.banner {
  color: #fff;
  background:
    radial-gradient(ellipse at 120% 134%, transparent 42%, #e9ad794d 43% 45%, transparent 46% 49%, #ffc58442 50% 52%, transparent 53%),
    linear-gradient(118deg, #801a33, #b4232c);
}
.banner h2 {
  font-size: 21px;
}
.metric {
  color: var(--hw-muted);
}
.metric strong {
  font-size: 26px;
  color: var(--hw-ink);
  font-variant-numeric: tabular-nums;
}
.metric + .metric {
  border-left: 1px solid var(--hw-line);
}
small {
  font-size: 13px;
  font-weight: 400;
}
@media (max-width: 1040px) {
  .strip {
    grid-template-columns: repeat(2, 1fr);
  }
  .banner {
    grid-column: 1/-1;
  }
}
</style>
