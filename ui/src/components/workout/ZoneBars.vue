<script setup lang="ts">
import { computed } from 'vue'
import type { WorkoutZoneSet } from '@/types/streams'
import { clock, paceClock } from '@/lib/workout/format'

// Time in zone as a stacked ribbon (the session at a glance) over one row per zone.
const props = defineProps<{ set: WorkoutZoneSet; title: string; paceUnit?: string }>()

const ZONE_COLORS = ['var(--z1)', 'var(--z2)', 'var(--z3)', 'var(--z4)', 'var(--z5)', 'var(--bad-c)', 'var(--strength)']

const total = computed(() => props.set.zones.reduce((a, z) => a + z.seconds, 0))

const rows = computed(() =>
  props.set.zones.map((z, i) => {
    const pct = total.value ? (z.seconds / total.value) * 100 : 0
    return { ...z, pct, color: ZONE_COLORS[Math.min(i, ZONE_COLORS.length - 1)], range: rangeLabel(z.low, z.high) }
  }),
)

const maxPct = computed(() => Math.max(1, ...rows.value.map((r) => r.pct)))

function rangeLabel(low: number, high: number | null): string {
  if (props.set.metric === 'Pace') {
    // Pace bands run slow → fast; zone 1 has no slow limit and the top zone no fast limit.
    if (high == null) return `> ${paceClock(low)}`
    if (low <= 0) return `< ${paceClock(high)}`
    return `${paceClock(high)}–${paceClock(low)}`
  }
  const unit = props.set.metric === 'Power' ? 'W' : ''
  if (high == null) return `${Math.round(low)}+${unit}`
  return `${Math.round(low)}–${Math.round(high)}${unit}`
}
</script>

<template>
  <div class="space-y-3" :data-testid="`zones-${set.metric.toLowerCase()}`">
    <div class="flex items-baseline justify-between">
      <h3 class="eyebrow">{{ title }}</h3>
      <span v-if="set.metric === 'Pace' && paceUnit" class="text-[11px] text-muted-foreground">{{ paceUnit }}</span>
    </div>

    <div class="flex h-2.5 w-full overflow-hidden rounded-full bg-[var(--surface-2)]">
      <div
        v-for="r in rows"
        :key="r.zone"
        :style="{ width: `${r.pct}%`, background: r.color }"
        :title="`Z${r.zone} ${r.label}: ${Math.round(r.pct)}%`"
      />
    </div>

    <ul class="space-y-1.5">
      <li v-for="r in rows" :key="r.zone" class="grid grid-cols-[2.25rem_minmax(0,7.5rem)_1fr_3rem_2.5rem] items-center gap-2 text-xs">
        <span class="font-mono font-semibold" :style="{ color: r.color }">Z{{ r.zone }}</span>
        <span class="truncate text-muted-foreground" :title="r.range">{{ r.label }}</span>
        <span class="relative h-4">
          <span
            class="absolute inset-y-0 left-0 rounded-[3px] transition-[width] duration-500"
            :style="{ width: `${(r.pct / maxPct) * 100}%`, background: r.color, opacity: r.seconds ? 0.85 : 0 }"
          />
          <span class="absolute inset-y-0 right-1 flex items-center font-mono text-[10px] text-muted-foreground">{{
            r.range
          }}</span>
        </span>
        <span class="text-right font-mono tabular-nums">{{ r.seconds ? clock(r.seconds) : '—' }}</span>
        <span class="text-right font-mono tabular-nums text-muted-foreground">{{ Math.round(r.pct) }}%</span>
      </li>
    </ul>
  </div>
</template>
