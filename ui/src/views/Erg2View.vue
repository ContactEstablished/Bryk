<script setup lang="ts">
import WorkoutRecord from '@/components/workout/WorkoutRecord.vue'
import { useWorkoutSelection, type WorkoutSelectionProps } from '@/composables/useWorkoutSelection'
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import TablePageControls from '@/components/common/TablePageControls.vue'
import { useTablePages } from '@/composables/useTablePages'
import { paceDistance, paceSeconds } from '@/lib/ergTimeline'
import { RefreshCw } from 'lucide-vue-next'
import AppShell from '@/components/layout/AppShell.vue'
import WorkoutTabs from '@/components/training/WorkoutTabs.vue'
import ErgDailyChart from '@/components/training/ErgDailyChart.vue'
import ErgWorkoutTimeline from '@/components/training/ErgWorkoutTimeline.vue'
import { Button } from '@/components/ui/button'
import { localTodayIso } from '@/lib/todaySession'
import { parseDate } from '@/lib/coachPreview'
import { clock } from '@/lib/workout/format'
import type { RowMedal } from '@/lib/rowingMedals'
import { compareDays, correlation, ergMetrics, machines, whoopMetrics, type ErgMetric, type WhoopMetric } from '@/lib/erg2'
import { ApiError } from '@/services/api'
import { readErgSessions, readWhoopDays, type ErgSession, type ErgSport, type WhoopDay } from '@/services/erg2'

const props = defineProps<WorkoutSelectionProps & { allErgs?: boolean }>()
const today = ref(localTodayIso())
const span = ref(30)
const machine = ref<ErgSport | ''>('')
const ergKey = ref<ErgMetric>('seconds')
const whoopKey = ref<WhoopMetric>('dayStrain')
const sessions = ref<ErgSession[]>([])
const whoop = ref<WhoopDay[]>([])
const loading = ref(true)
const issues = ref<string[]>([])
const picked = ref('')
const fmt = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 })
const dateFmt = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' })
const labelDate = (iso: string) => dateFmt.format(parseDate(iso))
const days = computed(() => compareDays(today.value, span.value, sessions.value, whoop.value, props.allErgs ? machine.value : 'Rowing', ergKey.value, whoopKey.value))
const selected = computed(() => {
  const newest = [...days.value].reverse()
  return newest.find(d => d.date === picked.value) ?? newest.find(d => d.erg !== null && d.whoop !== null)
    ?? newest.find(d => d.erg !== null || d.whoop !== null) ?? newest[0]
})
const ergPoints = computed(() => days.value.map(d => ({ date: d.date, value: d.erg })))
const whoopPoints = computed(() => days.value.map(d => ({ date: d.date, value: d.whoop })))
const relationship = computed(() => correlation(days.value))
const rows = computed(() => [...days.value].reverse().flatMap(d => d.sessions.map(session => ({ session, whoop: d.whoop }))))
const { size: rowsPerPage, page, offset: firstRow, items } = useTablePages(() => rows.value)
const rowMedals = ref(new Map<string, RowMedal>())
const medalsUnavailable = ref(false)
function updateMedals(awards: Map<string, RowMedal>, unavailable: boolean) {
  rowMedals.value = awards
  medalsUnavailable.value = unavailable
}
const pageRows = computed(() => items.value.map(row => ({ ...row, medal: rowMedals.value.get(row.session.id) })))
watch([machine, span, today], () => { page.value = 1 })
const visibleSessions = computed(() => rows.value.map(r => r.session))
const { workoutId, chooseWorkout, clearSelection } = useWorkoutSelection(props, today, span)
const moreDetails = ref(false)
watch(() => props.requestedDate, date => { picked.value = date ?? '' }, { immediate: true })
const workout = computed(() => workoutId.value ? rows.value.find(r => r.session.id === workoutId.value)?.session : rows.value[0]?.session)
function workoutLabel(session: ErgSession) {
  const finish = (session.endedAt ?? session.start).slice(11, 16)
  return [session.date, finish, machines[session.sport], session.meters == null ? '' : fmt.format(session.meters) + ' m'].filter(Boolean).join(' · ')
}
function historyPace(s: ErgSession) {
  const pace = paceSeconds(s.seconds, s.meters, s.sport)
  return pace == null ? '—' : clock(pace) + '/' + paceDistance(s.sport) + ' m'
}
function selectWorkout(session: ErgSession, scrollToOverview = false) {
  if (scrollToOverview) document.getElementById('timeline-heading')?.scrollIntoView()
  chooseWorkout(session.id, session.date)
  picked.value = session.date
}
function sourceIssue(source: string, reason: unknown) {
  return reason instanceof ApiError && reason.status === 409 ? `Connect ${source} to see its readings.` : `Could not load ${source} readings.`
}
let pending: AbortController | undefined
function setEnd(event: Event) {
  const input = event.target as HTMLInputElement
  if (input.value && input.validity.valid) { clearSelection(); today.value = input.value }
  else input.value = today.value
}
async function load() {
  pending?.abort()
  const request = new AbortController()
  pending = request
  loading.value = true
  updateMedals(new Map(), false)
  const [logbook, wearable] = await Promise.allSettled([readErgSessions(today.value, span.value, request.signal), readWhoopDays(request.signal)])
  if (request.signal.aborted) return
  issues.value = []
  sessions.value = logbook.status === 'fulfilled' ? logbook.value : []
  whoop.value = wearable.status === 'fulfilled' ? wearable.value : []
  if (logbook.status === 'rejected') issues.value.push(sourceIssue('Concept2', logbook.reason))
  if (wearable.status === 'rejected') issues.value.push(sourceIssue('WHOOP', wearable.reason))
  loading.value = false
}
watch([span, today], load, { immediate: true })
onBeforeUnmount(() => pending?.abort())
</script>

