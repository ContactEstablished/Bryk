<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { useRoute } from 'vue-router'
import {
  Home,
  Activity,
  TrendingUp,
  Target,
  User,
  Gauge,
  HeartPulse,
  CalendarDays,
  CalendarRange,
  Cable,
  Moon,
  Sun,
  Sparkles,
  type LucideIcon,
} from 'lucide-vue-next'
import { useProfileStore } from '@/stores/profile'
import { useCoachStore } from '@/stores/coach'
import { useTheme, type Theme } from '@/composables/useTheme'

interface NavItem {
  icon: LucideIcon
  label: string
  // Navigable items carry a route target + name; inert items omit both.
  to?: string
  routeName?: string
  badge?: () => number
}

const route = useRoute()
const profileStore = useProfileStore()
const coachStore = useCoachStore()
const { theme, setTheme } = useTheme()
const themes: { value: Theme; label: string; icon: LucideIcon }[] = [
  { value: 'dark', label: 'Dark', icon: Moon },
  { value: 'light', label: 'Soft light', icon: Sun },
]

onMounted(() => {
  if (!profileStore.required) void profileStore.loadRequired()
  void coachStore.load()
})

const trainItems: NavItem[] = [
  { icon: Home, label: 'Dashboard', to: '/', routeName: 'home' },
  { icon: HeartPulse, label: 'Daily Vitals', to: '/vitals', routeName: 'vitals' },
  { icon: Sparkles, label: 'Coach', to: '/coach', routeName: 'coach', badge: () => coachStore.pendingCount },
  { icon: Gauge, label: 'Zones', to: '/zones', routeName: 'zones' },
  { icon: CalendarRange, label: 'Training', to: '/plans', routeName: 'plans' },
  { icon: CalendarDays, label: 'Calendar', to: '/calendar', routeName: 'calendar' },
  { icon: Activity, label: 'Workouts', to: '/workouts', routeName: 'workouts' },
  { icon: TrendingUp, label: 'Progress', to: '/progress', routeName: 'progress' },
  { icon: Target, label: 'Goals', to: '/goals', routeName: 'goals' },
]

const accountItems: NavItem[] = [
  { icon: User, label: 'Profile', to: '/profile', routeName: 'profile' },
  { icon: Cable, label: 'Connections', to: '/connections', routeName: 'connections' },
]

// The mobile tab bar only shows navigable destinations.
const mobileItems = [...trainItems, ...accountItems].filter((i) => i.to != null)

const initials = computed(() => {
  const name = profileStore.required?.name?.trim()
  if (!name) return '—'
  const parts = name.split(/\s+/)
  const first = parts[0]?.[0] ?? ''
  const last = parts.length > 1 ? (parts[parts.length - 1][0] ?? '') : ''
  return (first + last).toUpperCase()
})

function isActive(item: NavItem): boolean {
  if (item.routeName === 'workouts' && route.path.startsWith('/workouts/')) return true
  return item.routeName != null && route.name === item.routeName
}

const itemBase =
  'group relative flex w-full items-center gap-3 rounded-[10px] border border-transparent px-3 py-2 text-sm font-medium transition-colors duration-[120ms]'

function itemClass(item: NavItem): string {
  if (isActive(item))
    return 'bg-surface-2 text-foreground'
  if (item.to) return 'text-subtle hover:bg-muted hover:text-foreground'
  return 'text-faint'
}

function iconClass(item: NavItem): string {
  return isActive(item) ? 'text-brand-text' : 'text-muted-foreground'
}
</script>

