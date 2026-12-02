<script setup lang="ts">
import { computed, onBeforeUnmount, ref, watch } from 'vue'
import { bestEfforts, type ErgEffort } from '@/lib/ergEfforts'
import { paceDistance, paceSeconds, timelineIntervals } from '@/lib/ergTimeline'
import { machines } from '@/lib/erg2'
import { clock } from '@/lib/workout/format'
import { readErgTimeline, type ErgSession, type ErgTimeline } from '@/services/erg2'

const props = defineProps<{ data: ErgTimeline; session: ErgSession; sessions: ErgSession[] }>()
const emit = defineEmits<{ select: [session: ErgSession] }>()
const candidates = computed(() => props.sessions.filter(s => s.sport === props.session.sport))
function calculate(data: ErgTimeline | null) {
  return data?.strokes.length ? bestEfforts(timelineIntervals(data, props.session.sport)) : [null, null]
}
const selected = computed(() => calculate(props.data))
type Entry = { session: ErgSession; efforts: (ErgEffort | null)[]; rate: number | null; failed?: boolean }
const comparison = ref<Entry[]>([])
const similarRate = ref(false)
const baselineRate = computed(() => props.data.summary?.strokeRate ?? props.session.strokeRate)
const visible = computed(() => comparison.value.filter(row => !similarRate.value || (row.rate != null && baselineRate.value != null && Math.abs(row.rate - baselineRate.value) <= 1)))
const running = ref(false)
let pending: AbortController | undefined
function reset() { pending?.abort(); pending = undefined; running.value = false; comparison.value = []; similarRate.value = false }
watch(() => [props.sessions, props.data], reset)
onBeforeUnmount(reset)
async function compare() {
  reset()
  const request = new AbortController()
  pending = request
  running.value = true
  try {
    for (const session of candidates.value) {
      if (request.signal.aborted) return
      try {
        const data = session.id === props.session.id ? props.data : await readErgTimeline(session.resultId, request.signal)
        if (request.signal.aborted) return
        comparison.value.push({ session, efforts: calculate(data), rate: data?.summary?.strokeRate ?? session.strokeRate ?? null })
      } catch {
        if (request.signal.aborted) return
        comparison.value.push({ session, efforts: [null, null], rate: null, failed: true })
      }
    }
  } finally { if (!request.signal.aborted) running.value = false }
}
const leaders = computed(() => [0, 1].map(i => visible.value.reduce((best, row) => Math.max(best, row.efforts[i]?.meters ?? 0), 0)))
function averagePace(session: ErgSession) {
  const p = paceSeconds(session.seconds, session.meters, session.sport)
  return p == null ? '—' : clock(p) + '/' + paceDistance(session.sport) + ' m'
}
function pace(e: ErgEffort) {
  const t = Math.round(10 * e.seconds * paceDistance(props.session.sport) / e.meters)
  return clock(Math.floor(t / 10)) + '.' + t % 10
}
</script>

<template>
  <section class="mt-5 border-t border-border pt-4" aria-label="Best efforts">
    <div class="mb-3 flex flex-wrap items-baseline justify-between gap-2"><h4 class="font-semibold">Best efforts</h4>
      <button v-if="candidates.length > 1" :disabled="running" class="text-xs underline underline-offset-4" @click="compare">
        {{ running ? 'Comparing ' + comparison.length + ' of ' + candidates.length : 'Compare ' + candidates.length + ' ' + machines[session.sport] + ' workouts' }}
      </button>
    </div>
    <div class="grid gap-3 sm:grid-cols-2"><div v-for="(e, i) in selected" :key="i" class="rounded-lg border border-border p-3">
      <h5 class="text-xs text-muted-foreground">Best {{ i === 0 ? '1 minute' : '5 minutes' }}</h5>
      <template v-if="e"><p class="mt-1 font-mono text-lg">{{ e.meters.toFixed(1) }} m <small class="text-xs text-muted-foreground">· {{ pace(e) }}/{{ paceDistance(session.sport) }} m</small></p>
        <p class="text-xs text-muted-foreground">{{ data.isInterval || e.interval ? 'Interval ' + (e.interval + 1) + ' · ' : '' }}{{ clock(e.start) }} – {{ clock(e.start + e.seconds) }}</p>
      </template><p v-else class="mt-1 text-sm">Insufficient continuous stroke data</p>
    </div></div>
    <p class="mt-2 text-xs text-muted-foreground">Distances use recorded strokes within one work interval. Gaps over 15 seconds break an effort.</p>
    <div v-if="comparison.length" class="mt-3 overflow-x-auto">
      <label v-if="baselineRate" class="mb-2 inline-flex items-center gap-2 text-xs"><input v-model="similarRate" type="checkbox" />
        Similar average rate ({{ baselineRate - 1 }}–{{ baselineRate + 1 }} {{ session.sport === 'Bike' ? 'rpm' : 'spm' }})</label>
      <table class="w-full whitespace-nowrap text-left text-xs tabular-nums"><caption class="mb-2 text-left font-semibold">{{ machines[session.sport] }} efforts in this period</caption>
        <thead><tr><th>Finished</th><th>Avg rate</th><th>Avg pace</th><th>1 minute</th><th>5 minutes</th></tr></thead>
        <tbody><tr v-for="entry in visible" :key="entry.session.id" class="border-t border-border"><td><button class="underline" @click="emit('select', entry.session)">{{ entry.session.endedAt ?? entry.session.start }}</button></td>
          <td>{{ entry.rate ?? '—' }} {{ session.sport === 'Bike' ? 'rpm' : 'spm' }}</td><td>{{ averagePace(entry.session) }}</td>
          <td v-for="(e,i) in entry.efforts" :key="i">{{ entry.failed ? 'Unavailable' : e ? e.meters.toFixed(1) + ' m · ' + pace(e) + '/' + paceDistance(session.sport) + ' m' : '—' }}
            <strong v-if="e && !running && e.meters === leaders[i]">{{ comparison.some(row => row.failed) ? 'Best loaded' : 'Period best' }}</strong></td>
        </tr></tbody>
      </table>
    </div>
  </section>
</template>
<style scoped>
th, td { padding: .6rem .75rem .6rem 0; } strong { color: var(--brand-text); margin-left: .4rem; }
</style>
