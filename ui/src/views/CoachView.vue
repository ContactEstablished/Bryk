<script setup lang="ts">
import { computed, nextTick, onBeforeUnmount, onMounted, ref, watch } from 'vue'
import { useRoute, useRouter } from 'vue-router'
import {
  ArrowLeftRight,
  Bike,
  Check,
  Circle,
  CircleCheck,
  Dumbbell,
  Footprints,
  Moon,
  RefreshCw,
  Sparkles,
  TriangleAlert,
  Undo2,
  Waves,
  X,
  type LucideIcon,
} from 'lucide-vue-next'
import AppShell from '@/components/layout/AppShell.vue'
import { useCoachStore } from '@/stores/coach'
import { dow, parseDate, previewWeek } from '@/lib/coachPreview'
import type { CoachProposal } from '@/types/coach'
import type { PlannedSport } from '@/types/training'

const coach = useCoachStore()
const router = useRouter()

onMounted(() => void coach.load())

// ---------- formatting ----------
const monthDay = (iso: string) =>
  parseDate(iso).toLocaleDateString('en-US', { month: 'short', day: 'numeric', timeZone: 'UTC' })
const dayNum = (iso: string) => parseDate(iso).getUTCDate()
const range = (from: string, to: string) => `${monthDay(from)} – ${monthDay(to)}`

function isoWeek(iso: string): number {
  const d = parseDate(iso)
  const day = d.getUTCDay() || 7
  d.setUTCDate(d.getUTCDate() + 4 - day)
  const yearStart = Date.UTC(d.getUTCFullYear(), 0, 1)
  return Math.ceil(((d.getTime() - yearStart) / 86400000 + 1) / 7)
}

const review = computed(() => coach.review)
const analysis = computed(() => review.value?.analysis ?? null)

// "push" reads as go, "rest" as stop; the word always shows, the colour only reinforces it.
const recoveryChip: Record<string, string> = {
  push: 'bg-good/15 text-good',
  steady: 'bg-brand/12 text-brand-text',
  'ease off': 'bg-warn/15 text-warn',
  rest: 'bg-bad/15 text-bad',
}

// The dashboard's "Read more" lands on #analysis; the section only exists once the review has loaded.
const route = useRoute()
watch(
  () => [analysis.value, coach.running] as const,
  async ([a, running]) => {
    if (!a || running || route.hash !== '#analysis') return
    await nextTick()
    document.getElementById('analysis')?.scrollIntoView({ behavior: 'smooth', block: 'start' })
  },
  { immediate: true },
)
const plan = computed(() => review.value?.planWeek)
const ev = computed(() => review.value?.evidence)

const subtitle = computed(() =>
  plan.value
    ? `Weekly review · Week ${isoWeek(plan.value.from)} · plan for ${range(plan.value.from, plan.value.to)}`
    : 'Weekly review',
)

// 'deepseek/deepseek-v4.1-flash-1017' → 'DeepSeek', 'anthropic/…' → 'Claude'.
function modelLabel(id: string): string {
  const vendor = id.split('/')[0]?.toLowerCase() ?? ''
  const names: Record<string, string> = { anthropic: 'Claude', deepseek: 'DeepSeek', openai: 'GPT', google: 'Gemini' }
  return names[vendor] ?? (id || 'your coach')
}

const writtenAt = computed(() => {
  if (!review.value) return ''
  const d = new Date(review.value.generatedAtUtc)
  const day = d.toLocaleDateString('en-US', { weekday: 'short', month: 'short', day: 'numeric' })
  const time = d.toLocaleTimeString('en-GB', { hour: '2-digit', minute: '2-digit' })
  return `Written by ${modelLabel(review.value.model)} · ${day}, ${time}`
})

