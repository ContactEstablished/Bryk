<script setup lang="ts">
import { computed, nextTick, onMounted, ref, watch } from 'vue'
import { RotateCcw } from 'lucide-vue-next'
import ZoneBoundaryBar from '@/components/zones/ZoneBoundaryBar.vue'
import { useZonesStore } from '@/stores/zones'
import { getHrTimeInZone } from '@/services/zones'
import {
  ZONE_NAMES,
  boundaryValue,
  formatThreshold,
  hm,
  metricLabel,
  metricUnit,
  parseBoundary,
  parseThreshold,
  thresholdLabel,
} from '@/lib/zoneFormat'
import type { HrTimeInZoneResponse, SportZoneSettingsDto, UnitSystem, ZoneMetric, ZoneSetDto } from '@/types/zones'

// One sport on the Zones page. Thresholds and boundaries are edited as a local draft (so switching
// sport tabs keeps unsaved work) and written together by Save. Boundaries are fractions of threshold.
const props = defineProps<{ sport: SportZoneSettingsDto; units: UnitSystem }>()
const store = useZonesStore()

interface Draft {
  threshold: number | null
  boundaries: number[]
}
const draft = ref<Record<string, Draft>>({})
function resetDraft() {
  draft.value = Object.fromEntries(
    props.sport.sets.map((s) => [s.metric, { threshold: s.threshold, boundaries: [...s.boundaries] }]),
  )
}
watch(() => props.sport, resetDraft, { immediate: true })

const same = (a: number[], b: number[]) => a.length === b.length && a.every((v, i) => Math.abs(v - b[i]!) < 0.0005)
const d = (m: ZoneMetric) => draft.value[m]!

const sets = computed(() => props.sport.sets)
const activeSets = computed(() => sets.value.filter((s) => d(s.metric).threshold != null))
const dirty = computed(() =>
  sets.value.some((s) => d(s.metric).threshold !== s.threshold || !same(d(s.metric).boundaries, s.boundaries)),
)
const customized = computed(() => sets.value.some((s) => !same(d(s.metric).boundaries, s.defaultBoundaries)))

// ---- thresholds
const updatedFmt = (iso: string | null) =>
  iso ? new Date(`${iso}T12:00:00`).toLocaleDateString(undefined, { month: 'short', day: 'numeric' }) : null

function sourceLine(s: ZoneSetDto): string {
  const t = d(s.metric).threshold
  if (t !== s.threshold) return t == null ? 'Removed · save to apply' : 'Changed · save to apply'
  if (t == null) return s.optional ? 'Optional · from a watch or foot pod' : 'Not set'
  const on = updatedFmt(s.thresholdUpdatedOn)
  const src = s.thresholdSource
  if (on && src) return `Updated ${on} · ${src}`
  if (src) return src
  return on ? `Updated ${on}` : 'Entered manually'
}

const thresholdTiles = computed(() =>
  sets.value.map((s) => {
    const t = d(s.metric).threshold
    const isPace = s.metric === 'Pace'
    return {
      set: s,
      label: thresholdLabel(s.metric, props.sport.sport),
      display: t == null ? '—' : formatThreshold(s.metric, props.sport.sport, t, props.units),
      unit: metricUnit(s.metric, props.sport.sport, props.units),
      value: t ?? Math.round((s.thresholdMin + s.thresholdMax) / 2),
      lo: formatThreshold(s.metric, props.sport.sport, isPace ? s.thresholdMax : s.thresholdMin, props.units),
      hi: formatThreshold(s.metric, props.sport.sport, isPace ? s.thresholdMin : s.thresholdMax, props.units),
      dir: isPace ? 'rtl' : 'ltr',
      source: sourceLine(s),
    }
  }),
)

function setThreshold(metric: ZoneMetric, v: number | null) {
  d(metric).threshold = v
}

const editingThr = ref<ZoneMetric | null>(null)
const thrText = ref('')
const thrInput = ref<HTMLInputElement[] | HTMLInputElement | null>(null)
async function editThreshold(s: ZoneSetDto) {
  editingThr.value = s.metric
  const t = d(s.metric).threshold
  thrText.value = t == null ? '' : formatThreshold(s.metric, props.sport.sport, t, props.units)
  await nextTick()
  const el = Array.isArray(thrInput.value) ? thrInput.value[0] : thrInput.value
  el?.focus()
  el?.select()
}
function commitThreshold(s: ZoneSetDto) {
  if (editingThr.value !== s.metric) return
  const text = thrText.value.trim()
  if (text === '' && s.optional) setThreshold(s.metric, null)
  else {
    const v = parseThreshold(s.metric, props.sport.sport, text, props.units)
    if (v != null) setThreshold(s.metric, Math.min(2000, v))
  }
  editingThr.value = null
}

