<script setup lang="ts">
import { computed } from 'vue'
import type { WorkoutSplit } from '@/types/streams'
import { clock, speedLabel } from '@/lib/workout/format'

// Per-km (run), per-5 km (bike) or per-100 m (swim) splits as columns: height is speed, so faster
// splits stand taller; the cap carries pace/speed, the foot HR (and power on the bike).
const props = defineProps<{ splits: WorkoutSplit[]; unitMeters: number; sport: string }>()

const rows = computed(() => {
  const speeds = props.splits.map((s) => s.distanceMeters / Math.max(1, s.seconds))
  const hi = Math.max(...speeds)
  const lo = Math.min(...speeds)
  const floor = Math.max(0, lo - (hi - lo) * 1.5 - 0.1)
  return props.splits.map((s, i) => ({
    ...s,
    speed: speeds[i],
    h: 28 + ((speeds[i] - floor) / Math.max(1e-6, hi - floor)) * 72,
    best: speeds[i] === hi,
    partial: s.distanceMeters < props.unitMeters * 0.95,
    label: speedLabel(props.sport, speeds[i]),
  }))
})

const unitLabel = computed(() => (props.unitMeters >= 1000 ? `${props.unitMeters / 1000} km` : `${props.unitMeters} m`))
const dense = computed(() => rows.value.length > 14)
</script>

<template>
  <div class="space-y-3" data-testid="splits">
    <div class="flex items-baseline justify-between">
      <h3 class="eyebrow">Splits · {{ unitLabel }}</h3>
      <span class="text-[11px] text-muted-foreground">{{ rows[0]?.label.unit }}</span>
    </div>
    <div class="flex items-end overflow-x-auto pb-1" :class="dense ? 'gap-0.5' : 'gap-1.5'">
      <div
        v-for="r in rows"
        :key="r.index"
        :class="dense ? 'min-w-0' : 'min-w-[2.75rem]'"
        class="flex flex-1 flex-col items-center gap-1"
        :title="`${r.index}: ${clock(r.seconds)} · ${r.label.value}${r.label.unit}${r.avgHr ? ` · ${r.avgHr} bpm` : ''}`"
      >
        <span
          v-if="!dense || r.best"
          class="whitespace-nowrap font-mono text-[11px] font-semibold tabular-nums"
          :class="r.best ? 'text-[var(--brand-text)]' : ''"
        >
          {{ r.label.value }}
        </span>
        <div class="flex h-[100px] w-full items-end">
          <div
            class="w-full rounded-t-md transition-[height] duration-500"
            :class="r.partial ? 'opacity-50' : ''"
            :style="{
              height: `${r.h}px`,
              background: r.best
                ? 'var(--brand)'
                : 'color-mix(in oklch, var(--swim) 70%, var(--surface-2))',
            }"
          />
        </div>
        <span class="font-mono text-[10px] text-muted-foreground">{{ !dense || r.index % 5 === 0 ? r.index : '' }}&#8203;</span>
        <span v-if="r.avgHr && !dense" class="font-mono text-[10px] tabular-nums text-[var(--bad-c)]">{{ r.avgHr }}</span>
        <span v-if="r.avgPower && !dense" class="font-mono text-[10px] tabular-nums text-[var(--brand-text)]">{{ r.avgPower }}W</span>
        <span v-if="!dense && r.elevationChange !== 0 && sport !== 'Swim'" class="font-mono text-[10px] text-muted-foreground">
          {{ r.elevationChange > 0 ? '▲' : '▼' }}{{ Math.abs(r.elevationChange) }}
        </span>
      </div>
    </div>
  </div>
</template>
