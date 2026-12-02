import gold from '@/assets/rowing-medals/gold-medal.svg'
import silver from '@/assets/rowing-medals/silver-medal.svg'
import bronze from '@/assets/rowing-medals/bronze-medal.svg'
import { rowingDistances } from './rowingDistances'
import type { ErgSession } from '@/services/erg2'

export const medals = [
  { name: 'Gold', image: gold }, { name: 'Silver', image: silver }, { name: 'Bronze', image: bronze },
] as const

export function formatRowDistance(meters: number) {
  if (meters === 21097) return 'Half marathon'
  if (meters === 42195) return 'Marathon'
  return meters < 1000 ? meters + ' m' : meters / 1000 + ' km'
}

export function rankRowingEfforts(sessions: ErgSession[], times: Map<string, (number | null)[]>) {
  return rowingDistances.map((_, index) => sessions.flatMap(session => {
    const seconds = times.get(session.id)?.[index]
    return seconds == null ? [] : [{ session, seconds }]
  }).sort((a, b) => a.seconds - b.seconds || a.session.start.localeCompare(b.session.start)).slice(0, 3))
}

export type RowMedal = { image: string; label: string; distanceTag: string }

export function logbookMedals(leaders: ReturnType<typeof rankRowingEfforts>) {
  const result = new Map<string, RowMedal>()
  medals.forEach((medal, rank) => {
    for (let index = leaders.length - 1; index >= 0; index--) {
      const entry = leaders[index][rank]
      if (!entry) continue
      const meters = rowingDistances[index]
      const label = medal.name + ' · ' + formatRowDistance(meters)
      const previous = result.get(entry.session.id)
      if (previous) previous.label += ', ' + label
      else result.set(entry.session.id, {
        image: medal.image, label,
        distanceTag: meters < 1000 ? String(meters) : Number((meters / 1000).toFixed(1)) + 'k',
      })
    }
  })
  return result
}
