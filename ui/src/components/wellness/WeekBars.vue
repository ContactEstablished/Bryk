<script setup lang="ts">
import { computed } from 'vue'
import { parseDate } from '@/lib/coachPreview'

const props = defineProps<{
  label: string
  points: { date: string; value: number | null }[]
  format: (n: number) => string
  color?: string
  ceiling?: number
}>()
const max = computed(() => props.ceiling ?? Math.max(1, ...props.points.map(p => p.value ?? 0)))
const day = new Intl.DateTimeFormat(undefined, { weekday: 'short', timeZone: 'UTC' })
</script>

<template>
  <figure class="card-surface min-w-0 p-4 sm:p-5">
    <figcaption class="mb-3 font-semibold">{{ label }}</figcaption>
    <ol class="week-bars" :aria-label="label">
      <li v-for="p in points" :key="p.date" :aria-label="`${p.date}: ${p.value == null ? 'No reading' : format(p.value)}`"
        :title="`${p.date} · ${p.value == null ? 'No reading' : format(p.value)}`">
        <span class="text-xs font-medium tabular-nums">{{ p.value == null ? '—' : format(p.value) }}</span>
        <div class="bar-track" aria-hidden="true"><i v-if="p.value != null" :style="{ height: `max(2px, ${100 * p.value / max}%)`, background: color || 'var(--ring-sleep)' }" /></div>
        <time :datetime="p.date" class="text-xs text-muted-foreground">{{ day.format(parseDate(p.date)) }}</time>
      </li>
    </ol>
  </figure>
</template>
<style scoped>
.week-bars { display:grid; grid-template-columns:repeat(7,minmax(0,1fr)); gap:3px; padding:0; margin:0; }
.week-bars li { display:grid; justify-items:center; align-content:end; gap:5px; text-align:center; min-width:0; }
.bar-track { width:100%; height:48px; border-bottom:1px solid var(--border); display:flex; justify-content:center; align-items:end; }
.bar-track i { display:block; width:55%; max-width:32px; border-radius:3px 3px 0 0; }
</style>
