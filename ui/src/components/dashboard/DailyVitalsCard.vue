<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useWellnessStore } from '@/stores/wellness'
import { sleepClock as hoursClock, sleepScoreColor as scoreColor, sleepScoreWord as scoreWord, sleepScoreTextColor } from '@/lib/vitals'
import type { WellnessDailyPoint, WellnessMetricSummary } from '@/types/wellness'

// Device vitals from the wearable: last night's sleep score + duration as a ring, then the day's
// calories, steps, all-day avg HR and resting HR, each over a 14-bar trend. Hovering any bar moves the
// whole card to that day, so the six numbers always describe the same date.
const store = useWellnessStore()
onMounted(() => {
  if (!store.summary) void store.loadSummary()
})

const days = computed<WellnessDailyPoint[]>(() =>
  (store.summary?.days ?? []).filter((d) => d.sleepScore != null || d.steps != null),
)
const hover = ref<number | null>(null)
const sel = computed(() => (hover.value != null ? hover.value : days.value.length - 1))
const day = computed(() => days.value[sel.value] ?? null)

const dayLabel = computed(() => {
  if (!day.value) return ''
  const d = new Date(`${day.value.date}T12:00:00`)
  const last = sel.value === days.value.length - 1 && hover.value == null
  const text = d.toLocaleDateString(undefined, { weekday: 'short', month: 'short', day: 'numeric' })
  return last ? `Latest · ${text}` : text
})

const R = 46
const C = 2 * Math.PI * R
const ringDash = computed(() => `${((day.value?.sleepScore ?? 0) / 100) * C} ${C}`)

type Key = 'caloriesBurned' | 'steps' | 'avgHr' | 'restingHr'
interface Metric {
  key: Key
  label: string
  unit: string
  color: string
  lowerIsBetter?: boolean
  goal?: number
  fmt: (v: number) => string
}
const metrics: Metric[] = [
  { key: 'caloriesBurned', label: 'Calories', unit: 'kcal', color: 'var(--z4)', fmt: (v) => Math.round(v).toLocaleString() },
  { key: 'steps', label: 'Steps', unit: '', color: 'var(--good-c)', goal: 10000, fmt: (v) => Math.round(v).toLocaleString() },
  { key: 'avgHr', label: 'Avg HR', unit: 'bpm', color: 'var(--bad-c)', lowerIsBetter: true, fmt: (v) => String(Math.round(v)) },
  { key: 'restingHr', label: 'Resting HR', unit: 'bpm', color: 'var(--swim)', lowerIsBetter: true, fmt: (v) => String(Math.round(v)) },
]

function bars(key: Key) {
  const vals = days.value.map((d) => d[key])
  const nums = vals.filter((v): v is number => v != null)
  if (!nums.length) return []
  const hi = Math.max(...nums)
  const lo = Math.min(...nums)
  // HR-style metrics move a few bpm, so their floor sits under the minimum; counts start near zero.
  const floor = key === 'avgHr' || key === 'restingHr' ? lo - Math.max(3, (hi - lo) * 0.8) : 0
  return vals.map((v) => (v == null ? 0 : 0.12 + 0.88 * ((v - floor) / Math.max(1e-6, hi - floor))))
}

function trend(m: Metric) {
  const s = store.summary?.[m.key] as WellnessMetricSummary | undefined
  if (!s || s.average == null) return null
  const avg = `7d avg ${m.fmt(s.average)}`
  if (s.delta == null || Math.abs(s.delta) < (m.key === 'steps' ? 50 : m.key === 'caloriesBurned' ? 10 : 0.5)) {
    return { avg, text: 'steady', cls: 'text-muted-foreground' }
  }
  const up = s.delta > 0
  const good = m.lowerIsBetter ? !up : up
  const neutral = m.key === 'caloriesBurned'
  return {
    avg,
    text: `${up ? '▲' : '▼'} ${m.fmt(Math.abs(s.delta))}`,
    cls: neutral ? 'text-muted-foreground' : good ? 'text-[var(--good-c)]' : 'text-[var(--bad-c)]',
  }
}

const scoreTrend = computed(() => {
  const s = store.summary?.sleepScore
  if (s?.average == null) return null
  return `7d avg ${Math.round(s.average)}`
})
</script>

