<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { Activity, Moon, Repeat2 } from 'lucide-vue-next'
import WeekBars from '@/components/wellness/WeekBars.vue'
import { apiFetch, ApiError } from '@/services/api'
import { duration, sessionStamp, sleepWeek, stageTypes, timeAsleep, wakeDate, type WhoopSleep } from '@/lib/whoopSleep'

const records = ref<WhoopSleep[]>([])
const selectedId = ref('')
const state = ref<'loading' | 'ready' | 'disconnected' | 'error'>('loading')
async function load() {
  state.value = 'loading'
  try {
    const data = await apiFetch<WhoopSleep[]>('/connections/whoop/sleeps')
    records.value = (data ?? []).sort((a, b) => Date.parse(b.end) - Date.parse(a.end))
    selectedId.value = (records.value.find(s => !s.nap) ?? records.value[0])?.id ?? ''
    state.value = 'ready'
  } catch (err) {
    state.value = err instanceof ApiError && err.status === 409 ? 'disconnected' : 'error'
  }
}
onMounted(load)
const session = computed(() => records.value.find(s => s.id === selectedId.value))
const score = computed(() => session.value?.scoreState === 'SCORED' ? session.value.score : null)
const stages = computed(() => score.value?.stageSummary)
const week = computed(() => session.value ? sleepWeek(records.value, wakeDate(session.value)) : [])
const minutes = (n: number) => n > 0 && n < 60000 ? '<1m' : Math.round(n / 60000) + 'm'
const rows = computed(() => stageTypes.map(type => {
  const ms = stages.value?.[type.key]
  const inBed = stages.value?.totalInBedTimeMilli
  return { ...type, ms, percent: ms != null && inBed != null && inBed > 0 ? 100 * ms / inBed : null }
}))
function date(s: WhoopSleep) {
  return sessionStamp(s.end, s.timezoneOffset, { weekday: 'short', month: 'short', day: 'numeric' })
}
function clock(iso: string, s: WhoopSleep) {
  return sessionStamp(iso, s.timezoneOffset, { hour: 'numeric', minute: '2-digit' })
}
</script>

