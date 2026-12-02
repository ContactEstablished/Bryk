<script setup lang="ts">
import { computed, ref } from 'vue'
import { useElementSize } from '@vueuse/core'
import type { WorkoutStreamSamples } from '@/types/streams'
import { clock, speedLabel } from '@/lib/workout/format'

// One chart for the whole session: elevation as a soft area, heart rate, power, speed and cadence as
// lines on their own scales. The legend doubles as the read-out: it shows the values under the cursor
// (or the session averages), and clicking a chip hides that line. The cursor index is shared with the map.
const props = defineProps<{ samples: WorkoutStreamSamples; sport: string }>()
const hover = defineModel<number | null>('hover', { default: null })

const box = ref<HTMLDivElement | null>(null)
const { width } = useElementSize(box)
const H = 280
const pad = { l: 40, r: 46, t: 14, b: 26 }
const W = computed(() => Math.max(320, Math.round(width.value || 720)))
const plotW = computed(() => W.value - pad.l - pad.r)
const plotH = H - pad.t - pad.b

type Key = 'hr' | 'power' | 'speed' | 'cadence'
interface Series {
  key: Key
  label: string
  color: string
  data: number[]
  lo: number
  hi: number
  format: (v: number) => { value: string; unit: string }
}

function smooth(x: number[], w: number): number[] {
  const half = Math.floor(w / 2)
  return x.map((_, i) => {
    let sum = 0
    let c = 0
    for (let j = Math.max(0, i - half); j <= Math.min(x.length - 1, i + half); j++) {
      sum += x[j]
      c++
    }
    return sum / c
  })
}

function range(x: number[], minSpan: number, floor?: number): [number, number] {
  const vals = x.filter((v) => v > 0)
  if (!vals.length) return [0, 1]
  let lo = Math.min(...vals)
  let hi = Math.max(...vals)
  if (hi - lo < minSpan) {
    const mid = (hi + lo) / 2
    lo = mid - minSpan / 2
    hi = mid + minSpan / 2
  }
  const p = (hi - lo) * 0.08
  return [floor != null ? Math.max(floor, lo - p) : lo - p, hi + p]
}

const series = computed<Series[]>(() => {
  const s = props.samples
  const out: Series[] = []
  if (s.heartRate?.length) {
    const [lo, hi] = range(s.heartRate, 30)
    out.push({
      key: 'hr',
      label: 'Heart rate',
      color: 'var(--bad-c)',
      data: s.heartRate,
      lo,
      hi,
      format: (v) => ({ value: String(Math.round(v)), unit: 'bpm' }),
    })
  }
  if (s.power?.length) {
    const d = smooth(s.power, props.sport === 'Bike' ? 5 : 3)
    out.push({
      key: 'power',
      label: 'Power',
      color: 'var(--brand-text)',
      data: d,
      lo: 0,
      hi: Math.max(...d) * 1.08,
      format: (v) => ({ value: String(Math.round(v)), unit: 'W' }),
    })
  }
  if (s.speed?.length) {
    const raw = smooth(s.speed, props.sport === 'Bike' ? 7 : 3)
    // Stops (wall rests, lights) read as gaps, not as dives to the axis.
    const sorted = raw.filter((v) => v > 0.05).sort((a, b) => a - b)
    const median = sorted[Math.floor(sorted.length / 2)] ?? 0
    const cut = median * (props.sport === 'Swim' ? 0.85 : 0.6)
    const d = raw.map((v) => (v < cut ? 0 : v))
    const [lo, hi] = range(d, props.sport === 'Swim' ? 0.3 : 1, 0)
    out.push({
      key: 'speed',
      label: props.sport === 'Bike' ? 'Speed' : 'Pace',
      color: 'var(--swim)',
      data: d,
      lo,
      hi,
      format: (v) => speedLabel(props.sport, v),
    })
  }
  if (s.cadence?.length && s.cadence.some((c) => c > 0)) {
    const [lo, hi] = range(s.cadence, 20, 0)
    out.push({
      key: 'cadence',
      label: 'Cadence',
      color: 'var(--strength)',
      data: s.cadence,
      lo,
      hi,
      format: (v) => ({ value: String(Math.round(v)), unit: ['Run', 'Walking', 'Swim', 'Rowing'].includes(props.sport) ? 'spm' : 'rpm' }),
    })
  }
  return out
})

