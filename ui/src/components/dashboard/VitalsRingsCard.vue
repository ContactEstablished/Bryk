<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { useWellnessStore } from '@/stores/wellness'
import { sleepClock } from '@/lib/vitals'
import type { WellnessDailyPoint } from '@/types/wellness'

// One three-ring graphic for the latest day the wearable reported: sleep score (outer), calories
// (middle) and steps (inner), average HR in the centre, with the numbers alongside. Arcs start at
// twelve o'clock, run clockwise and clamp at 100%; a missing value draws no arc and reads "—",
// distinct from a measured zero.
const props = withDefaults(defineProps<{ checkInTarget?: string }>(), { checkInTarget: '#wellness-entry' })

const store = useWellnessStore()
onMounted(() => {
  if (!store.summary) void store.loadSummary()
})

const STEP_GOAL = 10_000

const day = computed<WellnessDailyPoint | null>(() => {
  const list = (store.summary?.days ?? []).filter(
    (d) => d.sleepScore != null || d.steps != null || d.caloriesBurned != null || d.avgHr != null,
  )
  return list[list.length - 1] ?? null
})

function isoLocal(d: Date) {
  return `${d.getFullYear()}-${String(d.getMonth() + 1).padStart(2, '0')}-${String(d.getDate()).padStart(2, '0')}`
}
const dateLabel = computed(() => {
  if (!day.value) return ''
  const d = new Date(`${day.value.date}T12:00:00`)
  const short = d.toLocaleDateString(undefined, { month: 'short', day: 'numeric' })
  const now = new Date()
  const yesterday = new Date(now.getFullYear(), now.getMonth(), now.getDate() - 1)
  if (day.value.date === isoLocal(now)) return `Today · ${short}`
  if (day.value.date === isoLocal(yesterday)) return `Yesterday · ${short}`
  return d.toLocaleDateString(undefined, { weekday: 'short', month: 'short', day: 'numeric' })
})

// Calories have no set goal, so the ring measures today against the athlete's own 7-day average.
const calorieTarget = computed(() => {
  const avg = store.summary?.caloriesBurned?.average
  return avg != null && avg > 0 ? Math.round(avg / 50) * 50 : null
})

const fmt = (v: number) => Math.round(v).toLocaleString()

const rings = computed(() => {
  const d = day.value
  const frac = (v: number | null | undefined, of: number | null) =>
    v == null || of == null || of <= 0 ? null : Math.min(1, Math.max(0, v / of))
  return [
    {
      key: 'sleep',
      r: 88,
      color: 'var(--ring-sleep)',
      label: 'Sleep score',
      value: d?.sleepScore != null ? `${d.sleepScore} / 100` : '—',
      sub: d?.sleepHours != null ? `${sleepClock(d.sleepHours)} asleep` : null,
      frac: frac(d?.sleepScore, 100),
    },
    {
      key: 'calories',
      r: 71,
      color: 'var(--ring-calories)',
      label: 'Calories',
      value: d?.caloriesBurned != null ? (calorieTarget.value ? `${fmt(d.caloriesBurned)} / ${fmt(calorieTarget.value)}` : fmt(d.caloriesBurned)) : '—',
      sub: calorieTarget.value ? 'vs your 7-day average' : null,
      frac: frac(d?.caloriesBurned, calorieTarget.value),
    },
    {
      key: 'steps',
      r: 54,
      color: 'var(--ring-steps)',
      label: 'Steps',
      value: d?.steps != null ? `${fmt(d.steps)} / ${fmt(STEP_GOAL)}` : '—',
      sub: null,
      frac: frac(d?.steps, STEP_GOAL),
    },
  ]
})

const avgHr = computed(() => (day.value?.avgHr != null ? Math.round(day.value.avgHr) : null))
const restingHr = computed(() => (day.value?.restingHr != null ? Math.round(day.value.restingHr) : null))

const ariaLabel = computed(() => {
  const parts = rings.value.map((r) => `${r.label} ${r.value === '—' ? 'not recorded' : r.value}`)
  return `${avgHr.value != null ? `Average heart rate ${avgHr.value} bpm. ` : ''}${parts.join(', ')}.`
})

function goCheckIn() {
  document.querySelector(props.checkInTarget)?.scrollIntoView({ behavior: 'smooth', block: 'center' })
}
</script>