<template>
  <AppShell title="Workouts" subtitle="Your completed training history.">
    <div class="mx-auto w-full max-w-5xl">
      <WorkoutTabs />
      <div class="mb-5 flex flex-wrap items-start justify-between gap-4">
        <div><h2 class="text-2xl font-semibold tracking-tight">{{ allErgs ? 'Concept2 Logbook' : 'Rowing' }}</h2>
          <p class="mt-1 text-sm text-muted-foreground">{{ allErgs ? 'Explore your erg workouts' : 'Explore your rows' }} and compare training days with WHOOP.</p>
          <RouterLink v-if="!allErgs && sessions.some(s => s.sport !== 'Rowing')" to="/workouts/concept2" class="text-sm underline">View all Concept2 machines</RouterLink>
        </div>
        <Button variant="outline" size="sm" :disabled="loading" @click="load"><RefreshCw :size="14" :class="{ 'animate-spin': loading }" /> Refresh</Button>
      </div>
      <div class="mb-5 grid max-w-xl grid-cols-2 gap-3 sm:grid-cols-3">
        <label>Period<select v-model="span" @change="clearSelection"><option v-for="n in [7, 14, 30, 90, 365]" :key="n" :value="n">{{ n }} days</option></select></label>
        <label>Ending on<input type="date" :value="today" :max="localTodayIso()" @change="setEnd" /></label>
        <label v-if="allErgs">Machine<select v-model="machine" @change="clearSelection"><option value="">All machines</option><option v-for="(name, key) in machines" :key="key" :value="key">{{ name }}</option></select></label>
      </div>
      <p v-if="loading" class="card-surface p-5 text-sm text-muted-foreground" role="status">Loading Logbook and WHOOP readings…</p>
      <div v-else class="space-y-5">
        <p v-if="issues.length" class="card-surface p-4 text-sm" role="status">
          {{ issues.join(' ') }} <RouterLink to="/connections" class="underline">Connections</RouterLink>
        </p>
        <section v-if="workout" class="card-surface p-4 sm:p-5" aria-labelledby="timeline-heading">
          <div class="mb-4 flex flex-wrap items-end justify-between gap-3 border-b border-border pb-4">
            <div><h3 id="timeline-heading" class="text-lg font-semibold">Selected workout</h3>
              </div>
            <label>Workout<select :value="workout.id" @change="selectWorkout(rows.find(r => r.session.id === ($event.target as HTMLSelectElement).value)!.session)">
              <option v-for="{ session } in rows" :key="session.id" :value="session.id">{{ workoutLabel(session) }}</option>
            </select></label>
          </div>
          <ErgWorkoutTimeline :session="workout" :sessions="visibleSessions" @select="selectWorkout" @ranked="updateMedals" />
          <button class="mt-3 text-sm underline" type="button" :aria-expanded="moreDetails" @click="moreDetails = !moreDetails">Workout details and editing</button>
          <WorkoutRecord v-if="moreDetails" :key="workout.id" :workout-id="workout.id" :sport="workout.sport" @saved="load" />
        </section>
        <section v-else-if="workoutId" aria-label="Selected workout">
          <h3 class="mb-3 font-semibold">Selected workout</h3>
          <WorkoutRecord :key="workoutId" :workout-id="workoutId" :sport="allErgs ? undefined : 'Rowing'" @saved="load" />
        </section>
        <section aria-label="Daily comparison">
          <div class="mb-2 flex items-baseline justify-between gap-2">
            <h3 class="font-semibold">Daily comparison</h3><span class="text-xs text-muted-foreground">Selected day · {{ labelDate(selected.date) }}</span>
          </div>
          <div class="mb-3 grid max-w-md grid-cols-2 gap-3">
            <label>Concept2 measure<select v-model="ergKey"><option v-for="(m, key) in ergMetrics" :key="key" :value="key">{{ m.label }}</option></select></label>
            <label>WHOOP measure<select v-model="whoopKey"><option v-for="(m, key) in whoopMetrics" :key="key" :value="key">{{ m.label }}</option></select></label>
          </div>
          <div class="grid gap-3 lg:grid-cols-2">
            <ErgDailyChart source="Concept2" :label="ergMetrics[ergKey].label" :unit="ergMetrics[ergKey].unit"
              color="var(--brand)" :points="ergPoints" :selected="selected.date" @select="picked = $event" />
            <ErgDailyChart source="WHOOP" :label="whoopMetrics[whoopKey].label" :unit="whoopMetrics[whoopKey].unit"
              color="var(--ring-sleep)" :ceiling="whoopMetrics[whoopKey].ceiling" :points="whoopPoints" :selected="selected.date" @select="picked = $event" />
          </div>
          <p v-if="span > 30 || today !== localTodayIso()" class="mt-2 text-xs text-muted-foreground">WHOOP readings cover recent cycles. Older Logbook sessions are included in erg history.</p>
          <div class="card-surface mt-3 flex flex-wrap items-center justify-between gap-3 p-4">
            <div><h3 class="font-medium">Same-day correlation</h3>
              <p class="text-xs text-muted-foreground">{{ relationship.n }} paired {{ relationship.n === 1 ? 'day' : 'days' }} · Daily erg totals and {{ whoopMetrics[whoopKey].label.toLowerCase() }}</p></div>
            <p v-if="relationship.r != null" class="font-mono text-sm">Pearson r = {{ relationship.r.toFixed(2) }}</p>
            <p v-else class="text-sm text-muted-foreground">{{ relationship.reason }}</p>
          </div>
        </section>
        <section class="card-surface overflow-hidden" aria-labelledby="logbook-heading">
          <div class="flex items-baseline justify-between border-b border-border px-4 py-3">
            <h3 id="logbook-heading" class="font-semibold">Logbook sessions</h3><span class="text-xs text-muted-foreground">{{ rows.length }} sessions</span>
          </div>
          <div v-if="rows.length" class="overflow-x-auto">
            <p v-if="medalsUnavailable" role="status" class="px-4 py-2 text-xs text-muted-foreground">Medals are unavailable until all rowing efforts can be compared. Refresh to retry.</p>
            <table class="w-full whitespace-nowrap text-left text-sm tabular-nums">
              <thead class="text-xs text-muted-foreground"><tr><th>Finished</th><th>Machine</th><th>Work time</th><th>Distance</th><th>Avg pace</th><th>Avg rate</th><th>Avg HR</th><th>WHOOP {{ whoopMetrics[whoopKey].label }}</th></tr></thead>
              <tbody><tr v-for="{ session, whoop: reading, medal } in pageRows" :key="session.id" class="border-t border-border">
                <td>
                  <div class="grid grid-cols-[3.5rem_auto] items-center gap-x-2">
                    <details v-if="medal" class="contents">
                      <summary class="row-medal col-start-1 row-start-1" :title="medal.label" :aria-label="'Rowing medals: ' + medal.label">
                        <img :src="medal.image" alt="" width="18" height="30" />
                        <span class="text-[0.75rem] font-semibold leading-none tabular-nums" aria-hidden="true">{{ medal.distanceTag }}</span>
                      </summary>
                      <span class="col-span-2 row-start-2 max-w-56 whitespace-normal pt-1 text-xs text-muted-foreground">{{ medal.label }}</span>
                    </details>
                    <a href="#timeline-heading" class="col-start-2 row-start-1 underline decoration-dotted underline-offset-4" @click.prevent="selectWorkout(session, true)">{{ session.date }} {{ (session.endedAt ?? session.start).slice(11, 16) }}</a>
                  </div>
                </td>
                <td>{{ machines[session.sport] }}</td><td>{{ session.seconds == null ? '—' : clock(session.seconds) }}</td>
                <td>{{ session.meters == null ? '—' : session.meters.toLocaleString() + ' m' }}</td>
                <td>{{ historyPace(session) }}</td><td>{{ session.strokeRate ? session.strokeRate + (session.sport === 'Bike' ? ' rpm' : ' spm') : '—' }}</td>
                <td>{{ session.avgHr == null ? '—' : session.avgHr + ' bpm' }}</td>
                <td>{{ reading == null ? '—' : fmt.format(reading) + ' ' + whoopMetrics[whoopKey].unit }}</td>
              </tr></tbody>
            </table>
          </div>
          <p v-else class="p-5 text-sm text-muted-foreground">{{ issues.some(i => i.includes('Concept2')) ? 'Logbook sessions are unavailable.' : 'No Logbook sessions for this machine and period.' }}</p>
          <TablePageControls v-if="rows.length" v-model:size="rowsPerPage" v-model:page="page"
            :offset="firstRow" :shown="pageRows.length" :total="rows.length" />
        </section>
      </div>
    </div>
  </AppShell>
</template>

<style scoped>
label { min-width: 0; font-size: 0.75rem; color: var(--muted-foreground); }
select, input[type=date] { display: block; margin-top: 0.3rem; width: 100%; min-height: 2.25rem; border: 1px solid var(--border); border-radius: 0.5rem; padding: 0.3rem 0.4rem; background: var(--background); color: var(--foreground); font-size: 0.875rem; }
th, td { padding: 0.65rem 1rem; }
th { font-weight: 500; }
.row-medal { display: inline-flex; align-items: flex-start; gap: 2px; cursor: pointer; list-style: none; }
.row-medal::-webkit-details-marker { display: none; }
</style>
