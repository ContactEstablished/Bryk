<script setup lang="ts">
import { computed, ref, useId } from 'vue'
import type { WorkoutPeakCurve } from '@/types/streams'
import { shortDuration } from '@/lib/workout/format'

// Best average over each duration on a log time axis, drawn as a filled curve with marked points.
const props = defineProps<{ curve: WorkoutPeakCurve; title: string; color: string }>()

const gid = useId()
const W = 360
const H = 170
const pad = { l: 34, r: 12, t: 14, b: 22 }
const plotW = W - pad.l - pad.r
const plotH = H - pad.t - pad.b
const unit = computed(() => (props.curve.metric === 'Power' ? 'W' : 'bpm'))

const geo = computed(() => {
  const pts = props.curve.points.filter((p) => p.value > 0)
  if (pts.length < 2) return null
  const lx0 = Math.log(pts[0].seconds)
  const lx1 = Math.log(pts[pts.length - 1].seconds)
  const vals = pts.map((p) => p.value)
  const hi = Math.max(...vals)
  const lo = props.curve.metric === 'Power' ? 0 : Math.max(0, Math.min(...vals) - 15)
  const top = hi + (hi - lo) * 0.12
  const px = (s: number) => pad.l + ((Math.log(s) - lx0) / Math.max(1e-6, lx1 - lx0)) * plotW
  const py = (v: number) => pad.t + plotH - ((v - lo) / (top - lo)) * plotH
  const xy = pts.map((p) => ({ ...p, x: px(p.seconds), y: py(p.value) }))
  // Monotone-ish smooth path via cardinal-style control points.
  let d = `M${xy[0].x},${xy[0].y}`
  for (let i = 1; i < xy.length; i++) {
    const a = xy[i - 1]
    const b = xy[i]
    const cx = (a.x + b.x) / 2
    d += `C${cx},${a.y} ${cx},${b.y} ${b.x},${b.y}`
  }
  const area = `${d}L${xy[xy.length - 1].x},${pad.t + plotH}L${xy[0].x},${pad.t + plotH}Z`
  const yTicks = [lo, (lo + top) / 2, top].map((v) => ({ y: py(v), label: Math.round(v) }))
  return { xy, d, area, yTicks }
})

const active = ref<number | null>(null)
const highlight = computed(() => {
  const g = geo.value
  if (!g) return null
  return g.xy[active.value ?? g.xy.findIndex((p) => p.seconds === 300)] ?? g.xy[Math.floor(g.xy.length / 2)]
})
</script>

<template>
  <div class="space-y-2" :data-testid="`peaks-${curve.metric.toLowerCase()}`">
    <div class="flex items-baseline justify-between">
      <h3 class="eyebrow">{{ title }}</h3>
      <span v-if="highlight" class="font-mono text-xs text-muted-foreground tabular-nums">
        best {{ shortDuration(highlight.seconds) }}
        <span class="text-sm font-semibold text-foreground">{{ highlight.value }}</span> {{ unit }}
      </span>
    </div>
    <svg v-if="geo" :viewBox="`0 0 ${W} ${H}`" width="100%" class="block" @pointerleave="active = null">
      <defs>
        <linearGradient :id="gid" x1="0" x2="0" y1="0" y2="1">
          <stop offset="0%" :stop-color="color" stop-opacity="0.32" />
          <stop offset="100%" :stop-color="color" stop-opacity="0" />
        </linearGradient>
      </defs>
      <line
        v-for="(t, i) in geo.yTicks"
        :key="`y${i}`"
        :x1="pad.l"
        :x2="W - pad.r"
        :y1="t.y"
        :y2="t.y"
        stroke="var(--chart-grid)"
        :stroke-dasharray="i === 0 ? '' : '2 4'"
      />
      <text
        v-for="(t, i) in geo.yTicks"
        :key="`yl${i}`"
        :x="pad.l - 6"
        :y="t.y + 3.5"
        text-anchor="end"
        font-size="9.5"
        font-family="var(--font-mono, monospace)"
        fill="var(--text-3)"
      >
        {{ t.label }}
      </text>
      <path :d="geo.area" :fill="`url(#${gid})`" />
      <path :d="geo.d" fill="none" :stroke="color" stroke-width="2" />
      <g v-for="(p, i) in geo.xy" :key="p.seconds" @pointerenter="active = i">
        <rect :x="p.x - 12" :y="pad.t" width="24" :height="plotH" fill="transparent" />
        <circle
          :cx="p.x"
          :cy="p.y"
          :r="highlight?.seconds === p.seconds ? 4.5 : 2.5"
          :fill="highlight?.seconds === p.seconds ? color : 'var(--surface)'"
          :stroke="color"
          stroke-width="1.5"
        />
        <text
          :x="p.x"
          :y="H - 6"
          text-anchor="middle"
          font-size="9.5"
          font-family="var(--font-mono, monospace)"
          :fill="highlight?.seconds === p.seconds ? 'var(--text)' : 'var(--text-3)'"
        >
          {{ shortDuration(p.seconds) }}
        </text>
      </g>
    </svg>
  </div>
</template>
