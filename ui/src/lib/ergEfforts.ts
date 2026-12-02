import type { ErgPoint } from './ergTimeline'

export interface ErgEffort { meters: number; start: number; interval: number; seconds: number }
type Sample = { time: number; distance: number }

// Distance is piecewise linear between consecutive stroke observations. A window's
// maximum occurs when its start or end meets a sample. Check both sets of boundaries.
export function bestEfforts(intervals: ErgPoint[][]): (ErgEffort | null)[] {
  const durations = [60, 300]
  const best: (ErgEffort | null)[] = [null, null]
  function score(samples: Sample[], interval: number) {
    if (samples.length < 2) return
    const first = samples[0].time, last = samples[samples.length - 1].time
    function distanceAt(time: number) {
      let lo = 0, hi = samples.length - 1
      while (lo + 1 < hi) {
        const mid = (lo + hi) >>> 1
        if (samples[mid].time <= time) lo = mid
        else hi = mid
      }
      const a = samples[lo], b = samples[hi]
      return a.distance + (b.distance - a.distance) * (time - a.time) / (b.time - a.time)
    }
    durations.forEach((seconds, index) => {
      if (last - first < seconds) return
      for (const sample of samples) {
        for (const start of [sample.time, sample.time - seconds]) {
          if (start < first || start + seconds > last) continue
          const meters = distanceAt(start + seconds) - distanceAt(start)
          if (meters > (best[index]?.meters ?? 0)) best[index] = { meters, start, interval, seconds }
        }
      }
    })
  }
  intervals.forEach((points, interval) => {
    let samples: Sample[] = []
    for (const point of points) {
      const previous = samples.at(-1)
      if (point.distance == null || (previous && (point.end < previous.time || point.distance < previous.distance || point.end - previous.time > 15))) {
        score(samples, interval)
        samples = []
      }
      if (point.distance != null) {
        const sample = { time: point.end, distance: point.distance }
        if (samples.at(-1)?.time === point.end) samples[samples.length - 1] = sample
        else samples.push(sample)
      }
    }
    score(samples, interval)
  })
  return best
}
