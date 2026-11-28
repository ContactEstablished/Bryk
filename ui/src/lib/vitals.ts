// Shared presentation helpers for device vitals (Dashboard card, Calendar cells and day popover).

export function sleepScoreColor(score: number | null | undefined): string {
  if (score == null) return 'var(--text-4)'
  return score >= 80 ? 'var(--good-c)' : score >= 65 ? 'var(--brand)' : score >= 50 ? 'var(--z4)' : 'var(--bad-c)'
}

// Same bands, but readable as text on light surfaces (the brand lime is too pale for type).
export function sleepScoreTextColor(score: number | null | undefined): string {
  const c = sleepScoreColor(score)
  return c === 'var(--brand)' ? 'var(--brand-text)' : c
}

export function sleepScoreWord(score: number | null | undefined): string {
  if (score == null) return ''
  return score >= 85 ? 'Excellent' : score >= 75 ? 'Good' : score >= 60 ? 'Fair' : 'Poor'
}

// 7.02 -> "7h 01m"
export function sleepClock(hours: number | null | undefined): string {
  if (hours == null) return '—'
  const m = Math.round(hours * 60)
  return `${Math.floor(m / 60)}h ${String(m % 60).padStart(2, '0')}m`
}

// 8370 -> "8.4k", 950 -> "950"
export function compactSteps(steps: number): string {
  return steps >= 1000 ? `${(steps / 1000).toFixed(1)}k` : String(steps)
}
