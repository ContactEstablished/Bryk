<script setup lang="ts">
import { computed, onMounted, ref } from 'vue'
import { useRoute } from 'vue-router'
import { Flame, Footprints, HeartPulse, Moon, Scale, Smile, Thermometer } from 'lucide-vue-next'
import AppShell from '@/components/layout/AppShell.vue'
import WeekBars from '@/components/wellness/WeekBars.vue'
import SleepView from '@/views/SleepView.vue'
import { addDays, parseDate } from '@/lib/coachPreview'
import { localTodayIso } from '@/lib/todaySession'
import { getWellnessRange } from '@/services/wellness'
import { apiFetch } from '@/services/api'
import type { WellnessEntryResponse } from '@/types/wellness'

const metrics = [
  { tab: 'sleep', label: 'Sleep score', field: 'sleepScore', unit: '%', icon: Moon, color: '#a99cff' },
  { tab: 'calories', label: 'Calories', field: 'caloriesBurned', unit: 'kcal', icon: Flame, color: '#f3935c' },
  { tab: 'steps', label: 'Steps', field: 'steps', unit: 'steps', icon: Footprints, color: '#42c7ae' },
  { tab: 'resting-hr', label: 'Resting heart rate', field: 'restingHr', unit: 'bpm', icon: HeartPulse, color: '#ee90a2' },
  { tab: 'weight', label: 'Weight', field: 'weightKg', unit: 'kg', icon: Scale, color: '#88a9ed' },
  { tab: 'temperature', label: 'Body temp', field: 'skinTempCelsius', unit: '°F', icon: Thermometer, color: '#eab769' },
  { tab: 'feeling', label: 'How I feel', field: 'feelingScore', unit: '/ 10', icon: Smile, color: '#b7d972' },
] as const
const route = useRoute()
const metric = computed(() => metrics.find(m => m.tab === route.query.tab) ?? metrics[0])
const today = localTodayIso()
const dates = Array.from({ length: 7 }, (_, i) => addDays(today, i - 6))
const rows = ref<WellnessEntryResponse[]>([])
const loadState = ref<'loading' | 'ready' | 'error'>('loading')
const saving = ref(false)
const saveMessage = ref('')
const todayScore = computed(() => rows.value.find(row => row.date === today)?.feelingScore)
const number = new Intl.NumberFormat(undefined, { maximumFractionDigits: 1 })
const format = (n: number) => number.format(n)
const dateLabel = (iso: string) => parseDate(iso).toLocaleDateString(undefined, { month: 'short', day: 'numeric', timeZone: 'UTC' })
const points = computed(() => dates.map(date => {
  const raw = rows.value.find(row => row.date === date)?.[metric.value.field]
  const value = raw == null ? null : metric.value.tab === 'temperature' ? raw * 9 / 5 + 32 : raw
  return { date, value }
}))
const latest = computed(() => points.value.filter(p => p.value != null).at(-1))
async function load() {
  loadState.value = 'loading'
  try {
    rows.value = await getWellnessRange(dates[0], today)
    loadState.value = 'ready'
  } catch { loadState.value = 'error' }
}
async function saveFeeling(score: number) {
  if (saving.value) return
  saving.value = true
  saveMessage.value = ''
  try {
    const row = await apiFetch<WellnessEntryResponse>(`/wellness/${today}/feeling`, { method: 'PUT', body: JSON.stringify(score) })
    if (!row || row.feelingScore !== score) throw new Error('Save failed')
    rows.value = [...rows.value.filter(r => r.date !== today), row]
    saveMessage.value = 'Saved for today.'
  } catch { saveMessage.value = 'Couldn’t save your rating. Choose a number to retry.' }
  finally { saving.value = false }
}
onMounted(load)
</script>

