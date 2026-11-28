import type { CoachPlanSession, CoachPlanWeek, CoachProposal } from '@/types/coach'

export interface PreviewSession extends CoachPlanSession {
  note: string // '' when unchanged; 'From Thu', '−15 min', …
}

export interface PreviewDay {
  date: string
  sessions: PreviewSession[]
  newRest: boolean // was a training day, is a rest day after the accepted changes
}

export interface WeekPreview {
  days: PreviewDay[]
  load: number
  restDays: PreviewDay[]
  changed: boolean
}

const DOW = ['Sun', 'Mon', 'Tue', 'Wed', 'Thu', 'Fri', 'Sat']

export function parseDate(iso: string): Date {
  const [y, m, d] = iso.split('-').map(Number)
  return new Date(Date.UTC(y, m - 1, d))
}

export function isoDate(d: Date): string {
  return d.toISOString().slice(0, 10)
}

export function addDays(iso: string, n: number): string {
  const d = parseDate(iso)
  d.setUTCDate(d.getUTCDate() + n)
  return isoDate(d)
}

export function dow(iso: string): string {
  return DOW[parseDate(iso).getUTCDay()]
}

/** The plan week as it would look with `acceptedIds` applied. Mirrors CoachService.ApplyAsync. */
export function previewWeek(week: CoachPlanWeek, proposals: CoachProposal[], acceptedIds: string[]): WeekPreview {
  const sessions = new Map<string, PreviewSession>(week.sessions.map((s) => [s.id, { ...s, note: '' }]))
  const accepted = proposals.filter((p) => acceptedIds.includes(p.id))

  for (const p of accepted) {
    const s = sessions.get(p.plannedWorkoutId)
    if (!s) continue
    switch (p.type) {
      case 'move':
        if (p.newDate) {
          s.note = `From ${dow(s.date)}`
          s.date = p.newDate
        }
        break
      case 'shorten':
      case 'extend':
        if (p.newDurationMinutes != null) {
          const diff = p.newDurationMinutes - (s.durationMinutes ?? p.newDurationMinutes)
          s.note = `${diff > 0 ? '+' : '−'}${Math.abs(diff)} min`
          s.durationMinutes = p.newDurationMinutes
          s.load = Math.max(0, s.load + p.loadDelta)
        }
        break
      case 'remove':
        sessions.delete(s.id)
        break
      case 'swap': {
        const o = p.otherWorkoutId ? sessions.get(p.otherWorkoutId) : undefined
        if (!o) break
        s.note = `From ${dow(s.date)}`
        o.note = `From ${dow(o.date)}`
        ;[s.date, o.date] = [o.date, s.date]
        break
      }
    }
  }

  const before = new Set(week.sessions.map((s) => s.date))
  const days: PreviewDay[] = []
  for (let i = 0; i < 7; i++) {
    const date = addDays(week.from, i)
    const list = [...sessions.values()].filter((s) => s.date === date)
    days.push({ date, sessions: list, newRest: list.length === 0 && before.has(date) })
  }

  return {
    days,
    load: [...sessions.values()].reduce((a, s) => a + s.load, 0),
    restDays: days.filter((d) => d.sessions.length === 0),
    changed: accepted.length > 0,
  }
}
