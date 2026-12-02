import type { ErgTimeline } from '@/services/erg2'
import { paceWatts } from './ergTimeline'

// Durations are in PM tenths. Accumulate W × tenths before rounding for display.
interface Accumulator { energy: number; ticks: number; paceTicks: number }
const empty = (): Accumulator => ({ energy: 0, ticks: 0, paceTicks: 0 })
function add(a: Accumulator, watts: number, ticks: number, fromPace: boolean) {
  a.energy += watts * ticks
  a.ticks += ticks
  if (fromPace) a.paceTicks += ticks
}
function work(raw: number | null | undefined, a: Accumulator) {
  // Some results use 0 for missing work despite positive recorded stroke power.
  if (raw != null && raw >= 0 && (raw > 0 || a.energy === 0))
    return { value: raw, source: 'Logbook' }
  if (!a.ticks) return null
  return { value: a.energy / 600, source: 'Calculated over ' + (a.ticks / 10).toLocaleString() + ' s' }
}
export function workoutPower(data: ErgTimeline) {
  const total = empty()
  const splitData = data.splits.map(empty)
  const groups: typeof data.strokes[] = []
  for (const stroke of data.strokes) {
    if (stroke.t == null || stroke.t < 0) continue
    const group = groups.at(-1)
    if (!group || stroke.t < group.at(-1)!.t!) groups.push([stroke])
    else group.push(stroke)
  }
  const perInterval = !!data.isInterval && (groups.length === data.splits.length || !groups.length)
  let boundary = 0
  const windows = data.splits.map((s, index) => {
    const start = perInterval ? 0 : boundary
    boundary = s.time != null && s.time > 0 ? start + s.time : NaN
    return { start, end: boundary, group: perInterval ? index : 0 }
  })
  const aligned = groups.length <= 1 || perInterval
  const minutes = new Map<string, { group: number; start: number; end: number; a: Accumulator; official?: number }>()
  function bucket(group: number, start: number, limit: number) {
    const key = group + '/' + start
    let entry = minutes.get(key)
    if (!entry) {
      entry = { group, start, end: Math.min(start + 600, limit), a: empty() }
      minutes.set(key, entry)
    }
    return entry
  }
  groups.forEach((group, index) => {
    const last = group.at(-1)!.t!
    const declared = perInterval ? data.splits[index].time : groups.length === 1 ? data.summary?.time ?? windows.at(-1)?.end : null
    const limit = declared != null && Number.isFinite(declared) ? Math.max(last, declared) : last
    let previous = 0, splitIndex = perInterval ? index : 0
    for (const stroke of group) {
      const end = stroke.t!, start = previous
      previous = end
      const fromPace = stroke.watts == null
      const watts = stroke.watts ?? paceWatts(stroke.p == null ? null : stroke.p / 10)
      if (watts == null || !Number.isFinite(watts) || watts < 0 || end <= start || end - start > 150) continue
      add(total, watts, end - start, fromPace)
      for (let t = start; t < end;) {
        const minute = Math.floor(t / 600) * 600
        const next = Math.min(end, minute + 600)
        add(bucket(index, minute, limit).a, watts, next - t, fromPace)
        t = next
      }
      while (aligned && splitIndex < windows.length) {
        const w = windows[splitIndex]
        if (w.group !== index || !Number.isFinite(w.end)) break
        const overlap = Math.min(end, w.end) - Math.max(start, w.start)
        if (overlap > 0) add(splitData[splitIndex], watts, overlap, fromPace)
        if (end < w.end) break
        splitIndex++
      }
    }
  })
  // A reported total for an exactly aligned minute (or its actual final fraction)
  // supplies its mean directly. A longer split cannot establish power in each minute.
  windows.forEach((w, i) => {
    const raw = data.splits[i].wattminutesTotal
    const groupEnd = perInterval ? w.end : data.summary?.time ?? windows.at(-1)?.end
    if (!aligned || raw == null || raw < 0 || !Number.isFinite(w.end) || w.start % 600 !== 0 ||
      w.end <= w.start || w.end - w.start > 600 || (w.end - w.start < 600 && w.end !== groupEnd)) return
    const m = bucket(w.group, w.start, groupEnd ?? w.end)
    if (raw > 0 || m.a.energy === 0) {
      m.end = w.end
      m.official = raw
    }
  })
  const sessionTicks = data.summary?.time
  const sessionWork = data.summary?.wattminutesTotal
  if (!perInterval && groups.length <= 1 && sessionTicks != null && sessionTicks > 0 && sessionTicks <= 600 &&
    sessionWork != null && (sessionWork > 0 || (sessionWork === 0 && total.energy === 0))) {
    const minute = bucket(0, 0, sessionTicks)
    minute.end = sessionTicks
    minute.official = sessionWork
  }
  const splits = data.splits.map((s, i) => work(s.wattminutesTotal, splitData[i]))
  let summary = work(data.summary?.wattminutesTotal, total)
  if (summary?.source !== 'Logbook' && splits.length && splits.every(s => s?.source === 'Logbook') &&
    data.splits.reduce((sum, s) => sum + (s.time ?? 0), 0) === data.summary?.time) {
    summary = { value: splits.reduce((sum, s) => sum + s!.value, 0), source: 'Logbook splits' }
  }
  return { summary, splits, minutes: [...minutes.values()].sort((a,b) => a.group - b.group || a.start - b.start).map(m => ({
    group: m.group, start: m.start, end: m.end, covered: m.official == null ? m.a.ticks : m.end - m.start,
    watts: m.official == null ? m.a.energy / m.a.ticks : m.official * 600 / (m.end - m.start),
    source: m.official != null ? 'Logbook total' : m.a.paceTicks === 0 ? 'Stroke watts' :
      m.a.paceTicks === m.a.ticks ? 'Stroke pace' : 'Stroke watts + pace',
  })) }
}
