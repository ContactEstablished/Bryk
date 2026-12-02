<template>
  <nav aria-label="Workout views" class="mb-5 flex flex-wrap gap-x-4 border-b border-border">
    <RouterLink v-for="tab in tabs" :key="tab.to" :to="tab.to"
      class="flex min-h-10 items-center whitespace-nowrap border-b-2 border-transparent px-1 text-sm font-medium text-muted-foreground hover:text-foreground"
      exact-active-class="workout-tab-active">{{ tab.label }}</RouterLink>
  </nav>
</template>

<script setup lang="ts">
import { computed } from 'vue'
import { useRoute } from 'vue-router'
import { additionalActivityTabs, workoutTabs } from '@/lib/workoutTabs'
const route = useRoute()
const tabs = computed(() => [...workoutTabs, ...additionalActivityTabs
  .filter(tab => route?.path === '/workouts/' + tab.slug)
  .map(tab => ({ label: tab.title, to: '/workouts/' + tab.slug }))])
</script>

<style scoped>
.workout-tab-active { border-color: var(--primary); color: var(--foreground); }
</style>
