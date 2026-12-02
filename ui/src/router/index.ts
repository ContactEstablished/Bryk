import { createRouter, createWebHistory } from 'vue-router'
import HomeView from '@/views/HomeView.vue'
import { getWorkout } from '@/services/training'
import { activityTabs, additionalActivityTabs, selectionProps, workoutLocation } from '@/lib/workoutTabs'

const router = createRouter({
  history: createWebHistory(),
  scrollBehavior(to, from, savedPosition) {
    if (savedPosition) return savedPosition
    if (to.path.startsWith('/workouts/') && to.path !== from.path) return { top: 0 }
  },
  routes: [
    {
      path: '/',
      name: 'home',
      component: HomeView,
    },
    {
      path: '/coach',
      name: 'coach',
      component: () => import('@/views/CoachView.vue'),
    },
    {
      path: '/calendar',
      name: 'calendar',
      component: () => import('@/views/CalendarView.vue'),
    },
    {
      path: '/goals',
      name: 'goals',
      component: () => import('@/views/GoalsView.vue'),
    },
    {
      path: '/onboarding',
      name: 'onboarding',
      component: () => import('@/views/OnboardingView.vue'),
    },
    {
      path: '/profile',
      name: 'profile',
      component: () => import('@/views/ProfileView.vue'),
    },
    {
      path: '/training',
      name: 'training',
      component: () => import('@/views/TrainingView.vue'),
    },
    {
      path: '/plans',
      name: 'plans',
      component: () => import('@/views/PlansView.vue'),
    },
    {
      path: '/plans/:id',
      name: 'plan-detail',
      component: () => import('@/views/PlanDetailView.vue'),
    },
    {
      path: '/workouts',
      name: 'workouts',
      component: () => import('@/views/WorkoutsView.vue'),
    },
    {
      path: '/workouts/erg2',
      name: 'workouts-erg2',
      redirect: '/workouts/rowing',
    },
    {
      path: '/workouts/rowing',
      name: 'workouts-rowing',
      props: selectionProps,
      component: () => import('@/views/Erg2View.vue'),
    },
    {
      path: '/workouts/concept2',
      name: 'workouts-concept2',
      component: () => import('@/views/Erg2View.vue'),
      props: route => ({ ...selectionProps(route), allErgs: true }),
    },
    ...[...activityTabs, ...additionalActivityTabs].map(tab => ({
      path: '/workouts/' + tab.slug,
      name: 'workouts-' + tab.slug,
      component: () => import('@/views/SportWorkoutsView.vue'),
      props: (route: Parameters<typeof selectionProps>[0]) => ({ ...tab, ...selectionProps(route) }),
    })),
    {
      path: '/workouts/:id',
      name: 'workout-detail',
      component: () => import('@/views/WorkoutsView.vue'),
    },
    {
      path: '/connections',
      name: 'connections',
      component: () => import('@/views/ConnectionsView.vue'),
    },
    {
      path: '/zones',
      name: 'zones',
      component: () => import('@/views/ZonesView.vue'),
    },
    {
      path: '/sleep',
      name: 'sleep',
      redirect: '/vitals?tab=sleep',
    },
    {
      path: '/vitals',
      name: 'vitals',
      component: () => import('@/views/DailyVitalsView.vue'),
    },
    {
      path: '/progress',
      name: 'progress',
      component: () => import('@/views/ProgressView.vue'),
    },
  ],
})

// Calendar, imports, connections and saved links may know only the completed workout ID.
router.beforeEach(async to => {
  if (to.name !== 'workout-detail') return
  try {
    return workoutLocation(await getWorkout(String(to.params.id)))
  } catch {
    return { name: 'workouts', query: { unavailable: String(to.params.id) } }
  }
})

export default router
