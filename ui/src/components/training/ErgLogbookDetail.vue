<script setup lang="ts">
import { computed, ref } from 'vue'
import TablePageControls from '@/components/common/TablePageControls.vue'
import { useTablePages } from '@/composables/useTablePages'
import { clock } from '@/lib/workout/format'
import { paceDistance, paceSeconds, paceWatts } from '@/lib/ergTimeline'
import { workoutPower } from '@/lib/ergPower'
import { downloadErgExport, type ErgHeartRate, type ErgSession, type ErgTimeline, type ErgTargets } from '@/services/erg2'

const props = defineProps<{ data: ErgTimeline; session: ErgSession }>()
const summary = computed(() => props.data.summary)
const power = computed(() => workoutPower(props.data))
const { size, page, offset, items: minuteRows } = useTablePages(() => power.value.minutes)
const showInterval = computed(() => props.data.isInterval && power.value.minutes.some(row => row.group > 0))
const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 })
const rateUnit = computed(() => props.session.sport === 'Bike' ? 'rpm' : 'spm')
const unit = computed(() => '/' + paceDistance(props.session.sport).toLocaleString() + ' m')
const value = (n: number | null | undefined, suffix = '') => n == null ? '—' : number.format(n) + suffix
const tenths = (n: number | null | undefined) => n == null ? '—' : clock(Math.floor(n / 10)) + '.' + n % 10
function heartReadings(hr: ErgHeartRate | null | undefined) {
  const labels = { average: 'Avg', min: 'Min', max: 'Max', ending: 'End', rest: 'Rest', recovery: 'Recovery' } as const
  return (Object.keys(labels) as (keyof typeof labels)[]).flatMap(key => {
    const bpm = hr?.[key]
    return bpm && bpm > 0 ? [labels[key] + ' ' + bpm] : []
  }).join(' · ')
}
function targets(t?: ErgTargets | null) {
  if (!t) return ''
  return [t.pace && tenths(t.pace) + unit.value, t.watts && t.watts + ' W', t.strokeRate && t.strokeRate + ' ' + rateUnit.value,
    t.calories && 'Calorie target ' + t.calories, t.heartRateZone && 'HR zone ' + t.heartRateZone].filter(Boolean).join(' · ')
}
const stats = computed(() => {
  const s = summary.value
  if (!s) return []
  const pace = paceSeconds(s.time == null ? null : s.time / 10, s.distance, props.session.sport)
  const watts = paceWatts(pace)
  return [
    ['Average pace', pace == null ? null : tenths(Math.round(pace * 10)) + unit.value],
    ['Power from pace', watts == null ? null : Math.round(watts) + ' W'],
    ['Average rate', s.strokeRate && value(s.strokeRate, ' ' + rateUnit.value)],
    ['Stroke count', s.strokeCount], ['Drag factor', s.dragFactor], ['Monitor calories', s.caloriesTotal],
    [power.value.summary?.source.startsWith('Calculated') ? 'Work over recorded strokes' : 'Total work',
      power.value.summary ? value(power.value.summary.value, ' W·min') : null],
    ['Rest time', s.restTime == null ? null : tenths(s.restTime)], ['Rest distance', s.restDistance == null ? null : value(s.restDistance, ' m')],
  ].filter(([, reading]) => reading != null)
})
const splits = computed(() => props.data.splits.map((split, i) => {
  const pace = paceSeconds(split.time == null ? null : split.time / 10, split.distance, props.session.sport)
  const watts = paceWatts(pace)
  const target = { ...props.data.targets }
  if (split.targets?.pace || split.targets?.watts || split.targets?.calories) {
    delete target.pace
    delete target.watts
    delete target.calories
  }
  return { number: i + 1, raw: split, pace, watts, work: power.value.splits[i], hr: heartReadings(split.heartRate),
    target: targets({ ...target, ...Object.fromEntries(Object.entries(split.targets ?? {}).filter(([,v]) => v != null)) }) }
}))
const columns = computed(() => ({
  hr: splits.value.some(s => s.hr), calories: splits.value.some(s => s.raw.caloriesTotal != null),
  work: splits.value.some(s => s.work != null),
  rest: splits.value.some(s => s.raw.restTime != null || s.raw.restDistance != null), target: splits.value.some(s => s.target),
}))
const formats = ['csv', 'fit', 'tcx'] as const
const exporting = ref(false)
const exportError = ref('')
async function download(format: typeof formats[number]) {
  exporting.value = true
  exportError.value = ''
  try { await downloadErgExport(props.session.resultId, format) }
  catch (e) { exportError.value = e instanceof Error ? e.message : 'Download failed.' }
  finally { exporting.value = false }
}
</script>

