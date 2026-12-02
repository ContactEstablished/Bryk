<script setup lang="ts">
import { computed, onMounted, ref, watch } from 'vue'
import { Bike, Footprints, Waves, type LucideIcon } from 'lucide-vue-next'
import { useProfileStore } from '@/stores/profile'
import { getEventReadiness } from '@/services/events'
import type { RaceReadinessLeg, RaceReadinessResponse } from '@/types/profile'

// The primary race: name, date, one countdown in days, and race-distance readiness — per discipline,
// the longest session in the last six weeks against the long session most plans build to before this
// race (the server sets both). Bars clamp at 100%; the text always shows the real distances.
const store = useProfileStore()

onMounted(() => {
  if (!store.goals) void store.loadGoals()
})

// Whole days from today (UTC) to the event date, parsed as a UTC calendar date so the diff is
// timezone-stable and matches the server's DateOnly.
function daysUntil(eventDate: string): number {
  const [y, m, d] = eventDate.split('-').map(Number)
  const event = Date.UTC(y!, m! - 1, d)
  const now = new Date()
  const today = Date.UTC(now.getUTCFullYear(), now.getUTCMonth(), now.getUTCDate())
  return Math.round((event - today) / 86_400_000)
}

const ev = computed(() => store.primaryEvent)

const formattedDate = computed(() => {
  if (!ev.value) return ''
  const [y, m, d] = ev.value.eventDate.split('-').map(Number)
  return new Date(Date.UTC(y!, m! - 1, d)).toLocaleDateString(undefined, {
    month: 'long',
    day: 'numeric',
    year: 'numeric',
    timeZone: 'UTC',
  })
})

const days = computed(() => (ev.value ? daysUntil(ev.value.eventDate) : null))

const readiness = ref<RaceReadinessResponse | null>(null)
const readinessError = ref(false)
watch(
  () => ev.value?.id,
  async (id) => {
    readiness.value = null
    readinessError.value = false
    if (!id) return
    try {
      readiness.value = await getEventReadiness(id)
    } catch {
      readinessError.value = true
    }
  },
  { immediate: true },
)

const icons: Record<string, LucideIcon> = { Swim: Waves, Bike, Run: Footprints }
const imperial = computed(() => readiness.value?.unitSystem === 'Imperial')

// Swim in km (yd in imperial), bike and run in km (mi).
function dist(leg: RaceReadinessLeg, meters: number): string {
  if (imperial.value) {
    if (leg.sport === 'Swim') return Math.round(meters / 0.9144).toLocaleString()
    return trim(meters / 1609.344)
  }
  return trim(meters / 1000)
}
function unit(leg: RaceReadinessLeg): string {
  if (imperial.value) return leg.sport === 'Swim' ? 'yd' : 'mi'
  return 'km'
}
function trim(v: number): string {
  return (Math.round(v * 10) / 10).toLocaleString(undefined, { maximumFractionDigits: 1 })
}

const rows = computed(() =>
  (readiness.value?.legs ?? []).map((l) => ({
    leg: l,
    pct: Math.round(l.readiness * 100),
    width: Math.min(100, Math.max(0, l.readiness * 100)),
    text:
      l.longestMeters != null
        ? `${dist(l, l.longestMeters)} / ${dist(l, l.targetMeters)} ${unit(l)}`
        : `— / ${dist(l, l.targetMeters)} ${unit(l)}`,
  })),
)

// Targets that stop short of the race distance get one plain line of explanation.
const shortTargets = computed(() =>
  (readiness.value?.legs ?? [])
    .filter((l) => l.targetMeters < l.raceMeters)
    .map((l) => `${l.sport} target ${dist(l, l.targetMeters)} ${unit(l)} (race ${dist(l, l.raceMeters)})`),
)
</script>