// ---- bars + table
const fmt = (s: ZoneSetDto) => (a: number) =>
  boundaryValue(s.metric, props.sport.sport, d(s.metric).threshold ?? 0, a, props.units)
const parse = (s: ZoneSetDto) => (text: string) =>
  parseBoundary(s.metric, props.sport.sport, d(s.metric).threshold ?? 0, text, props.units)

const zoneCount = computed(() => sets.value[0]?.zoneCount ?? 5)
const pc = (a: number) => Math.round(a * 100)

function cell(s: ZoneSetDto, i: number) {
  const b = d(s.metric).boundaries
  const n = b.length + 1
  if (i >= n) return { range: '—', pct: '' }
  const val = fmt(s)
  const isPace = s.metric === 'Pace'
  if (i === 0) return { range: isPace ? `${val(b[0]!)} and slower` : `under ${val(b[0]!)}`, pct: `under ${pc(b[0]!)}%` }
  if (i === n - 1) return { range: isPace ? `faster than ${val(b[i - 1]!)}` : `${val(b[i - 1]!)} and up`, pct: `over ${pc(b[i - 1]!)}%` }
  return { range: `${val(b[i - 1]!)} – ${val(b[i]!)}`, pct: `${pc(b[i - 1]!)} – ${pc(b[i]!)}%` }
}

const rows = computed(() =>
  Array.from({ length: zoneCount.value }, (_, i) => ({
    z: `Z${i + 1}`,
    name: ZONE_NAMES[i] ?? '',
    color: `var(--z${i + 1})`,
    cells: activeSets.value.map((s) => cell(s, i)),
  })),
)
const hrNote = computed(() => activeSets.value.some((s) => s.zoneCount < zoneCount.value))

// ---- save / reset
const saving = ref(false)
const saved = ref(false)
const saveError = ref<string | null>(null)

function resetToComputed() {
  for (const s of sets.value) d(s.metric).boundaries = [...s.defaultBoundaries]
}

async function save() {
  if (!dirty.value || saving.value) return
  saving.value = true
  saveError.value = null
  try {
    await store.saveSettings(props.sport.sport, {
      sets: sets.value.map((s) => ({
        metric: s.metric,
        threshold: d(s.metric).threshold,
        boundaries: same(d(s.metric).boundaries, s.defaultBoundaries) ? null : d(s.metric).boundaries,
      })),
    })
    saved.value = true
    setTimeout(() => (saved.value = false), 1500)
    void loadTiz()
  } catch (e) {
    saveError.value = (e as Error).message || 'Couldn’t save your zones.'
  } finally {
    saving.value = false
  }
}

// ---- time in zone (HR, last 90 days)
const tiz = ref<HrTimeInZoneResponse | null>(null)
async function loadTiz() {
  try {
    tiz.value = await getHrTimeInZone(props.sport.sport, 90)
  } catch {
    tiz.value = null
  }
}
onMounted(loadTiz)

const donut = computed(() => {
  const t = tiz.value
  if (!t || t.totalSeconds <= 0) return null
  let acc = 0
  const stops: string[] = []
  const legend = t.zones.map((z) => {
    const a0 = (acc / t.totalSeconds) * 100
    acc += z.seconds
    const color = `var(--z${z.zone})`
    stops.push(`${color} ${a0}% ${(acc / t.totalSeconds) * 100}%`)
    return {
      zone: z.zone,
      seconds: z.seconds,
      color,
      name: `Z${z.zone} ${ZONE_NAMES[z.zone - 1]}`,
      time: hm(z.seconds),
      pct: `${Math.round((z.seconds / t.totalSeconds) * 100)}%`,
    }
  })
  const easy = Math.round((((t.zones[0]?.seconds ?? 0) + (t.zones[1]?.seconds ?? 0)) / t.totalSeconds) * 100)
  return {
    conic: `conic-gradient(${stops.join(', ')})`,
    legend: legend.filter((l) => l.seconds > 0),
    total: hm(t.totalSeconds),
    easy,
  }
})
</script>

