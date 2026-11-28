<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { Bike, Footprints, Waves, type LucideIcon } from 'lucide-vue-next'
import AppShell from '@/components/layout/AppShell.vue'
import ZoneSportPanel from '@/components/zones/ZoneSportPanel.vue'
import { Button } from '@/components/ui/button'
import { useZonesStore } from '@/stores/zones'
import type { UnitSystem, ZoneSport } from '@/types/zones'

const store = useZonesStore()
onMounted(() => {
  void store.loadSettings()
})

const order: ZoneSport[] = ['Swim', 'Bike', 'Run']
const icons: Record<ZoneSport, LucideIcon> = { Swim: Waves, Bike, Run: Footprints }
const sports = computed(() =>
  [...(store.settings?.sports ?? [])].sort((a, b) => order.indexOf(a.sport) - order.indexOf(b.sport)),
)
const units = computed<UnitSystem>(() => store.settings?.unitSystem ?? 'Metric')

const active = ref<ZoneSport>('Run')
watch(
  sports,
  (list) => {
    if (list.length && !list.some((s) => s.sport === active.value)) active.value = list[0]!.sport
  },
  { immediate: true },
)

const unitError = ref(false)
async function setUnits(u: UnitSystem) {
  if (u === units.value) return
  unitError.value = false
  try {
    await store.setUnitSystem(u)
  } catch {
    unitError.value = true
  }
}
</script>

<template>
  <AppShell title="Training Zones" subtitle="Computed from your thresholds">
    <template #actions>
      <div class="flex items-center gap-2.5">
        <span class="text-[13px] text-muted-foreground">Units</span>
        <div
          role="radiogroup"
          aria-label="Units"
          class="flex gap-0.5 rounded-[9px] border border-border bg-[var(--surface-2)] p-[3px]"
        >
          <button
            v-for="u in (['Metric', 'Imperial'] as UnitSystem[])"
            :key="u"
            type="button"
            role="radio"
            :aria-checked="units === u"
            class="rounded-md px-3 py-[5px] text-[13px] font-semibold transition-colors"
            :class="units === u ? 'bg-[var(--surface-3)] text-foreground' : 'text-muted-foreground hover:text-foreground'"
            @click="setUnits(u)"
          >
            {{ u }}
          </button>
        </div>
      </div>
    </template>

    <div class="flex max-w-[1160px] flex-col gap-4">
      <template v-if="store.settings">
        <div role="tablist" aria-label="Sport" class="flex flex-wrap gap-2">
          <button
            v-for="s in sports"
            :key="s.sport"
            type="button"
            role="tab"
            :aria-selected="s.sport === active"
            class="inline-flex items-center gap-2 rounded-[9px] border px-4 py-2 text-sm font-semibold transition-colors"
            :style="
              s.sport === active
                ? {
                    borderColor: `var(--${s.sport.toLowerCase()})`,
                    background: `color-mix(in oklab, var(--${s.sport.toLowerCase()}) 14%, transparent)`,
                    color: 'var(--text)',
                  }
                : { borderColor: 'var(--line-strong)', color: 'var(--text-2)' }
            "
            @click="active = s.sport"
          >
            <component :is="icons[s.sport]" :size="16" :style="{ color: `var(--${s.sport.toLowerCase()})` }" />
            {{ s.sport }}
          </button>
        </div>
        <p v-if="unitError" class="text-sm text-destructive">Couldn’t save your unit setting.</p>

        <!-- v-show keeps each sport's unsaved edits alive when switching tabs. -->
        <ZoneSportPanel
          v-for="s in sports"
          v-show="s.sport === active"
          :key="s.sport"
          :sport="s"
          :units="units"
        />
      </template>

      <div v-else-if="store.settingsError" class="card-surface p-6">
        <p class="text-sm text-destructive">Couldn't load your training zones.</p>
        <Button class="mt-3" variant="outline" @click="store.loadSettings()">Retry</Button>
      </div>

      <p v-else class="text-sm text-muted-foreground">Loading…</p>
    </div>
  </AppShell>
</template>
