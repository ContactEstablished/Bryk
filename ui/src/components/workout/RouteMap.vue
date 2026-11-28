<script setup lang="ts">
import { onBeforeUnmount, onMounted, ref, watch } from 'vue'
import L from 'leaflet'
import 'leaflet/dist/leaflet.css'
import { useTheme } from '@/composables/useTheme'

// The workout's route on real streets (CARTO basemap, follows the theme), coloured by heart-rate zone,
// with start/finish pins, numbered split markers and a dot that follows the chart cursor.
const props = defineProps<{
  route: [number, number][]
  /** [lat, lng] per sample, parallel to `zones`. */
  positions: [number, number][] | null
  /** HR zone (1-5) per sample; colours the line. */
  zones: number[] | null
  /** Sample indices where each split ends, for the numbered markers. */
  splitAt?: number[]
  hoverIndex: number | null
}>()

const el = ref<HTMLDivElement | null>(null)
const { theme } = useTheme()
let map: L.Map | null = null
let tiles: L.TileLayer | null = null
let cursor: L.CircleMarker | null = null

// Esri's muted canvas basemaps (no key needed): a grey base plus a separate label layer, light or dark.
const ESRI = 'https://server.arcgisonline.com/ArcGIS/rest/services/Canvas'
const tileUrl = (t: string, layer: 'Base' | 'Reference') =>
  `${ESRI}/World_${t === 'light' ? 'Light' : 'Dark'}_Gray_${layer}/MapServer/tile/{z}/{y}/{x}`

let labels: L.TileLayer | null = null

function setTiles() {
  if (!map) return
  tiles?.remove()
  labels?.remove()
  tiles = L.tileLayer(tileUrl(theme.value, 'Base'), {
    maxZoom: 17,
    maxNativeZoom: 16,
    attribution: 'Tiles &copy; Esri &mdash; Esri, HERE, Garmin, &copy; OpenStreetMap contributors',
  }).addTo(map)
  labels = L.tileLayer(tileUrl(theme.value, 'Reference'), { maxZoom: 17, maxNativeZoom: 16, pane: 'labels' }).addTo(map)
}

function draw() {
  if (!map || props.route.length < 2) return
  const line = L.polyline(props.route, { className: 'route-glow', interactive: false }).addTo(map)
  L.polyline(props.route, { className: 'route-base', interactive: false }).addTo(map)

  // Zone-coloured segments, merged into runs of the same zone.
  const pos = props.positions
  const z = props.zones
  if (pos && z && pos.length === z.length) {
    let start = 0
    for (let i = 1; i <= pos.length; i++) {
      if (i === pos.length || z[i] !== z[start]) {
        const seg = pos.slice(start, Math.min(i + 1, pos.length))
        if (seg.length > 1) L.polyline(seg, { className: `route-z route-z${z[start]}`, interactive: false }).addTo(map)
        start = i
      }
    }
  }

  for (const [n, i] of (props.splitAt ?? []).entries()) {
    const p = pos?.[i]
    if (!p) continue
    L.marker(p, {
      interactive: false,
      icon: L.divIcon({ className: 'split-pin', html: `<span>${n + 1}</span>`, iconSize: [18, 18] }),
    }).addTo(map)
  }

  const first = props.route[0]
  const last = props.route[props.route.length - 1]
  const loop = map.distance(first, last) < 60
  L.marker(first, { icon: L.divIcon({ className: 'route-pin route-pin-start', iconSize: [14, 14] }), interactive: false }).addTo(map)
  if (!loop) {
    L.marker(last, { icon: L.divIcon({ className: 'route-pin route-pin-end', iconSize: [14, 14] }), interactive: false }).addTo(map)
  }

  cursor = L.circleMarker(first, { radius: 7, className: 'route-cursor', interactive: false })
  map.fitBounds(line.getBounds(), { padding: [28, 28] })
}

onMounted(() => {
  if (!el.value) return
  map = L.map(el.value, { scrollWheelZoom: false, maxZoom: 17, zoomControl: true, attributionControl: true, zoomSnap: 0.25 })
  map.zoomControl.setPosition('topright')
  const pane = map.createPane('labels')
  pane.style.zIndex = '350'
  pane.style.pointerEvents = 'none'
  map.attributionControl.setPrefix(false)
  setTiles()
  draw()
})

watch(theme, setTiles)

watch(
  () => props.hoverIndex,
  (i) => {
    if (!map || !cursor) return
    const p = i == null ? null : props.positions?.[i]
    if (!p) {
      cursor.remove()
      return
    }
    cursor.setLatLng(p)
    if (!map.hasLayer(cursor)) cursor.addTo(map)
  },
)

onBeforeUnmount(() => {
  map?.remove()
  map = null
})
</script>

<template>
  <div ref="el" class="route-map h-full w-full" data-testid="route-map" />
</template>

<style>
.route-map {
  background: var(--surface-2);
  font-family: inherit;
}
.route-map .leaflet-control-attribution {
  background: color-mix(in oklch, var(--surface) 80%, transparent);
  color: var(--text-3);
  font-size: 10px;
}
.route-map .leaflet-control-attribution a {
  color: var(--text-2);
}
.route-map .leaflet-bar {
  border: 1px solid var(--line-strong);
  box-shadow: none;
}
.route-map .leaflet-bar a {
  background: var(--surface);
  color: var(--text);
  border-bottom-color: var(--line);
}
.route-map .leaflet-bar a:hover {
  background: var(--surface-2);
}
.route-glow {
  stroke: var(--brand);
  stroke-width: 14;
  stroke-opacity: 0.16;
  stroke-linecap: round;
  stroke-linejoin: round;
  fill: none;
}
.route-base {
  stroke: var(--text);
  stroke-width: 6;
  stroke-opacity: 0.35;
  stroke-linecap: round;
  stroke-linejoin: round;
  fill: none;
}
.route-z {
  stroke-width: 3.5;
  stroke-linecap: round;
  stroke-linejoin: round;
  fill: none;
}
.route-z1 { stroke: var(--z1); }
.route-z2 { stroke: var(--z2); }
.route-z3 { stroke: var(--z3); }
.route-z4 { stroke: var(--z4); }
.route-z5 { stroke: var(--z5); }
.route-cursor {
  fill: var(--brand);
  fill-opacity: 1;
  stroke: var(--brand-ink);
  stroke-width: 2.5;
}
.route-pin {
  border-radius: 9999px;
  border: 2.5px solid var(--surface);
  box-shadow: 0 0 0 1.5px var(--text-3);
}
.route-pin-start { background: var(--good-c); }
.route-pin-end { background: var(--bad-c); }
.split-pin span {
  display: grid;
  place-items: center;
  width: 18px;
  height: 18px;
  border-radius: 9999px;
  background: var(--surface);
  color: var(--text);
  border: 1px solid var(--line-strong);
  font: 600 9.5px/1 var(--font-mono, monospace);
}
</style>
