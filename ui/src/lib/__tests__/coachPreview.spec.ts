import { describe, expect, it } from 'vitest'
import { addDays, dow, previewWeek } from '@/lib/coachPreview'
import type { CoachPlanWeek, CoachProposal } from '@/types/coach'

const week: CoachPlanWeek = {
  from: '2026-11-30',
  to: '2026-12-06',
  plannedLoad: 200,
  sessions: [
    { id: 'a', date: '2026-11-30', sport: 'Swim', title: 'Swim — technique', durationMinutes: 40, load: 40 },
    { id: 'b', date: '2026-12-02', sport: 'Swim', title: 'Swim — endurance', durationMinutes: 40, load: 45 },
    { id: 'c', date: '2026-12-03', sport: 'Run', title: 'Run — intervals', durationMinutes: 50, load: 65 },
    { id: 'd', date: '2026-12-05', sport: 'Bike', title: 'Bike — long', durationMinutes: 150, load: 50 },
  ],
}

function proposal(o: Partial<CoachProposal> & Pick<CoachProposal, 'id' | 'type' | 'plannedWorkoutId'>): CoachProposal {
  return {
    otherWorkoutId: null,
    title: 't',
    sessionTitle: 's',
    sport: 'Run',
    fromLabel: '',
    toLabel: '',
    newDate: null,
    newDurationMinutes: null,
    loadDelta: 0,
    reason: '',
    evidence: [],
    ...o,
  }
}

const proposals = [
  proposal({ id: 'p1', type: 'swap', plannedWorkoutId: 'a', otherWorkoutId: 'b' }),
  proposal({ id: 'p2', type: 'shorten', plannedWorkoutId: 'c', newDurationMinutes: 35, loadDelta: -20 }),
  proposal({ id: 'p3', type: 'remove', plannedWorkoutId: 'd', loadDelta: -50 }),
  proposal({ id: 'p4', type: 'move', plannedWorkoutId: 'c', newDate: '2026-12-04' }),
]

const day = (p: ReturnType<typeof previewWeek>, iso: string) => p.days.find((d) => d.date === iso)!

describe('coachPreview helpers', () => {
  it('adds days across a month boundary and names the weekday', () => {
    expect(addDays('2026-11-30', 2)).toBe('2026-12-02')
    expect(dow('2026-11-30')).toBe('Mon')
  })
})

describe('previewWeek', () => {
  it('shows the plan unchanged when nothing is accepted', () => {
    const p = previewWeek(week, proposals, [])
    expect(p.changed).toBe(false)
    expect(p.days).toHaveLength(7)
    expect(p.load).toBe(200)
    expect(p.days.flatMap((d) => d.sessions).every((s) => s.note === '')).toBe(true)
    expect(p.restDays.map((d) => d.date)).toEqual(['2026-12-01', '2026-12-04', '2026-12-06'])
  })

  it('swaps two sessions and notes where each came from', () => {
    const p = previewWeek(week, proposals, ['p1'])
    expect(day(p, '2026-11-30').sessions.map((s) => [s.id, s.note])).toEqual([['b', 'From Wed']])
    expect(day(p, '2026-12-02').sessions.map((s) => [s.id, s.note])).toEqual([['a', 'From Mon']])
    expect(p.changed).toBe(true)
  })

  it('shortens a session and scales its load', () => {
    const p = previewWeek(week, proposals, ['p2'])
    const s = day(p, '2026-12-03').sessions[0]
    expect(s.durationMinutes).toBe(35)
    expect(s.note).toBe('−15 min')
    expect(p.load).toBe(180)
  })

  it('removes a session and marks the new rest day', () => {
    const p = previewWeek(week, proposals, ['p3'])
    const sat = day(p, '2026-12-05')
    expect(sat.sessions).toHaveLength(0)
    expect(sat.newRest).toBe(true)
    expect(day(p, '2026-12-01').newRest).toBe(false) // was already a rest day
    expect(p.load).toBe(150)
  })

  it('moves a session to a new day', () => {
    const p = previewWeek(week, proposals, ['p4'])
    expect(day(p, '2026-12-04').sessions.map((s) => [s.id, s.note])).toEqual([['c', 'From Thu']])
    expect(day(p, '2026-12-03').newRest).toBe(true)
  })

  it('does not mutate the input week', () => {
    previewWeek(week, proposals, ['p1', 'p2', 'p3'])
    expect(week.sessions[0].date).toBe('2026-11-30')
    expect(week.sessions[2].durationMinutes).toBe(50)
  })
})