const hidden = ref(new Set<Key>(['cadence']))
function toggle(k: Key) {
  const next = new Set(hidden.value)
  if (next.has(k)) next.delete(k)
  else next.add(k)
  hidden.value = next
}

const n = computed(() => props.samples.time.length)
const x = (i: number) => pad.l + (n.value <= 1 ? 0 : (i / (n.value - 1)) * plotW.value)
const y = (v: number, lo: number, hi: number) => pad.t + plotH - ((v - lo) / Math.max(1e-6, hi - lo)) * plotH
const clampY = (s: Series, v: number) => y(Math.max(s.lo, Math.min(s.hi, v)), s.lo, s.hi)
const isGap = (s: Series, v: number) => (s.key === 'speed' || s.key === 'cadence') && v <= 0.05

function linePath(s: Series): string {
  let d = ''
  let pen = false
  for (let i = 0; i < s.data.length; i++) {
    const v = s.data[i]
    // Gaps (stopped, zero cadence) break the line rather than diving to the floor.
    if (isGap(s, v)) {
      pen = false
      continue
    }
    d += `${pen ? 'L' : 'M'}${x(i).toFixed(1)},${clampY(s, v).toFixed(1)}`
    pen = true
  }
  return d
}

const elevation = computed(() => {
  const a = props.samples.altitude
  if (!a?.length) return null
  const lo = Math.min(...a)
  const top = Math.max(...a)
  const hi = Math.max(lo + 40, top)
  // Terrain fills the lower ~55% of the plot so it reads as ground, not as another line.
  const yE = (v: number) => pad.t + plotH - ((v - lo) / (hi - lo)) * plotH * 0.55
  let d = `M${x(0)},${pad.t + plotH}`
  a.forEach((v, i) => (d += `L${x(i).toFixed(1)},${yE(v).toFixed(1)}`))
  d += `L${x(a.length - 1)},${pad.t + plotH}Z`
  return d
})

const visible = computed(() => series.value.filter((s) => !hidden.value.has(s.key)))
const left = computed(() => visible.value.find((s) => s.key === 'hr') ?? null)
const right = computed(
  () => visible.value.find((s) => s.key === 'power') ?? visible.value.find((s) => s.key === 'speed') ?? null,
)

function ticks(lo: number, hi: number, count = 4): number[] {
  const step = (hi - lo) / count
  return Array.from({ length: count + 1 }, (_, i) => lo + step * i)
}

const timeTicks = computed(() => {
  const total = props.samples.time[n.value - 1] ?? 0
  const steps = [300, 600, 900, 1200, 1800, 3600]
  const step = steps.find((s) => total / s <= 7) ?? 3600
  const out: { x: number; label: string }[] = []
  for (let t = step; t < total - step * 0.4; t += step) {
    out.push({ x: pad.l + (t / total) * plotW.value, label: clock(t) })
  }
  return out
})

function onMove(e: PointerEvent) {
  const rect = (e.currentTarget as SVGElement).getBoundingClientRect()
  const px = ((e.clientX - rect.left) / rect.width) * W.value
  const i = Math.round(((px - pad.l) / plotW.value) * (n.value - 1))
  hover.value = i < 0 || i >= n.value ? null : i
}

function mean(xs: number[], skipZero: boolean): number {
  const v = skipZero ? xs.filter((a) => a > 0.05) : xs
  return v.reduce((a, b) => a + b, 0) / Math.max(1, v.length)
}

const readout = computed(() =>
  series.value.map((s) => {
    const i = hover.value
    const v = i == null ? mean(s.data, s.key !== 'hr') : s.data[i]
    return { key: s.key, label: s.label, color: s.color, shown: s.format(v) }
  }),
)

const cursor = computed(() => {
  const i = hover.value
  if (i == null) return null
  return {
    x: x(i),
    time: clock(props.samples.time[i]),
    km: (props.samples.distance[i] / 1000).toFixed(2),
    ele: props.samples.altitude?.[i] ?? null,
    dots: visible.value
      .filter((s) => !isGap(s, s.data[i]))
      .map((s) => ({ key: s.key, color: s.color, y: clampY(s, s.data[i]) })),
  }
})
</script>