<template>
  <div class="card-surface p-5" data-testid="daily-vitals">
    <div class="mb-4 flex items-baseline justify-between gap-3">
      <div class="flex items-baseline gap-2">
        <h3 class="eyebrow">Daily vitals</h3>
        <span class="text-[11px] text-muted-foreground">from your wearable</span>
      </div>
      <span class="font-mono text-[11px] text-muted-foreground">{{ dayLabel }}</span>
    </div>

    <p v-if="store.loadingSummary && !store.summary" class="text-sm text-muted-foreground">Loading…</p>
    <p v-else-if="!days.length" class="text-sm text-muted-foreground">
      Connect a wearable to see sleep score, steps and calories here.
    </p>

    <div v-else class="grid gap-5 md:grid-cols-[auto_1fr]" @mouseleave="hover = null">
      <!-- Sleep -->
      <div class="flex items-center gap-4 md:flex-col md:gap-2 md:border-r md:border-border md:pr-6">
        <div class="relative size-[112px] shrink-0">
          <svg viewBox="0 0 112 112" class="size-full -rotate-90">
            <circle cx="56" cy="56" :r="R" fill="none" stroke="var(--surface-2)" stroke-width="9" />
            <circle
              cx="56" cy="56" :r="R" fill="none" stroke-linecap="round" stroke-width="9"
              :stroke="scoreColor(day?.sleepScore)"
              :stroke-dasharray="ringDash"
              class="transition-[stroke-dasharray] duration-500"
            />
          </svg>
          <div class="absolute inset-0 flex flex-col items-center justify-center">
            <span class="font-mono text-3xl font-bold tabular-nums leading-none">{{ day?.sleepScore ?? '—' }}</span>
            <span class="mt-1 text-[10px] uppercase tracking-wider text-muted-foreground">sleep score</span>
          </div>
        </div>
        <div class="space-y-0.5 md:text-center">
          <p class="text-sm font-semibold" :style="{ color: sleepScoreTextColor(day?.sleepScore) }">{{ scoreWord(day?.sleepScore) }}</p>
          <p class="font-mono text-lg font-semibold tabular-nums">{{ hoursClock(day?.sleepHours) }}</p>
          <p class="text-[11px] text-muted-foreground">asleep<template v-if="scoreTrend"> · {{ scoreTrend }}</template></p>
          <!-- Sleep score trend, same hover as the rest of the card -->
          <div class="mt-2 flex h-6 items-end gap-[2px]">
            <div
              v-for="(d, i) in days"
              :key="d.date"
              class="w-1.5 cursor-pointer rounded-sm transition-opacity"
              :style="{
                height: `${Math.max(12, ((d.sleepScore ?? 0) - 30) / 70 * 100)}%`,
                background: scoreColor(d.sleepScore),
                opacity: i === sel ? 1 : 0.35,
              }"
              @mouseenter="hover = i"
            />
          </div>
        </div>
      </div>

      <!-- Day metrics -->
      <div class="grid grid-cols-2 gap-x-6 gap-y-5 lg:grid-cols-4">
        <div v-for="m in metrics" :key="m.key" class="min-w-0">
          <p class="text-xs text-muted-foreground">{{ m.label }}</p>
          <p class="mt-0.5 flex items-baseline gap-1">
            <span class="font-mono text-2xl font-bold tabular-nums">{{ day?.[m.key] != null ? m.fmt(day[m.key] as number) : '—' }}</span>
            <span v-if="m.unit" class="text-xs text-muted-foreground">{{ m.unit }}</span>
          </p>
          <div v-if="m.goal && day?.[m.key] != null" class="mt-1 h-1 overflow-hidden rounded-full bg-[var(--surface-2)]">
            <div
              class="h-full rounded-full transition-[width] duration-500"
              :style="{ width: `${Math.min(100, ((day[m.key] as number) / m.goal) * 100)}%`, background: m.color }"
            />
          </div>
          <div class="mt-2 flex h-10 items-end gap-[2px]">
            <div
              v-for="(h, i) in bars(m.key)"
              :key="i"
              class="flex-1 cursor-pointer rounded-t-sm transition-opacity"
              :style="{ height: `${h * 100}%`, background: m.color, opacity: i === sel ? 1 : 0.28 }"
              @mouseenter="hover = i"
            />
          </div>
          <p v-if="trend(m)" class="mt-1.5 flex justify-between gap-2 text-[11px]">
            <span class="truncate text-muted-foreground">{{ trend(m)!.avg }}</span>
            <span class="whitespace-nowrap font-mono" :class="trend(m)!.cls">{{ trend(m)!.text }}</span>
          </p>
        </div>
      </div>
    </div>
  </div>
</template>
