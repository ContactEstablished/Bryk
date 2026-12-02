<script setup lang="ts">
import { computed, onMounted } from 'vue'
import { useProfileStore } from '@/stores/profile'
import { machines } from '@/lib/erg2'
import { clock } from '@/lib/workout/format'
import { paceDistance, paceSeconds, timelineIntervals } from '@/lib/ergTimeline'
import type { ErgSession, ErgTimeline } from '@/services/erg2'
import man from '@/assets/workout-heroes/row-man.webp'
import woman from '@/assets/workout-heroes/row-woman.webp'

const props = defineProps<{ session: ErgSession; data: ErgTimeline | null }>()
const profile = useProfileStore()
onMounted(() => { if (!profile.required && !profile.loadingRequired) void profile.loadRequired() })
const portrait = computed(() => props.session.sport !== 'Rowing' ? null :
  profile.required?.gender === 'Male' ? man : profile.required?.gender === 'Female' ? woman : null)
const pace = computed(() => paceSeconds(props.session.seconds, props.session.meters, props.session.sport))
const series = computed(() => {
  if (!props.data) return []
  const groups = timelineIntervals(props.data, props.session.sport)
  const duration = groups.reduce((sum, g) => sum + (g.at(-1)?.end ?? 0), 0)
  if (!duration) return []
  const split = !props.data.strokes.length
  return (['power','rate','hr'] as const).flatMap(key => {
    let min = Infinity, max = -Infinity
    for (const g of groups) for (const p of g) if (p[key] != null) {
      min = Math.min(min, p[key]); max = Math.max(max, p[key])
    }
    if (!Number.isFinite(min)) return []
    let path = '', offset = 0
    for (const g of groups) {
      let last: number | null = null
      for (const p of g) {
        const v = p[key]
        if (v == null) { last=null; continue }
        const x = (time: number) => ((offset + time) * 600 / duration).toFixed(2)
        const y = (max === min ? 25 : 46 - 42 * (v-min)/(max-min)).toFixed(2)
        if (split) path += 'M'+x(p.start)+','+y+'H'+x(p.end)
        else path += (last == null || p.end-last>15 ? 'M':'L')+x(p.end)+','+y
        last = p.end
      }
      offset += g.at(-1)?.end ?? 0
    }
    const [label, unit, color] = key==='power' ? ['Power','W','#55daca'] :
      key==='hr' ? ['Heart rate','bpm','#ff8b93'] : [props.session.sport==='Bike' ? 'Cadence':'Stroke rate',props.session.sport==='Bike' ? 'rpm':'spm','#e8b961']
    return [{key,label,unit,color,path,min: Math.round(min),max:Math.round(max),duration}]
  })
})
</script>
<template>
  <section class="overview" aria-label="Workout overview">
    <img v-if="portrait" alt="" :src="portrait" class="portrait" />
    <div class="content"><p class="text-xs tracking-wide text-slate-300">{{ session.date }} · {{ machines[session.sport] }}</p>
      <h3 class="mt-1 text-2xl font-semibold">Workout overview</h3>
      <dl class="my-4 flex flex-wrap gap-x-7 gap-y-2">
        <div v-if="session.meters != null"><dt>Distance</dt><dd>{{ session.meters.toLocaleString() }} <small>m</small></dd></div>
        <div v-if="session.seconds != null"><dt>Work time</dt><dd>{{ clock(session.seconds) }}</dd></div>
        <div v-if="pace != null"><dt>Average pace</dt><dd>{{ clock(pace) }} <small>/{{ paceDistance(session.sport) }} m</small></dd></div>
      </dl>
      <div v-if="series.length" class="max-w-lg border-t border-white/20 pt-3">
        <figure v-for="s in series" :key="s.key" class="trace">
          <figcaption>{{ s.label }}<small>{{ s.min === s.max ? s.min : s.min+'–'+s.max }} {{ s.unit }}</small></figcaption>
          <svg viewBox="0 0 600 50" preserveAspectRatio="none" role="img" :aria-label="s.label+' over work time'"><path :d="s.path" :stroke="s.color" stroke-width="1.6" vector-effect="non-scaling-stroke" fill="none"/></svg>
        </figure>
        <p class="mt-1 flex justify-between pl-24 text-[10px] text-slate-300"><span>0:00</span><span>Work time · {{ clock(series[0].duration) }}</span></p>
      </div>
    </div>
  </section>
</template>
<style scoped>
.overview { position:relative; isolation:isolate; overflow:hidden; background:linear-gradient(115deg,#112527,#162123 65%,#244143); border-radius:.8rem; color:#fff; }
.portrait { position:absolute; right:0; top:0; height:100%; width:51%; object-fit:cover; object-position:50% 48%; opacity:.66; mask-image:linear-gradient(to right,transparent,#000 36%); z-index:-1; }
.content { padding:clamp(1rem,3vw,2rem); width:72%; }
dt,.trace small { color:#ccd7d7; font-size:.7rem; } dd { font-size:clamp(1.15rem,2.4vw,1.7rem); font-variant-numeric:tabular-nums; font-weight:600; } dd small { font-size:.7rem; }
.trace { display:grid; grid-template-columns:6rem 1fr; align-items:center; }
.trace figcaption {font-size:.75rem;} .trace small {display:block;} .trace svg {width:100%;height:2rem; border-bottom:1px solid #ffffff1c;}
@media (max-width:640px){ .content{width:100%;} .portrait{width:62%;opacity:.23;} }
</style>
