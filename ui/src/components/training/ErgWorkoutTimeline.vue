<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { useElementSize } from '@vueuse/core'
import ErgOverview from './ErgOverview.vue'
import ErgMachinePicker from './ErgMachinePicker.vue'
import type { RowMedal } from '@/lib/rowingMedals'
import RowingMedals from './RowingMedals.vue'
import ErgLogbookDetail from './ErgLogbookDetail.vue'
import ErgBestEfforts from './ErgBestEfforts.vue'
import { clock } from '@/lib/workout/format'
import { timelineIntervals, type ErgPoint } from '@/lib/ergTimeline'
import { readErgTimeline, type ErgSession, type ErgTimeline } from '@/services/erg2'

const props = defineProps<{ session: ErgSession; sessions: ErgSession[] }>()
const emit = defineEmits<{ select: [session: ErgSession]; ranked: [awards: Map<string, RowMedal>, unavailable: boolean] }>()
const data = ref<ErgTimeline | null>(null)
const state = ref<'loading' | 'ready' | 'error'>('loading')
const retry = ref(0)
const interval = ref(0)
const cursor = ref<number | null>(null)
watch(() => [props.session.resultId, retry.value], async (_, __, cleanup) => {
  const controller = new AbortController()
  cleanup(() => controller.abort())
  state.value = 'loading'
  data.value = null
  interval.value = 0
  cursor.value = null
  try {
    const result = await readErgTimeline(props.session.resultId, controller.signal, true)
    if (controller.signal.aborted) return
    data.value = result
    state.value = 'ready'
  } catch {
    if (!controller.signal.aborted) state.value = 'error'
  }
}, { immediate: true })
watch(interval, () => { cursor.value = null })

const intervals = computed(() => data.value ? timelineIntervals(data.value, props.session.sport) : [])
const points = computed(() => intervals.value[interval.value] ?? [])
const splits = computed(() => !data.value?.strokes.length)
const active = computed(() => cursor.value == null ? null : points.value[cursor.value])
const duration = computed(() => Math.max(1, points.value.at(-1)?.end ?? 0,
  intervals.value.length === 1 && !splits.value ? props.session.seconds ?? 0 : 0))
const paceUnit = computed(() => props.session.sport === 'Bike' ? '/1,000 m' : '/500 m')
const plot = ref<HTMLDivElement | null>(null)
const { width } = useElementSize(plot)
const w = computed(() => Math.max(120, width.value || 600))
const height = 82
type Metric = Exclude<keyof ErgPoint, 'start' | 'end'>
const metrics = computed(() => [
  { key: 'pace', label: 'Pace', unit: paceUnit.value, color: 'var(--brand-text)' },
  { key: 'power', label: data.value?.strokes.some(s => s.watts != null) ? 'Stroke power' : 'Power from pace', unit: 'W', color: 'var(--strength)' },
  { key: 'rate', label: props.session.sport === 'Bike' ? 'Cadence' : 'Stroke rate', unit: props.session.sport === 'Bike' ? 'rpm' : 'spm', color: 'var(--swim)' },
  { key: 'hr', label: 'Heart rate', unit: 'bpm', color: 'var(--bad-c)' },
  { key: 'distance', label: splits.value ? 'Distance at split end' : 'Distance', unit: 'm', color: 'var(--ring-sleep)' },
] as const)
const x = (seconds: number) => seconds / duration.value * w.value
const display = (key: Metric, value: number) => key === 'pace' ? clock(value) : Math.round(value).toLocaleString()
const tracks = computed(() => metrics.value.flatMap(metric => {
  let min = Infinity, max = -Infinity
  for (const point of points.value) {
    const v = point[metric.key]
    if (v != null) { min = Math.min(min, v); max = Math.max(max, v) }
  }
  if (!Number.isFinite(min)) return []
  if (min === max) { min = Math.max(0, min - 1); max += 1 }
  const y = (v: number) => {
    const fraction = (v - min) / (max - min)
    return 5 + (height - 10) * (metric.key === 'pace' ? fraction : 1 - fraction)
  }
  let path = '', pen = false
  const markers: { x: number; y: number }[] = []
  points.value.forEach((point, i, all) => {
    const value = point[metric.key]
    if (value == null) { pen = false; return }
    const py = y(value).toFixed(2)
    if (splits.value && metric.key === 'distance') {
      markers.push({ x: x(point.end), y: y(value) })
    } else if (splits.value) {
      path += `M${x(point.start).toFixed(2)},${py}H${x(point.end).toFixed(2)}`
    } else {
      path += `${pen ? 'L' : 'M'}${x(point.end).toFixed(2)},${py}`
      if (!pen && all[i + 1]?.[metric.key] == null) markers.push({ x: x(point.end), y: y(value) })
    }
    pen = true
  })
  return [{ ...metric, path, markers, top: metric.key === 'pace' ? min : max, bottom: metric.key === 'pace' ? max : min }]
}))
const ticks = computed(() => {
  const steps = [1, 2, 5, 10, 15, 30, 60, 120, 300, 600, 900, 1800, 3600]
  const step = steps.find(v => duration.value / v <= (w.value < 420 ? 4 : 7)) ?? Math.ceil(duration.value / 5)
  const result = [0]
  for (let t = step; t < duration.value - step * 0.45; t += step) result.push(t)
  return [...result, duration.value]
})
function inspect(event: PointerEvent) {
  const rect = (event.currentTarget as SVGSVGElement).getBoundingClientRect()
  const time = Math.min(1, Math.max(0, (event.clientX - rect.left) / rect.width)) * duration.value
  let lo = 0, hi = points.value.length - 1
  while (lo < hi) {
    const mid = (lo + hi) >>> 1
    if (points.value[mid].end < time) lo = mid + 1
    else hi = mid
  }
  if (!splits.value && lo > 0 && time - points.value[lo - 1].end < points.value[lo].end - time) lo--
  cursor.value = lo
}
</script>

