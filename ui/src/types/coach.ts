import type { PlannedSport } from '@/types/training'

// Mirrors Bryk.Application.Coach.CoachModels. Dates are 'YYYY-MM-DD' (DateOnly).

export type CoachProposalType = 'move' | 'shorten' | 'extend' | 'remove' | 'swap'

export interface CoachYesterday {
  date: string
  sleepHours: number | null
  sleepHoursAvg: number | null
  hrvMs: number | null
  hrvAvg: number | null
  restingHr: number | null
  restingHrAvg: number | null
  soreness: number | null
  activity: string
}

export interface CoachThisWeek {
  from: string
  to: string
  sessionsPlanned: number
  sessionsDone: number
  cutShort: number
  missed: number
  unplanned: number
  actualLoad: number
  plannedLoadToDate: number
  missedSessions: string[]
  cutShortSessions: string[]
}

export interface CoachWeekLoad {
  weekStart: string
  actualLoad: number
  plannedLoad: number
}

export interface CoachSixWeeks {
  weeks: CoachWeekLoad[]
  ctlNow: number | null
  ctlChange: number | null
  atlNow: number | null
  tsbNow: number | null
  acwr: number | null
  acwrBand: 'low' | 'sweet-spot' | 'caution' | 'high' | null
}

export interface CoachEvidence {
  yesterday: CoachYesterday
  thisWeek: CoachThisWeek
  sixWeeks: CoachSixWeeks
}

export interface CoachPlanSession {
  id: string
  date: string
  sport: PlannedSport
  title: string
  durationMinutes: number | null
  load: number
}

export interface CoachPlanWeek {
  from: string
  to: string
  plannedLoad: number
  sessions: CoachPlanSession[]
}

export interface CoachProposal {
  id: string
  type: CoachProposalType
  plannedWorkoutId: string
  otherWorkoutId: string | null
  title: string
  sessionTitle: string
  sport: PlannedSport
  fromLabel: string
  toLabel: string
  newDate: string | null
  newDurationMinutes: number | null
  loadDelta: number
  reason: string
  evidence: string[]
}

export type CoachRecoveryCall = 'push' | 'steady' | 'ease off' | 'rest'

export interface CoachAnalysis {
  overview: string
  strengths: string[]
  workOn: string[]
  recoveryCall: CoachRecoveryCall | null
  recovery: string
  raceOutlook: string | null
}

export interface CoachReview {
  id: string
  generatedAtUtc: string
  model: string
  headline: string
  summary: string
  /** Null on reviews written before the analysis existed. */
  analysis?: CoachAnalysis | null
  evidence: CoachEvidence
  planWeek: CoachPlanWeek
  proposals: CoachProposal[]
  status: 'open' | 'applied'
  appliedAtUtc: string | null
  appliedProposalIds: string[]
  canUndo: boolean
}

export type CoachDecision = 'accepted' | 'rejected'