<template>
  <section class="card-surface flex min-w-0 flex-col justify-between gap-4 p-[clamp(18px,1.65vw,29px)]" data-testid="primary-goal">
    <!-- Populated -->
    <template v-if="ev">
      <div>
        <p class="mb-2 text-[11px] font-bold uppercase tracking-[1.65px] text-muted-foreground">{{ ev.priority }} race</p>
        <h2 class="text-[clamp(26px,2.3vw,36px)] font-bold leading-[1.16] tracking-[-0.04em]">{{ ev.name }}</h2>
        <time class="mt-1 block text-sm text-muted-foreground" :datetime="ev.eventDate">{{ formattedDate }}</time>
        <div class="mt-2 flex items-baseline gap-3">
          <template v-if="days != null && days <= 1">
            <strong class="text-[clamp(44px,3.8vw,62px)] font-bold leading-[1.12] tracking-[-0.06em]">{{ days <= 0 ? 'Today' : 'Tomorrow' }}</strong>
          </template>
          <template v-else>
            <strong class="text-[clamp(55px,4.7vw,78px)] font-bold leading-[1.12] tracking-[-0.065em] tabular-nums">{{ days }}</strong>
            <span class="text-base">days to go</span>
          </template>
        </div>
      </div>

      <div class="border-t border-border pt-3.5">
        <div class="flex items-baseline justify-between gap-2">
          <h3 class="text-base font-semibold tracking-[-0.3px]">Race-distance readiness</h3>
          <span v-if="readiness?.legs.length" class="text-[11px] text-muted-foreground">longest session · {{ readiness.windowDays / 7 }} wk</span>
        </div>

        <p v-if="readinessError" class="mt-3 text-sm text-muted-foreground">Readiness isn’t available right now.</p>
        <p v-else-if="!readiness" class="mt-3 text-sm text-muted-foreground">Loading…</p>
        <p v-else-if="!readiness.legs.length" class="mt-3 text-sm text-muted-foreground">
          Add the race distance to see readiness.
          <router-link to="/goals" class="font-medium text-primary-hi hover:underline">Edit race</router-link>
        </p>

        <template v-else>
          <div
            v-for="r in rows"
            :key="r.leg.sport"
            class="readiness-row mt-3 grid items-center gap-2.5 text-[13px]"
            :data-testid="`readiness-${r.leg.sport}`"
          >
            <span class="flex items-center gap-1.5">
              <component :is="icons[r.leg.sport]" :size="18" :style="{ color: `var(--${r.leg.sport.toLowerCase()})` }" aria-hidden="true" />
              {{ r.leg.sport }}
            </span>
            <div
              class="h-2 overflow-hidden rounded-full bg-[var(--surface-2)]"
              role="progressbar"
              aria-valuemin="0"
              aria-valuemax="100"
              :aria-valuenow="Math.round(r.width)"
              :aria-label="`${r.leg.sport} readiness ${r.pct}%: ${r.text}`"
            >
              <div class="h-full rounded-full transition-[width] duration-500" :style="{ width: `${r.width}%`, background: `var(--${r.leg.sport.toLowerCase()})` }" />
            </div>
            <span class="whitespace-nowrap text-right tabular-nums">{{ r.text }}</span>
            <span class="w-10 text-right font-semibold tabular-nums">{{ r.pct }}%</span>
          </div>
          <p v-if="shortTargets.length" class="mt-3 text-[11px] leading-snug text-muted-foreground">
            {{ shortTargets.join(' · ') }}: the longest session most plans build to before race day.
          </p>
        </template>

        <router-link to="/goals" class="mt-3 inline-block text-sm font-semibold text-primary-hi hover:underline">Race details →</router-link>
      </div>
    </template>

    <!-- Loading (goals not yet fetched) -->
    <p v-else-if="!store.goals" class="text-sm text-muted-foreground">Loading…</p>

    <!-- Empty (no upcoming events) -->
    <div v-else>
      <p class="mb-2 text-[11px] font-bold uppercase tracking-[1.65px] text-muted-foreground">Race</p>
      <p class="text-sm text-muted-foreground">No upcoming race.</p>
      <router-link to="/goals" class="mt-2 inline-block text-sm font-medium text-primary-hi hover:underline">Add a race</router-link>
    </div>
  </section>
</template>

<style scoped>
.readiness-row {
  grid-template-columns: 62px minmax(35px, 1fr) auto auto;
}
</style>
