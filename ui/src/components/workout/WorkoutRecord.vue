<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRouter } from 'vue-router'
import { workoutLocation } from '@/lib/workoutTabs'
import { Button } from '@/components/ui/button'
import MetricTile from '@/components/common/MetricTile.vue'
import TypePill from '@/components/common/TypePill.vue'
import { sportToPillKind } from '@/components/common/pills'
import LogWorkoutForm from '@/components/training/LogWorkoutForm.vue'
import { useTrainingStore } from '@/stores/training'
import { getWorkoutSource } from '@/services/activityFiles'
import { getWorkout, getStructure } from '@/services/training'
import type { ActivityFileSource } from '@/types/activityFiles'
import { ApiError } from '@/services/api'
import type { CompletedSport, WorkoutResponse, PlannedWorkoutResponse, WorkoutStepResponse } from '@/types/training'
import type { WorkoutStreamsResponse } from '@/types/streams'
import { getWorkoutStreams } from '@/services/streams'
import { speedLabel } from '@/lib/workout/format'
import RouteMap from '@/components/workout/RouteMap.vue'
import EffortProfileChart from '@/components/workout/EffortProfileChart.vue'
import ZoneBars from '@/components/workout/ZoneBars.vue'
import PeakCurve from '@/components/workout/PeakCurve.vue'
import SplitsChart from '@/components/workout/SplitsChart.vue'

const props = defineProps<{ workoutId: string; sport?: CompletedSport }>()
const emit = defineEmits<{ saved: [] }>()
const router = useRouter()
const store = useTrainingStore()
const source = ref<ActivityFileSource | null>(null)
const structure = ref<PlannedWorkoutResponse | null>(null)
const workout = ref<WorkoutResponse | null>(null)
const loading = ref(true)
const readError = ref('')

const editing = ref(false)
const confirmingDelete = ref(false)
const deleteError = ref<string | null>(null)

const streams = ref<WorkoutStreamsResponse | null>(null)
const hoverIndex = ref<number | null>(null)

async function loadStreams() {
  streams.value = null
  try {
    const result = await getWorkoutStreams(props.workoutId)
    if (result.isSimulated === false) streams.value = result
  } catch {
    // The visuals are extra: the page still works on totals alone.
    streams.value = null
  }
}

async function load() {
  loading.value = true
  readError.value = ''
  try {
    const record = await getWorkout(props.workoutId)
    if (props.sport && record.sport !== props.sport) {
      readError.value = 'This workout belongs to another sport.'
      return
    }
    workout.value = record
    void loadStreams()
    source.value = await getWorkoutSource(record.id).catch(() => null)
    structure.value = record.plannedWorkoutId && record.trainingPlanId
      ? await getStructure(record.trainingPlanId, record.plannedWorkoutId).catch(() => null) : null
  } catch (error) {
    readError.value = error instanceof ApiError && error.status === 404 ? 'Workout not found.' : 'Couldn’t load this workout.'
  } finally {
    loading.value = false
  }
}

onMounted(load)

// Planned steps for this workout's linked structure (flattened, ordered).
const plannedSteps = computed<WorkoutStepResponse[]>(() => {
  const s = structure.value
  if (!s || !workout.value || s.id !== workout.value.plannedWorkoutId) return []
  return (s.blocks ?? [])
    .slice()
    .sort((a, b) => a.orderIndex - b.orderIndex)
    .flatMap((b) => b.steps.slice().sort((s1, s2) => s1.orderIndex - s2.orderIndex))
})

// Zip planned steps to step results by workoutStepId; append any unmatched (ad-hoc) actuals.
const comparisonRows = computed(() => {
  const results = workout.value?.stepResults ?? []
  const used = new Set<string>()
  const planned = plannedSteps.value.map((step, i) => {
    const result = results.find((r) => r.workoutStepId === step.id) ?? null
    if (result) used.add(result.id)
    return { key: step.id, index: i + 1, step, result }
  })
  const extra = results
    .filter((r) => !used.has(r.id))
    .map((result, i) => ({ key: result.id, index: planned.length + i + 1, step: null, result }))
  return [...planned, ...extra]
})

