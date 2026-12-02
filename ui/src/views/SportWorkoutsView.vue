<script setup lang="ts">
import WorkoutRecord from '@/components/workout/WorkoutRecord.vue'
import { useWorkoutSelection, type WorkoutSelectionProps } from '@/composables/useWorkoutSelection'
import { computed, onMounted, ref, shallowRef, watch } from 'vue'
import { RefreshCw } from 'lucide-vue-next'
import AppShell from '@/components/layout/AppShell.vue'
import TablePageControls from '@/components/common/TablePageControls.vue'
import WorkoutTabs from '@/components/training/WorkoutTabs.vue'
import ErgDailyChart from '@/components/training/ErgDailyChart.vue'
import EffortProfileChart from '@/components/workout/EffortProfileChart.vue'
import { Button } from '@/components/ui/button'
import { useTablePages } from '@/composables/useTablePages'
import { addDays, parseDate } from '@/lib/coachPreview'
import { localTodayIso } from '@/lib/todaySession'
import { clock, speedLabel } from '@/lib/workout/format'
import { getWorkouts } from '@/services/training'
import { getWorkoutStreams } from '@/services/streams'
import { readWhoopDays, type WhoopDay } from '@/services/erg2'
import { useProfileStore } from '@/stores/profile'
import type { WorkoutResponse } from '@/types/training'
import type { WorkoutStreamsResponse } from '@/types/streams'

const props = defineProps<WorkoutSelectionProps & {
  sport: 'Run' | 'Bike' | 'Swim' | 'Strength' | 'Yoga' | 'Pilates' | 'Walking' | 'Triathlon' | 'SkiErg'
  title: string
  slug: string
}>()
const artwork = import.meta.glob<string>('../assets/workout-heroes/sport-tabs/*.webp', { eager: true, import: 'default' })
const profile = useProfileStore()
onMounted(() => { if (!profile.required && !profile.loadingRequired) void profile.loadRequired() })
const portrait = computed(() => {
  const gender = profile.required?.gender
  if (gender !== 'Female' && gender !== 'Male') return
  return artwork[`../assets/workout-heroes/sport-tabs/${props.slug}-${gender === 'Female' ? 'woman' : 'man'}.webp`]
})

const end = ref(localTodayIso())
const period = ref(30)
const from = computed(() => addDays(end.value, 1 - period.value))
const refresh = ref(0)
const loading = ref(true)
const historyError = ref(false)
const workouts = shallowRef<WorkoutResponse[]>([])
const whoop = shallowRef<WhoopDay[]>([])
const { workoutId, chooseWorkout, clearSelection } = useWorkoutSelection(props, end, period)
const moreDetails = ref(false)
const selected = computed(() => workoutId.value ? workouts.value.find(w => w.id === workoutId.value) : workouts.value[0])
const comparedDate = ref('')
const { size, page, offset, items } = useTablePages(() => workouts.value)

watch([() => props.sport, from, end, refresh], async (_, __, cleanup) => {
  let current = true
  cleanup(() => { current = false })
  loading.value = true
  historyError.value = false
  page.value = 1
  workouts.value = []
  comparedDate.value = ''
  const filters = { sport: props.sport, from: from.value, to: end.value }
  const records: WorkoutResponse[] = []
  try {
    // The API caps each page at 100. Date comparisons and the workout picker cover the whole period.
    for (let skip = 0; ; skip += 100) {
      const batch = await getWorkouts({ ...filters, skip, take: 100 })
      if (!current) return
      // Older APIs return unfiltered history for sport names added later.
      records.push(...batch.filter(workout => workout.sport === filters.sport))
      if (batch.length < 100) break
    }
    workouts.value = records
  } catch { if (current) historyError.value = true }
  finally { if (current) loading.value = false }
}, { immediate: true })

watch(refresh, async (_, __, cleanup) => {
  const controller = new AbortController()
  cleanup(() => controller.abort())
  try {
    const days = await readWhoopDays(controller.signal)
    if (!controller.signal.aborted) whoop.value = days
  } catch { if (!controller.signal.aborted) whoop.value = [] }
}, { immediate: true })