<template>
  <AppShell title="Daily Vitals" :subtitle="dateLabel(today)">
    <div class="mx-auto w-full max-w-5xl space-y-5">
      <nav aria-label="Daily vitals tabs" class="vital-tabs">
        <RouterLink v-for="item in metrics" :key="item.tab" :to="{ name: 'vitals', query: { tab: item.tab } }"
          :aria-current-value="item.tab === metric.tab ? 'page' : 'false'" :style="{ '--tile-color': item.color }">
          <component :is="item.icon" :size="21" :stroke-width="1.8" aria-hidden="true" />
          <span v-if="item.tab === 'resting-hr'" class="whitespace-nowrap">Resting HR</span>
            <span v-else>{{ item.label }}</span>
        </RouterLink>
      </nav>
      <SleepView v-if="metric.tab === 'sleep'" />
      <p v-if="loadState === 'loading'" class="text-sm text-muted-foreground">Loading weekly readings…</p>
      <p v-else-if="loadState === 'error'" class="card-surface p-4">Couldn’t load daily readings. <button class="underline" @click="load">Retry</button></p>
      <template v-else>
        <section v-if="metric.tab === 'feeling'" class="card-surface space-y-4 p-5">
          <h2 class="text-xl font-semibold">How do I feel today?</h2>
          <p class="text-sm text-muted-foreground">Choose a number to save your overall feeling for {{ dateLabel(today) }}. 1 = very poor, 10 = excellent.</p>
          <div class="rating-scale" role="group" aria-label="Today's feeling, from 1 to 10">
            <button v-for="n in 10" :key="n" :aria-pressed="todayScore === n" :disabled="saving" @click="saveFeeling(n)">{{ n }}</button>
          </div>
          <p role="status" class="text-sm">{{ saving ? 'Saving…' : saveMessage || (todayScore != null ? 'Today’s rating: ' + todayScore + ' / 10' : 'No rating yet today.') }}</p>
        </section>
        <section v-else-if="metric.tab !== 'sleep'" class="card-surface space-y-2 p-5">
          <h2 class="text-xl font-semibold">{{ metric.tab === 'temperature' ? 'Overnight skin temperature' : metric.label }}</h2>
          <p v-if="latest?.value != null" class="text-4xl font-semibold tabular-nums">{{ format(latest.value) }} <small class="text-base text-muted-foreground">{{ metric.unit }}</small></p>
          <p class="text-sm text-muted-foreground">{{ latest ? 'Latest reading · ' + dateLabel(latest.date) : 'No readings in the last seven days.' }}</p>
          <p v-if="metric.tab === 'temperature'" class="text-sm text-muted-foreground">WHOOP skin temperature from overnight recovery, shown on the wake date.</p>
        </section>
        <WeekBars :label="`${metric.label} · Last 7 days (${metric.unit})`" :points="points" :format="format"
          :ceiling="metric.tab === 'feeling' ? 10 : metric.tab === 'sleep' ? 100 : undefined" />
      </template>
    </div>
  </AppShell>
</template>

<style scoped>
.vital-tabs { display:grid; grid-template-columns:repeat(auto-fit,minmax(88px,1fr)); gap:6px; }
.vital-tabs a {
  display:flex; flex-direction:column; align-items:center; justify-content:center; gap:6px;
  min-height:70px; padding:7px 3px; border:1px solid var(--line-strong); border-radius:9px;
  background:var(--surface); color:var(--text-2); font-size:13px; font-weight:550; line-height:1.15; text-align:center;
}
.vital-tabs svg { color:var(--tile-color); flex:none; }
:global([data-theme='light'] .vital-tabs svg) { color:color-mix(in srgb,var(--tile-color) 64%,#161e25); }
.vital-tabs a:hover { background:var(--surface-2); color:var(--text); }
.vital-tabs a[aria-current='page'] {
  background:color-mix(in srgb,var(--tile-color) 16%,var(--surface));
  border-color:var(--tile-color); color:var(--text); font-weight:700;
}
.vital-tabs a:focus-visible { outline:2px solid var(--brand-text); outline-offset:2px; }
@media(max-width:520px) { .vital-tabs { grid-template-columns:repeat(4,minmax(0,1fr)); } }
.rating-scale button[aria-pressed="true"] { background:var(--brand); color:var(--brand-ink); font-weight:650; }
.rating-scale { display:grid; grid-template-columns:repeat(10,minmax(0,1fr)); gap:.4rem; max-width:40rem; }
.rating-scale button { min-height:2.75rem; border:1px solid var(--border); border-radius:.5rem; font-variant-numeric:tabular-nums; }
@media(max-width:600px) { .rating-scale { grid-template-columns:repeat(5,minmax(0,1fr)); } }
</style>