<template>
  <div class="space-y-3">
    <!-- Legend / read-out -->
    <div class="flex flex-wrap items-center gap-2">
      <button
        v-for="s in readout"
        :key="s.key"
        type="button"
        class="flex items-baseline gap-2 rounded-lg border px-3 py-1.5 text-left transition-colors"
        :class="hidden.has(s.key) ? 'border-dashed border-border opacity-50' : 'border-border bg-[var(--surface-2)]'"
        :aria-pressed="!hidden.has(s.key)"
        :data-testid="`effort-series-${s.key}`"
        @click="toggle(s.key)"
      >
        <span class="size-2 shrink-0 self-center rounded-full" :style="{ background: s.color }" />
        <span class="text-xs text-muted-foreground">{{ s.label }}</span>
        <span class="font-mono text-sm font-semibold tabular-nums">{{ s.shown.value }}</span>
        <span class="text-[11px] text-muted-foreground">{{ s.shown.unit }}</span>
      </button>
      <span class="ml-auto font-mono text-xs text-muted-foreground tabular-nums">
        <template v-if="cursor">
          {{ cursor.time }} · {{ cursor.km }} km<template v-if="cursor.ele != null">
            · {{ Math.round(cursor.ele) }} m</template
          >
        </template>
        <template v-else>averages · hover to scrub</template>
      </span>
    </div>

    <div ref="box" class="relative w-full">
      <svg
        :viewBox="`0 0 ${W} ${H}`"
        :height="H"
        width="100%"
        class="block touch-none select-none"
        data-testid="effort-chart"
        @pointermove="onMove"
        @pointerleave="hover = null"
      >
        <!-- grid -->
        <line
          v-for="(t, i) in ticks(0, 1)"
          :key="`g${i}`"
          :x1="pad.l"
          :x2="W - pad.r"
          :y1="pad.t + plotH * (1 - t)"
          :y2="pad.t + plotH * (1 - t)"
          stroke="var(--chart-grid)"
          :stroke-dasharray="i === 0 ? '' : '2 4'"
        />

        <!-- terrain -->
        <path
          v-if="elevation"
          :d="elevation"
          fill="var(--text-4)"
          fill-opacity="0.2"
          stroke="var(--text-4)"
          stroke-opacity="0.5"
          stroke-width="1"
        />

        <!-- series -->
        <path
          v-for="s in visible"
          :key="s.key"
          :d="linePath(s)"
          fill="none"
          :stroke="s.color"
          :stroke-width="s.key === 'hr' ? 1.8 : 1.4"
          stroke-linejoin="round"
          stroke-linecap="round"
          :opacity="s.key === 'cadence' ? 0.7 : 0.95"
        />

        <!-- axes -->
        <template v-if="left">
          <text
            v-for="(t, i) in ticks(left.lo, left.hi)"
            :key="`l${i}`"
            :x="pad.l - 8"
            :y="y(t, left.lo, left.hi) + 3.5"
            text-anchor="end"
            font-size="10"
            font-family="var(--font-mono, monospace)"
            :fill="left.color"
            opacity="0.85"
          >
            {{ Math.round(t) }}
          </text>
        </template>
        <template v-if="right">
          <text
            v-for="(t, i) in ticks(right.lo, right.hi)"
            :key="`r${i}`"
            :x="W - pad.r + 8"
            :y="y(t, right.lo, right.hi) + 3.5"
            font-size="10"
            font-family="var(--font-mono, monospace)"
            :fill="right.color"
            opacity="0.85"
          >
            {{ right.format(t).value }}
          </text>
        </template>
        <text
          v-for="(t, i) in timeTicks"
          :key="`t${i}`"
          :x="t.x"
          :y="H - 8"
          text-anchor="middle"
          font-size="10"
          font-family="var(--font-mono, monospace)"
          fill="var(--text-3)"
        >
          {{ t.label }}
        </text>

        <!-- cursor -->
        <g v-if="cursor" pointer-events="none">
          <line
            :x1="cursor.x"
            :x2="cursor.x"
            :y1="pad.t"
            :y2="pad.t + plotH"
            stroke="var(--text-2)"
            stroke-width="1"
            stroke-dasharray="3 3"
          />
          <circle
            v-for="d in cursor.dots"
            :key="d.key"
            :cx="cursor.x"
            :cy="d.y"
            r="3.5"
            :fill="d.color"
            stroke="var(--surface)"
            stroke-width="1.5"
          />
        </g>
      </svg>
    </div>
  </div>
</template>
