<script setup lang="ts">
import { Button } from '@/components/ui/button'
import type { PageSize } from '@/composables/useTablePages'

defineProps<{ offset: number; shown: number; total: number }>()
const size = defineModel<PageSize>('size', { required: true })
const page = defineModel<number>('page', { required: true })
</script>

<template>
  <div class="flex flex-wrap items-center justify-between gap-3 border-t border-border px-4 py-3">
    <label class="flex items-center gap-2 whitespace-nowrap text-xs text-muted-foreground">Rows per page
      <select v-model="size" class="min-h-9 w-auto rounded-lg border border-border bg-background px-2 text-sm text-foreground">
        <option v-for="count in [10, 50, 100]" :key="count" :value="count">{{ count }}</option>
        <option value="all">All</option>
      </select>
    </label>
    <div class="flex items-center gap-3">
      <span aria-live="polite" class="text-xs text-muted-foreground">{{ offset + 1 }}–{{ offset + shown }} of {{ total }}</span>
      <template v-if="shown < total">
        <Button variant="outline" size="sm" :disabled="page === 1" @click="page--">Previous</Button>
        <Button variant="outline" size="sm" :disabled="offset + shown >= total" @click="page++">Next</Button>
      </template>
    </div>
  </div>
</template>