<template>
  <section class="card-surface flex min-w-0 flex-col p-[clamp(16px,1.4vw,24px)]" data-testid="vitals-rings">
    <div class="flex items-baseline justify-between gap-2.5">
      <h2 class="text-[clamp(21px,1.8vw,27px)] font-bold leading-[1.16] tracking-[-0.035em]"><RouterLink to="/vitals" class="hover:underline">Daily Vitals</RouterLink></h2>
      <small class="text-[13px] text-muted-foreground">
        {{ dateLabel }}<template v-if="day"> · <router-link to="/calendar" class="font-semibold text-primary-hi hover:underline">History</router-link></template>
      </small>
    </div>

    <p v-if="store.loadingSummary && !store.summary" class="my-6 text-sm text-muted-foreground">Loading…</p>
    <p v-else-if="!day" class="my-6 text-sm text-muted-foreground">
      Connect a wearable to see sleep score, calories and steps here.
      <router-link to="/connections" class="font-medium text-primary-hi hover:underline">Connections</router-link>
    </p>

    <div v-else class="vitals-body my-3 grid items-center">
      <svg viewBox="0 0 200 200" class="vitals-ring block w-full justify-self-center" role="img" :aria-label="ariaLabel">
        <template v-for="r in rings" :key="r.key">
          <circle cx="100" cy="100" :r="r.r" fill="none" stroke="var(--surface-2)" stroke-width="11" />
          <circle
            v-if="r.frac"
            cx="100"
            cy="100"
            :r="r.r"
            fill="none"
            :stroke="r.color"
            stroke-width="11"
            pathLength="100"
            :stroke-dasharray="`${r.frac * 100} 100`"
            stroke-linecap="round"
            transform="rotate(-90 100 100)"
            class="transition-[stroke-dasharray] duration-700"
            :data-testid="`arc-${r.key}`"
          />
        </template>
        <text x="100" y="103" text-anchor="middle" class="ring-value">{{ avgHr ?? '—' }}</text>
        <text x="100" y="122" text-anchor="middle" class="ring-unit">avg bpm</text>
      </svg>

      <dl class="vital-list m-0">
        <div v-for="r in rings" :key="r.key">
          <dt>
            <i class="size-[9px] shrink-0 rounded-full" :style="{ background: r.color }" />
            <span>
              <RouterLink v-if="r.key === 'sleep'" to="/sleep" class="underline decoration-dotted underline-offset-4">{{ r.label }}</RouterLink>
              <template v-else>{{ r.label }}</template>
              <span v-if="r.sub" class="block text-[11px] text-muted-foreground">{{ r.sub }}</span>
            </span>
          </dt>
          <dd :class="r.value === '—' ? 'text-muted-foreground' : ''">{{ r.value }}</dd>
        </div>
        <div>
          <dt><i class="size-[9px] shrink-0" /><span>Resting HR</span></dt>
          <dd :class="restingHr == null ? 'text-muted-foreground' : ''">{{ restingHr != null ? `${restingHr} bpm` : '—' }}</dd>
        </div>
      </dl>
    </div>

    <div class="flex items-center justify-between gap-2.5 border-t border-border pt-3 text-[15px] font-semibold">
      <span>Wellness check-in</span>
      <button type="button" class="text-sm font-semibold text-primary-hi hover:underline" @click="goCheckIn">Log today →</button>
    </div>
  </section>
</template>

<style scoped>
.vitals-body {
  grid-template-columns: minmax(120px, 0.9fr) minmax(160px, 1.25fr);
  gap: clamp(12px, 1.4vw, 26px);
}
.vitals-ring {
  max-width: 190px;
}
.ring-value {
  font-weight: 700;
  font-size: 38px;
  letter-spacing: -2px;
  fill: var(--text);
}
.ring-unit {
  font-weight: 500;
  font-size: 12px;
  fill: var(--text-3);
}
.vital-list > div {
  display: flex;
  align-items: center;
  justify-content: space-between;
  gap: 5px;
  border-bottom: 1px solid var(--border);
  padding: 8px 0;
}
.vital-list > div:last-child {
  border: 0;
}
.vital-list dt,
.vital-list dd {
  margin: 0;
  font-size: 14px;
}
.vital-list dt {
  display: flex;
  align-items: center;
  gap: 7px;
}
.vital-list dd {
  font-weight: 650;
  text-align: right;
  white-space: nowrap;
  font-variant-numeric: tabular-nums;
}
@media (max-width: 1250px) {
  .vitals-body {
    grid-template-columns: minmax(112px, 0.84fr) minmax(148px, 1.16fr);
    gap: 10px;
  }
}
@media (max-width: 760px) {
  .vitals-ring {
    max-width: 168px;
  }
}
@media (max-width: 405px) {
  .vital-list > div {
    display: grid;
    gap: 2px;
    padding: 5px 0;
  }
  .vital-list dd {
    text-align: left;
    margin-left: 16px;
  }
}
</style>
