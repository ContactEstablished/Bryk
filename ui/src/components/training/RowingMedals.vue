<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { readErgTimeline, type ErgSession, type ErgTimeline } from '@/services/erg2'
import { rowingDistances, rowingTimes } from '@/lib/rowingDistances'
import { formatRowDistance, logbookMedals, medals, rankRowingEfforts, type RowMedal } from '@/lib/rowingMedals'
import { clock } from '@/lib/workout/format'

const props = defineProps<{ sessions: ErgSession[]; session: ErgSession; data: ErgTimeline | null; loading: boolean }>()
const emit = defineEmits<{ select: [session: ErgSession]; ranked: [awards: Map<string, RowMedal>, unavailable: boolean] }>()
const rows = computed(() => props.sessions.filter(s => s.sport === 'Rowing'))
const cache = new Map<string, (number | null)[]>()
const rankings = ref<ReturnType<typeof rankRowingEfforts>>([])
const pending = ref(false)
const failures = ref(0)
const retry = ref(0)
const selectedDistance = ref<typeof rowingDistances[number]>(500)
watch(() => [props.sessions, props.session.id, props.data, props.loading, retry.value], async (_, __, cleanup) => {
  const controller = new AbortController()
  cleanup(() => controller.abort())
  rankings.value = []
  emit('ranked', new Map(), false)
  failures.value = 0
  pending.value = true
  if (props.loading && props.session.sport === 'Rowing') return
  if (props.data && props.session.sport === 'Rowing') cache.set(props.session.id, rowingTimes(props.data))
  for (const s of rows.value) {
    if (controller.signal.aborted) return
    try {
      if (!cache.has(s.id)) {
        const data = await readErgTimeline(s.resultId, controller.signal)
        if (controller.signal.aborted) return
        if (!data) throw Error()
        cache.set(s.id, rowingTimes(data))
      }
    } catch { if (!controller.signal.aborted) failures.value++ }
  }
  if (controller.signal.aborted) return
  rankings.value = rankRowingEfforts(rows.value, cache)
  pending.value = false
  emit('ranked', failures.value ? new Map() : logbookMedals(rankings.value), failures.value > 0)
}, { immediate: true })
const availableDistances = computed(() => rowingDistances.filter((meters, index) =>
  meters <= 10000 || rankings.value[index]?.length))
const distance = computed(() => availableDistances.value.includes(selectedDistance.value) ? selectedDistance.value : 500)
const leaders = computed(() => rankings.value[rowingDistances.indexOf(distance.value)] ?? [])
function finish(t: number) { const tenths = Math.round(t*10); return clock(Math.floor(tenths/10)) + '.' + tenths%10 }
</script>
<template>
  <section v-if="session.sport === 'Rowing'" aria-label="Rowing distance medals" class="my-5 border-y border-border py-4">
    <div class="flex flex-wrap items-baseline justify-between gap-2"><h3 class="font-semibold">Rowing distance medals</h3>
      <span class="text-xs text-muted-foreground">Top 3 workouts · selected period</span></div>
    <div class="my-3 flex flex-wrap gap-1" aria-label="Ranked distance">
      <button v-for="d in availableDistances" :key="d" class="rounded-md border border-border px-3 py-1 text-xs" :aria-pressed="distance===d" @click="selectedDistance=d">{{ formatRowDistance(d) }}</button>
    </div>
    <p v-if="pending || failures" role="status" class="mb-2 text-xs text-muted-foreground">{{ pending ? 'Comparing workouts…' : 'Some workouts could not be ranked.' }}
      <button v-if="failures && !pending" class="underline" @click="retry++">Retry</button></p>
    <ol v-if="leaders.length" class="grid gap-2 sm:grid-cols-3">
      <li v-for="(entry,i) in leaders" :key="entry.session.id"><button class="flex w-full items-center gap-3 rounded-lg border border-border p-3 text-left" @click="emit('select', entry.session)">
        <img :src="medals[i].image" alt="" width="30" height="50" class="shrink-0 object-contain" />
        <span><small class="block text-muted-foreground">{{ medals[i].name }} · {{ entry.session.date }}</small>
        <strong class="font-mono text-lg">{{ finish(entry.seconds) }}</strong></span>
      </button></li>
    </ol>
    <p v-else-if="!pending" class="text-sm text-muted-foreground">No qualifying {{ distance.toLocaleString() }} m effort in the loaded workouts.</p>
    <p class="mt-2 text-xs text-muted-foreground">Fastest continuous effort from each row. Stroke estimates stay within one work interval and skip recording gaps over 15 seconds.</p>
  </section>
</template>
<style scoped>
button[aria-pressed=true] { background:var(--foreground);color:var(--background); }
</style>
