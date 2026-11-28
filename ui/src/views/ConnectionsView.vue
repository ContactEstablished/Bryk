<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import {
  CheckCircle2,
  Link2,
  Loader2,
  RefreshCw,
  Terminal,
} from "lucide-vue-next";
import AppShell from "@/components/layout/AppShell.vue";
import { Button } from "@/components/ui/button";
import { ApiError } from "@/services/api";
import { getConnections, syncGarmin } from "@/services/connections";
import type {
  ConnectionProvider,
  ConnectionSyncResponse,
} from "@/types/connections";

const providers = ref<ConnectionProvider[] | null>(null);
const loadError = ref<string | null>(null);
const syncing = ref(false);
const syncResult = ref<ConnectionSyncResponse | null>(null);
const syncError = ref<string | null>(null);
const showSetup = ref(false);

// Brand tiles: the company's own icon from /public/brands, with a monogram fallback if it fails to load.
const brand: Record<
  string,
  { mark: string; bg: string; fg: string; logo?: string }
> = {
  garmin: { mark: "G", bg: "#007CC3", fg: "#fff", logo: "/brands/garmin.png" },
  strava: { mark: "S", bg: "#FC4C02", fg: "#fff", logo: "/brands/strava.png" },
  "apple-health": {
    mark: "♥",
    bg: "#FF2D55",
    fg: "#fff",
    logo: "/brands/apple-health.svg",
  },
  whoop: { mark: "W", bg: "#111", fg: "#fff", logo: "/brands/whoop.svg" },
  coros: { mark: "C", bg: "#E10600", fg: "#fff", logo: "/brands/coros.png" },
  amazfit: {
    mark: "A",
    bg: "#F5A623",
    fg: "#111",
    logo: "/brands/amazfit.svg",
  },
  trainingpeaks: {
    mark: "TP",
    bg: "#1C75BC",
    fg: "#fff",
    logo: "/brands/trainingpeaks.png",
  },
  polar: { mark: "P", bg: "#D50032", fg: "#fff", logo: "/brands/polar.png" },
  suunto: { mark: "S", bg: "#2B2B2B", fg: "#fff", logo: "/brands/suunto.png" },
  wahoo: { mark: "W", bg: "#1E90FF", fg: "#fff", logo: "/brands/wahoo.svg" },
  zwift: { mark: "Z", bg: "#FC6719", fg: "#fff", logo: "/brands/zwift.png" },
  oura: { mark: "O", bg: "#3A3A3A", fg: "#E8E0D0", logo: "/brands/oura.png" },
};

const broken = ref(new Set<string>());
const logoOf = (key: string) =>
  broken.value.has(key) ? undefined : brand[key]?.logo;
function onLogoError(key: string) {
  broken.value = new Set(broken.value).add(key);
}

const live = computed(
  () => providers.value?.filter((p) => p.status !== "coming_soon") ?? [],
);
const soon = computed(
  () => providers.value?.filter((p) => p.status === "coming_soon") ?? [],
);

async function load() {
  loadError.value = null;
  try {
    providers.value = (await getConnections()).providers;
  } catch {
    loadError.value = "Could not load connections.";
    providers.value = [];
  }
}

async function onSync() {
  syncing.value = true;
  syncError.value = null;
  syncResult.value = null;
  try {
    syncResult.value = await syncGarmin(7);
    await load();
  } catch (err) {
    syncError.value =
      err instanceof ApiError && err.status === 409
        ? "Garmin is not connected yet. Run the one-time sign-in below."
        : "Sync failed. Check that Garmin Connect is reachable and try again.";
  } finally {
    syncing.value = false;
  }
}

function relative(iso: string | null): string {
  if (!iso) return "never";
  const then = new Date(iso.endsWith("Z") ? iso : `${iso}Z`).getTime();
  const mins = Math.round((Date.now() - then) / 60000);
  if (mins < 1) return "just now";
  if (mins < 60) return `${mins} min ago`;
  const hrs = Math.round(mins / 60);
  if (hrs < 24) return `${hrs} h ago`;
  return new Date(then).toLocaleDateString(undefined, {
    month: "short",
    day: "numeric",
  });
}

