<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { Button } from '@/components/ui/button'
import { Activity } from 'lucide-vue-next'
import { useOnboardingStore } from '@/stores/onboarding'
import AppShell from '@/components/layout/AppShell.vue'
import CoachTeaserCard from '@/components/dashboard/CoachTeaserCard.vue'
import PrimaryGoalCard from '@/components/dashboard/PrimaryGoalCard.vue'
import RestingHrCard from '@/components/dashboard/RestingHrCard.vue'
import SleepCard from '@/components/dashboard/SleepCard.vue'
import ThisWeekCard from '@/components/dashboard/ThisWeekCard.vue'
import WeeklyLoadCard from '@/components/dashboard/WeeklyLoadCard.vue'
import WeightCard from '@/components/dashboard/WeightCard.vue'
import HrvCard from '@/components/dashboard/HrvCard.vue'
import FormCard from '@/components/dashboard/FormCard.vue'
import RecentActivityCard from '@/components/dashboard/RecentActivityCard.vue'
import TodaySessionHero from '@/components/dashboard/TodaySessionHero.vue'
import VitalsRingsCard from '@/components/dashboard/VitalsRingsCard.vue'
import WhoopStrainCard from '@/components/dashboard/WhoopStrainCard.vue'
import WellnessQuickEntryCard from '@/components/wellness/WellnessQuickEntryCard.vue'

const router = useRouter()
const store = useOnboardingStore()

onMounted(() => {
  void store.loadStatus()
})

function goToOnboarding() {
  void router.push('/onboarding')
}

const onboarded = computed(
  () => store.status && store.requiredComplete && store.recommendedComplete && store.goalsComplete,
)

const formattedDate = computed(() => {
  const now = new Date()
  const weekday = now.toLocaleDateString(undefined, { weekday: 'short' })
  const month = now.toLocaleDateString(undefined, { month: 'short' })
  const day = now.getDate()
  const start = new Date(now.getFullYear(), 0, 1)
  const week = Math.ceil(((now.getTime() - start.getTime()) / 86400000 + start.getDay() + 1) / 7)
  return `${weekday}, ${month} ${day} · Week ${week}`
})
</script>

<template>
  <!-- Loading / error / get-started: keep the centered hero layout -->
  <div
    v-if="!onboarded"
    class="flex min-h-screen flex-col items-center justify-center gap-8"
  >
    <div class="flex flex-col items-center gap-5">
      <div
        class="flex size-12 items-center justify-center rounded-xl bg-gradient-to-br from-primary-hi to-primary-lo text-xl font-extrabold tracking-[-0.04em] text-primary-foreground shadow-[0_0_0_1px_oklch(0.68_0.19_250_/_0.4),0_10px_30px_var(--bryk-accent-glow)]"
      >
        B
      </div>
      <div class="flex flex-col items-center gap-2">
        <h1 class="text-6xl font-bold tracking-[-0.04em] text-foreground">Bryk</h1>
        <p class="eyebrow">Performance Training</p>
      </div>
    </div>

    <p
      v-if="store.loadingStatus"
      class="text-lg text-muted-foreground"
    >
      Loading…
    </p>

    <div
      v-else-if="store.error && !store.status"
      class="max-w-lg text-center"
    >
      <p class="text-destructive">
        Couldn't load onboarding status — check the API and refresh.
      </p>
      <Button class="mt-4" variant="outline" @click="store.loadStatus()">
        Retry
      </Button>
    </div>

    <Button v-else @click="goToOnboarding">
      <Activity />
      Get started
    </Button>
  </div>

  <!-- Dashboard shell -->
  <AppShell v-else title="Dashboard" :subtitle="formattedDate">
    <!-- Today's session + primary race -->
    <div class="stagger-in grid grid-cols-1 gap-[18px] lg:grid-cols-[minmax(0,1.64fr)_minmax(325px,1fr)]">
      <TodaySessionHero />
      <PrimaryGoalCard />
    </div>

    <!-- The week + today's vitals -->
    <!-- Daily Vitals sets the row height; This Week fills it and scrolls inside. -->
    <div class="stagger-in grid grid-cols-1 gap-[18px] lg:grid-cols-2">
      <div class="relative max-lg:max-h-[440px] max-lg:[&>*]:max-h-[440px]">
        <ThisWeekCard class="lg:absolute lg:inset-0" />
      </div>
      <VitalsRingsCard />
    </div>

    <!-- Stat row -->
    <WhoopStrainCard />
    <div class="stagger-in grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
      <WeeklyLoadCard />
      <RestingHrCard />
      <SleepCard />
      <FormCard />
    </div>

    <!-- Wellness: today's entry plus the two metrics with no tile of their own -->
    <div class="stagger-in grid grid-cols-1 gap-4 sm:grid-cols-2 lg:grid-cols-4">
      <div id="wellness-entry" class="scroll-mt-24 lg:col-span-2">
        <WellnessQuickEntryCard />
      </div>
      <WeightCard />
      <HrvCard />
    </div>

    <!-- Coach + recent activity -->
    <div class="stagger-in grid grid-cols-1 gap-6 lg:grid-cols-3">
      <div class="lg:col-span-2">
        <RecentActivityCard />
      </div>
      <CoachTeaserCard />
    </div>
  </AppShell>
</template>
