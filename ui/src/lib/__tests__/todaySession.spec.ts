import { describe, expect, it } from 'vitest'
import { duration, headline, photoSport, summarize } from '@/lib/todaySession'
import type { PlannedWorkoutResponse } from '@/types/training'

function pw(sport: PlannedWorkoutResponse['sport'], title: string, minutes: number | null, load: number | null = null): PlannedWorkoutResponse {
  return {
    id: title,
    trainingPlanId: 'p',
    sport,
    scheduledDate: '2026-11-28',
    title,
    description: null,
    plannedDurationMinutes: minutes,
    plannedLoad: null,
    effectiveLoad: load,
  }
}

describe('todaySession', () => {
  it('builds the brick headline from the session titles', () => {
    expect(headline([pw('Bike', 'Bike - long endurance', 145), pw('Run', 'Run - brick off the bike', 20)])).toBe(
      'Long ride, then a brick run.',
    )
  })

  it('handles single sessions, strength and an "an" article', () => {
    expect(headline([pw('Run', 'Run - long', 75)])).toBe('Long run.')
    expect(headline([pw('Bike', 'Bike - intervals', 60)])).toBe('Bike intervals.')
    expect(headline([pw('Strength', 'Strength - core & posterior chain', 40)])).toBe('Core & posterior chain.')
    expect(headline([pw('Swim', 'Swim - technique', 40), pw('Strength', 'Strength - core', 40)])).toBe(
      'Swim technique, then strength.',
    )
    expect(headline([pw('Swim', 'Swim - endurance', 45), pw('Run', 'Run - easy aerobic', 40)])).toBe(
      'Swim endurance, then an easy aerobic run.',
    )
    expect(headline([])).toBe('Rest day.')
  })

  it('picks the photo from the longest leg, ties keeping schedule order', () => {
    expect(photoSport([pw('Bike', 'b', 145), pw('Run', 'r', 20)])).toBe('Bike')
    expect(photoSport([pw('Swim', 's', 40), pw('Strength', 'st', 40)])).toBe('Swim')
    expect(photoSport([pw('Triathlon', 't', 90)])).toBeNull()
  })

  it('totals duration and TSS, and drops TSS when any leg has no load', () => {
    expect(summarize([pw('Bike', 'b', 145, 140), pw('Run', 'r', 20, 25)])).toMatchObject({ minutes: 165, tss: 165 })
    expect(summarize([pw('Bike', 'b', 145, 140), pw('Run', 'r', 20)]).tss).toBeNull()
    expect(duration(165)).toBe('2h 45m')
    expect(duration(40)).toBe('40m')
    expect(duration(120)).toBe('2h')
  })
})
