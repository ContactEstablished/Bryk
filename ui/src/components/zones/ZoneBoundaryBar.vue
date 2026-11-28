<script setup lang="ts">
import { computed, nextTick, ref } from 'vue'

// One metric's zones as a coloured bar with a drag handle on every boundary. Values are fractions of
// threshold on a fixed axis; the parent formats them (pace, watts, bpm) and parses typed edits.
const props = defineProps<{
  label: string
  sub: string
  boundaries: number[]
  axisMin: number
  axisMax: number
  format: (fraction: number) => string
  parse: (text: string) => number | null
}>()
const emit = defineEmits<{ 'update:boundaries': [value: number[]] }>()

const GAP = 0.01 // keep neighbouring boundaries at least 1% of threshold apart
const track = ref<HTMLElement | null>(null)
const dragging = ref<number | null>(null)
const editing = ref<number | null>(null)
const editText = ref('')
const editInput = ref<HTMLInputElement[] | HTMLInputElement | null>(null)

const pos = (a: number) => ((a - props.axisMin) / (props.axisMax - props.axisMin)) * 100
const n = computed(() => props.boundaries.length + 1)
const segments = computed(() => {
  const edges = [props.axisMin, ...props.boundaries, props.axisMax]
  return edges.slice(0, -1).map((e0, i) => ({
    name: `Z${i + 1}`,
    left: pos(e0),
    width: pos(edges[i + 1]!) - pos(e0),
    color: `var(--z${i + 1})`,
    radius: i === 0 ? '7px 0 0 7px' : i === n.value - 1 ? '0 7px 7px 0' : '0',
  }))
})

function clampAt(i: number, a: number): number {
  const b = props.boundaries
  const lo = (i > 0 ? b[i - 1]! : props.axisMin) + GAP
  const hi = (i < b.length - 1 ? b[i + 1]! : props.axisMax) - GAP
  return Math.round(Math.min(hi, Math.max(lo, a)) * 1000) / 1000
}

function setAt(i: number, a: number) {
  const next = props.boundaries.slice()
  next[i] = clampAt(i, a)
  emit('update:boundaries', next)
}

function onDown(e: PointerEvent, i: number) {
  if (!track.value) return
  e.preventDefault()
  const rect = track.value.getBoundingClientRect()
  dragging.value = i
  const move = (ev: PointerEvent) => {
    const t = Math.min(1, Math.max(0, (ev.clientX - rect.left) / rect.width))
    setAt(i, props.axisMin + t * (props.axisMax - props.axisMin))
  }
  const up = () => {
    dragging.value = null
    window.removeEventListener('pointermove', move)
    window.removeEventListener('pointerup', up)
  }
  window.addEventListener('pointermove', move)
  window.addEventListener('pointerup', up)
}

// Arrow keys nudge a focused handle by 0.5% (Shift: 2%).
function onKey(e: KeyboardEvent, i: number) {
  const step = e.shiftKey ? 0.02 : 0.005
  if (e.key === 'ArrowRight' || e.key === 'ArrowUp') setAt(i, props.boundaries[i]! + step)
  else if (e.key === 'ArrowLeft' || e.key === 'ArrowDown') setAt(i, props.boundaries[i]! - step)
  else if (e.key === 'Enter') startEdit(i)
  else return
  e.preventDefault()
}

async function startEdit(i: number) {
  editing.value = i
  editText.value = props.format(props.boundaries[i]!)
  await nextTick()
  const el = Array.isArray(editInput.value) ? editInput.value[0] : editInput.value
  el?.focus()
  el?.select()
}

function commitEdit() {
  const i = editing.value
  if (i == null) return
  const a = props.parse(editText.value)
  if (a != null) setAt(i, a)
  editing.value = null
}
</script>

<template>
  <div>
    <div class="mb-1.5 flex items-baseline gap-2.5">
      <span class="text-sm font-semibold">{{ label }}</span>
      <span class="text-xs text-muted-foreground">{{ sub }}</span>
    </div>
    <div ref="track" class="relative mx-2.5 h-16 select-none">
      <div
        v-for="s in segments"
        :key="s.name"
        class="absolute top-0 h-[34px]"
        :style="{ left: `${s.left}%`, width: `${s.width}%` }"
      >
        <div class="overflow-hidden whitespace-nowrap text-center text-[11px] font-semibold text-muted-foreground">{{ s.name }}</div>
        <div class="absolute inset-x-0 top-5 h-3.5" :style="{ background: s.color, borderRadius: s.radius }" />
      </div>

      <div
        v-for="(b, i) in boundaries"
        :key="i"
        class="absolute top-[13px] w-0"
        :style="{ left: `${pos(b)}%` }"
      >
        <div
          role="slider"
          tabindex="0"
          :aria-label="`${label} Z${i + 1} / Z${i + 2} boundary`"
          :aria-valuetext="format(b)"
          :aria-valuenow="Math.round(b * 1000) / 10"
          class="absolute -left-[9px] top-0 flex h-7 w-[18px] cursor-ew-resize touch-none justify-center rounded focus-visible:outline-2 focus-visible:outline-[var(--brand-text)]"
          :data-testid="`handle-${i}`"
          @pointerdown="onDown($event, i)"
          @keydown="onKey($event, i)"
        >
          <div
            class="h-full w-1 rounded-sm bg-[var(--text)] shadow-[0_0_0_2px_var(--surface)] transition-transform"
            :class="dragging === i ? 'scale-x-150' : ''"
          />
        </div>
        <input
          v-if="editing === i"
          ref="editInput"
          v-model="editText"
          class="absolute left-0 top-[31px] w-16 -translate-x-1/2 rounded border border-[var(--line-strong)] bg-[var(--surface-2)] px-1 py-0.5 text-center font-mono text-[11px] outline-none focus:border-[var(--brand-text)]"
          :aria-label="`${label} boundary value`"
          @keydown.enter.prevent="commitEdit"
          @keydown.esc.prevent="editing = null"
          @blur="commitEdit"
        />
        <button
          v-else
          type="button"
          class="absolute left-0 top-[33px] -translate-x-1/2 whitespace-nowrap rounded px-1 font-mono text-[11px] text-[var(--text-2)] hover:bg-[var(--surface-2)] hover:text-foreground"
          :title="`Type a value`"
          :data-testid="`handle-value-${i}`"
          @click="startEdit(i)"
        >
          {{ format(b) }}
        </button>
      </div>
    </div>
  </div>
</template>