const hasComparison = computed(() => comparisonRows.value.length > 0)

// ---- Streams-derived views ----
const hrZones = computed(() => streams.value?.zones.find((z) => z.metric === 'Hr') ?? null)
const otherZones = computed(() => streams.value?.zones.find((z) => z.metric !== 'Hr') ?? null)
const powerPeaks = computed(() => streams.value?.peaks.find((p) => p.metric === 'Power') ?? null)
const hrPeaks = computed(() => streams.value?.peaks.find((p) => p.metric === 'Hr') ?? null)

// HR zone per sample, to colour the route.
const sampleZones = computed<number[] | null>(() => {
  const hr = streams.value?.samples.heartRate
  const zones = hrZones.value?.zones
  if (!hr || !zones?.length) return null
  return hr.map((v) => {
    const z = zones.find((b) => v >= b.low && (b.high == null || v < b.high))
    return z?.zone ?? 1
  })
})

// Sample index where each split ends (numbered pins on the map), at most ~20 pins.
const splitEnds = computed<number[]>(() => {
  const s = streams.value
  if (!s?.splits) return []
  const step = s.samples.intervalSeconds || 1
  const last = s.samples.time.length - 1
  const items = s.splits.items
  const every = Math.ceil(items.length / 20)
  let t = 0
  const ends = items.map((sp) => Math.min(last, Math.round((t += sp.seconds) / step)))
  return ends.filter((_, i) => i < items.length - 1 && (i + 1) % every === 0)
})

// Some sessions only have heart rate in the recorded samples.
const streamAvgHr = computed(() => {
  const hr = streams.value?.samples.heartRate
  return hr?.length ? Math.round(hr.reduce((a, b) => a + b, 0) / hr.length) : null
})

const speedTile = computed(() => {
  const w = workout.value
  const sport = w?.sport ?? ''
  const mps =
    streams.value?.summary.avgSpeed ??
    (w?.actualDistanceMeters && w.actualDurationSeconds ? w.actualDistanceMeters / w.actualDurationSeconds : null)
  return { label: sport === 'Bike' ? 'Avg speed' : 'Avg pace', ...speedLabel(sport, mps) }
})

const paceUnit = computed(() => (workout.value?.sport === 'Swim' ? 'min/100m' : 'min/km'))

function formatDuration(totalSeconds: number | null): string | null {
  if (totalSeconds == null) return null
  const h = Math.floor(totalSeconds / 3600)
  const m = Math.floor((totalSeconds % 3600) / 60)
  const s = Math.floor(totalSeconds % 60)
  return h > 0
    ? `${h}:${String(m).padStart(2, '0')}:${String(s).padStart(2, '0')}`
    : `${m}:${String(s).padStart(2, '0')}`
}

function formatDistance(meters: number | null): string | null {
  return meters == null ? null : `${(meters / 1000).toFixed(1)} km`
}

// avgPace / planned pace are sec per unit (run = /km, swim = /100m) → M:SS.
function formatPace(secPerUnit: number | null): string {
  if (secPerUnit == null) return '—'
  const m = Math.floor(secPerUnit / 60)
  const s = Math.floor(secPerUnit % 60)
  return `${m}:${String(s).padStart(2, '0')}`
}

function formatDay(iso: string): string {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d)).toLocaleDateString(undefined, {
    weekday: 'short',
    month: 'short',
    day: 'numeric',
    year: 'numeric',
    timeZone: 'UTC',
  })
}