// ---------- evidence ----------
interface Delta {
  text: string
  cls: string
}
// `goodWhenUp`: HRV and sleep are better higher; resting HR is better lower.
function delta(value: number | null, avg: number | null, goodWhenUp: boolean, threshold: number, digits = 0): Delta | null {
  if (value == null || avg == null) return null
  const d = value - avg
  if (Math.abs(d) < threshold) return { text: '· usual', cls: 'text-text-3' }
  const good = d > 0 === goodWhenUp
  return { text: `${d > 0 ? '↑' : '↓'} ${Math.abs(d).toFixed(digits)}`, cls: good ? 'text-good' : 'text-bad' }
}

const yesterday = computed(() => {
  const y = ev.value?.yesterday
  if (!y) return null
  return {
    label: `Yesterday · ${dow(y.date)} ${dayNum(y.date)}`,
    activity: y.activity,
    rows: [
      { k: 'Sleep', v: y.sleepHours != null ? `${y.sleepHours.toFixed(1)} h` : '—', d: delta(y.sleepHours, y.sleepHoursAvg, true, 0.3, 1) },
      { k: 'HRV', v: y.hrvMs != null ? `${y.hrvMs} ms` : '—', d: delta(y.hrvMs, y.hrvAvg, true, 3) },
      { k: 'Resting HR', v: y.restingHr != null ? `${y.restingHr}` : '—', d: delta(y.restingHr, y.restingHrAvg, false, 2) },
    ],
  }
})

const thisWeek = computed(() => ev.value?.thisWeek ?? null)

const six = computed(() => {
  const s = ev.value?.sixWeeks
  if (!s) return null
  const max = Math.max(1, ...s.weeks.map((w) => Math.max(w.actualLoad, w.plannedLoad)))
  const bars = s.weeks.map((w, i) => ({
    h: `${Math.max(4, Math.round((w.actualLoad / max) * 100))}%`,
    current: i === s.weeks.length - 1,
    title: `Week of ${monthDay(w.weekStart)}: ${w.actualLoad} TSS`,
  }))
  const band: Record<string, { text: string; cls: string }> = {
    low: { text: 'below band', cls: 'text-warn' },
    'sweet-spot': { text: 'in band', cls: 'text-good' },
    caution: { text: 'above band', cls: 'text-warn' },
    high: { text: 'high', cls: 'text-bad' },
  }
  return {
    bars,
    fitness:
      s.ctlNow != null && s.ctlChange != null
        ? `${Math.round(s.ctlNow - s.ctlChange)} → ${Math.round(s.ctlNow)} CTL`
        : s.ctlNow != null
          ? `${Math.round(s.ctlNow)} CTL`
          : '—',
    acwr: s.acwr != null ? s.acwr.toFixed(2) : '—',
    band: s.acwrBand ? band[s.acwrBand] : null,
  }
})

// ---------- proposals ----------
const sportIcon: Record<string, LucideIcon> = { Run: Footprints, Bike, Swim: Waves, Strength: Dumbbell }
const sportText: Record<string, string> = { Run: 'text-run', Bike: 'text-bike', Swim: 'text-swim', Strength: 'text-strength' }
const sportTint: Record<string, string> = { Run: 'bg-run/15', Bike: 'bg-bike/15', Swim: 'bg-swim/15', Strength: 'bg-strength/15' }

function proposalIcon(p: CoachProposal): LucideIcon {
  if (p.type === 'remove') return Moon
  if (p.type === 'swap') return ArrowLeftRight
  return sportIcon[p.sport] ?? Sparkles
}

const sessionsById = computed(() => new Map((plan.value?.sessions ?? []).map((s) => [s.id, s])))