<template>
  <!-- Desktop sidebar -->
  <aside
    class="sticky top-0 hidden h-screen flex-col gap-0.5 border-r border-sidebar-border bg-sidebar px-3 py-5 md:flex"
  >
    <!-- Brand -->
    <div class="flex items-center gap-3 px-3 pb-4">
      <div
        class="flex size-[30px] items-center justify-center rounded-lg bg-brand text-sm font-extrabold tracking-[-0.04em] text-brand-ink"
      >
        B
      </div>
      <span class="text-[17px] font-bold tracking-[-0.03em] text-foreground">Bryk</span>
      <span
        class="ml-auto rounded border border-border-strong px-1.5 py-0.5 text-[11px] font-medium text-muted-foreground"
      >
        PRO
      </span>
    </div>

    <!-- Theme switcher -->
    <div class="mx-1 mb-2 grid grid-cols-2 gap-0.5 rounded-[10px] bg-surface-2 p-0.5" role="group" aria-label="Theme">
      <button
        v-for="t in themes"
        :key="t.value"
        type="button"
        class="flex items-center justify-center gap-1.5 rounded-lg px-2 py-1.5 text-[12px] font-medium transition-colors"
        :class="theme === t.value ? 'bg-surface-3 text-foreground' : 'text-muted-foreground hover:text-foreground'"
        :aria-pressed="theme === t.value"
        @click="setTheme(t.value)"
      >
        <component :is="t.icon" :size="13" /> {{ t.label }}
      </button>
    </div>

    <!-- TRAIN section -->
    <h2 class="eyebrow px-3 pt-3 pb-1 text-faint">Train</h2>
    <nav class="flex flex-col gap-0.5">
      <template v-for="item in trainItems" :key="item.label">
        <RouterLink
          v-if="item.to"
          :to="item.to"
          :class="[itemBase, itemClass(item)]"
          :aria-current="isActive(item) ? 'page' : undefined"
        >
          <component :is="item.icon" :size="16" :class="iconClass(item)" />
          <span>{{ item.label }}</span>
          <span
            v-if="item.badge && item.badge() > 0"
            class="ml-auto min-w-5 rounded-full bg-brand px-1.5 text-center text-[11px] leading-5 font-semibold text-brand-ink"
            :data-testid="`nav-badge-${item.routeName}`"
          >
            {{ item.badge() }}
          </span>
        </RouterLink>
        <div v-else :class="[itemBase, itemClass(item)]">
          <component :is="item.icon" :size="16" class="text-faint" />
          <span>{{ item.label }}</span>
          <span
            class="ml-auto rounded border border-border px-1 py-px text-[11px] font-medium text-faint"
          >
            soon
          </span>
        </div>
      </template>
    </nav>

    <!-- ACCOUNT section -->
    <h2 class="eyebrow px-3 pt-3 pb-1 text-faint">Account</h2>
    <nav class="flex flex-col gap-0.5">
      <RouterLink
        v-for="item in accountItems"
        :key="item.label"
        :to="item.to!"
        :class="[itemBase, itemClass(item)]"
        :aria-current="isActive(item) ? 'page' : undefined"
      >
        <component :is="item.icon" :size="16" :class="iconClass(item)" />
        <span>{{ item.label }}</span>
      </RouterLink>
    </nav>

    <!-- Athlete footer -->
    <div class="mt-auto flex items-center gap-3 border-t border-sidebar-border px-3 pt-3">
      <div
        class="flex size-8 items-center justify-center rounded-full border border-border-strong bg-surface-3 text-[11px] font-bold text-subtle"
      >
        {{ initials }}
      </div>
      <div class="flex min-w-0 flex-col">
        <span class="truncate text-[13px] font-semibold text-foreground">
          {{ profileStore.required?.name ?? 'Athlete' }}
        </span>
        <span class="text-[11px] text-muted-foreground">
          {{ profileStore.required?.methodology ?? 'Athlete' }}
        </span>
      </div>
    </div>
  </aside>

  <!-- Mobile bottom tab bar -->
  <nav
    class="fixed inset-x-0 bottom-0 z-40 flex justify-around border-t border-border bg-background/90 px-2 py-2 backdrop-blur-xl md:hidden"
  >
    <RouterLink
      v-for="item in mobileItems"
      :key="item.label"
      :to="item.to!"
      class="flex flex-col items-center gap-0.5 rounded-lg px-3 py-1 text-[10px] font-medium transition-colors duration-[120ms]"
      :class="isActive(item) ? 'text-primary-hi' : 'text-muted-foreground'"
      :aria-current="isActive(item) ? 'page' : undefined"
    >
      <component :is="item.icon" :size="18" />
      <span>{{ item.label }}</span>
    </RouterLink>
  </nav>
</template>
