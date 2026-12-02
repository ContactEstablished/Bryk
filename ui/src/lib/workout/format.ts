// Formatting shared by the workout detail visuals.

/** 754 → "12:34", 3725 → "1:02:05". */
export function clock(totalSeconds: number): string {
  const s = Math.max(0, Math.round(totalSeconds))
  const h = Math.floor(s / 3600)
  const m = Math.floor((s % 3600) / 60)
  const sec = s % 60
  return h > 0 ? `${h}:${String(m).padStart(2, '0')}:${String(sec).padStart(2, '0')}` : `${m}:${String(sec).padStart(2, '0')}`
}

/** Short duration label for curve axes: 5s, 1m, 20m, 1h, 1h30. */
export function shortDuration(seconds: number): string {
  if (seconds < 60) return `${seconds}s`
  if (seconds < 3600) return `${Math.round(seconds / 60)}m`
  const h = Math.floor(seconds / 3600)
  const m = Math.round((seconds % 3600) / 60)
  return m ? `${h}h${String(m).padStart(2, '0')}` : `${h}h`
}

/** Speed in m/s as the sport reads it: bike km/h, run min/km, swim min/100m. */
export function speedLabel(sport: string, mps: number | null | undefined): { value: string; unit: string } {
  if (mps == null || mps <= 0.05) return { value: '—', unit: '' }
  if (sport === 'Bike') return { value: (mps * 3.6).toFixed(1), unit: 'km/h' }
  if (sport === 'Swim') return { value: clock(100 / mps), unit: '/100m' }
  if (sport === 'Rowing' || sport === 'SkiErg') return { value: clock(500 / mps), unit: '/500m' }
  return { value: clock(1000 / mps), unit: '/km' }
}

/** Pace bound (s per km or s per 100 m) → "4:15". */
export function paceClock(sec: number): string {
  return clock(sec)
}
