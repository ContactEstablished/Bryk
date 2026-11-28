import type { InjectionKey } from 'vue'
import type { Ref } from 'vue'
import type { DragRescheduleContext } from './useDragReschedule'
import type { WellnessEntryResponse } from '@/types/wellness'

export const DRAG_RESCHEDULE_KEY = Symbol() as InjectionKey<DragRescheduleContext>

// Daily wellness/device vitals for the visible calendar window, keyed by 'YYYY-MM-DD'.
export const CALENDAR_VITALS_KEY = Symbol() as InjectionKey<Ref<Map<string, WellnessEntryResponse>>>