// Planned target summary for a step (cardio: zone/power/pace/duration; strength: sets×reps×load).
function plannedSummary(s: WorkoutStepResponse): string {
  if (workout.value?.sport === 'Strength') {
    return `${s.sets ?? '–'}×${s.reps ?? '–'}${s.loadKg != null ? ` @ ${s.loadKg}kg` : ''}`
  }
  const bits: string[] = []
  if (s.targetZone != null) bits.push(`Z${s.targetZone}`)
  if (s.targetPowerLow != null || s.targetPowerHigh != null) {
    bits.push(`${s.targetPowerLow ?? ''}–${s.targetPowerHigh ?? ''}W`)
  }
  if (s.targetPaceLow != null || s.targetPaceHigh != null) {
    bits.push(`${formatPace(s.targetPaceLow)}–${formatPace(s.targetPaceHigh)}`)
  }
  if (s.durationSeconds != null) bits.push(formatDuration(s.durationSeconds) ?? '')
  if (s.distanceMeters != null) bits.push(`${s.distanceMeters}m`)
  return bits.filter(Boolean).join(' · ') || '—'
}

function stepLabel(s: WorkoutStepResponse, index: number): string {
  return s.title || s.intent || `Step ${index}`
}

async function onSaved(updated: WorkoutResponse) {
  editing.value = false
  await router.replace(workoutLocation(updated))
  emit('saved')
}

async function confirmDelete() {
  deleteError.value = null
  try {
    await store.deleteWorkout(props.workoutId)
    await router.push('/workouts')
  } catch (e) {
    confirmingDelete.value = false
    deleteError.value =
      e instanceof ApiError ? `Couldn't delete: ${e.statusText} (${e.status})` : "Couldn't delete — please try again."
  }
}
</script>

