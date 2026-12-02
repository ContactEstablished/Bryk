import type { PlannedSport, PlannedWorkoutResponse } from '@/types/training'

// Today's planned sessions as the dashboard hero shows them: a one-line headline built from the
// session titles ("Long ride, then a brick run."), the legs in schedule order, totals, and which
// photo to use (the longest leg with a photo; ties keep schedule order).

export type HeroPhotoKey = 'Bike' | 'Run' | 'Swim' | 'Strength' | 'Yoga'

const NOUN: Record<string, string> = { Bike: 'ride', Run: 'run', Swim: 'swim', Strength: 'strength' }

/** "Bike - long endurance" → "long endurance"; titles without a "Sport - " prefix come back whole. */
export function descriptor(title: string): string {
  const m = /^\s*(swim|bike|run|strength|yoga|triathlon)\s*[-–—:]\s*(.+)$/i.exec(title)
  return (m ? m[2]! : title).trim()
}

/** One leg as a short phrase, lower-case: "long ride", "brick run", "bike intervals", "easy aerobic run". */
export function legPhrase(w: Pick<PlannedWorkoutResponse, 'sport' | 'title'>, joined: boolean): string {
  const d = descriptor(w.title).toLowerCase()
  const noun = NOUN[w.sport] ?? w.sport.toLowerCase()
  if (w.sport === 'Strength') return joined ? 'strength' : d
  if (/\bbrick\b/.test(d)) return `brick ${noun}`
  if (/^long\b/.test(d)) return `long ${noun}`
  if (/\b(easy|recovery|aerobic|tempo|steady|threshold|hill|hilly)\b/.test(d)) return `${d} ${noun}`
  return `${w.sport.toLowerCase()} ${d}`
}

const article = (p: string) => (/^[aeiou]/.test(p) ? 'an' : 'a')
const cap = (s: string) => s.charAt(0).toUpperCase() + s.slice(1)

/** "Long ride, then a brick run." · "Swim technique, then strength." · "Rest day." */
export function headline(legs: Pick<PlannedWorkoutResponse, 'sport' | 'title'>[]): string {
  if (!legs.length) return 'Rest day.'
  const multi = legs.length > 1
  const parts = legs.map((w) => legPhrase(w, multi))
  if (!multi) return `${cap(parts[0]!)}.`
  const withArticle = (p: string, w: Pick<PlannedWorkoutResponse, 'sport'>) =>
    w.sport === 'Strength' ? p : `${article(p)} ${p}`
  const head = cap(parts[0]!)
  const middle = parts.slice(1, -1).map((p, i) => withArticle(p, legs[i + 1]!))
  const last = withArticle(parts[parts.length - 1]!, legs[legs.length - 1]!)
  return [head, ...middle].join(', ') + `, then ${last}.`
}

/** The leg that picks the photo: longest planned duration among sports with a photo. */
export function photoSport(legs: Pick<PlannedWorkoutResponse, 'sport' | 'plannedDurationMinutes'>[]): HeroPhotoKey | null {
  let best: { sport: HeroPhotoKey; minutes: number } | null = null
  for (const w of legs) {
    const key = toPhotoKey(w.sport)
    if (!key) continue
    const minutes = w.plannedDurationMinutes ?? 0
    if (!best || minutes > best.minutes) best = { sport: key, minutes }
  }
  return best?.sport ?? null
}

function toPhotoKey(sport: PlannedSport | string): HeroPhotoKey | null {
  return sport === 'Bike' || sport === 'Run' || sport === 'Swim' || sport === 'Strength' || sport === 'Yoga'
    ? sport
    : null
}

/** "2h 45m", "40m", "0m". */
export function duration(minutes: number): string {
  const h = Math.floor(minutes / 60)
  const m = minutes % 60
  return [h ? `${h}h` : '', m ? `${m}m` : ''].filter(Boolean).join(' ') || '0m'
}

export interface HeroSummary {
  title: string
  minutes: number
  /** Null unless every leg has a load. */
  tss: number | null
  photo: HeroPhotoKey | null
}

export function summarize(legs: PlannedWorkoutResponse[]): HeroSummary {
  const minutes = legs.reduce((n, w) => n + (w.plannedDurationMinutes ?? 0), 0)
  const allLoads = legs.length > 0 && legs.every((w) => w.effectiveLoad != null)
  return {
    title: headline(legs),
    minutes,
    tss: allLoads ? Math.round(legs.reduce((n, w) => n + (w.effectiveLoad ?? 0), 0)) : null,
    photo: photoSport(legs),
  }
}

/** The athlete's local calendar date as YYYY-MM-DD. */
export function localTodayIso(now = new Date()): string {
  const y = now.getFullYear()
  const m = String(now.getMonth() + 1).padStart(2, '0')
  const d = String(now.getDate()).padStart(2, '0')
  return `${y}-${m}-${d}`
}