<template>
  <div class="flex flex-col gap-4" :data-testid="`zone-panel-${sport.sport}`">
    <div class="flex flex-wrap items-stretch gap-4">
      <!-- Thresholds -->
      <section class="card-surface flex min-w-0 flex-[1.6_1_380px] flex-col gap-3.5 p-5">
        <div>
          <h2 class="text-base font-semibold">Thresholds</h2>
          <p class="text-[13px] text-muted-foreground">What you enter. Every zone below is a percentage of these.</p>
        </div>
        <div class="grid gap-2.5 [grid-template-columns:repeat(auto-fit,minmax(190px,1fr))]">
          <div
            v-for="t in thresholdTiles"
            :key="t.set.metric"
            class="flex min-w-0 flex-col gap-2 rounded-[10px] bg-[var(--surface-2)] p-3.5"
            :data-testid="`threshold-${t.set.metric}`"
          >
            <div class="text-xs text-muted-foreground">{{ t.label }}</div>
            <div class="flex items-baseline gap-1.5">
              <input
                v-if="editingThr === t.set.metric"
                ref="thrInput"
                v-model="thrText"
                class="w-24 rounded-md border border-[var(--line-strong)] bg-[var(--surface)] px-1.5 py-0.5 text-[26px] font-semibold leading-none tabular-nums outline-none focus:border-[var(--brand-text)]"
                :aria-label="`${t.label} value`"
                :placeholder="t.set.metric === 'Pace' ? 'm:ss' : ''"
                @keydown.enter.prevent="commitThreshold(t.set)"
                @keydown.esc.prevent="editingThr = null"
                @blur="commitThreshold(t.set)"
              />
              <button
                v-else
                type="button"
                class="-mx-1 rounded-md px-1 text-[30px] font-semibold leading-none tracking-[-0.02em] tabular-nums hover:bg-[var(--surface-3)]"
                title="Type a value"
                @click="editThreshold(t.set)"
              >
                {{ t.display }}
              </button>
              <span class="text-[13px] text-muted-foreground">{{ t.unit }}</span>
            </div>
            <input
              type="range"
              :min="t.set.thresholdMin"
              :max="t.set.thresholdMax"
              step="1"
              :value="t.value"
              :aria-label="t.label"
              class="mt-1 w-full cursor-pointer accent-[var(--brand-text)]"
              :class="{ 'opacity-50': draft[t.set.metric]?.threshold == null }"
              :style="{ direction: t.dir as 'rtl' | 'ltr' }"
              @input="setThreshold(t.set.metric, Number(($event.target as HTMLInputElement).value))"
            />
            <div class="flex justify-between font-mono text-[11px] text-muted-foreground">
              <span>{{ t.lo }}</span><span>{{ t.hi }}</span>
            </div>
            <div class="text-xs text-muted-foreground">{{ t.source }}</div>
          </div>
        </div>
      </section>

      <!-- Time in zone -->
      <section class="card-surface flex min-w-0 flex-[1_1_290px] flex-col gap-3.5 p-5" data-testid="time-in-zone">
        <div>
          <h2 class="text-base font-semibold">Time in zone</h2>
          <p class="text-[13px] text-muted-foreground">{{ sport.sport }} · last 90 days · by heart rate</p>
        </div>
        <template v-if="donut">
          <div class="flex flex-wrap items-center gap-[18px]">
            <div class="relative size-[124px] flex-none rounded-full" :style="{ background: donut.conic }">
              <div class="absolute inset-[17px] flex flex-col items-center justify-center rounded-full bg-[var(--surface)]">
                <div class="font-mono text-sm font-medium">{{ donut.total }}</div>
                <div class="text-[11px] text-muted-foreground">total</div>
              </div>
            </div>
            <div class="flex min-w-0 flex-[1_1_130px] flex-col gap-[7px]">
              <div v-for="l in donut.legend" :key="l.zone" class="flex items-center gap-2 text-[13px]">
                <span class="size-[9px] flex-none rounded-[3px]" :style="{ background: l.color }" />
                <span class="min-w-0 flex-1 truncate">{{ l.name }}</span>
                <span class="font-mono text-xs text-muted-foreground">{{ l.time }}</span>
                <span class="w-[34px] text-right font-mono text-xs">{{ l.pct }}</span>
              </div>
            </div>
          </div>
          <p class="border-t border-border pt-3 text-[13px] text-[var(--text-2)] [text-wrap:pretty]">
            Polarized plans aim for about 80% easy (Z1–2). {{ sport.sport }} is at {{ donut.easy }}%.
          </p>
        </template>
        <p v-else-if="tiz" class="text-sm text-muted-foreground">No {{ sport.sport.toLowerCase() }} sessions with heart rate in the last 90 days.</p>
        <p v-else class="text-sm text-muted-foreground">Loading…</p>
      </section>
    </div>

    <!-- Zones -->
    <section class="card-surface flex flex-col gap-[18px] p-5">
      <div class="flex flex-wrap items-start justify-between gap-3.5">
        <div class="min-w-0 flex-[1_1_300px]">
          <div class="flex items-center gap-2.5">
            <h2 class="text-base font-semibold">{{ sport.sport }} zones</h2>
            <span
              v-if="customized"
              class="rounded-[5px] border border-[var(--line-strong)] px-[7px] py-0.5 text-[11px] font-semibold text-[var(--text-2)]"
              data-testid="customized-badge"
            >Customized</span>
          </div>
          <p class="max-w-[66ch] text-[13px] text-muted-foreground [text-wrap:pretty]">
            Drag a boundary to override it, or click its value to type one. Bounds are stored as a percentage of
            threshold, so they follow when a threshold changes.
          </p>
        </div>
        <div class="flex gap-2">
          <button
            type="button"
            class="inline-flex items-center gap-1.5 rounded-lg border border-[var(--line-strong)] bg-[var(--surface-2)] px-3 py-2 text-[13px] font-semibold transition-opacity disabled:cursor-default disabled:opacity-45"
            :disabled="!customized"
            @click="resetToComputed"
          >
            <RotateCcw :size="14" />Reset to computed
          </button>
          <button
            type="button"
            class="rounded-lg bg-[var(--brand)] px-3.5 py-2 text-[13px] font-semibold text-[var(--brand-ink)] transition-opacity disabled:cursor-default disabled:opacity-45"
            :disabled="(!dirty && !saved) || saving"
            data-testid="save-zones"
            @click="save"
          >
            {{ saved ? 'Saved' : saving ? 'Saving…' : 'Save changes' }}
          </button>
        </div>
      </div>
      <p v-if="saveError" class="-mt-2 text-sm text-destructive">{{ saveError }}</p>

      <ZoneBoundaryBar
        v-for="s in activeSets"
        :key="s.metric"
        v-model:boundaries="draft[s.metric]!.boundaries"
        :label="metricLabel(s.metric)"
        :sub="`${s.zoneCount} zones · ${metricUnit(s.metric, sport.sport, units)}${same(draft[s.metric]!.boundaries, s.defaultBoundaries) ? '' : ' · customized'}`"
        :axis-min="s.axisMin"
        :axis-max="s.axisMax"
        :format="fmt(s)"
        :parse="parse(s)"
      />

      <div class="overflow-x-auto">
        <div class="min-w-[520px]">
          <div class="flex gap-3 py-2 text-xs text-muted-foreground">
            <div class="flex-[0_0_150px]">Zone</div>
            <div v-for="s in activeSets" :key="s.metric" class="min-w-0 flex-1">
              {{ metricLabel(s.metric) }} · {{ metricUnit(s.metric, sport.sport, units) }}
            </div>
          </div>
          <div
            v-for="r in rows"
            :key="r.z"
            class="flex items-center gap-3 border-t border-border py-[9px]"
            data-testid="zone-row"
          >
            <div class="flex min-w-0 flex-[0_0_150px] items-center gap-[9px]">
              <span class="size-2.5 flex-none rounded-[3px]" :style="{ background: r.color }" />
              <span class="font-mono text-[13px] font-medium">{{ r.z }}</span>
              <span class="text-[13px] text-[var(--text-2)]">{{ r.name }}</span>
            </div>
            <div v-for="(c, ci) in r.cells" :key="ci" class="min-w-0 flex-1">
              <div class="font-mono text-[13px]">{{ c.range }}</div>
              <div class="text-[11px] text-muted-foreground">{{ c.pct }}</div>
            </div>
          </div>
          <p v-if="hrNote" class="border-t border-border pt-2.5 text-xs text-muted-foreground">
            Heart rate stops at Z5: it responds too slowly to mark efforts as short as Z6 and Z7.
          </p>
        </div>
      </div>
    </section>
  </div>
</template>