<template>
  <ErgOverview :session="session" :data="data" />
  <ErgMachinePicker :session="session" />
  <RowingMedals :loading="state === 'loading'" :sessions="sessions" :session="session" :data="data" @select="emit('select',$event)" @ranked="(awards, unavailable) => emit('ranked', awards, unavailable)" />
  <h3 class="mb-3 font-semibold">Workout timeline</h3>
  <p v-if="state === 'loading'" class="py-4 text-sm text-muted-foreground" role="status">Loading workout timeline…</p>
  <p v-else-if="state === 'error'" class="py-4 text-sm" role="status">Couldn’t load this timeline. <button class="underline" @click="retry++">Retry</button></p>
  <p v-else-if="!tracks.length" class="py-4 text-sm text-muted-foreground">Only a workout summary is available for this session.</p>
  <div v-else>
    <div class="mb-3 flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
      <span>{{ points.length }} {{ splits ? 'recorded splits' : 'stroke records' }}</span>
      <label v-if="intervals.length > 1">Work interval
        <select v-model="interval" class="rounded border border-border bg-background p-1">
          <option v-for="(_, i) in intervals" :key="i" :value="i">{{ i + 1 }}</option>
        </select>
      </label>
      <span class="font-mono">{{ active ? (splits ? clock(active.start) + ' – ' : '') + clock(active.end) : 'Hover or tap to inspect' }}</span>
    </div>
    <figure v-for="track in tracks" :key="track.key" class="mb-3">
      <figcaption class="flex items-baseline gap-2 text-sm">
        <i class="size-2 rounded-full" :style="{ background: track.color }" />
        <strong>{{ track.label }}</strong>
        <span class="font-mono">{{ active && active[track.key] != null ? display(track.key, active[track.key]!) : '' }}</span>
        <span class="text-xs text-muted-foreground">{{ track.unit }}</span>
      </figcaption>
      <div class="mt-1 grid grid-cols-[3rem_minmax(0,1fr)]">
        <div class="flex flex-col justify-between pr-2 text-right font-mono text-[10px] text-muted-foreground">
          <span>{{ display(track.key, track.top) }}</span><span>{{ display(track.key, track.bottom) }}</span>
        </div>
        <svg :viewBox="`0 0 ${w} ${height}`" :height="height" width="100%" preserveAspectRatio="none" role="img"
          :aria-label="track.label + ' over work time'" class="timeline-plot" @pointermove="inspect" @pointerdown="inspect">
          <line v-for="t in ticks" :key="t" :x1="x(t)" :x2="x(t)" y1="0" :y2="height" stroke="var(--border)" stroke-dasharray="2 4" />
          <path :d="track.path" :stroke="track.color" fill="none" stroke-width="2" stroke-linejoin="round" />
          <circle v-for="(dot, i) in track.markers" :key="i" :cx="dot.x" :cy="dot.y" r="2" :fill="track.color" />
          <line v-if="active" :x1="x(active.end)" :x2="x(active.end)" y1="0" :y2="height" stroke="var(--foreground)" stroke-dasharray="3 3" />
        </svg>
      </div>
    </figure>
    <div class="ml-12">
      <div ref="plot" class="relative h-4 font-mono text-[10px] text-muted-foreground">
        <span v-for="(t, i) in ticks" :key="t" class="absolute" :style="{ left: t / duration * 100 + '%', transform: i === 0 ? '' : i === ticks.length - 1 ? 'translateX(-100%)' : 'translateX(-50%)' }">{{ clock(t) }}</span>
      </div>
      <div class="mt-1 flex flex-wrap items-center justify-between gap-2 text-xs text-muted-foreground">
        <span>{{ splits ? 'Work time · split averages' : 'Elapsed work time' }}</span>
        <label class="flex items-center gap-2">Inspect {{ splits ? 'split' : 'stroke' }}
          <input type="range" min="0" :max="points.length - 1" :value="cursor ?? 0" :aria-valuetext="clock(points[cursor ?? 0]?.end ?? 0)"
            class="w-24 accent-[var(--brand)]" @input="cursor = Number(($event.target as HTMLInputElement).value)" />
        </label>
      </div>
    </div>
  </div>
  <template v-if="state === 'ready' && data">
    <ErgLogbookDetail :key="session.id" :session="session" :data="data" />
    <ErgBestEfforts :session="session" :data="data" :sessions="sessions" @select="emit('select', $event)" />
  </template>
</template>

<style scoped>
.timeline-plot { background: linear-gradient(180deg, var(--surface-2), transparent); border-block: 1px solid var(--border); cursor: crosshair; touch-action: pan-y; }
</style>
