import type { ErgSport, ErgTimeline } from '@/services/erg2'

export interface ErgPoint {
  start: number
  end: number
  pace: number | null
  power: number | null
  rate: number | null
  hr: number | null
  distance: number | null
}

const positive = (value: number | null | undefined) => value != null && value > 0 ? value : null

export const paceDistance = (sport: ErgSport) => sport === 'Bike' ? 1000 : 500
export const paceSeconds = (seconds: number | null, meters: number | null, sport: ErgSport) =>
  seconds && seconds > 0 && meters && meters > 0 ? seconds * paceDistance(sport) / meters : null
// Concept2 uses the same equivalent power at a given 500 m row/ski or 1000 m bike split.
export const paceWatts = (pace: number | null) => pace && pace > 0 ? 2.8 * (500 / pace) ** 3 : null

export function timelineIntervals(data: ErgTimeline, sport: ErgSport): ErgPoint[][] {
  if (data.strokes.length) {
    const groups: ErgPoint[][] = []
    let current: ErgPoint[] = []
    for (const stroke of data.strokes) {
      if (stroke.t == null || stroke.t < 0) continue
      const time = stroke.t / 10
      // Concept2 restarts its clock at each work interval.
      if (!current.length || time < current[current.length - 1].end) {
        current = []
        groups.push(current)
      }
      const pace = stroke.p && stroke.p > 0 ? stroke.p / 10 : null
      current.push({ start: time, end: time, pace, power: stroke.watts ?? paceWatts(pace),
        rate: positive(stroke.spm), hr: positive(stroke.hr),
        distance: stroke.d != null && stroke.d >= 0 ? stroke.d / 10 : null })
    }
    return groups
  }
  const splits: ErgPoint[] = []
  let start = 0
  let totalDistance: number | null = 0
  for (const split of data.splits) {
    if (split.time == null || split.time <= 0) break
    const seconds = split.time / 10
    totalDistance = totalDistance != null && split.distance != null ? totalDistance + split.distance : null
    const pace = paceSeconds(seconds, split.distance, sport)
    splits.push({ start, end: start + seconds, pace, power: paceWatts(pace),
      rate: positive(split.strokeRate), hr: positive(split.heartRate?.average), distance: totalDistance })
    start += seconds
  }
  return splits.length ? [splits] : []
}
