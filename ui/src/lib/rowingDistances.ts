import type { ErgTimeline } from '@/services/erg2'
import { timelineIntervals } from './ergTimeline'

export const rowingDistances = [100, 500, 1000, 2000, 5000, 6000, 10000, 21097, 42195] as const
type Sample = { distance: number; time: number }

// On a piecewise-linear stroke trace, a fastest fixed-distance window starts
// or ends on a recorded stroke. Check both boundaries, including flat sections.
export function rowingTimes(data: ErgTimeline): (number | null)[] {
  const best = rowingDistances.map((): number | null => null)
  function consider(i: number, seconds: number) {
    if (seconds > 0 && seconds < (best[i] ?? Infinity)) best[i] = seconds
  }
  function score(samples: Sample[]) {
    if (samples.length < 2) return
    function at(distance: number, latest: boolean) {
      let lo = 0, hi = samples.length
      while (lo < hi) {
        const mid = (lo + hi) >>> 1
        if (samples[mid].distance < distance || (latest && samples[mid].distance === distance)) lo = mid + 1
        else hi = mid
      }
      const a = samples[Math.max(0, lo - 1)], b = samples[Math.min(samples.length - 1, lo)]
      if (a.distance === distance) return a.time
      if (b.distance === distance) return b.time
      return a.time + (b.time - a.time) * (distance - a.distance) / (b.distance - a.distance)
    }
    rowingDistances.forEach((meters, i) => {
      if (samples.at(-1)!.distance - samples[0].distance < meters) return
      for (const p of samples) {
        if (p.distance + meters <= samples.at(-1)!.distance) consider(i, at(p.distance + meters, false) - p.time)
        if (p.distance - meters >= samples[0].distance) consider(i, p.time - at(p.distance - meters, true))
      }
    })
  }
  if (data.strokes.length) for (const group of timelineIntervals(data, 'Rowing')) {
    let samples: Sample[] = []
    if (group[0]?.end > 0 && group[0].end <= 15) samples.push({ time: 0, distance: 0 })
    for (const p of group) {
      const prev = samples.at(-1)
      if (p.distance == null || (prev && (p.end - prev.time > 15 || p.distance < prev.distance))) {
        score(samples); samples = []
      }
      if (p.distance != null) samples.push({ time: p.end, distance: p.distance })
    }
    score(samples)
  }
  // Official exact-distance splits and uninterrupted whole results also qualify.
  for (const split of [...data.splits, ...(data.summary && !data.isInterval && !data.summary.workoutType?.toLowerCase().includes('interval') ? [data.summary] : [])]) {
    const i = rowingDistances.findIndex(m => m === split.distance)
    if (i >= 0 && split.time != null) consider(i, split.time / 10)
  }
  return best
}
