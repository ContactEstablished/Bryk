<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { ArrowRight, Bike, Dumbbell, Footprints, Waves, Flower2, type LucideIcon } from 'lucide-vue-next'
import { useTrainingStore } from '@/stores/training'
import { descriptor, duration, localTodayIso, summarize, type HeroPhotoKey } from '@/lib/todaySession'
import type { PlannedWorkoutResponse } from '@/types/training'
import bikePhoto from '@/assets/workout-heroes/bike.webp'
import runPhoto from '@/assets/workout-heroes/run.webp'
import swimPhoto from '@/assets/workout-heroes/swim.webp'
import strengthPhoto from '@/assets/workout-heroes/strength.webp'
import yogaPhoto from '@/assets/workout-heroes/yoga.webp'

// Today's planned session over a workout photograph (dark shade on the left for the text, the athlete
// visible on the right). A brick lists its legs in order; a rest day gets a quiet ink panel, never an
// invented workout.
const store = useTrainingStore()
onMounted(() => {
  if (!store.thisWeek) void store.loadThisWeek()
})

const photos: Record<HeroPhotoKey, string> = {
  Bike: bikePhoto,
  Run: runPhoto,
  Swim: swimPhoto,
  Strength: strengthPhoto,
  Yoga: yogaPhoto,
}
const icons: Record<string, LucideIcon> = { Bike, Run: Footprints, Swim: Waves, Strength: Dumbbell, Yoga: Flower2 }

const today = localTodayIso()
const all = computed(() => store.thisWeek?.plannedWorkouts ?? [])

// Same-day legs in schedule order; a brick leg always follows the leg it comes off.
const legs = computed<PlannedWorkoutResponse[]>(() => {
  const list = all.value.filter((w) => w.scheduledDate === today)
  const isBrick = (w: PlannedWorkoutResponse) => /\bbrick\b/i.test(w.title)
  return [...list.filter((w) => !isBrick(w)), ...list.filter(isBrick)]
})
const summary = computed(() => summarize(legs.value))
const photo = computed(() => (summary.value.photo ? photos[summary.value.photo] : null))

const kicker = computed(() => {
  const weekday = new Date(`${today}T12:00:00`).toLocaleDateString(undefined, { weekday: 'long' })
  return `${weekday}’s session`
})

const meta = computed(() => {
  if (!legs.value.length) return 'No sessions planned'
  const s = summary.value
  return s.tss != null ? `${duration(s.minutes)}  ·  ${s.tss} TSS planned` : duration(s.minutes)
})

const legLabel = (w: PlannedWorkoutResponse) => {
  const d = descriptor(w.title)
  return d.charAt(0).toUpperCase() + d.slice(1)
}

// Rest day: point at what's next this week (a real planned session, not a suggestion).
const next = computed(() => {
  if (legs.value.length) return null
  const w = all.value.filter((p) => p.scheduledDate > today).sort((a, b) => a.scheduledDate.localeCompare(b.scheduledDate))[0]
  if (!w) return null
  const day = new Date(`${w.scheduledDate}T12:00:00`).toLocaleDateString(undefined, { weekday: 'long' })
  return `Up next · ${day} · ${legLabel(w)}`
})

const sessionLink = computed(() => {
  const first = legs.value[0]
  return first ? { path: `/plans/${first.trainingPlanId}`, query: { workout: first.id } } : null
})
</script>

<template>
  <section
    class="hero relative isolate flex min-w-0 overflow-hidden rounded-[15px] text-white"
    :class="photo ? 'bg-[#112d38]' : 'bg-[#172a32]'"
    aria-labelledby="hero-title"
    data-testid="today-hero"
  >
    <img
      v-if="photo"
      :src="photo"
      alt=""
      class="hero-photo absolute inset-0 -z-10 size-full object-cover"
      data-testid="hero-photo"
    />
    <div v-if="photo" class="hero-shade absolute inset-0 -z-10" />

    <div class="hero-copy flex w-full flex-col items-start justify-center">
      <p class="text-[11px] font-bold uppercase tracking-[1.65px] text-[#e5f0f1]">{{ kicker }}</p>

      <p v-if="!store.thisWeek" class="mt-4 text-lg text-white/80">Loading…</p>
      <template v-else>
        <h2 id="hero-title" class="hero-title">{{ summary.title }}</h2>
        <p class="hero-meta whitespace-pre">{{ meta }}</p>

        <ul v-if="legs.length" class="leg-list">
          <li v-for="w in legs" :key="w.id">
            <component :is="icons[w.sport] ?? Footprints" :size="18" aria-hidden="true" />
            <b class="font-semibold">{{ legLabel(w) }}</b>
            <span class="ml-auto tabular-nums">{{ w.plannedDurationMinutes ?? '—' }} min</span>
          </li>
        </ul>
        <p v-else-if="next" class="mt-4 text-sm text-white/75">{{ next }}</p>

        <RouterLink
          v-if="sessionLink"
          :to="sessionLink"
          class="inline-flex min-h-[42px] items-center gap-3 rounded-lg bg-white px-4 py-2.5 text-sm font-semibold text-[#102a34] transition-colors hover:bg-[#eef2f3] focus-visible:outline-3 focus-visible:outline-offset-4 focus-visible:outline-white"
        >
          View session <ArrowRight :size="16" aria-hidden="true" />
        </RouterLink>
      </template>
    </div>
  </section>
</template>

<style scoped>
.hero-photo {
  object-position: 72% center;
}
.hero-shade {
  background: linear-gradient(
    90deg,
    rgba(7, 27, 35, 0.94) 0%,
    rgba(7, 27, 35, 0.8) 30%,
    rgba(7, 27, 35, 0.35) 58%,
    rgba(7, 27, 35, 0.03) 86%
  );
}
.hero-copy {
  padding: clamp(24px, 2.2vw, 40px);
  min-height: 342px;
}
.hero-title {
  font-weight: 750;
  font-size: clamp(38px, 3.5vw, 62px);
  line-height: 0.99;
  letter-spacing: -0.03em;
  margin: 14px 0 12px;
  max-width: 13ch;
  text-wrap: balance;
  text-shadow: 0 1px 8px #10242c28;
}
.hero-meta {
  font-size: clamp(15px, 1.3vw, 19px);
  font-weight: 520;
  line-height: 1.45;
}
.leg-list {
  list-style: none;
  padding: 0;
  width: min(61%, 310px);
  margin: 18px 0;
}
.leg-list li {
  border-top: 1px solid #ffffff52;
  display: flex;
  gap: 9px;
  align-items: center;
  padding: 7px 0;
  font-size: 14px;
}
.leg-list li:last-child {
  border-bottom: 1px solid #ffffff52;
}
@media (min-width: 1650px) {
  .hero-copy {
    min-height: 425px;
  }
}
@media (max-width: 1250px) {
  .leg-list {
    width: min(70%, 270px);
  }
}
@media (max-width: 760px) {
  .hero-copy {
    min-height: 305px;
    padding: 20px;
  }
  .hero-title {
    font-size: 38px;
    max-width: 12ch;
  }
  .hero-photo {
    object-position: 76% center;
  }
  .hero-shade {
    background: linear-gradient(90deg, rgba(7, 27, 35, 0.93), rgba(7, 27, 35, 0.65) 45%, rgba(7, 27, 35, 0.1));
  }
  .leg-list {
    width: min(65%, 260px);
  }
}
@media (max-width: 405px) {
  .hero-title {
    font-size: 35px;
  }
  .leg-list {
    width: 70%;
  }
}
</style>