const streams = shallowRef<WorkoutStreamsResponse | null>(null)
const streamError = ref(false)
watch(() => selected.value?.id, async (id, _, cleanup) => {
  let current = true
  cleanup(() => { current = false })
  streams.value = null
  streamError.value = false
  if (!id) return
  try {
    const result = await getWorkoutStreams(id)
    if (current && result.isSimulated === false) streams.value = result
  } catch { if (current) streamError.value = true }
}, { immediate: true })
const samples = computed(() => {
  const s = streams.value?.samples
  return s?.time.length && [s.heartRate, s.power, s.speed, s.cadence, s.altitude].some(values => values?.length) ? s : null
})
const distanceSport = computed(() => ['Run', 'Walking', 'Bike', 'Swim'].includes(props.sport))
const dateFormat = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', year: 'numeric', timeZone: 'UTC' })
const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 2 })
const dayLabel = (day: string) => dateFormat.format(parseDate(day))
const distanceLabel = (m: number) => props.sport === 'Swim' ? number.format(m) + ' m' : number.format(m / 1000) + ' km'
function optionLabel(w: WorkoutResponse) {
  return [dayLabel(w.completedDate), w.plannedTitle, w.actualDurationSeconds == null ? null : clock(w.actualDurationSeconds),
    distanceSport.value && w.actualDistanceMeters != null ? distanceLabel(w.actualDistanceMeters) : null].filter(Boolean).join(' · ')
}
const metrics = computed(() => {
  const w = selected.value
  if (!w) return []
  const m = w.actualDistanceMeters, t = w.actualDurationSeconds
  const speed = distanceSport.value && t && m ? speedLabel(props.sport, m / t) : null
  return [
    ['Duration', t == null ? null : clock(t)],
    ['Distance', distanceSport.value && m != null ? distanceLabel(m) : null],
    [props.sport === 'Bike' ? 'Average speed' : 'Average pace', speed?.unit ? speed.value + ' ' + speed.unit : null],
    ['Average HR', w.avgHr == null ? null : w.avgHr + ' bpm'],
    ['Max HR', w.maxHr == null ? null : w.maxHr + ' bpm'],
    ['Workout strain', w.whoopWorkoutStrain == null ? null : number.format(w.whoopWorkoutStrain)],
    ['Perceived exertion', w.rpe == null ? null : w.rpe + ' / 10'],
  ].filter(([, value]) => value != null)
})
const dailyDuration = computed(() => {
  const seconds = new Map<string, number | null>()
  for (const w of workouts.value) {
    const sum = seconds.get(w.completedDate)
    seconds.set(w.completedDate, sum === null || w.actualDurationSeconds == null ? null : (sum ?? 0) + w.actualDurationSeconds)
  }
  return Array.from({ length: period.value }, (_, i) => {
    const date = addDays(from.value, i)
    const total = seconds.get(date)
    return { date, value: total == null ? null : total / 60 }
  })
})
const strainPoints = computed(() => {
  const byDate = new Map(whoop.value.map(d => [d.date, d.dayStrain]))
  return dailyDuration.value.map(({ date }) => ({ date, value: byDate.get(date) ?? null }))
})
const hasStrain = computed(() => strainPoints.value.some(d => d.value != null))
const chartDate = computed(() => comparedDate.value || selected.value?.completedDate || end.value)
function selectWorkout(id: string, scrollToOverview = false) {
  if (scrollToOverview) document.getElementById('sport-workout-overview')?.scrollIntoView()
  const workout = workouts.value.find(w => w.id === id)
  if (workout) chooseWorkout(id, workout.completedDate)
  comparedDate.value = ''
}
function changeEnd(event: Event) {
  const input = event.target as HTMLInputElement
  if (input.value && input.validity.valid) { clearSelection(); end.value = input.value }
  else input.value = end.value
}
</script>

