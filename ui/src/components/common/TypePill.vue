<script setup lang="ts">
import { computed } from 'vue'
import { cva } from 'class-variance-authority'
import { Bike, Dumbbell, Footprints, Medal, Waves, type LucideIcon } from 'lucide-vue-next'
import type { PillKind } from '@/components/common/pills'

const props = withDefaults(
  defineProps<{
    kind?: PillKind
  }>(),
  { kind: 'neutral' },
)

// Sport pill: glyph + label on a 15% tint of the sport colour, no outline,
// so sport never relies on colour alone.
const pill = cva(
  'inline-flex items-center gap-1 rounded-md px-1.5 py-0.5 text-[12px] font-medium leading-5 capitalize whitespace-nowrap',
  {
    variants: {
      kind: {
        run: 'text-run bg-run/15',
        bike: 'text-bike bg-bike/15',
        swim: 'text-swim bg-swim/15',
        strength: 'text-strength bg-strength/15',
        triathlon: 'text-text-2 bg-surface-3',
        neutral: 'text-text-2 bg-surface-3',
      },
    },
  },
)

const icons: Partial<Record<PillKind, LucideIcon>> = {
  run: Footprints,
  bike: Bike,
  swim: Waves,
  strength: Dumbbell,
  triathlon: Medal,
}
const icon = computed(() => icons[props.kind])
</script>

<template>
  <span :class="pill({ kind: props.kind })">
    <component :is="icon" v-if="icon" :size="12" :stroke-width="2.25" aria-hidden="true" />
    <slot />
  </span>
</template>