<template>
    <div class="mx-auto w-full max-w-5xl space-y-5">
      <p v-if="loading && !workout" class="card-surface p-6 text-sm text-muted-foreground">
        Loading…
      </p>

      <p v-else-if="!workout" class="card-surface p-6 text-sm text-muted-foreground">
        {{ readError }}
        <button type="button" class="underline" @click="load">Retry</button>
      </p>

      <template v-else>
        <!-- Header -->
        <div class="flex flex-wrap items-center justify-between gap-3">
          <div class="flex items-center gap-3">
            <TypePill :kind="sportToPillKind(workout.sport)">{{ workout.sport }}</TypePill>
            <span
              v-if="source"
              class="rounded border border-border px-1.5 py-px text-[11px] font-medium text-muted-foreground"
              :title="source.fileName"
            >
              from file
            </span>
            <span class="font-mono text-sm text-muted-foreground">{{ formatDay(workout.completedDate) }}</span>
          </div>
          <div class="flex items-center gap-2">
            <Button v-if="!editing" type="button" variant="outline" size="sm" @click="editing = true">Edit</Button>
            <Button
              v-if="!confirmingDelete"
              type="button"
              variant="ghost"
              size="sm"
              @click="confirmingDelete = true"
            >
              Delete
            </Button>
            <template v-else>
              <span class="text-sm text-muted-foreground">Delete this workout?</span>
              <Button type="button" variant="destructive" size="sm" @click="confirmDelete">Confirm</Button>
              <Button type="button" variant="ghost" size="sm" @click="confirmingDelete = false">Cancel</Button>
            </template>
          </div>
        </div>

        <p v-if="deleteError" class="rounded-md bg-destructive/10 px-4 py-3 text-sm text-destructive">
          {{ deleteError }}
        </p>

        <!-- Route -->
        <div
          v-if="streams?.route"
          class="card-surface relative h-[340px] overflow-hidden p-0 sm:h-[400px]"
          data-testid="workout-map"
        >
          <RouteMap
            :route="streams.route.points"
            :positions="streams.samples.position"
            :zones="sampleZones"
            :split-at="splitEnds"
            :hover-index="hoverIndex"
          />
          <div
            class="pointer-events-none absolute bottom-3 left-3 z-[500] rounded-lg border border-border bg-[color-mix(in_oklch,var(--surface)_85%,transparent)] px-3 py-2 backdrop-blur"
          >
            <p class="text-sm font-semibold">{{ streams.route.name }}</p>
            <p class="font-mono text-[11px] text-muted-foreground">
              {{ formatDistance(workout.actualDistanceMeters) }}
              <template v-if="streams.summary.elevationGain != null"> · ▲ {{ streams.summary.elevationGain }} m</template>
            </p>
          </div>
          <div
            class="pointer-events-none absolute right-3 top-3 z-[500] hidden items-center gap-2 rounded-lg border border-border bg-[color-mix(in_oklch,var(--surface)_85%,transparent)] px-2.5 py-1.5 backdrop-blur sm:flex"
            style="margin-right: 44px"
          >
            <span class="text-[10px] text-muted-foreground">HR zone</span>
            <span v-for="z in 5" :key="z" class="flex items-center gap-1 font-mono text-[10px]">
              <span class="h-1 w-3 rounded-full" :style="{ background: `var(--z${z})` }" />{{ z }}
            </span>
          </div>
        </div>

        <!-- Metric strip -->
        <div class="grid grid-cols-2 gap-3 sm:grid-cols-4">
          <MetricTile label="Load" :value="workout.effectiveLoad" unit="TSS" />
          <MetricTile v-if="workout.whoopWorkoutStrain != null" label="WHOOP workout strain" :value="workout.whoopWorkoutStrain.toFixed(1)" unit="/ 21" />
          <MetricTile label="Duration" :value="formatDuration(workout.actualDurationSeconds)" />
          <MetricTile v-if="workout.actualDistanceMeters" label="Distance" :value="formatDistance(workout.actualDistanceMeters)" />
          <MetricTile
            v-if="workout.actualDistanceMeters"
            :label="speedTile.label"
            :value="speedTile.value"
            :unit="speedTile.unit"
          />
          <MetricTile label="Avg HR" :value="workout.avgHr ?? streamAvgHr" unit="bpm" />
          <MetricTile v-if="(workout.maxHr ?? streams?.summary.maxHr) != null" label="Max HR" :value="workout.maxHr ?? streams?.summary.maxHr" unit="bpm" />
          <MetricTile
            v-if="streams?.summary.normalizedPower != null"
            label="Norm. power"
            :value="streams.summary.normalizedPower"
            unit="W"
          >
            <template #footer>
              <p class="text-xs text-muted-foreground">
                avg {{ streams.summary.avgPower }} W · max {{ streams.summary.maxPower }} W
              </p>
            </template>
          </MetricTile>
          <MetricTile
            v-else-if="streams?.summary.elevationGain != null"
            label="Elevation gain"
            :value="streams.summary.elevationGain"
            unit="m"
          />
          <MetricTile v-if="streams?.summary.calories != null" label="Calories" :value="streams.summary.calories" unit="kcal" />
        </div>

        <!-- Effort profile -->
        <div v-if="streams" class="card-surface p-5" data-testid="effort-profile">
          <div class="mb-3 flex items-baseline justify-between">
            <h3 class="text-sm font-semibold">Effort profile</h3>
            <span v-if="streams.summary.avgCadence != null" class="text-xs text-muted-foreground">
              avg cadence {{ streams.summary.avgCadence }} {{ workout.sport === 'Run' ? 'spm' : 'rpm' }}
            </span>
          </div>
          <EffortProfileChart v-model:hover="hoverIndex" :samples="streams.samples" :sport="workout.sport" />
        </div>

        <!-- Zones -->
        <div v-if="streams && hrZones" class="grid gap-4" :class="otherZones ? 'md:grid-cols-2' : ''">
          <div class="card-surface p-5">
            <ZoneBars :set="hrZones" title="Heart-rate zones" />
          </div>
          <div v-if="otherZones" class="card-surface p-5">
            <ZoneBars
              :set="otherZones"
              :title="otherZones.metric === 'Power' ? 'Power zones' : 'Pace zones'"
              :pace-unit="paceUnit"
            />
          </div>
        </div>

        <!-- Peaks + splits -->
        <div
          v-if="streams && (powerPeaks || hrPeaks || streams.splits?.items.length)"
          class="grid gap-4"
          :class="(powerPeaks || hrPeaks) && (streams.splits?.items.length || (powerPeaks && hrPeaks)) ? 'md:grid-cols-2' : ''"
        >
          <div v-if="powerPeaks || hrPeaks" class="card-surface p-5">
            <PeakCurve v-if="powerPeaks" :curve="powerPeaks" title="Peak power" color="var(--brand-text)" />
            <PeakCurve v-else-if="hrPeaks" :curve="hrPeaks" title="Peak heart rate" color="var(--bad-c)" />
          </div>
          <div v-if="streams.splits?.items.length" class="card-surface p-5">
            <SplitsChart :splits="streams.splits.items" :unit-meters="streams.splits.unitMeters" :sport="workout.sport" />
          </div>
          <div v-else-if="powerPeaks && hrPeaks" class="card-surface p-5">
            <PeakCurve :curve="hrPeaks" title="Peak heart rate" color="var(--bad-c)" />
          </div>
        </div>

        <!-- Edit form -->
        <LogWorkoutForm v-if="editing" :workout="workout" @saved="onSaved" @close="editing = false" />

        <!-- Notes -->
        <div v-if="workout.notes" class="card-surface p-5">
          <h3 class="eyebrow mb-2">Notes</h3>
          <p class="whitespace-pre-line text-sm text-foreground">{{ workout.notes }}</p>
        </div>

        <!-- Planned vs actual -->
        <div v-if="hasComparison || !streams" class="card-surface overflow-hidden">
          <div class="border-b border-border px-6 py-4">
            <h3 class="text-sm font-semibold">Planned vs. actual</h3>
          </div>

          <div v-if="hasComparison" class="overflow-x-auto">
            <table class="w-full text-sm">
              <thead>
                <tr class="border-b border-border text-left">
                  <th class="px-4 py-2 font-medium text-muted-foreground">Step</th>
                  <th class="px-4 py-2 font-medium text-muted-foreground">Planned</th>
                  <th class="px-4 py-2 text-right font-medium text-muted-foreground">Power</th>
                  <th class="px-4 py-2 text-right font-medium text-muted-foreground">Pace</th>
                  <th class="px-4 py-2 text-right font-medium text-muted-foreground">HR</th>
                  <th class="px-4 py-2 text-right font-medium text-muted-foreground">Dur</th>
                  <th class="px-4 py-2 text-right font-medium text-muted-foreground">RPE</th>
                </tr>
              </thead>
              <tbody class="font-mono text-[13px]">
                <tr v-for="row in comparisonRows" :key="row.key" class="border-b border-border last:border-0">
                  <td class="px-4 py-2.5 font-sans">
                    {{ row.step ? stepLabel(row.step, row.index) : `Step ${row.index}` }}
                  </td>
                  <td class="px-4 py-2.5 text-muted-foreground">{{ row.step ? plannedSummary(row.step) : '—' }}</td>
                  <td class="px-4 py-2.5 text-right">{{ row.result?.avgPower ?? '—' }}</td>
                  <td class="px-4 py-2.5 text-right">{{ row.result?.avgPace != null ? formatPace(row.result.avgPace) : '—' }}</td>
                  <td class="px-4 py-2.5 text-right">{{ row.result?.avgHr ?? '—' }}</td>
                  <td class="px-4 py-2.5 text-right">{{ formatDuration(row.result?.actualDurationSeconds ?? null) ?? '—' }}</td>
                  <td class="px-4 py-2.5 text-right">{{ row.result?.rpe ?? '—' }}</td>
                </tr>
              </tbody>
            </table>
          </div>

          <p v-else class="px-6 py-6 text-sm text-muted-foreground">No per-step detail for this workout.</p>
        </div>
      </template>
    </div>
</template>
