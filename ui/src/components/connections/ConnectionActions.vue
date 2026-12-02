<script setup lang="ts">
import { Link2, Loader2, RefreshCw, Unlink } from 'lucide-vue-next'
import { Button } from '@/components/ui/button'

defineProps<{
  provider: 'whoop' | 'garmin' | 'concept2'
  connected: boolean
  connectDisabled?: boolean
  syncing: boolean
  disconnecting: boolean
}>()
defineEmits<{ connect: []; disconnect: []; sync: [] }>()
</script>

<template>
  <div
    class="flex min-w-32 shrink-0 flex-col gap-2"
  >
    <Button
      v-if="connected"
      type="button"
      size="lg"
      variant="destructive"
      class="rounded-lg border-destructive/40 px-3.5 font-semibold"
      :disabled="syncing || disconnecting"
      :data-testid="`${provider}-disconnect`"
      @click="$emit('disconnect')"
    >
      <Loader2 v-if="disconnecting" :size="14" class="animate-spin" />
      <Unlink v-else :size="14" />
      {{ disconnecting ? "Disconnecting…" : "Disconnect" }}
    </Button>
    <Button
      v-else
      type="button"
      size="lg"
      variant="secondary"
      class="rounded-lg bg-brand px-3.5 font-semibold text-brand-ink hover:bg-brand hover:brightness-110"
      :disabled="connectDisabled"
      :data-testid="`${provider}-connect`"
      @click="$emit('connect')"
    >
      <Link2 :size="14" /> Connect
    </Button>
    <Button
      v-if="connected"
      type="button"
      variant="outline"
      :disabled="syncing || disconnecting"
      :data-testid="`${provider}-sync`"
      @click="$emit('sync')"
    >
      <Loader2 v-if="syncing" :size="14" class="animate-spin" />
      <RefreshCw v-else :size="14" />
      {{ syncing ? "Syncing…" : "Sync last 7 days" }}
    </Button>
  </div>
</template>