<template>
  <AppShell title="Workouts" subtitle="Your completed training history.">
    <div class="mx-auto w-full max-w-5xl">
      <WorkoutTabs />
      <div class="mb-5 flex items-center justify-between gap-4">
        <h2 class="text-2xl font-semibold tracking-tight">{{ title }}</h2>
        <Button variant="outline" size="sm" :disabled="loading" @click="refresh++">
          <RefreshCw :size="14" :class="{ 'animate-spin': loading }" /> Refresh
        </Button>
      </div>
      <div class="mb-5 grid max-w-2xl grid-cols-2 gap-3 sm:grid-cols-[8rem_10rem_minmax(0,1fr)]">
        <label>Period<select v-model="period" @change="clearSelection"><option v-for="n in [7,14,30,90,365]" :key="n" :value="n">{{ n }} days</option></select></label>
        <label>Ending on<input type="date" :value="end" :max="localTodayIso()" @change="changeEnd" /></label>
        <label v-if="workouts.length" class="col-span-2 sm:col-span-1">Selected workout
          <select :value="selected?.id ?? ''" @change="selectWorkout(($event.target as HTMLSelectElement).value)">
            <option v-if="!selected" disabled value="">Choose workout</option>
            <option v-for="w in workouts" :key="w.id" :value="w.id">{{ optionLabel(w) }}</option>
          </select>
        </label>
      </div>
      <section id="sport-workout-overview" aria-label="Workout overview" class="sport-overview">
        <img v-if="portrait" :src="portrait" alt="" class="sport-portrait" />
        <div class="overview-copy">
          <p v-if="selected" class="mb-2 text-xs text-slate-300">{{ dayLabel(selected.completedDate) }}</p>
          <h3 class="text-2xl font-semibold">{{ selected?.plannedTitle || 'Workout overview' }}</h3>
          <p v-if="loading" class="mt-4 text-sm" role="status">Loading workouts…</p>
          <p v-else-if="historyError" role="alert" class="mt-4 text-sm">Couldn’t load these workouts. Use Refresh to try again.</p>
          <p v-else-if="!selected && workoutId" class="mt-4 text-sm" role="status">The selected workout is unavailable in this period.</p>
          <p v-else-if="!selected" class="mt-4 text-sm">No {{ title.toLowerCase() }} workouts recorded in this period.</p>
          <template v-else>
            <dl class="my-5 flex flex-wrap gap-x-7 gap-y-3">
              <div v-for="[label, reading] in metrics" :key="String(label)">
                <dt class="text-xs text-slate-300">{{ label }}</dt><dd class="mt-1 text-lg font-semibold tabular-nums">{{ reading }}</dd>
              </div>
            </dl>
            <button type="button" class="text-sm underline underline-offset-4" :aria-expanded="moreDetails" @click="moreDetails = !moreDetails">Workout details and editing</button>
          </template>
        </div>
      </section>
      <template v-if="selected">
        <WorkoutRecord v-if="moreDetails" :key="selected.id" :workout-id="selected.id" :sport="sport" @saved="refresh++" />
        <section v-if="samples" class="card-surface mt-5 p-4 sm:p-5" aria-label="Workout timeline">
          <h3 class="mb-3 font-semibold">Workout timeline</h3>
          <EffortProfileChart :key="selected.id" :samples="samples" :sport="sport" />
        </section>
        <p v-else-if="streamError" role="status" class="mt-3 text-xs text-muted-foreground">The workout timeline could not be loaded.</p>
        <section class="mt-5" aria-label="Daily comparison">
          <div class="mb-2 flex flex-wrap items-baseline justify-between gap-2">
            <h3 class="font-semibold">{{ hasStrain ? 'Daily comparison' : 'Daily training' }}</h3>
            <span class="text-xs text-muted-foreground">{{ dayLabel(chartDate) }}</span>
          </div>
          <div class="grid gap-3" :class="{ 'lg:grid-cols-2': hasStrain }">
            <ErgDailyChart :source="title" label="Workout duration" unit="min" color="var(--brand)" :points="dailyDuration"
              :selected="chartDate" @select="comparedDate = $event" />
            <ErgDailyChart v-if="hasStrain" source="WHOOP" label="Day strain" unit="/ 21" color="var(--ring-sleep)"
              :ceiling="21" :points="strainPoints" :selected="chartDate" @select="comparedDate = $event" />
          </div>
        </section>
        <section class="card-surface mt-5 overflow-hidden" aria-label="Workout history">
          <div class="flex items-center justify-between gap-3 border-b border-border px-4 py-3">
            <h3 class="font-semibold">Workout history</h3><span class="text-xs text-muted-foreground">{{ workouts.length }} {{ workouts.length === 1 ? 'workout' : 'workouts' }}</span>
          </div>
          <div class="overflow-x-auto">
            <table class="w-full whitespace-nowrap text-left text-sm tabular-nums">
              <thead class="text-xs text-muted-foreground"><tr>
                <th>Date</th><th>Duration</th><th v-if="distanceSport">Distance</th><th>Average HR</th>
                <th>{{ distanceSport ? 'Workout strain' : 'Perceived exertion' }}</th>
              </tr></thead>
              <tbody><tr v-for="w in items" :key="w.id" class="border-t border-border" :class="{ 'bg-[var(--surface-2)]': w.id === selected.id }">
                <td><a href="#sport-workout-overview" class="underline decoration-dotted underline-offset-4" @click.prevent="selectWorkout(w.id, true)">{{ dayLabel(w.completedDate) }}</a></td>
                <td>{{ w.actualDurationSeconds == null ? '—' : clock(w.actualDurationSeconds) }}</td>
                <td v-if="distanceSport">{{ w.actualDistanceMeters == null ? '—' : distanceLabel(w.actualDistanceMeters) }}</td>
                <td>{{ w.avgHr == null ? '—' : w.avgHr + ' bpm' }}</td>
                <td>{{ distanceSport ? (w.whoopWorkoutStrain ?? '—') : (w.rpe == null ? '—' : w.rpe + ' / 10') }}</td>
              </tr></tbody>
            </table>
          </div>
          <TablePageControls v-model:size="size" v-model:page="page" :offset="offset" :shown="items.length" :total="workouts.length" />
        </section>
      </template>
    </div>
  </AppShell>
</template>

<style scoped>
label { min-width: 0; font-size: .75rem; color: var(--muted-foreground); }
select, input { display: block; margin-top: .3rem; width: 100%; min-height: 2.25rem; border: 1px solid var(--border); border-radius: .5rem; padding: .3rem .5rem; background: var(--background); color: var(--foreground); font-size: .875rem; }
.sport-overview { position: relative; isolation: isolate; overflow: hidden; border-radius: .8rem; background: linear-gradient(115deg,#112527,#162123 65%,#244143); color: #fff; }
.sport-portrait { position: absolute; inset: 0 0 0 auto; z-index: -1; width: 51%; height: 100%; object-fit: cover; opacity: .7; mask-image: linear-gradient(to right,transparent,#000 36%); }
.overview-copy { width: 72%; min-height: 12rem; padding: clamp(1rem,3vw,2rem); }
th, td { padding: .65rem 1rem; } th { font-weight: 500; }
@media (max-width:640px) { .overview-copy { width: 100%; } .sport-portrait { width: 63%; opacity: .23; } }
</style>
