<script setup lang="ts">
import { computed, onMounted, ref } from "vue";
import { useRoute, useRouter } from "vue-router";
import {
  CheckCircle2,
  Terminal,
} from "lucide-vue-next";
import ConnectionActions from "@/components/connections/ConnectionActions.vue";
import AppShell from "@/components/layout/AppShell.vue";
import { Button } from "@/components/ui/button";
import { ApiError } from "@/services/api";
import {
  concept2AuthorizeUrl,
  disconnectConcept2,
  getConcept2Status,
  syncConcept2,
  type Concept2Status,
  disconnectGarmin,
  disconnectWhoop,
  getConnections,
  getWhoopStatus,
  syncGarmin,
  syncWhoop,
  whoopAuthorizeUrl,
} from "@/services/connections";
import type {
  ConnectionProvider,
  ConnectionSyncResponse,
  WhoopStatus,
  WhoopSyncResponse,
} from "@/types/connections";

const providers = ref<ConnectionProvider[] | null>(null);
const loadError = ref<string | null>(null);
const syncing = ref(false);
const garminDisconnecting = ref(false);
const stakeholderDemo = import.meta.env.VITE_STAKEHOLDER_DEMO === "true";
const syncResult = ref<ConnectionSyncResponse | null>(null);
const syncError = ref<string | null>(null);
const showSetup = ref(false);

// WHOOP: real OAuth. Its card status comes from the API's WHOOP endpoints, not the catalogue.
const route = useRoute();
const router = useRouter();
const concept2 = ref<Concept2Status | null>(null);
const concept2Busy = ref<"sync" | "disconnect" | null>(null);
const concept2Message = ref("");
const concept2Result = ref<ConnectionSyncResponse | null>(null);
const whoop = ref<WhoopStatus | null>(null);
const whoopSyncing = ref(false);
const whoopDisconnecting = ref(false);
const whoopResult = ref<WhoopSyncResponse | null>(null);
const whoopError = ref<string | null>(null);
const whoopNotice = ref<{ ok: boolean; text: string } | null>(null);

const whoopReasons: Record<string, string> = {
  access_denied: "You declined access on WHOOP's screen.",
  invalid_state: "The sign-in link expired. Try Connect again.",
  token_exchange_failed: "WHOOP didn't accept the sign-in. Try Connect again.",
};

// Brand tiles: the company's own icon from /public/brands, with a monogram fallback if it fails to load.
const brand: Record<
  string,
  { mark: string; bg: string; fg: string; logo?: string }
> = {
  concept2: { mark: "C2", bg: "#000", fg: "#B8BE14", logo: "/brands/concept2.svg" },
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
  () => (providers.value ?? [])
    .filter((p) => p.status !== "coming_soon")
    .sort((a, b) => Number(b.key === "whoop") - Number(a.key === "whoop")),
);
const soon = computed(
  () => providers.value?.filter((p) => p.status === "coming_soon") ?? [],
);

async function load() {
  loadError.value = null;
  try {
    const [list, status, logbook] = await Promise.all([
      getConnections(),
      getWhoopStatus().catch(() => null),
      getConcept2Status().catch(() => null),
    ]);
    whoop.value = status;
    concept2.value = logbook;
    providers.value = list.providers.map((p) => {
      if (p.key === "concept2") return {
        ...p, status: logbook?.connected ? "connected" : "available",
        statusMessage: !logbook ? "Could not check your Logbook connection." :
          logbook.configured ? null : "Concept2 app setup is incomplete.",
      };
      return p.key === "whoop" && status ? withWhoop(p, status) : p;
    });
  } catch {
    loadError.value = "Could not load connections.";
    providers.value = [];
  }
}

function withWhoop(p: ConnectionProvider, s: WhoopStatus): ConnectionProvider {
  return {
    ...p,
    description:
      "Recovery, HRV, resting heart rate, sleep and strain feed your Daily Vitals; WHOOP-tracked workouts land on your calendar.",
    dataTypes: ["Recovery", "HRV", "Resting HR", "Sleep", "Calories", "Workouts"],
    status: s.connected ? "connected" : "available",
    accountName: s.accountName,
    statusMessage: s.configured
      ? s.statusMessage
      : "WHOOP app keys aren't set on the API yet (Whoop:ClientId / ClientSecret / RedirectUri).",
  };
}

function connectConcept2() {
  window.location.assign(concept2AuthorizeUrl);
}

async function actOnConcept2(action: "sync" | "disconnect") {
  if (concept2Busy.value) return;
  concept2Busy.value = action;
  concept2Message.value = "";
  concept2Result.value = null;
  try {
    if (action === "sync") concept2Result.value = await syncConcept2();
    else await disconnectConcept2();
    await load();
  } catch {
    concept2Message.value = action === "sync" ? "Could not sync Concept2. Try again or reconnect your Logbook." : "Could not disconnect Concept2.";
  } finally {
    concept2Busy.value = null;
  }
}

