<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { useRouter } from 'vue-router'
import { ArrowRight, Sparkles } from 'lucide-vue-next'
import { useCoachStore } from '@/stores/coach'
import { parseDate } from '@/lib/coachPreview'

// Dashboard entry point to the weekly review (handoff: "Coach · weekly review" teaser).
const coach = useCoachStore()
const router = useRouter()

onMounted(() => {
  void coach.load()
})

function plural(n: number) {
  return `${n} change${n === 1 ? '' : 's'}`
}

function range(from: string, to: string) {
  const f = (iso: string) =>
    parseDate(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' })
  return `${f(from)} – ${f(to)}`
}

// The analysis overview, clamped on the card; "Read more" opens the full analysis on the Coach page.
const excerpt = computed(() =>
  !coach.running && coach.review?.analysis?.overview ? coach.review.analysis.overview : null,
)

const view = computed(() => {
  const r = coach.review
  if (coach.running) {
    return { title: 'Weekly review in progress', body: 'Your coach is analyzing your training…', cta: 'Open Coach' }
  }
  if (!r) {
    return {
      title: 'Get a read on your week',
      body: 'Your coach looks at yesterday, this week and the last 6 weeks, then suggests changes to next week.',
      cta: 'Run analysis',
    }
  }
  if (coach.isApplied) {
    return {
      title: `${plural(r.appliedProposalIds.length)} applied to next week.`,
      body: `Your calendar for ${range(r.planWeek.from, r.planWeek.to)} is updated.`,
      cta: 'See what changed',
    }
  }
  const n = r.proposals.length
  return {
    title: r.headline,
    body:
      n > 0
        ? `I have ${n} suggested ${n === 1 ? 'change' : 'changes'} for next week.`
        : 'No changes needed for next week.',
    cta: n > 0 ? 'Review changes' : 'Open Coach',
  }
})

function go() {
  if (!coach.review && !coach.running) void coach.run()
  void router.push({ name: 'coach' })
}
</script>

<template>
  <section
    class="flex flex-col gap-3 self-start rounded-[14px] border border-brand-text/35 bg-brand/7 p-5"
    data-testid="coach-teaser"
  >
    <div class="flex items-center gap-2 text-[13px] font-semibold text-brand-text">
      <Sparkles class="size-[15px]" />
      Coach · weekly review
    </div>
    <div class="text-[17px] leading-snug font-semibold text-pretty" data-testid="coach-teaser-title">
      {{ view.title }}
    </div>
    <div v-if="excerpt" class="flex flex-col gap-1">
      <p class="line-clamp-7 text-[13px] leading-[1.55] text-pretty text-text-2" data-testid="coach-teaser-excerpt">{{ excerpt }}</p>
      <RouterLink
        :to="{ name: 'coach', hash: '#analysis' }"
        class="self-start text-[13px] font-semibold text-brand-text hover:underline"
        data-testid="coach-teaser-more"
      >
        …read more
      </RouterLink>
    </div>
    <div class="text-[13px] text-pretty text-text-2">{{ view.body }}</div>
    <button
      type="button"
      class="inline-flex items-center gap-1.5 self-start rounded-lg bg-brand px-3.5 py-2 text-[13px] font-semibold text-brand-ink hover:brightness-110"
      data-testid="coach-teaser-cta"
      @click="go"
    >
      {{ view.cta }}
      <ArrowRight class="size-3.5" />
    </button>
  </section>
</template>
