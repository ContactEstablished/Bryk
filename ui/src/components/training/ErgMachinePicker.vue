<script setup lang="ts">
import { computed, ref, watch } from 'vue'
import { MapPin } from 'lucide-vue-next'
import { apiFetch } from '@/services/api'
import type { ErgSession } from '@/services/erg2'
import { machines } from '@/lib/erg2'

type Machine = {id: string; name: string; location: string}
type Inventory = { machines: Machine[]; selected: string | null; monitorDetected: boolean }
const props = defineProps<{ session: ErgSession }>()
const info = ref<Inventory | null>(null)
const active = computed(() => info.value?.machines.find(m => m.id === info.value?.selected))
const editing = ref(false)
const choice = ref('')
const name = ref('')
const location = ref('')
const saving = ref(false)
const error = ref('')
const retry = ref(0)
const path = computed(() => '/connections/concept2/sessions/' + props.session.resultId + '/machine')
watch(() => [props.session.id, retry.value], async (_, __, cleanup) => {
  const controller = new AbortController()
  cleanup(() => controller.abort())
  info.value = null
  editing.value = false
  error.value = ''
  saving.value = false
  try {
    const result = await apiFetch<Inventory>(path.value + '?sport=' + props.session.sport, {signal: controller.signal})
    if (!controller.signal.aborted) info.value = result
  } catch { if (!controller.signal.aborted) error.value = 'Couldn’t load saved machines.' }
}, { immediate: true })
function pick(id: string) {
  choice.value = id
  const saved = info.value?.machines.find(m => m.id === id)
  name.value = saved?.name ?? ''
  location.value = saved?.location ?? ''
}
function open() { pick(active.value?.id ?? ''); editing.value = true; error.value = '' }
async function save() {
  const id = props.session.id
  saving.value = true
  error.value = ''
  try {
    const result = await apiFetch<Inventory>(path.value, {method:'PUT', body:JSON.stringify({
      sport: props.session.sport, machineId: choice.value || null, name: name.value.trim(), location: location.value.trim(),
    })})
    if (props.session.id === id) { info.value = result; editing.value = false }
  } catch { if (props.session.id === id) error.value = 'Couldn’t save this machine. Try again.' }
  finally { if (props.session.id === id) saving.value = false }
}
</script>
<template>
  <section class="my-4 border-b border-border pb-4 text-sm" aria-label="Workout machine">
    <div v-if="info" class="flex flex-wrap items-center gap-2">
      <MapPin :size="16" aria-hidden="true" /><strong>{{ active?.name ?? machines[session.sport] }}</strong>
      <span v-if="active?.location" class="text-muted-foreground">{{ active.location }}</span>
      <button v-if="!editing" class="ml-2 underline underline-offset-4" @click="open">{{ active ? 'Edit machine' : 'Name this machine' }}</button>
    </div>
    <form v-if="editing && info" class="mt-3 grid max-w-2xl gap-3 sm:grid-cols-3" @submit.prevent="save">
      <p class="text-xs text-muted-foreground sm:col-span-3">{{ info.monitorDetected ? 'Workouts with this monitor share the saved name and location.' : 'Choose a machine for this workout or add a new one.' }}</p>
      <label>Saved machine<select :value="choice" @change="pick(($event.target as HTMLSelectElement).value)">
        <option value="">Add a new machine</option><option v-for="m in info.machines" :key="m.id" :value="m.id">{{ m.name }}{{ m.location ? ' · ' + m.location : '' }}</option>
      </select></label>
      <label>Machine name<input v-model="name" required maxlength="80" placeholder="Home RowErg" /></label>
      <label>Location (optional)<input v-model="location" maxlength="120" placeholder="Garage" /></label>
      <div class="flex items-center gap-4 sm:col-span-3"><button class="rounded bg-primary px-3 py-1.5 text-primary-foreground" :disabled="saving || !name.trim()">Save machine</button>
        <button type="button" :disabled="saving" @click="editing=false; error=''">Cancel</button></div>
    </form>
    <p v-if="error" role="status">{{ error }} <button v-if="!info" class="underline" @click="retry++">Retry</button></p>
  </section>
</template>
<style scoped>
label { font-size: .75rem; }
input,select { display: block; width: 100%; color: var(--foreground); background: var(--background); margin-top: .25rem; border: 1px solid var(--border); border-radius: .45rem; padding: .45rem; }
</style>