function when(local: string | null): string {
  if (!local) return "";
  const d = new Date(local.replace(" ", "T"));
  return d.toLocaleDateString(undefined, {
    weekday: "short",
    month: "short",
    day: "numeric",
  });
}

onMounted(load);
</script>

<template>
  <AppShell
    title="Connections"
    subtitle="Devices & platforms that feed your training data"
  >
    <div class="mx-auto w-full max-w-5xl space-y-8">
      <p v-if="!providers" class="text-sm text-muted-foreground">Loading…</p>
      <p v-if="loadError" class="text-sm text-bad">{{ loadError }}</p>

      <!-- Live integrations -->
      <section v-if="live.length" class="space-y-3">
        <h2 class="eyebrow">Live</h2>
        <div
          v-for="p in live"
          :key="p.key"
          class="card-surface p-6"
          :data-testid="`provider-${p.key}`"
        >
          <div class="flex flex-wrap items-start gap-4">
            <img
              v-if="logoOf(p.key)"
              :src="logoOf(p.key)"
              :alt="`${p.name} logo`"
              class="size-12 shrink-0 rounded-xl object-cover ring-1 ring-border"
              :data-testid="`provider-logo-${p.key}`"
              @error="onLogoError(p.key)"
            />
            <div
              v-else
              class="flex size-12 shrink-0 items-center justify-center rounded-xl text-lg font-bold"
              :style="{ background: brand[p.key]?.bg, color: brand[p.key]?.fg }"
            >
              {{ brand[p.key]?.mark ?? p.name[0] }}
            </div>
            <div class="min-w-0 flex-1">
              <div class="flex flex-wrap items-center gap-2">
                <h3 class="text-base font-semibold">{{ p.name }}</h3>
                <span
                  v-if="p.status === 'connected'"
                  class="inline-flex items-center gap-1 rounded-full border border-good/40 bg-good/10 px-2 py-0.5 text-[11px] font-medium text-good"
                >
                  <CheckCircle2 :size="11" /> Connected
                </span>
                <span
                  v-else
                  class="rounded-full border border-border-strong px-2 py-0.5 text-[11px] font-medium text-muted-foreground"
                >
                  Not connected
                </span>
              </div>
              <p class="mt-1 text-sm text-muted-foreground">
                {{ p.description }}
              </p>
              <p class="mt-2 font-mono text-[11px] text-muted-foreground">
                <template v-if="p.accountName">{{ p.accountName }} · </template>
                {{ p.importedActivities }} activities imported · last sync
                {{ relative(p.lastSyncedAtUtc) }}
              </p>
              <div class="mt-3 flex flex-wrap gap-1.5">
                <span
                  v-for="d in p.dataTypes"
                  :key="d"
                  class="rounded-md bg-raised px-2 py-0.5 font-mono text-[10px] text-subtle"
                  >{{ d }}</span
                >
              </div>
            </div>
            <div class="flex shrink-0 flex-col items-end gap-2">
              <Button
                v-if="p.status === 'connected'"
                type="button"
                size="sm"
                :disabled="syncing"
                @click="onSync"
              >
                <Loader2 v-if="syncing" :size="14" class="animate-spin" />
                <RefreshCw v-else :size="14" />
                {{ syncing ? "Syncing…" : "Sync last 7 days" }}
              </Button>
              <Button
                v-else
                type="button"
                size="sm"
                @click="showSetup = !showSetup"
              >
                <Link2 :size="14" /> Connect
              </Button>
            </div>
          </div>

          <!-- One-time sign-in instructions (demo bridge; official OAuth replaces this) -->
          <div
            v-if="p.status !== 'connected' && showSetup"
            class="mt-4 rounded-lg border border-border-strong bg-raised p-4 text-sm"
          >
            <p class="flex items-center gap-2 font-medium">
              <Terminal :size="14" /> One-time Garmin sign-in
            </p>
            <p class="mt-1 text-muted-foreground">
              Run this on the server and sign in with your Garmin account. Your
              password goes to Garmin only; Bryk keeps just the access token
              Garmin issues.
            </p>
            <pre
              class="mt-2 overflow-x-auto rounded-md bg-background p-3 font-mono text-[12px]"
            >