function changeLine(p: CoachProposal): string {
  const s = sessionsById.value.get(p.plannedWorkoutId)
  if (!s) return `${p.sessionTitle} · ${p.fromLabel} → ${p.toLabel}`
  switch (p.type) {
    case 'move':
      return `${s.title} · ${dow(s.date)} ${dayNum(s.date)} → ${p.newDate ? `${dow(p.newDate)} ${dayNum(p.newDate)}` : p.toLabel}`
    case 'shorten':
    case 'extend':
      return `${s.title} · ${p.fromLabel} → ${p.toLabel} · ${s.load} → ${s.load + p.loadDelta} TSS`
    case 'remove':
      return `${s.title} · ${dow(s.date)} ${dayNum(s.date)} → rest day · −${s.load} TSS`
    case 'swap': {
      const o = p.otherWorkoutId ? sessionsById.value.get(p.otherWorkoutId) : undefined
      return o ? `${s.title} ${dow(s.date)} ↔ ${o.title} ${dow(o.date)}` : `${s.title} · ${p.fromLabel} ↔ ${p.toLabel}`
    }
  }
}

const proposals = computed(() =>
  (review.value?.proposals ?? []).map((p) => {
    const decision = coach.decisions[p.id] ?? null
    const accepted = coach.isApplied ? coach.acceptedIds.includes(p.id) : decision === 'accepted'
    const rejected = !coach.isApplied && decision === 'rejected'
    return {
      p,
      icon: proposalIcon(p),
      iconCls: p.type === 'remove' ? 'text-text-2 bg-surface-3' : `${sportText[p.sport] ?? 'text-text-2'} ${sportTint[p.sport] ?? 'bg-surface-3'}`,
      change: changeLine(p),
      decision,
      accepted,
      rejected,
      dim: rejected || (coach.isApplied && !accepted),
    }
  }),
)

const acceptedCount = computed(() => coach.acceptedIds.length)
const plural = (n: number, word = 'change') => `${n} ${word}${n === 1 ? '' : 's'}`
const propCount = computed(() =>
  coach.isApplied
    ? `${acceptedCount.value} applied`
    : `${acceptedCount.value} accepted · ${coach.pendingCount} to review`,
)

// ---------- next week preview ----------
const preview = computed(() =>
  plan.value && review.value ? previewWeek(plan.value, review.value.proposals, coach.running ? [] : coach.acceptedIds)
    : null,
)
const loadText = computed(() => {
  if (!plan.value || !preview.value) return '—'
  const before = Math.round(plan.value.plannedLoad)
  const after = Math.round(preview.value.load)
  return before === after ? `${before} TSS` : `${before} → ${after} TSS`
})
const restText = computed(() => {
  const r = preview.value?.restDays ?? []
  return r.length ? `${r.length} · ${r.map((d) => dow(d.date)).join(', ')}` : '0'
})
const stripTitle = computed(() => (coach.isApplied ? 'Next week · updated' : 'Next week'))
const stripSub = computed(() =>
  coach.isApplied ? 'now in your calendar' : coach.running ? 'current plan' : acceptedCount.value ? 'preview with accepted changes' : 'current plan',
)
const canApply = computed(() => !coach.isApplied && !coach.running && acceptedCount.value > 0 && !coach.applying)
const applyLabel = computed(() => {
  if (coach.running) return 'Waiting for review…'
  if (coach.applying) return 'Applying…'
  return acceptedCount.value ? `Apply ${plural(acceptedCount.value, 'accepted change')}` : 'Accept a change to apply'
})
const applyHint = computed(() => {
  if (coach.running) return ''
  return coach.pendingCount
    ? `${coach.pendingCount} still to review. Unreviewed suggestions are not applied.`
    : 'Updates your calendar. You can undo.'
})

function sessionMeta(s: { durationMinutes: number | null; load: number }) {
  return `${s.durationMinutes != null ? `${s.durationMinutes} min · ` : ''}${Math.round(s.load)} TSS`
}
function sessionIcon(sport: PlannedSport) {
  return sportIcon[sport] ?? Circle
}

// ---------- analyzing state ----------
const step = ref(0)
let timer: ReturnType<typeof setInterval> | undefined
watch(
  () => coach.running,
  (running) => {
    clearInterval(timer)
    step.value = 0
    if (running) timer = setInterval(() => (step.value = Math.min(step.value + 1, 3)), 2600)
  },
  { immediate: true },
)
onBeforeUnmount(() => clearInterval(timer))

