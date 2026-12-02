<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { getWhoopStatus } from '@/services/connections'
import { getWellnessRange } from '@/services/wellness'
import { localTodayIso } from '@/lib/todaySession'
import { addDays, parseDate } from '@/lib/coachPreview'

const props = withDefaults(defineProps<{ days?: number }>(), { days: 7 })
const connected = ref(false)
const loading = ref(true)
const failed = ref(false)
const today = localTodayIso()
const first = addDays(today, 1 - props.days)
const scores = ref(new Map<string, number>())
const dateLabel = new Intl.DateTimeFormat(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' })
const label = (date: string) => dateLabel.format(parseDate(date))
const calendar = computed(() => Array.from({ length: props.days }, (_, i) => {
  const date = addDays(first, i)
  return { date, score: scores.value.get(date) }
}))
const recorded = computed(() => calendar.value.flatMap(day =>
  day.score == null ? [] : [{ date: day.date, score: day.score }]))
const latest = computed(() => recorded.value.at(-1))
const average = computed(() => recorded.value.length
  ? recorded.value.reduce((sum, day) => sum + day.score, 0) / recorded.value.length : null)

async function load() {
  failed.value = false
  loading.value = true
  try {
    connected.value = (await getWhoopStatus()).connected
    if (connected.value) {
      const rows = await getWellnessRange(first, today)
      scores.value = new Map(rows.flatMap(row => row.whoopDayStrain == null ? [] : [[row.date, row.whoopDayStrain] as const]))
    }
  } catch {
    failed.value = true
  } finally {
    loading.value = false
  }
}
onMounted(load)
</script>

<template>
  <section v-if="connected" class="card-surface space-y-4 p-5" aria-label="WHOOP day strain">
    <div class="flex items-baseline justify-between gap-4">
      <h2 class="eyebrow">WHOOP day strain</h2>
      <span class="text-xs text-muted-foreground">Last {{ days }} days</span>
    </div>
    <p v-if="loading" class="text-sm text-muted-foreground">Loading strain…</p>
    <p v-else-if="failed" class="text-sm">Couldn’t load strain history. <button class="underline" @click="load">Retry</button></p>
    <template v-else-if="latest">
      <div class="flex flex-wrap items-end justify-between gap-3">
        <div>
          <p class="text-4xl font-bold tabular-nums">{{ latest.score.toFixed(1) }} <span class="text-sm font-normal text-muted-foreground">/ 21</span></p>
          <p class="text-xs text-muted-foreground">{{ latest.date === today ? 'Today' : 'Latest' }} · {{ label(latest.date) }}</p>
        </div>
        <p v-if="recorded.length > 1" class="text-xs text-muted-foreground">Average {{ average?.toFixed(1) }} · {{ recorded.length }} scored days</p>
      </div>
      <div class="flex h-14 items-end gap-px border-b border-border" role="img" :aria-label="`Day strain, ${label(first)} through ${label(today)}. ${recorded.length} scored days. Latest ${latest.score.toFixed(1)}.`">
        <div v-for="day in calendar" :key="day.date" class="flex h-full min-w-0 flex-1 items-end justify-center"
          :title="`${label(day.date)} · ${day.score?.toFixed(1) ?? 'No score'}`">
          <span v-if="day.score != null" class="block w-full max-w-8 rounded-t-sm bg-primary"
            :style="{ height: `max(2px, ${day.score / 21 * 100}%)` }" />
        </div>
      </div>
      <div class="flex justify-between font-mono text-xs text-muted-foreground"><span>{{ label(first) }}</span><span>{{ label(today) }}</span></div>
      <details v-if="days > 7">
        <summary class="cursor-pointer text-sm">Daily scores ({{ recorded.length }})</summary>
        <table class="mt-2 w-full text-left text-sm">
          <thead><tr><th>Date</th><th class="text-right">Day strain</th></tr></thead>
          <tbody><tr v-for="day in [...recorded].reverse()" :key="day.date" class="border-t border-border">
            <td class="py-1">{{ label(day.date) }}</td><td class="text-right tabular-nums">{{ day.score.toFixed(1) }}</td>
          </tr></tbody>
        </table>
      </details>
      <RouterLink v-else to="/progress#whoop-strain" class="text-sm underline">View 30-day history</RouterLink>
    </template>
    <p v-else class="text-sm text-muted-foreground">No scored days in this period. <RouterLink to="/connections" class="underline">Sync WHOOP</RouterLink></p>
  </section>
</template>