function connectWhoop() {
  window.location.href = whoopAuthorizeUrl;
}

async function onWhoopSync() {
  whoopSyncing.value = true;
  whoopError.value = null;
  whoopResult.value = null;
  try {
    whoopResult.value = await syncWhoop(7);
    await load();
  } catch (err) {
    whoopError.value =
      err instanceof ApiError && err.status === 409
        ? "WHOOP is not connected. Click Connect to sign in."
        : "Sync failed. WHOOP may be unreachable; try again in a minute.";
  } finally {
    whoopSyncing.value = false;
  }
}

async function onWhoopDisconnect() {
  if (whoopDisconnecting.value || whoopSyncing.value) return;
  whoopDisconnecting.value = true;
  whoopError.value = null;
  try {
    await disconnectWhoop();
    whoopResult.value = null;
    whoopNotice.value = null;
    await load();
  } catch {
    whoopError.value = "Could not disconnect WHOOP.";
  } finally {
    whoopDisconnecting.value = false;
  }
}

function fmt(n: number | null, digits = 0, unit = ""): string {
  return n === null ? "–" : `${n.toFixed(digits)}${unit}`;
}

async function onGarminDisconnect() {
  if (garminDisconnecting.value || syncing.value) return;
  garminDisconnecting.value = true;
  syncError.value = null;
  try {
    await disconnectGarmin();
    syncResult.value = null;
    showSetup.value = false;
    await load();
  } catch {
    syncError.value = "Could not disconnect Garmin.";
  } finally {
    garminDisconnecting.value = false;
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
// Back from WHOOP's consent screen: /connections?whoop=connected | error&reason=…
onMounted(() => {
  const logbook = route.query.concept2;
  if (typeof logbook === "string") {
    const messages: Record<string, string> = {
      connected: "Concept2 connected. Select Sync last 7 days to import your workouts.",
      denied: "Concept2 access was declined.",
      invalid_state: "This sign-in link expired. Select Connect to start again.",
    };
    concept2Message.value = messages[logbook] ?? "Concept2 could not complete sign-in. Try connecting again.";
    const { concept2: _flag, ...rest } = route.query;
    router.replace({ query: rest });
  }
  const flag = route.query.whoop;
  if (flag === "connected") {
    whoopNotice.value = { ok: true, text: "WHOOP connected. Pull your last 7 days with Sync." };
  } else if (flag === "error") {
    const reason = String(route.query.reason ?? "");
    whoopNotice.value = {
      ok: false,
      text: whoopReasons[reason] ?? `WHOOP connection failed (${reason || "unknown"}).`,
    };
  }
  if (flag) router.replace({ query: {} });
});
</script>

<template>
  <AppShell
    title="Connections"
    subtitle="Devices & platforms that feed your training data"
  >
    <div class="mx-auto w-full max-w-5xl space-y-8">
      <p v-if="!providers" class="text-sm text-muted-foreground">Loading…</p>
      <p v-if="loadError" class="text-sm text-bad">{{ loadError }}</p>
      <p
        v-if="whoopNotice"
        class="rounded-lg border px-4 py-3 text-sm"
        :class="
          whoopNotice.ok
            ? 'border-good/40 bg-good/10 text-good'
            : 'border-bad/40 bg-bad/10 text-bad'
        "
        data-testid="whoop-notice"
      >
        {{ whoopNotice.text }}
      </p>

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
              <p
                v-if="p.key === 'whoop'"
                class="mt-2 font-mono text-[11px] text-muted-foreground"
              >
                <template v-if="p.accountName">{{ p.accountName }} · </template>
                {{
                  p.status === "connected"
                    ? "signed in with WHOOP"
                    : "sign in with your WHOOP account"
                }}
              </p>
              <p v-else-if="p.key === 'garmin'" class="mt-2 font-mono text-[11px] text-muted-foreground">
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
            <ConnectionActions
              v-if="p.key === 'whoop'"
              provider="whoop"
              :connected="!!whoop?.connected"
              :connect-disabled="!whoop?.configured"
              :syncing="whoopSyncing"
              :disconnecting="whoopDisconnecting"
              @connect="connectWhoop"
              @disconnect="onWhoopDisconnect"
              @sync="onWhoopSync"
            />
            <ConnectionActions
              v-else-if="p.key === 'concept2'"
              provider="concept2"
              :connected="!!concept2?.connected"
              :connect-disabled="!concept2?.configured"
              :syncing="concept2Busy === 'sync'"
              :disconnecting="concept2Busy === 'disconnect'"
              @connect="connectConcept2"
              @disconnect="actOnConcept2('disconnect')"
              @sync="actOnConcept2('sync')"
            />
            <ConnectionActions
              v-else-if="p.key === 'garmin'"
              provider="garmin"
              :connected="p.status === 'connected'"
              :syncing="syncing"
              :disconnecting="garminDisconnecting"
              @connect="showSetup = !showSetup"
              @disconnect="onGarminDisconnect"
              @sync="onSync"
            />
          </div>

          <!-- One-time sign-in instructions (demo bridge; official OAuth replaces this) -->
          <div
            v-if="p.key === 'garmin' && p.status !== 'connected' && showSetup"
            class="mt-4 rounded-lg border border-border-strong bg-raised p-4 text-sm"
          >
            <p class="flex items-center gap-2 font-medium">
              <Terminal :size="14" /> One-time Garmin sign-in
            </p>
            <p v-if="stakeholderDemo" class="mt-1 text-muted-foreground">
              Garmin uses a server-side sign-in. Browser sign-in is unavailable on this DEV site.
            </p>
            <template v-else>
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
            </template>
          </div>

          <p
            v-if="p.statusMessage && p.status !== 'connected'"
            class="mt-3 font-mono text-[11px] text-warn"
          >
            {{ p.statusMessage }}
          </p>
          <p v-if="p.key === 'garmin' && syncError" class="mt-3 text-sm text-bad">
            {{ syncError }}
          </p>
          <p v-if="p.key === 'whoop' && whoopError" class="mt-3 text-sm text-bad">
            {{ whoopError }}
          </p>

          <div v-if="p.key === 'concept2'" aria-live="polite" class="text-sm">
            <p v-if="concept2Message" class="mt-3">{{ concept2Message }}</p>
            <div v-if="concept2Result" class="mt-4 border-t border-border pt-4">
              <p>{{ concept2Result.imported }} imported · {{ concept2Result.skipped }} already in Bryk · {{ concept2Result.failed }} unsupported or incomplete</p>
              <ul class="mt-2 space-y-1">
                <li v-for="a in concept2Result.activities" :key="a.externalId">
                  <RouterLink v-if="a.workoutId" :to="`/workouts/${a.workoutId}`" class="text-primary-hi">{{ a.name }}</RouterLink>
                  <span v-else>{{ a.type }}</span> · {{ a.message }}
                </li>
              </ul>
            </div>
          </div>
          <!-- WHOOP sync result -->
          <div
            v-if="p.key === 'whoop' && whoopResult"
            class="mt-4 border-t border-border pt-4"
            data-testid="whoop-result"
          >
            <p class="text-sm">
              <span class="font-semibold text-good"
                >{{ whoopResult.daysUpdated }} days of vitals updated</span
              >
              <span class="text-muted-foreground">
                · {{ whoopResult.workoutsImported }} workouts imported ·
                {{ whoopResult.workoutsSkipped }} skipped</span
              >
            </p>
            <table
              v-if="whoopResult.days.length"
              class="mt-3 w-full font-mono text-[11px]"
            >
              <thead class="text-left text-muted-foreground">
                <tr>
                  <th class="py-1 font-normal">Day</th>
                  <th class="font-normal">Recovery</th>
                  <th class="font-normal">HRV</th>
                  <th class="font-normal">RHR</th>
                  <th class="font-normal">Sleep</th>
                  <th class="font-normal">Strain</th>
                  <th class="font-normal">kcal</th>
                </tr>
              </thead>
              <tbody>
                <tr v-for="d in whoopResult.days" :key="d.date">
                  <td class="py-0.5 text-muted-foreground">{{ d.date }}</td>
                  <td>{{ fmt(d.recoveryScore, 0, "%") }}</td>
                  <td>{{ fmt(d.hrvMs, 0, " ms") }}</td>
                  <td>{{ fmt(d.restingHr) }}</td>
                  <td>{{ fmt(d.sleepHours, 1, " h") }}</td>
                  <td>{{ fmt(d.dayStrain, 1) }}</td>
                  <td>{{ fmt(d.caloriesBurned) }}</td>
                </tr>
              </tbody>
            </table>
            <ul v-if="whoopResult.workouts.length" class="mt-3 space-y-1">
              <li
                v-for="a in whoopResult.workouts"
                :key="a.externalId"
                class="flex items-center gap-3 font-mono text-[11px]"
              >
                <span class="w-24 shrink-0 text-muted-foreground">{{
                  when(a.startTimeLocal)
                }}</span>
                <span class="min-w-0 flex-1 truncate capitalize text-foreground">{{
                  a.name ?? a.type
                }}</span>
                <RouterLink
                  v-if="a.workoutId"
                  :to="`/workouts/${a.workoutId}`"
                  class="shrink-0 text-primary-hi hover:underline"
                  >{{ a.message }}</RouterLink
                >
                <span v-else class="shrink-0 text-muted-foreground">{{
                  a.message
                }}</span>
              </li>
            </ul>
          </div>

          <!-- Sync result -->
          <div
            v-if="p.key === 'garmin' && syncResult"
            class="mt-4 border-t border-border pt-4"
          >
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