pwsh scripts/garmin/Connect-Garmin.ps1</pre>
            <Button
              type="button"
              size="sm"
              variant="outline"
              class="mt-3"
              @click="load"
              >I've signed in</Button
            >
          </div>

          <p
            v-if="p.statusMessage && p.status !== 'connected'"
            class="mt-3 font-mono text-[11px] text-warn"
          >
            {{ p.statusMessage }}
          </p>
          <p v-if="syncError" class="mt-3 text-sm text-bad">{{ syncError }}</p>

          <!-- Sync result -->
          <div v-if="syncResult" class="mt-4 border-t border-border pt-4">
            <p class="text-sm">
              <span class="font-semibold text-good"
                >{{ syncResult.imported }} imported</span
              >
              <span class="text-muted-foreground">
                · {{ syncResult.skipped }} already in Bryk</span
              >
              <span v-if="syncResult.failed" class="text-warn">
                · {{ syncResult.failed }} skipped (unsupported)</span
              >
            </p>
            <ul class="mt-2 space-y-1">
              <li
                v-for="a in syncResult.activities"
                :key="a.externalId"
                class="flex items-center gap-3 font-mono text-[11px]"
              >
                <span class="w-24 shrink-0 text-muted-foreground">{{
                  when(a.startTimeLocal)
                }}</span>
                <span class="min-w-0 flex-1 truncate text-foreground">{{
                  a.name ?? a.type
                }}</span>
                <RouterLink
                  v-if="a.workoutId"
                  :to="`/workouts/${a.workoutId}`"
                  class="shrink-0 text-primary-hi hover:underline"
                  >{{ a.message }}</RouterLink
                >
                <span
                  v-else
                  class="shrink-0"
                  :class="
                    a.outcome === 'failed'
                      ? 'text-warn'
                      : 'text-muted-foreground'
                  "
                  >{{ a.message }}</span
                >
              </li>
            </ul>
          </div>
        </div>
      </section>

      <!-- Roadmap integrations -->
      <section v-if="soon.length" class="space-y-3">
        <div class="flex items-baseline justify-between">
          <h2 class="eyebrow">Coming soon</h2>
          <span class="font-mono text-[11px] text-muted-foreground"
            >{{ soon.length }} integrations in progress</span
          >
        </div>
        <div class="grid grid-cols-1 gap-3 sm:grid-cols-2 lg:grid-cols-3">
          <div
            v-for="p in soon"
            :key="p.key"
            class="card-surface flex flex-col p-5"
            :data-testid="`provider-${p.key}`"
          >
            <div class="flex items-center gap-3">
              <img
                v-if="logoOf(p.key)"
                :src="logoOf(p.key)"
                :alt="`${p.name} logo`"
                class="size-10 shrink-0 rounded-lg object-cover ring-1 ring-border"
                :data-testid="`provider-logo-${p.key}`"
                @error="onLogoError(p.key)"
              />
              <div
                v-else
                class="flex size-10 shrink-0 items-center justify-center rounded-lg text-sm font-bold"
                :style="{
                  background: brand[p.key]?.bg,
                  color: brand[p.key]?.fg,
                }"
              >
                {{ brand[p.key]?.mark ?? p.name[0] }}
              </div>
              <div class="min-w-0">
                <h3 class="truncate text-sm font-semibold">{{ p.name }}</h3>
                <p class="text-[11px] font-medium text-muted-foreground">
                  {{ p.category }}
                </p>
              </div>
            </div>
            <p class="mt-3 flex-1 text-[13px] text-muted-foreground">
              {{ p.description }}
            </p>
            <div class="mt-3 flex items-center justify-between">
              <div class="flex flex-wrap gap-1">
                <span
                  v-for="d in p.dataTypes.slice(0, 3)"
                  :key="d"
                  class="rounded-md bg-raised px-1.5 py-0.5 font-mono text-[10px] text-subtle"
                  >{{ d }}</span
                >
              </div>
              <span
                class="shrink-0 rounded-full border border-border-strong px-2 py-0.5 text-[11px] font-medium text-faint"
                >Soon</span
              >
            </div>
          </div>
        </div>
      </section>
    </div>
  </AppShell>
</template>