<template>
  <section class="mt-5 border-t border-border pt-4" aria-label="Logbook details">
    <div class="mb-3 flex flex-wrap items-baseline justify-between gap-2">
      <h4 class="font-semibold">Logbook details</h4>
      <div class="flex items-center gap-3 text-xs"><span class="text-muted-foreground">Download</span>
        <button v-for="format in formats" :key="format" :disabled="exporting" class="underline underline-offset-4" @click="download(format)">{{ format.toUpperCase() }}</button>
      </div>
    </div>
    <p v-if="exportError" role="alert" class="mb-2 text-sm">{{ exportError }}</p>
    <dl v-if="stats.length" class="grid grid-cols-2 gap-x-3 gap-y-3 rounded-lg bg-[var(--surface-2)] p-3 sm:grid-cols-3 lg:grid-cols-6">
      <div v-for="[label, reading] in stats" :key="String(label)"><dt class="text-xs text-muted-foreground">{{ label }}</dt><dd class="mt-1 font-mono text-sm">{{ reading }}</dd></div>
    </dl>
    <div class="my-3 space-y-1 text-sm">
      <p><span class="text-muted-foreground">Heart rate · </span>{{ heartReadings(summary?.heartRate) || (data.strokes.some(s => (s.hr ?? 0) > 0) ? 'See stroke readings above' : 'No session HR summary recorded') }}<span v-if="heartReadings(summary?.heartRate)"> bpm</span></p>
      <p v-if="summary"><span class="text-muted-foreground">Finished · </span>{{ summary.date || session.endedAt || session.start }} {{ summary.timezone }}</p>
      <p v-if="summary" class="text-muted-foreground">{{ [summary.workoutType?.replace(/([a-z])([A-Z])/g, '$1 $2'), summary.source, summary.verified == null ? '' : summary.verified ? 'Verified result' : 'Unverified result'].filter(Boolean).join(' · ') }}</p>
      <p v-if="summary?.comments">{{ summary.comments }}</p>
      <p v-if="targets(data.targets)">Workout target · {{ targets(data.targets) }}</p>
    </div>
    <h4 class="mb-2 mt-5 font-semibold">{{ data.isInterval ? 'Official intervals' : 'Official splits' }}</h4>
    <p v-if="!splits.length" class="text-sm text-muted-foreground">No official splits or intervals in this result.</p>
    <div v-else class="overflow-x-auto">
      <table class="w-full whitespace-nowrap text-left text-xs tabular-nums">
        <thead class="text-muted-foreground"><tr><th>{{ data.isInterval ? 'Interval' : 'Split' }}</th><th>Work time</th><th>Distance</th><th>Pace {{ unit }}</th><th>Power from pace</th><th>Rate</th>
          <th v-if="columns.hr">HR (bpm)</th><th v-if="columns.calories">Calories</th>
          <th v-if="columns.work">W·min</th><th v-if="columns.rest">Rest time / distance</th>
          <th v-if="columns.target">Target</th></tr></thead>
        <tbody><tr v-for="s in splits" :key="s.number" class="border-t border-border"><td>{{ s.number }}</td><td>{{ tenths(s.raw.time) }}</td><td>{{ value(s.raw.distance, ' m') }}</td>
          <td>{{ s.pace == null ? '—' : tenths(Math.round(s.pace * 10)) }}</td><td>{{ s.watts == null ? '—' : Math.round(s.watts) + ' W' }}</td><td>{{ value(s.raw.strokeRate, ' ' + rateUnit) }}</td>
          <td v-if="columns.hr">{{ s.hr || '—' }}</td><td v-if="columns.calories">{{ value(s.raw.caloriesTotal) }}</td>
          <td v-if="columns.work">{{ value(s.work?.value) }} <small v-if="s.work?.source.startsWith('Calculated')" class="text-muted-foreground">{{ s.work.source }}</small></td>
          <td v-if="columns.rest">{{ tenths(s.raw.restTime) }} / {{ value(s.raw.restDistance, ' m') }}</td>
          <td v-if="columns.target">{{ s.target || '—' }}</td></tr></tbody>
      </table>
    </div>
    <details v-if="power.minutes.length" open class="mt-5">
      <summary class="cursor-pointer font-semibold">Average power by minute</summary>
      <p class="my-2 text-xs text-muted-foreground">Each average uses the recorded work time in that minute. Gaps over 15 seconds are excluded from stroke calculations.</p>
      <div class="overflow-x-auto"><table class="w-full text-left text-xs tabular-nums">
        <thead class="text-muted-foreground"><tr><th>Work time</th><th>Average power</th><th>Time covered</th><th>Source</th></tr></thead>
        <tbody><tr v-for="m in minuteRows" :key="m.group + '/' + m.start" class="border-t border-border">
          <td>{{ showInterval ? 'Interval ' + (m.group + 1) + ' · ' : '' }}{{ tenths(m.start) }}–{{ tenths(m.end) }}</td>
          <td>{{ Math.round(m.watts) }} W</td><td>{{ value(m.covered / 10, ' s') }}</td><td>{{ m.source }}</td>
        </tr></tbody>
      </table></div>
      <TablePageControls v-model:size="size" v-model:page="page" :offset="offset" :shown="minuteRows.length" :total="power.minutes.length" />
    </details>
  </section>
</template>
<style scoped>
th, td { padding: .6rem .7rem .6rem 0; } th { font-weight: 500; }
</style>