const steps = computed(() => {
  return [
    { label: 'Yesterday', detail: 'sleep, HRV, resting HR' },
    { label: 'This week', detail: 'sessions, compliance, load vs plan' },
    { label: 'Last 6 weeks', detail: 'load, fitness, fatigue, form' },
    { label: 'Goals', detail: 'upcoming events and targets' },
  ].map((s, i) => ({ ...s, done: i < step.value, active: i === step.value }))
})

function viewInCalendar() {
  void router.push({ name: 'calendar' })
}
</script>

<template>
  <AppShell title="Coach" :subtitle="subtitle">
    <template #actions>
      <button
        type="button"
        class="inline-flex items-center gap-2 rounded-lg border border-border-strong bg-surface-2 px-3.5 py-2 text-[13px] font-semibold text-foreground transition hover:bg-surface-3 disabled:opacity-50"
        :disabled="coach.running || coach.applying"
        data-testid="coach-rerun"
        @click="coach.run()"
      >
        <RefreshCw :size="14" :class="coach.running ? 'animate-spin' : ''" />
        {{ review ? 'Re-run analysis' : 'Run analysis' }}
      </button>
    </template>

    <div class="flex w-full max-w-[1160px] flex-wrap items-start gap-5">
      <!-- Main column -->
      <div class="flex min-w-0 flex-[1.7_1_360px] flex-col gap-4">
        <!-- Error -->
        <div
          v-if="coach.error"
          class="flex items-start gap-3 rounded-xl border border-bad/40 bg-bad/10 px-4 py-3 text-sm"
          role="alert"
        >
          <TriangleAlert :size="18" class="mt-0.5 shrink-0 text-bad" />
          <div class="flex-1">{{ coach.error }}</div>
        </div>

        <!-- Applied banner -->
        <div
          v-if="coach.isApplied && !coach.running && plan"
          class="flex flex-wrap items-center gap-3.5 rounded-xl border border-good/40 bg-good/10 px-4.5 py-4"
          data-testid="coach-applied"
        >
          <CircleCheck :size="22" class="shrink-0 text-good" />
          <div class="min-w-[220px] flex-1">
            <div class="text-[15px] font-semibold">{{ plural(acceptedCount) }} applied to next week</div>
            <div class="text-[13px] text-text-2">
              Your calendar is updated for {{ range(plan.from, plan.to) }}. Suggestions you didn't accept were dismissed.
            </div>
          </div>
          <div class="flex gap-2">
            <button
              type="button"
              class="inline-flex items-center gap-1.5 rounded-lg border border-border-strong px-3 py-1.5 text-[13px] font-semibold disabled:opacity-50"
              :disabled="coach.applying"
              data-testid="coach-undo"
              @click="coach.undo()"
            >
              <Undo2 :size="14" /> Undo
            </button>
            <button
              type="button"
              class="rounded-lg bg-foreground px-3 py-1.5 text-[13px] font-semibold text-background"
              @click="viewInCalendar"
            >
              View in calendar
            </button>
          </div>
        </div>

        <!-- Analyzing -->
        <template v-if="coach.running">
          <section class="flex flex-col gap-4.5 rounded-[14px] border border-border bg-surface p-6" data-testid="coach-analyzing">
            <div class="flex items-center gap-3">
              <span class="block size-[26px] shrink-0 animate-spin rounded-full border-[3px] border-border-strong border-t-brand-text" />
              <div>
                <div class="text-xl font-semibold tracking-[-0.01em]">Your coach is analyzing your training…</div>
                <div class="text-[13px] text-text-3">Usually takes about 10 seconds. You can leave this page.</div>
              </div>
            </div>
            <div class="flex flex-col">
              <div
                v-for="s in steps"
                :key="s.label"
                class="flex items-center gap-3 border-t border-border py-2.5 transition-opacity"
                :class="s.done || s.active ? 'opacity-100' : 'opacity-45'"
              >
                <div class="flex size-[18px] shrink-0 items-center justify-center">
                  <Check v-if="s.done" :size="16" class="text-good" />
                  <span
                    v-else-if="s.active"
                    class="block size-3.5 animate-spin rounded-full border-2 border-border-strong border-t-brand-text"
                  />
                  <Circle v-else :size="16" class="text-text-3" />
                </div>
                <div class="min-w-0 flex-1">
                  <span class="font-semibold">{{ s.label }}</span><span class="text-text-3"> · {{ s.detail }}</span>
                </div>
              </div>
            </div>
          </section>
          <div class="flex flex-col gap-3">
            <div
              v-for="i in 3"
              :key="i"
              class="flex gap-3.5 rounded-xl border border-border bg-surface px-4.5 py-4"
            >
              <div class="size-[34px] animate-pulse rounded-[9px] bg-surface-3" />
              <div class="flex flex-1 flex-col gap-2.5">
                <div class="h-3.5 w-[46%] animate-pulse rounded bg-surface-3" />
                <div class="h-2.5 w-[92%] animate-pulse rounded bg-surface-3" />
                <div class="h-2.5 w-[70%] animate-pulse rounded bg-surface-3" />
              </div>
            </div>
          </div>
        </template>

        <!-- Empty -->
        <section
          v-else-if="coach.loaded && !review"
          class="flex flex-col items-start gap-3 rounded-[14px] border border-border bg-surface p-6"
          data-testid="coach-empty"
        >
          <div class="flex items-center gap-2 text-[13px] font-semibold text-brand-text">
            <Sparkles :size="15" /> Weekly review
          </div>
          <h2 class="text-[22px] font-semibold tracking-[-0.02em]">Let your coach review your training</h2>
          <p class="max-w-[60ch] text-[15px] leading-relaxed text-text-2">
            It reads yesterday's recovery, this week's sessions and the last six weeks of load, then
            suggests changes to next week. You accept or reject each one before anything changes.
          </p>
          <button
            type="button"
            class="mt-1 inline-flex items-center gap-1.5 rounded-lg bg-brand px-3.5 py-2 text-[13px] font-semibold text-brand-ink hover:brightness-110"
            @click="coach.run()"
          >
            <Sparkles :size="14" /> Run analysis
          </button>
        </section>

        <p v-else-if="!review" class="text-sm text-muted-foreground">Loading…</p>

        <!-- Review -->
        <template v-if="review && !coach.running">
          <section class="flex flex-col gap-4 rounded-[14px] border border-border bg-surface p-6" data-testid="coach-summary">
            <div class="flex flex-wrap items-center justify-between gap-3">
              <div class="flex items-center gap-2 text-[13px] font-semibold text-brand-text">
                <Sparkles :size="15" /> How training is going
              </div>
              <div class="text-[12px] text-text-3" :title="review.model">{{ writtenAt }}</div>
            </div>
            <h2 class="text-[26px] leading-[1.15] font-semibold tracking-[-0.02em] text-balance">{{ review.headline }}</h2>
            <p class="max-w-[62ch] text-[15px] leading-[1.55] text-pretty text-text-2">{{ review.summary }}</p>

            <div class="grid grid-cols-[repeat(auto-fit,minmax(170px,1fr))] gap-2.5">
              <!-- Yesterday -->
              <div v-if="yesterday" class="flex flex-col gap-2 rounded-[10px] bg-surface-2 p-3.5">
                <div class="text-[12px] text-text-3">{{ yesterday.label }}</div>
                <div class="truncate font-semibold" :title="yesterday.activity">{{ yesterday.activity }}</div>
                <div v-for="r in yesterday.rows" :key="r.k" class="flex justify-between text-[13px]">
                  <span class="text-text-2">{{ r.k }}</span>
                  <span class="font-mono">{{ r.v }} <span v-if="r.d" :class="r.d.cls">{{ r.d.text }}</span></span>
                </div>
              </div>
              <!-- This week -->
              <div v-if="thisWeek" class="flex flex-col gap-2 rounded-[10px] bg-surface-2 p-3.5">
                <div class="text-[12px] text-text-3">This week</div>
                <div class="font-semibold">{{ thisWeek.sessionsDone }} of {{ thisWeek.sessionsPlanned }} sessions done</div>
                <div class="flex justify-between text-[13px]">
                  <span class="text-text-2">Load</span>
                  <span class="font-mono">{{ thisWeek.actualLoad }} / {{ thisWeek.plannedLoadToDate }} TSS</span>
                </div>
                <div class="flex justify-between gap-2 text-[13px]">
                  <span class="text-text-2">Missed</span>
                  <span class="truncate">{{ thisWeek.missedSessions.join(', ') || 'None' }}</span>
                </div>
                <div class="flex justify-between gap-2 text-[13px]">
                  <span class="text-text-2">Cut short</span>
                  <span class="truncate">{{ thisWeek.cutShortSessions.join(', ') || 'None' }}</span>
                </div>
              </div>
              <!-- Six weeks -->
              <div v-if="six" class="flex flex-col gap-2 rounded-[10px] bg-surface-2 p-3.5">
                <div class="text-[12px] text-text-3">Last 6 weeks</div>
                <div class="flex h-9 items-end gap-1">
                  <div
                    v-for="(b, i) in six.bars"
                    :key="i"
                    class="flex-1 rounded-t-[2px]"
                    :style="{
                      height: b.h,
                      background: b.current
                        ? 'repeating-linear-gradient(135deg, var(--text-3) 0 2px, transparent 2px 5px)'
                        : 'var(--chart-actual)',
                    }"
                    :title="b.title"
                  />
                </div>
                <div class="flex justify-between text-[13px]">
                  <span class="text-text-2">Fitness</span><span class="font-mono">{{ six.fitness }}</span>
                </div>
                <div class="flex justify-between text-[13px]">
                  <span class="text-text-2">ACWR</span>
                  <span class="font-mono">{{ six.acwr }} <span v-if="six.band" :class="six.band.cls">{{ six.band.text }}</span></span>
                </div>
              </div>
            </div>
          </section>

          <!-- The coach's read on the athlete (prose; the dashboard teaser links here) -->
          <section
            v-if="analysis"
            id="analysis"
            class="flex scroll-mt-24 flex-col gap-5 rounded-[14px] border border-border bg-surface p-6"
            data-testid="coach-analysis"
          >
            <div class="flex flex-wrap items-center justify-between gap-3">
              <h2 class="text-base font-semibold">Coach's analysis</h2>
              <span
                v-if="analysis.recoveryCall"
                class="rounded-full px-2.5 py-1 text-[12px] font-semibold capitalize"
                :class="recoveryChip[analysis.recoveryCall]"
                data-testid="coach-recovery-call"
              >
                {{ analysis.recoveryCall }}
              </span>
            </div>
            <p v-if="analysis.overview" class="max-w-[72ch] text-[15px] leading-[1.6] text-pretty">{{ analysis.overview }}</p>

            <div class="grid gap-4 md:grid-cols-2">
              <div v-if="analysis.strengths.length" class="flex flex-col gap-2 rounded-[10px] bg-surface-2 p-4">
                <div class="text-[13px] font-semibold text-good">Going well</div>
                <ul class="flex flex-col gap-2 text-sm leading-normal text-text-2">
                  <li v-for="(t, i) in analysis.strengths" :key="i" class="flex gap-2">
                    <Check :size="15" class="mt-0.5 shrink-0 text-good" aria-hidden="true" />{{ t }}
                  </li>
                </ul>
              </div>
              <div v-if="analysis.workOn.length" class="flex flex-col gap-2 rounded-[10px] bg-surface-2 p-4">
                <div class="text-[13px] font-semibold text-warn">Work on</div>
                <ul class="flex flex-col gap-2 text-sm leading-normal text-text-2">
                  <li v-for="(t, i) in analysis.workOn" :key="i" class="flex gap-2">
                    <span class="mt-[7px] size-1.5 shrink-0 rounded-full bg-warn" aria-hidden="true" />{{ t }}
                  </li>
                </ul>
              </div>
            </div>

            <div v-if="analysis.recovery" class="flex flex-col gap-1">
              <div class="text-[13px] font-semibold">Recovery</div>
              <p class="max-w-[72ch] text-sm leading-normal text-pretty text-text-2">{{ analysis.recovery }}</p>
            </div>
            <div v-if="analysis.raceOutlook" class="flex flex-col gap-1">
              <div class="text-[13px] font-semibold">Race outlook</div>
              <p class="max-w-[72ch] text-sm leading-normal text-pretty text-text-2">{{ analysis.raceOutlook }}</p>
            </div>
          </section>

          <div class="flex flex-wrap items-baseline justify-between gap-3 px-0.5 pt-2">
            <div class="flex items-baseline gap-2.5">
              <div class="text-base font-semibold">Proposed changes for next week</div>
              <div class="text-[13px] text-text-3" data-testid="coach-count">{{ propCount }}</div>
            </div>
            <button
              v-if="!coach.isApplied && coach.pendingCount > 0"
              type="button"
              class="text-[13px] font-semibold text-brand-text hover:underline"
              @click="coach.acceptAll()"
            >
              Accept all
            </button>
          </div>

          <p v-if="review.proposals.length === 0" class="rounded-xl border border-border bg-surface px-4.5 py-4 text-sm text-text-2">
            No changes suggested. Next week's plan fits how you're training.
          </p>

          <div
            v-for="row in proposals"
            :key="row.p.id"
            class="flex flex-wrap gap-3.5 rounded-xl border bg-surface px-4.5 py-4 transition-opacity"
            :class="[row.accepted ? 'border-brand-text/45' : 'border-border', row.dim ? 'opacity-50' : '']"
            :data-testid="`proposal-${row.p.id}`"
          >
            <div class="flex size-[34px] shrink-0 items-center justify-center rounded-[9px]" :class="row.iconCls">
              <component :is="row.icon" :size="17" />
            </div>
            <div class="flex min-w-[280px] flex-1 flex-col gap-1.5">
              <div class="text-base font-semibold text-pretty" :class="row.rejected ? 'line-through' : ''">{{ row.p.title }}</div>
              <div class="font-mono text-[12px] text-text-3">{{ row.change }}</div>
              <div class="max-w-[60ch] text-sm leading-normal text-pretty text-text-2">{{ row.p.reason }}</div>
              <div v-if="row.p.evidence.length" class="mt-0.5 flex flex-wrap gap-1.5">
                <span
                  v-for="c in row.p.evidence"
                  :key="c"
                  class="rounded-[5px] bg-surface-3 px-[7px] py-0.5 font-mono text-[11px] text-text-2"
                >{{ c }}</span>
              </div>
            </div>
            <div class="flex shrink-0 items-start">
              <template v-if="coach.isApplied">
                <span
                  class="mt-1.5 inline-flex items-center gap-1.5 text-[13px] font-semibold"
                  :class="row.accepted ? 'text-brand-text' : 'text-text-3'"
                >
                  <component :is="row.accepted ? Check : X" :size="14" />
                  {{ row.accepted ? 'Applied' : 'Not applied' }}
                </span>
              </template>
              <template v-else-if="row.decision">
                <div class="flex items-center gap-2.5 pt-1.5">
                  <span
                    class="inline-flex items-center gap-1.5 text-[13px] font-semibold"
                    :class="row.decision === 'accepted' ? 'text-brand-text' : 'text-text-3'"
                  >
                    <component :is="row.decision === 'accepted' ? Check : X" :size="14" />
                    {{ row.decision === 'accepted' ? 'Accepted' : 'Rejected' }}
                  </span>
                  <button type="button" class="text-[13px] text-text-3 hover:text-foreground" @click="coach.decide(row.p.id, null)">
                    Undo
                  </button>
                </div>
              </template>
              <div v-else class="flex gap-2">
                <button
                  type="button"
                  class="rounded-lg border border-border-strong px-3 py-1.5 text-[13px] font-semibold text-text-2 hover:text-foreground"
                  @click="coach.decide(row.p.id, 'rejected')"
                >
                  Reject
                </button>
                <button
                  type="button"
                  class="inline-flex items-center gap-1 rounded-lg bg-brand px-3.5 py-1.5 text-[13px] font-semibold text-brand-ink hover:brightness-110"
                  @click="coach.decide(row.p.id, 'accepted')"
                >
                  <Check :size="14" /> Accept
                </button>
              </div>
            </div>
          </div>
        </template>
      </div>

      <!-- Next week -->
      <aside
        v-if="plan && preview"
        class="sticky top-[84px] flex min-w-0 flex-[1_1_270px] flex-col gap-3.5 rounded-[14px] border border-border bg-surface p-5"
        data-testid="coach-week"
      >
        <div>
          <div class="text-base font-semibold">{{ stripTitle }}</div>
          <div class="text-[13px] text-text-3">{{ range(plan.from, plan.to) }} · {{ stripSub }}</div>
        </div>
        <div>
          <div v-for="d in preview.days" :key="d.date" class="flex gap-3 border-t border-border py-2">
            <div class="w-10 shrink-0 pt-1">
              <div class="text-[13px] font-semibold">{{ dow(d.date) }}</div>
              <div class="font-mono text-[11px] text-text-3">{{ monthDay(d.date) }}</div>
            </div>
            <div class="flex min-w-0 flex-1 flex-col gap-1.5">
              <div
                v-for="s in d.sessions"
                :key="s.id"
                class="flex items-center gap-2 rounded-lg border px-2 py-1.5"
                :class="s.note ? 'border-brand-text/40 bg-brand/8' : 'border-transparent bg-surface-2'"
              >
                <component :is="sessionIcon(s.sport)" :size="14" class="shrink-0" :class="sportText[s.sport] ?? 'text-text-2'" />
                <div class="min-w-0 flex-1">
                  <div class="truncate text-[13px] font-medium" :title="s.title">{{ s.title }}</div>
                  <div class="font-mono text-[11px] text-text-3">{{ sessionMeta(s) }}</div>
                </div>
                <span v-if="s.note" class="shrink-0 text-[11px] font-semibold text-brand-text">{{ s.note }}</span>
              </div>
              <div
                v-if="!d.sessions.length"
                class="px-2 py-1.5 text-[13px]"
                :class="d.newRest ? 'text-brand-text' : 'text-text-3'"
              >
                {{ d.newRest ? 'Rest day · new' : 'Rest day' }}
              </div>
            </div>
          </div>
        </div>
        <div class="grid grid-cols-2 gap-2.5 border-t border-border pt-3.5">
          <div>
            <div class="text-[12px] text-text-3">Planned load</div>
            <div class="mt-0.5 font-mono text-sm">{{ loadText }}</div>
          </div>
          <div>
            <div class="text-[12px] text-text-3">Rest days</div>
            <div class="mt-0.5 font-mono text-sm">{{ restText }}</div>
          </div>
        </div>
        <template v-if="!coach.isApplied">
          <button
            type="button"
            class="rounded-[10px] bg-brand px-3.5 py-2.5 text-sm font-semibold text-brand-ink transition"
            :class="canApply ? 'hover:brightness-110' : 'cursor-not-allowed opacity-40'"
            :disabled="!canApply"
            data-testid="coach-apply"
            @click="coach.apply()"
          >
            {{ applyLabel }}
          </button>
          <div class="text-center text-[12px] text-text-3">{{ applyHint }}</div>
        </template>
      </aside>
    </div>
  </AppShell>
</template>