<template>
    <div v-if="state !== 'ready' || !session" class="card-surface p-6" aria-live="polite">
      <p v-if="state === 'loading'">Loading sleep sessions…</p>
      <p v-else-if="state === 'disconnected'"><RouterLink to="/connections" class="underline">Connect WHOOP</RouterLink> to see your sleep stages.</p>
      <p v-else-if="state === 'error'">Couldn’t load sleep data. <button class="underline" @click="load">Try again</button></p>
      <p v-else>WHOOP has no sleep sessions for the last 30 days.</p>
    </div>
    <div v-else class="mx-auto w-full max-w-5xl space-y-5">
      <header class="flex flex-wrap items-end justify-between gap-3">
        <div><p class="eyebrow mb-1">{{ session.nap ? 'Nap' : 'Overnight sleep' }}</p>
          <h2 class="text-2xl font-semibold tracking-tight">{{ date(session) }}</h2></div>
        <label v-if="records.length > 1" class="flex flex-col gap-1 text-xs text-muted-foreground">
          Sleep session
          <select v-model="selectedId" class="max-w-full rounded-md border border-border bg-background px-3 py-2 text-sm text-foreground">
            <option v-for="s in records" :key="s.id" :value="s.id">{{ date(s) }} · {{ s.nap ? 'Nap' : 'Sleep' }} · {{ clock(s.end, s) }}</option>
          </select>
        </label>
      </header>
      <section class="card-surface overflow-hidden">
        <div class="sleep-hero flex flex-wrap items-center justify-between gap-5 border-b border-border p-5 sm:p-7">
          <div><div class="mb-2 flex items-center gap-2 text-sm font-medium"><Moon :size="17" aria-hidden="true" /> Time asleep</div>
            <p class="sleep-duration font-semibold tabular-nums">{{ duration(timeAsleep(stages)) }}</p>
            <p class="mt-2 text-sm text-muted-foreground">{{ clock(session.start, session) }} – {{ clock(session.end, session) }}</p>
          </div>
          <div class="flex flex-wrap gap-6 text-sm">
            <div><p class="text-muted-foreground">In bed</p><p class="mt-1 text-xl font-semibold">{{ duration(stages?.totalInBedTimeMilli) }}</p></div>
            <div v-if="score?.sleepPerformancePercentage != null"><p class="text-muted-foreground">Sleep performance</p>
              <p class="mt-1 text-xl font-semibold">{{ Math.round(score.sleepPerformancePercentage) }}%</p></div>
          </div>
        </div>
        <div v-if="stages" class="p-5 sm:p-7">
          <h3 class="text-xl font-semibold tracking-tight">Sleep stages</h3>
          <p class="mt-1 text-sm text-muted-foreground">Share of time in bed</p>
          <div v-if="rows.some(row => row.percent != null)" aria-hidden="true" class="stage-bar flex h-7 overflow-hidden rounded-md bg-muted">
            <span v-for="row in rows" :key="row.key" :style="{width: (row.percent ?? 0) + '%', backgroundColor: row.color}" />
          </div>
          <dl class="divide-y divide-border">
            <div v-for="row in rows" :key="row.key" class="flex items-center gap-3 py-2.5 text-sm">
              <dt class="flex flex-1 items-center gap-2.5"><span class="size-2.5 rounded-sm" :style="{backgroundColor: row.color}" />{{ row.label }}</dt>
              <dd class="font-semibold tabular-nums">{{ duration(row.ms) }}</dd>
              <dd class="w-12 text-right tabular-nums text-muted-foreground">{{ row.percent == null ? '—' : row.percent.toFixed(1) + '%' }}</dd>
            </div>
          </dl>
        </div>
        <p v-else class="p-5 text-sm text-muted-foreground">{{ session.scoreState === 'PENDING_SCORE' ? 'WHOOP is still scoring this session.' : 'WHOOP has no sleep stage breakdown for this session.' }}</p>
      </section>
      <dl v-if="stages" class="grid grid-cols-2 gap-3">
        <div class="card-surface p-4 sm:p-5"><dt class="flex flex-wrap items-center gap-2 text-sm"><Repeat2 :size="17" aria-hidden="true" /> Sleep cycles</dt>
          <dd class="mt-2 text-3xl font-semibold tabular-nums">{{ stages.sleepCycleCount ?? '—' }}</dd></div>
        <div class="card-surface p-4 sm:p-5"><dt class="flex flex-wrap items-center gap-2 text-sm"><Activity :size="17" aria-hidden="true" /> Disturbances</dt>
          <dd class="mt-2 text-3xl font-semibold tabular-nums">{{ stages.disturbanceCount ?? '—' }}</dd></div>
      </dl>
      <section class="space-y-3">
        <h2 class="text-xl font-semibold">Weekly sleep stages</h2>
        <p class="text-sm text-muted-foreground">Seven nights ending {{ date(session) }} · Longest scored overnight session per wake date. A dash means no reading.</p>
        <div class="grid gap-3 lg:grid-cols-2">
          <WeekBars v-for="stage in stageTypes" :key="stage.key" :label="stage.label" :color="stage.color" :format="minutes"
            :points="week.map(day => ({ date: day.date, value: day.stages?.[stage.key] ?? null }))" />
        </div>
      </section>
    </div>
</template>

<style scoped>
.sleep-hero { background: linear-gradient(115deg, color-mix(in srgb, var(--ring-sleep) 15%, var(--surface)), var(--surface) 82%); }
.sleep-duration { font-size: clamp(2.5rem, 5vw, 3.25rem); line-height: 1; letter-spacing: -.045em; }
.stage-bar { margin: 1rem 0 .75rem; }
</style>
