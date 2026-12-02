<script setup lang="ts">
import { computed } from 'vue'
import { parseDate } from '@/lib/coachPreview'

const props = defineProps<{
  source: string; label: string; unit: string; color: string
  points: { date: string; value: number | null }[]
  selected: string; ceiling?: number
}>()
const emit = defineEmits<{ select: [date: string] }>()
const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 })
const calendar = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' })
const max = computed(() => props.ceiling ?? Math.max(1, Math.ceil(Math.max(...props.points.map(p => p.value ?? 0)))))
const current = computed(() => props.points.find(p => p.date === props.selected)?.value)
const hasValues = computed(() => props.points.some(p => p.value !== null))
function step(event: KeyboardEvent, index: number) {
  const offset = event.key === 'ArrowLeft' ? -1 : event.key === 'ArrowRight' ? 1 : 0
  if (!offset) return
  event.preventDefault()
  const button = event.currentTarget as HTMLButtonElement
  const next = button.parentElement?.children[index + offset] as HTMLButtonElement | undefined
  next?.focus()
}
</script>

<template>
  <figure class="card-surface min-w-0 p-4 sm:p-5" :style="{ '--plot-color': color }">
    <figcaption>
      <span class="eyebrow flex items-center gap-2"><i class="size-2 rounded-full bg-[var(--plot-color)]" />{{ source }}</span>
      <div class="mt-2 flex flex-wrap items-baseline justify-between gap-1">
        <h3 class="font-semibold">{{ label }}</h3>
        <span class="font-mono text-sm">{{ current == null ? '—' : number.format(current) }} <small class="text-muted-foreground">{{ unit }}</small></span>
      </div>
    </figcaption>
    <div class="mt-4 grid grid-cols-[2rem_1fr] gap-x-2">
      <div class="flex flex-col justify-between text-right font-mono text-[10px] text-muted-foreground" aria-hidden="true"><span>{{ number.format(max) }}</span><span>0</span></div>
      <div class="plot relative h-28" :aria-label="source + ' ' + label">
        <p v-if="!hasValues" class="pointer-events-none absolute inset-0 z-10 grid place-items-center text-xs text-muted-foreground">No readings in this period</p>
        <div class="absolute inset-0 flex">
          <button v-for="(p, i) in points" :key="p.date" type="button"
            class="plot-day" :class="{ selected: p.date === selected }"
            :tabindex="p.date === selected ? 0 : -1"
            :aria-pressed="p.date === selected" :aria-label="`${p.date}, ${label}, ${p.value == null ? 'no reading' : number.format(p.value) + ' ' + unit}`"
            @focus="emit('select', p.date)" @click="emit('select', p.date)" @pointerenter="event => event.pointerType === 'mouse' && emit('select', p.date)" @keydown="step($event, i)">
            <i v-if="p.value !== null" :style="{ height: Math.max(1.5, 100 * p.value / max) + '%' }" />
          </button>
        </div>
      </div>
      <div class="col-start-2 mt-1.5 flex justify-between font-mono text-[10px] text-muted-foreground">
        <time>{{ calendar.format(parseDate(points[0].date)) }}</time>
        <time>{{ calendar.format(parseDate(points[points.length - 1].date)) }}</time>
      </div>
    </div>
  </figure>
</template>

<style scoped>
.plot { border-block: 1px solid var(--border); background: linear-gradient(to bottom, transparent 49.5%, var(--border) 50%, transparent 50.5%); }
.plot-day { position: relative; display: flex; align-items: end; justify-content: center; min-width: 0; flex: 1; outline-offset: 1px; }
.plot-day i { display: block; width: 75%; max-width: 26px; border-radius: 3px 3px 0 0; background: var(--plot-color); }
.plot-day.selected { background: color-mix(in srgb, var(--plot-color) 13%, transparent); box-shadow: inset 0 -2px var(--plot-color); }
</style>
