<#
.SYNOPSIS
  Resets the demo athlete and seeds ~16 weeks of realistic training history, an active race plan
  (through race day), events, goals and daily wellness — all anchored to the day it runs.

.DESCRIPTION
  Dev/demo only. Writes straight to the dev SQL Server database with Windows auth (sqlcmd -E).
  Deletes ONLY the target athlete's workouts, planned workouts, plans, events, goals, wellness,
  activity files and step results; the athlete row, sport profiles, zones and equipment are kept.
  A COPY_ONLY backup of the database is taken first (SQL Server's default backup folder) unless
  -SkipBackup is passed.

  Story the data tells (for the demo and for the AI weekly review):
    * A triathlete ~9 weeks out from an A race (Desert Sun 70.3), in a 3-build / 1-recovery plan.
    * Steady progression: weekly load ramps, paces get faster at the same heart rate.
    * A C race 10K six weeks ago (personal best), a travel week with missed sessions, and a B race
      half marathon ~4 weeks ahead.
    * The last ~9 days show strain: HRV sliding, resting HR up, worse sleep, higher soreness, one missed
      session and one cut short — while next week is planned as the heaviest build week.
  Today's wellness is left blank so the "Today" entry card can be demoed live.

  Completed-workout loads use the same HR-based formula as LoadCalculator.ComputeActualLoad
  (sec × (avgHr / Lt2)² / 3600 × 100; strength = RPE × minutes × 0.165), so seeded numbers match
  what the app would compute.

.EXAMPLE
  pwsh scripts/demo/Seed-DemoData.ps1                     # anchor = today
  pwsh scripts/demo/Seed-DemoData.ps1 -AnchorDate 2026-11-30 -WhatIf   # write SQL only, don't run it
#>
[CmdletBinding(SupportsShouldProcess)]
param(
    [string]$Server = 'IRONMAN',
    [string]$Database = 'Bryk',
    [Guid]$AthleteId = '11111111-1111-1111-1111-111111111112',
    [DateTime]$AnchorDate = (Get-Date).Date,
    [int]$HistoryWeeks = 16,
    [int]$WeeksToRace = 9,
    [int]$Seed = 42,
    [switch]$SkipBackup,
    [string]$SqlOut
)

$ErrorActionPreference = 'Stop'
Set-StrictMode -Version Latest
$inv = [Globalization.CultureInfo]::InvariantCulture
$rng = [Random]::new($Seed)

# ---------------------------------------------------------------- helpers
function Gauss([double]$sd = 1.0) {
    $u1 = 1.0 - $rng.NextDouble(); $u2 = $rng.NextDouble()
    [Math]::Sqrt(-2.0 * [Math]::Log($u1)) * [Math]::Sin(2.0 * [Math]::PI * $u2) * $sd
}
function Chance([double]$p) { $rng.NextDouble() -lt $p }
function Pick([object[]]$items) { $items[$rng.Next($items.Count)] }
function Clamp([double]$v, [double]$lo, [double]$hi) { [Math]::Min($hi, [Math]::Max($lo, $v)) }
function Q($v) {
    if ($null -eq $v) { return 'NULL' }
    if ($v -is [string]) { return "N'" + $v.Replace("'", "''") + "'" }
    if ($v -is [DateTime]) { return "'" + $v.ToString('yyyy-MM-dd', $inv) + "'" }
    if ($v -is [Guid]) { return "'$v'" }
    if ($v -is [bool]) { return $(if ($v) { '1' } else { '0' }) }
    return ([IFormattable]$v).ToString($null, $inv)
}
function Invoke-Sql([string]$query) {
    $out = & sqlcmd -S $Server -d $Database -E -b -I -h -1 -W -s '|' -Q "SET NOCOUNT ON; $query"
    if ($LASTEXITCODE -ne 0) { throw "sqlcmd failed: $out" }
    $out | Where-Object { $_ -and $_.Trim() }
}

# ---------------------------------------------------------------- athlete thresholds (read, never written)
$profiles = @{}
foreach ($line in Invoke-Sql "SELECT Sport, ISNULL(ThresholdValue,0), ISNULL(Lt2,0) FROM AthleteSportProfiles WHERE AthleteId='$AthleteId' AND IsActive=1") {
    $p = $line.Split('|')
    $profiles[[int]$p[0]] = @{ Threshold = [decimal]::Parse($p[1], $inv); Lt2 = [decimal]::Parse($p[2], $inv) }
}
foreach ($s in 1, 2, 3) {
    if (-not $profiles.ContainsKey($s) -or $profiles[$s].Lt2 -le 0) { throw "Athlete $AthleteId has no active sport profile with Lt2 for sport $s." }
}
$athleteName = Invoke-Sql "SELECT Name FROM Athletes WHERE Id='$AthleteId'"
if (-not $athleteName) { throw "Athlete $AthleteId not found." }

$SWIM = 1; $BIKE = 2; $RUN = 3; $TRI = 4; $STRENGTH = 5

# ---------------------------------------------------------------- calendar anchors
$anchor = $AnchorDate.Date
$dow = ([int]$anchor.DayOfWeek + 6) % 7                      # Monday = 0
$currentWeekStart = $anchor.AddDays(-$dow)
$historyStart = $currentWeekStart.AddDays(-7 * $HistoryWeeks)
$currentWeekIdx = $HistoryWeeks
$raceWeekIdx = $currentWeekIdx + $WeeksToRace
$raceDate = $historyStart.AddDays(7 * $raceWeekIdx + 6)       # Sunday of race week
$halfWeekIdx = $currentWeekIdx + 4
$halfDate = $historyStart.AddDays(7 * $halfWeekIdx + 6)
$tenKWeekIdx = $currentWeekIdx - 6
$tenKDate = $historyStart.AddDays(7 * $tenKWeekIdx + 6)
$travelWeekIdx = $currentWeekIdx - 8
$fatigueStart = $anchor.AddDays(-9)

# ---------------------------------------------------------------- plans & weekly load targets (planned TSS)
# Three consecutive plans, each 3 build : 1 recovery at 70 %. Weekly targets are reproduced EXACTLY from
# WeeklyTargetCalculator (ADR-0009): baseline = trailing 4-week mean actual load before the plan's first
# week, ×1.07 per build week, recovery = ramp × 70 %, taper = ×0.75 the week before the event and ×0.50
# event week. Planned sessions are then sized to that target, so the app's targets and plans agree.
# Plan boundaries are chosen so last week was a heavy build week, the week under way opens the race plan and
# the next two weeks ramp further — exactly what the recent fatigue signals argue against.
$PreHistoryWeeks = 4                                           # unplanned base training before the history
$PreHistoryTarget = 360
$plans = @(
    @{ Id = [Guid]::NewGuid(); Name = 'Summer Base'; Start = 0; End = $currentWeekIdx - 10; Event = $false }
    @{ Id = [Guid]::NewGuid(); Name = 'Fall Build'; Start = $currentWeekIdx - 9; End = $currentWeekIdx - 1; Event = $false }
    @{ Id = [Guid]::NewGuid(); Name = 'Desert Sun 70.3 Build'; Start = $currentWeekIdx; End = $raceWeekIdx; Event = $true }
)
function PlanFor([int]$w) { foreach ($pl in $plans) { if ($w -ge $pl.Start -and $w -le $pl.End) { return $pl } }; $null }
function WeekKind([int]$w) {
    $pl = PlanFor $w
    if ($null -eq $pl) { return 'base' }
    if ($pl.Event -and $w -eq $raceWeekIdx) { return 'race' }
    if ($pl.Event -and $w -eq $raceWeekIdx - 1) { return 'taper' }
    if ((($w - $pl.Start) % 4) -eq 3) { return 'recovery' }
    return 'build'
}
$weekTargets = @{}
function Set-PlanTargets($pl) {
    $from = $historyStart.AddDays(7 * $pl.Start - 28); $to = $historyStart.AddDays(7 * $pl.Start)
    $sum = [decimal]0; foreach ($r in $workoutRows) { if ($r.Date -ge $from -and $r.Date -lt $to) { $sum += $r.Load } }
    $current = [Math]::Round($sum / 4, 2); $seen = $false
    for ($w = $pl.Start; $w -le $pl.End; $w++) {
        $i = $w - $pl.Start; $rec = ($i % 4) -eq 3
        if (-not $rec) { if ($seen) { $current = [Math]::Round($current * [decimal]1.07, 2) }; $seen = $true }
        $script:weekTargets[$w] = switch (WeekKind $w) {
            'race' { [Math]::Round($current * [decimal]0.50, 2) }
            'taper' { [Math]::Round($current * [decimal]0.75, 2) }
            'recovery' { [Math]::Round($current * [decimal]0.70, 2) }
            default { $current }
        }
    }
}
function WeekTarget([int]$w) { if ($w -lt 0) { return $PreHistoryTarget }; [double]$weekTargets[$w] }

# ---------------------------------------------------------------- performance model
# HR-based intensity factor (avgHr / Lt2) drives load; pace/speed improve with fitness (phi).
function Phi([DateTime]$d) {
    $wk = ($d - $historyStart).TotalDays / 7.0
    $v = 1.0 + 0.0025 * [Math]::Min($wk, $HistoryWeeks + 1)
    if ($d -ge $fatigueStart -and $d -lt $anchor) { $v -= 0.015 }
    $v
}
function RunPaceSecPerKm([double]$i, [double]$phi) { [double]$profiles[$RUN].Threshold / (0.97 * $i * $phi - 0.02) }
function BikeKmh([double]$i, [double]$phi) { 29.0 * ($i / 0.8) * [Math]::Sqrt($phi) }
function SwimPaceSecPer100([double]$i, [double]$phi) { [double]$profiles[$SWIM].Threshold / (1.02 * $i * $phi + 0.08) }
function HrLoad([int]$sport, [int]$sec, [int]$hr) {
    $lt2 = $profiles[$sport].Lt2
    $ifac = [decimal]$hr / $lt2
    [Math]::Round([decimal]$sec * $ifac * $ifac / 3600 * 100, 2)
}
function StrengthLoad([decimal]$rpe, [int]$sec) { [Math]::Round($rpe * ($sec / 60.0) * 0.165, 2) }

# ---------------------------------------------------------------- session templates
# Base minutes are for a ~430 TSS week; each week's minutes are scaled to hit WeekTarget.
function WeekSessions([int]$w) {
    $kind = WeekKind $w
    $block = [Math]::Floor($w / 4)
    $rec = $kind -eq 'recovery' -or $kind -eq 'taper'
    $s = [Collections.Generic.List[object]]::new()

    $bikeSets = @('4 × 8 min @ 95–100% FTP, 4 min easy between', '3 × 12 min sweet spot (88–93% FTP), 5 min easy', '5 × 5 min VO2 (110–115% FTP), 5 min easy', '2 × 20 min @ 95% FTP, 8 min easy')
    $runSets = @('6 × 1 km @ 10K pace, 90 s jog', '3 × 2 km @ threshold, 2 min jog', '25 min tempo @ half-marathon effort', '8 × 400 m @ 5K pace, 200 m jog')

    $s.Add(@{ Day = 0; Sport = $SWIM; Title = 'Swim — technique'; Desc = 'Drills: catch-up, fingertip drag, 6-kick switch. 10 × 100 easy–moderate, 15 s rest.'; Min = 40; IF = 0.78; Type = 'easy' })
    if (-not $rec) { $s.Add(@{ Day = 0; Sport = $STRENGTH; Title = 'Strength — core & posterior chain'; Desc = '3 × 10 RDL, split squat, single-arm row; plank and side-plank series.'; Min = 40; Rpe = 6.0; Type = 'strength' }) }
    if ($rec) { $s.Add(@{ Day = 1; Sport = $BIKE; Title = 'Bike — openers'; Desc = 'Easy spin with 4 × 1 min high cadence and 3 × 30 s @ 120% FTP.'; Min = 50; IF = 0.80; Type = 'easy' }) }
    else { $s.Add(@{ Day = 1; Sport = $BIKE; Title = 'Bike — intervals'; Desc = $bikeSets[$block % $bikeSets.Count]; Min = 60; IF = 0.88; Type = 'interval' }) }
    $s.Add(@{ Day = 2; Sport = $RUN; Title = 'Run — easy aerobic'; Desc = 'Conversational, HR under 145. Finish with 4 × 20 s strides.'; Min = 40; IF = 0.78; Type = 'easy' })
    $s.Add(@{ Day = 2; Sport = $SWIM; Title = 'Swim — endurance'; Desc = 'Main set 3 × 400 steady, 30 s rest. Bilateral breathing.'; Min = 40; IF = 0.82; Type = 'endurance' })
    if ($rec) { $s.Add(@{ Day = 3; Sport = $RUN; Title = 'Run — easy with strides'; Desc = '40 min easy, 6 × 20 s strides.'; Min = 40; IF = 0.80; Type = 'easy' }) }
    else { $s.Add(@{ Day = 3; Sport = $RUN; Title = 'Run — intervals'; Desc = $runSets[$block % $runSets.Count]; Min = 50; IF = 0.88; Type = 'interval' }) }
    $s.Add(@{ Day = 5; Sport = $BIKE; Title = 'Bike — long endurance'; Desc = $(if ($block -ge 3) { 'Steady Z2, fuel every 30 min. Last 20 min at race effort.' } else { 'Steady Z2, fuel every 30 min.' }); Min = 150; IF = 0.76; Type = 'long' })
    if ($w -ge 8 -and -not $rec) { $s.Add(@{ Day = 5; Sport = $RUN; Title = 'Run — brick off the bike'; Desc = 'Straight off the bike: 5 min easy, then race pace.'; Min = 20; IF = 0.87; Type = 'brick' }) }
    $s.Add(@{ Day = 6; Sport = $RUN; Title = 'Run — long'; Desc = $(if ($block -ge 2) { 'Steady Z2. Last 15 min at half-marathon effort.' } else { 'Steady Z2, relaxed form.' }); Min = 80; IF = 0.80; Type = 'long' })

    # Scale durations to the week's target (strength and swim technique stay fixed-length).
    $fixed = 0.0; $scalable = 0.0
    foreach ($x in $s) {
        $tss = if ($x.Sport -eq $STRENGTH) { [double](StrengthLoad $x.Rpe ($x.Min * 60)) } else { $x.Min / 60.0 * $x.IF * $x.IF * 100 }
        if ($x.Sport -eq $STRENGTH -or $x.Title -eq 'Swim — technique') { $fixed += $tss } else { $scalable += $tss }
    }
    $f = Clamp (((WeekTarget $w) - $fixed) / $scalable) 0.6 2.4
    foreach ($x in $s) {
        if ($x.Sport -ne $STRENGTH -and $x.Title -ne 'Swim — technique') {
            $cap = switch ($x.Type) { 'long' { if ($x.Sport -eq $BIKE) { 270 } else { 115 } } 'interval' { 90 } 'brick' { 30 } default { 70 } }
            $x.Min = [int](5 * [Math]::Round((Clamp ($x.Min * $f) 20 $cap) / 5))
        }
    }

    # Special days.
    if ($w -eq $tenKWeekIdx) {
        $long = $s | Where-Object { $_.Day -eq 6 }; $s.Remove($long) | Out-Null
        $s.Add(@{ Day = 6; Sport = $RUN; Title = 'Fall Classic 10K'; Desc = 'C race. Warm up 15 min beforehand. Go out at 4:25/km and build.'; Min = 45; IF = 0.97; Type = 'race10k' })
    }
    if ($w -eq $halfWeekIdx) {
        $long = $s | Where-Object { $_.Day -eq 6 }; $s.Remove($long) | Out-Null
        $s.Add(@{ Day = 6; Sport = $RUN; Title = 'Harbor Half Marathon'; Desc = 'B race. Target 1:36 (4:33/km). Even pacing, negative split the last 5 km.'; Min = 110; IF = 0.93; Type = 'race' })
    }
    if ($kind -eq 'race') {
        $s.Clear()
        $s.Add(@{ Day = 0; Sport = $SWIM; Title = 'Swim — easy with race-pace 50s'; Desc = '1500 m easy, 6 × 50 at race pace.'; Min = 30; IF = 0.80; Type = 'easy' })
        $s.Add(@{ Day = 1; Sport = $BIKE; Title = 'Bike — race openers'; Desc = '45 min easy with 3 × 3 min at race power.'; Min = 45; IF = 0.82; Type = 'easy' })
        $s.Add(@{ Day = 3; Sport = $RUN; Title = 'Run — shakeout'; Desc = '25 min easy with 4 strides.'; Min = 25; IF = 0.80; Type = 'easy' })
        $s.Add(@{ Day = 5; Sport = $BIKE; Title = 'Bike — pre-race spin'; Desc = '20 min easy, check the bike, rack it.'; Min = 20; IF = 0.75; Type = 'easy' })
        $s.Add(@{ Day = 6; Sport = $TRI; Title = 'Desert Sun 70.3'; Desc = 'A race. Target 5:10–5:15. Swim steady, bike 200–210 W, run 4:50/km, fuel 80 g carbs/h.'; Min = 315; IF = 0.85; Type = 'race' })
    }
    $s
}

# ---------------------------------------------------------------- notes
$notes = @{
    easy      = @('Felt smooth, kept it honest.', 'Easy day, legs a little heavy from yesterday.', 'Nice and relaxed.', 'Recovery pace, good form focus.')
    endurance = @('Steady, felt strong on the last 400.', 'Breathing felt controlled the whole set.', 'Good rhythm today.')
    interval  = @('Hit every rep, last one was a fight.', 'Strong session — splits right on target.', 'Windy, but the numbers were there.', 'Felt sharp, could have done one more.', 'Tough one. Held pace but HR crept up.')
    long      = @('Fuelled every 30 min, no fade.', 'Long and steady, felt good in the last hour.', 'Hot one, drank 3 bottles.', 'Group ride, kept it in Z2 mostly.', 'Legs good, nutrition on point.')
    brick     = @('Legs felt like bricks for 5 min, then settled.', 'Transition run felt better than last week.')
    strength  = @('Upped RDL weight by 5 kg.', 'Core work feels easier now.', 'Short session, focused on form.')
}

# ---------------------------------------------------------------- build the dataset
$plannedRows = [Collections.Generic.List[object]]::new()
$workoutRows = [Collections.Generic.List[object]]::new()
function New-PlannedRows([int]$wFrom, [int]$wTo, $planId) {
    $rows = [Collections.Generic.List[object]]::new()
    for ($w = $wFrom; $w -le $wTo; $w++) {
        $weekStart = $historyStart.AddDays(7 * $w)
        foreach ($x in (WeekSessions $w)) {
            $sec = $x.Min * 60
            $plannedLoad = if ($x.Sport -eq $STRENGTH) { StrengthLoad $x.Rpe $sec }
                           elseif ($x.Sport -eq $TRI) { [decimal]::Round([decimal]($x.Min / 60.0 * 0.85 * 0.85 * 100), 2) }
                           else { [Math]::Round([decimal]($sec / 3600.0 * $x.IF * $x.IF * 100), 2) }
            $rows.Add([ordered]@{ Id = [Guid]::NewGuid(); PlanId = $planId; Sport = $x.Sport; Date = $weekStart.AddDays($x.Day); Title = $x.Title; Desc = $x.Desc; Min = $x.Min; Load = $plannedLoad; T = $x })
        }
    }
    $rows
}

function Add-Actuals($rows, [bool]$linked) {
    # Fixed story beats in the recent window (recomputed from everything planned so far).
    $recentPlanned = @($plannedRows | Where-Object { $_.Date -ge $anchor.AddDays(-6) -and $_.Date -lt $anchor -and $_.Sport -ne $STRENGTH })
    $missedId = @($recentPlanned | Where-Object { $_.Date -le $anchor.AddDays(-3) -and $_.T.Type -in 'easy', 'endurance' } | ForEach-Object { $_.Id }) | Select-Object -Last 1
    $cutShortId = @($recentPlanned | Where-Object { $_.T.Type -eq 'interval' } | ForEach-Object { $_.Id }) | Select-Object -Last 1

    foreach ($p in $rows) {
        if ($p.Date -ge $anchor) { continue }                          # future & today: planned only
        $t = $p.T
        $w = [int][Math]::Floor(($p.Date - $historyStart).TotalDays / 7)
        $inFatigue = $p.Date -ge $fatigueStart
        $note = $null

        # Missed sessions: travel week Wed/Thu, a few random misses, the story miss.
        if ($p.Id -eq $missedId) { continue }
        if ($w -eq $travelWeekIdx -and $t.Day -in 2, 3) { continue }
        if ((WeekKind $w) -ne 'recovery' -and $t.Type -in 'easy', 'endurance' -and (Chance 0.05)) { continue }

        $durFactor = Clamp (1 + (Gauss 0.05)) 0.88 1.12
        if ($t.Type -eq 'long' -and (Chance 0.15)) { $durFactor *= 1.08 }
        if ($p.Id -eq $cutShortId) { $durFactor = 0.72; $note = 'Cut the last rep — legs flat and HR wouldn''t come up. Slept badly.' }
        if ($w -eq $travelWeekIdx -and $t.Type -eq 'long' -and $p.Sport -eq $BIKE) { $durFactor = 0.5; $note = 'Hotel spin bike only. Travel week.' }
        $sec = [int]($p.Min * 60 * $durFactor)
        $phi = Phi $p.Date

        $row = [ordered]@{ Id = [Guid]::NewGuid(); PlannedId = $(if ($linked) { $p.Id } else { $null }); Sport = $p.Sport; Date = $p.Date; Sec = $sec; Dist = $null; AvgHr = $null; MaxHr = $null; Load = $null; Rpe = $null; Notes = $null }

        if ($p.Sport -eq $STRENGTH) {
            $rpe = [decimal](Clamp ([Math]::Round((6 + (Gauss 0.6) + $(if ($inFatigue) { 1 } else { 0 })) * 2) / 2) 4 9)
            $row.Rpe = $rpe; $row.Load = StrengthLoad $rpe $sec
            if (Chance 0.3) { $note = Pick $notes.strength }
        }
        else {
            $ifac = $t.IF + (Gauss 0.012)
            if ($inFatigue -and $t.Type -eq 'interval') { $ifac -= 0.02 }   # suppressed HR when overreached
            $lt2 = [double]$profiles[$p.Sport].Lt2
            $hr = [int][Math]::Round($lt2 * $ifac)
            $row.AvgHr = $hr
            $row.MaxHr = [int](Clamp ($hr + $(if ($t.Type -in 'interval', 'race10k', 'brick') { 18 + $rng.Next(8) } else { 9 + $rng.Next(7) })) 0 189)
            $row.Load = HrLoad $p.Sport $sec $hr
            $paceI = $ifac
            switch ($p.Sport) {
                $RUN { $row.Dist = [int]($sec / (RunPaceSecPerKm $paceI $phi) * 1000) }
                $BIKE { $row.Dist = [int]((BikeKmh $paceI $phi) * $sec / 3600.0 * 1000) }
                $SWIM { $row.Dist = [int](25 * [Math]::Round($sec / (SwimPaceSecPer100 $paceI $phi) * 100 / 25)) }
            }
            $rpeBase = 2 + ($ifac - 0.7) * 25
            if ($inFatigue) { $rpeBase += 1 }
            $row.Rpe = [decimal](Clamp ([Math]::Round(($rpeBase + (Gauss 0.4)) * 2) / 2) 2 10)
            if ($t.Type -eq 'race10k') {
                # Race: exactly 10 km in 43:41 (the PB the notes and the event mention).
                $row.Sec = 2621; $row.Dist = 10000; $row.Load = HrLoad $p.Sport 2621 $hr
                $row.Rpe = [decimal]9.0
                $note = 'PB! 43:41. Negative split, felt controlled until 8 km then emptied the tank.'
            }
            elseif (-not $note -and (Chance 0.35)) { $note = Pick $notes[$t.Type] }
            if ($inFatigue -and -not $note -and $t.Type -in 'long', 'interval') { $note = Pick @('Harder than it should have been.', 'HR low but effort felt high. Tired.', 'Legs heavy all session.') }
        }
        $row.Notes = $note
        $workoutRows.Add($row)
    }
}

# Pre-history: unplanned base training so the first plan has a real trailing baseline (and CTL isn't 0).
Add-Actuals (New-PlannedRows (-$PreHistoryWeeks) (-1) $null) $false
# Plans in order: targets from the actuals so far, sessions sized to them, then that plan's actuals.
foreach ($pl in $plans) {
    Set-PlanTargets $pl
    $rows = New-PlannedRows $pl.Start $pl.End $pl.Id
    foreach ($r in $rows) { $plannedRows.Add($r) }
    Add-Actuals $rows $true
}
# A couple of unplanned extras (social ride, recovery swim).
foreach ($extra in @(@{ W = 5; Day = 4; Sport = $BIKE; Min = 60; IF = 0.78; Note = 'Unplanned coffee ride with the club.' }, @{ W = 12; Day = 4; Sport = $SWIM; Min = 30; IF = 0.78; Note = 'Extra easy swim — shoulders felt tight.' })) {
    $d = $historyStart.AddDays(7 * $extra.W + $extra.Day)
    if ($d -ge $anchor) { continue }
    $sec = $extra.Min * 60; $hr = [int][Math]::Round([double]$profiles[$extra.Sport].Lt2 * $extra.IF); $phi = Phi $d
    $dist = if ($extra.Sport -eq $BIKE) { [int]((BikeKmh $extra.IF $phi) * $sec / 3600.0 * 1000) } else { [int](25 * [Math]::Round($sec / (SwimPaceSecPer100 $extra.IF $phi) * 100 / 25)) }
    $workoutRows.Add([ordered]@{ Id = [Guid]::NewGuid(); PlannedId = $null; Sport = $extra.Sport; Date = $d; Sec = $sec; Dist = $dist; AvgHr = $hr; MaxHr = $hr + 10; Load = HrLoad $extra.Sport $sec $hr; Rpe = [decimal]3.0; Notes = $extra.Note })
}

# ---------------------------------------------------------------- wellness
$loadByDay = @{}
foreach ($r in $workoutRows) { $k = $r.Date.ToString('yyyy-MM-dd'); $loadByDay[$k] = [double]$loadByDay[$k] + [double]$r.Load }

# Device vitals (sleep score, steps, calories, all-day avg HR) use their own random stream so adding them
# leaves every other seeded value unchanged.
$vrng = [Random]::new($Seed + 7)
function VGauss([double]$sd = 1.0) {
    $u1 = 1.0 - $vrng.NextDouble(); $u2 = $vrng.NextDouble()
    $sd * [Math]::Sqrt(-2.0 * [Math]::Log($u1)) * [Math]::Cos(2.0 * [Math]::PI * $u2)
}
$kcalByDay = @{}; $runMByDay = @{}; $minByDay = @{}
foreach ($r in $workoutRows) {
    $k = $r.Date.ToString('yyyy-MM-dd'); $min = [double]$r.Sec / 60.0
    $kcal = switch ([int]$r.Sport) {
        $BIKE { $min * 10.5 }
        $RUN { [double]$r.Dist / 1000.0 * 75 }
        $SWIM { $min * 9.5 }
        default { $min * 6.5 }
    }
    $kcalByDay[$k] = [double]$kcalByDay[$k] + $kcal
    $minByDay[$k] = [double]$minByDay[$k] + $min
    if ([int]$r.Sport -eq $RUN) { $runMByDay[$k] = [double]$runMByDay[$k] + [double]$r.Dist }
}
$wellRows = [Collections.Generic.List[object]]::new()
$totalDays = ($anchor - $historyStart).TotalDays
for ($d = $historyStart; $d -lt $anchor; $d = $d.AddDays(1)) {
    $i = ($d - $historyStart).TotalDays
    $w = [int][Math]::Floor($i / 7)
    $yLoad = [double]$loadByDay[$d.AddDays(-1).ToString('yyyy-MM-dd')]
    $fat = if ($d -ge $fatigueStart) { ($d - $fatigueStart).TotalDays / 8.0 } else { 0.0 }   # 0 → ~1 across the window
    $travel = $w -eq $travelWeekIdx -and ([int]$d.DayOfWeek) -in 3, 4, 5
    $weekend = ([int]$d.DayOfWeek) -in 0, 6
    if (-not $travel -and -not ($d -ge $anchor.AddDays(-3)) -and (Chance 0.07)) { continue }   # occasional unlogged day

    $sleep = 7.25 + $(if ($weekend) { 0.5 } else { 0 }) - 0.55 * $fat - $(if ($travel) { 1.2 } else { 0 }) + (Gauss 0.4)
    $quality = [int](Clamp ([Math]::Round(3.7 - 1.3 * $fat - $(if ($travel) { 1.2 } else { 0 }) + (Gauss 0.6))) 1 5)
    $rhr = [int][Math]::Round(48 - 0.12 * $w + $(if ($yLoad -gt 120) { 1.5 } else { 0 }) + 4.5 * $fat + $(if ($travel) { 3 } else { 0 }) + (Gauss 1.0))
    $hrv = [int][Math]::Round(72 + 0.25 * $w - $(if ($yLoad -gt 120) { 6 } else { 0 }) - 13 * $fat - $(if ($travel) { 8 } else { 0 }) + (Gauss 4.0))
    $sore = [int](Clamp ([Math]::Round(2 + $yLoad / 45.0 + 2.5 * $fat + (Gauss 0.8))) 1 10)
    $weight = 76.9 - 2.4 * ($i / $totalDays) + (Gauss 0.3)
    $note = if ($travel) { 'Travel — hotel bed, late dinner.' } elseif ($fat -gt 0.6 -and (Chance 0.4)) { Pick @('Woke up at 3am, couldn''t get back to sleep.', 'Work stress this week.', 'Feeling run down.') } else { $null }

    $dk = $d.ToString('yyyy-MM-dd')
    $sleepScore = [int](Clamp ([Math]::Round(70 + 8 * ($sleep - 7) + 6 * ($quality - 3) + (VGauss 3))) 30 98)
    $steps = [int][Math]::Round((Clamp ($(if ($weekend) { 9800 } else { 7600 }) - $(if ($travel) { 2600 } else { 0 }) + 0.92 * [double]$runMByDay[$dk] + (VGauss 1400)) 2500 32000) / 10) * 10
    $calories = [int][Math]::Round(1760 + [double]$kcalByDay[$dk] + 0.045 * $steps + (VGauss 60))
    $avgHr = [int][Math]::Round($rhr + 17 + 0.05 * [double]$minByDay[$dk] + (VGauss 1.8))

    $wellRows.Add([ordered]@{
        Date = $d
        SleepScore = $sleepScore
        Steps = $steps
        Calories = $calories
        AvgHr = $avgHr
        Sleep = [decimal][Math]::Round((Clamp $sleep 4.5 9.5), 2)
        Quality = $quality
        Rhr = $rhr
        Weight = $(if (Chance 0.7) { [decimal][Math]::Round($weight, 1) } else { $null })
        Sore = $sore
        Hrv = $(if (Chance 0.92) { $hrv } else { $null })
        Notes = $note
    })
}

# ---------------------------------------------------------------- events & goals
$raceEventId = [Guid]::NewGuid(); $halfEventId = [Guid]::NewGuid(); $tenKEventId = [Guid]::NewGuid()
$events = @(
    @{ Id = $raceEventId; Name = 'Desert Sun 70.3'; Date = $raceDate; Sport = $TRI; TriDist = 3; Pri = 1; Notes = 'Season A race. Hot, exposed bike course; run is two loops with one climb.' }
    @{ Id = $halfEventId; Name = 'Harbor Half Marathon'; Date = $halfDate; Sport = $RUN; TriDist = $null; Pri = 2; Notes = 'Fitness check for the run. Flat and fast.' }
    @{ Id = $tenKEventId; Name = 'Fall Classic 10K'; Date = $tenKDate; Sport = $RUN; TriDist = $null; Pri = 3; Notes = 'Finished 43:41 (PB).' }
)
$goals = @(
    @{ Type = 2; Desc = 'Finish Desert Sun 70.3 under 5:15'; Date = $raceDate }
    @{ Type = 1; Desc = 'Reach race weight of 72 kg by race day'; Date = $raceDate }
    @{ Type = 1; Desc = 'Average 7.5 h of sleep with quality 4 or better'; Date = $anchor.AddDays(56) }
    @{ Type = 1; Desc = 'Raise bike FTP to 265 W'; Date = $anchor.AddDays(70) }
)

# ---------------------------------------------------------------- SQL
$sb = [Text.StringBuilder]::new()
$a = Q $AthleteId
[void]$sb.AppendLine("SET XACT_ABORT ON; SET NOCOUNT ON; BEGIN TRANSACTION;")
[void]$sb.AppendLine("DELETE FROM WorkoutStepResults WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM ActivityFiles WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM Workouts WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM WorkoutSteps WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM WorkoutBlocks WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM PlannedWorkouts WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM TrainingPlans WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM Goals WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM Events WHERE AthleteId = $a;")
[void]$sb.AppendLine("DELETE FROM DailyWellness WHERE AthleteId = $a;")
$now = 'SYSUTCDATETIME()'

foreach ($e in $events) {
    [void]$sb.AppendLine("INSERT INTO Events (Id, AthleteId, Name, EventDate, Sport, TriathlonDistance, CustomDistanceName, Priority, Notes, CreatedAt, UpdatedAt) VALUES ($(Q $e.Id), $a, $(Q $e.Name), $(Q $e.Date), $(Q $e.Sport), $(Q $e.TriDist), NULL, $(Q $e.Pri), $(Q $e.Notes), $now, $now);")
}
foreach ($g in $goals) {
    [void]$sb.AppendLine("INSERT INTO Goals (Id, AthleteId, Type, Description, TargetDate, CreatedAt, UpdatedAt) VALUES ($(Q ([Guid]::NewGuid())), $a, $(Q $g.Type), $(Q $g.Desc), $(Q $g.Date), $now, $now);")
}
foreach ($pl in $plans) {
    $ps = $historyStart.AddDays(7 * $pl.Start); $pe = if ($pl.Event) { $raceDate } else { $historyStart.AddDays(7 * $pl.End + 6) }
    $ev = if ($pl.Event) { Q $raceEventId } else { 'NULL' }
    [void]$sb.AppendLine("INSERT INTO TrainingPlans (Id, AthleteId, Name, EventId, StartDate, EndDate, Methodology, BuildWeeks, RecoveryWeeks, RecoveryWeekPercentage, CreatedAt, UpdatedAt) VALUES ($(Q $pl.Id), $a, $(Q $pl.Name), $ev, $(Q $ps), $(Q $pe), 3, 3, 1, 70, $now, $now);")
}
foreach ($p in $plannedRows) {
    [void]$sb.AppendLine("INSERT INTO PlannedWorkouts (Id, AthleteId, TrainingPlanId, Sport, ScheduledDate, Title, Description, PlannedDurationMinutes, PlannedLoad, CreatedAt, UpdatedAt) VALUES ($(Q $p.Id), $a, $(Q $p.PlanId), $(Q $p.Sport), $(Q $p.Date), $(Q $p.Title), $(Q $p.Desc), $(Q $p.Min), $(Q $p.Load), $now, $now);")
}
foreach ($r in $workoutRows) {
    [void]$sb.AppendLine("INSERT INTO Workouts (Id, AthleteId, PlannedWorkoutId, Sport, CompletedDate, ActualDurationSeconds, ActualDistanceMeters, AvgHr, MaxHr, ComputedLoad, LoadOverride, Rpe, Notes, CreatedAt, UpdatedAt) VALUES ($(Q $r.Id), $a, $(Q $r.PlannedId), $(Q $r.Sport), $(Q $r.Date), $(Q $r.Sec), $(Q $r.Dist), $(Q $r.AvgHr), $(Q $r.MaxHr), $(Q $r.Load), NULL, $(Q $r.Rpe), $(Q $r.Notes), $now, $now);")
}
foreach ($x in $wellRows) {
    [void]$sb.AppendLine("INSERT INTO DailyWellness (Id, AthleteId, Date, SleepHours, SleepQuality, RestingHr, WeightKg, Soreness, HrvMs, Notes, SleepScore, Steps, CaloriesBurned, AvgHr, CreatedAt, UpdatedAt) VALUES ($(Q ([Guid]::NewGuid())), $a, $(Q $x.Date), $(Q $x.Sleep), $(Q $x.Quality), $(Q $x.Rhr), $(Q $x.Weight), $(Q $x.Sore), $(Q $x.Hrv), $(Q $x.Notes), $(Q $x.SleepScore), $(Q $x.Steps), $(Q $x.Calories), $(Q $x.AvgHr), $now, $now);")
}
[void]$sb.AppendLine("COMMIT;")

$sqlPath = if ($SqlOut) { $SqlOut } else { Join-Path ([IO.Path]::GetTempPath()) "bryk-demo-seed-$($anchor.ToString('yyyyMMdd')).sql" }
[IO.File]::WriteAllText($sqlPath, $sb.ToString(), [Text.UTF8Encoding]::new($false))

# ---------------------------------------------------------------- summary
Write-Host "Athlete      : $athleteName ($AthleteId)"
Write-Host "Anchor (today): $($anchor.ToString('ddd yyyy-MM-dd'))   history from $($historyStart.ToString('yyyy-MM-dd'))"
Write-Host "A race       : Desert Sun 70.3 on $($raceDate.ToString('ddd yyyy-MM-dd'))   B race: $($halfDate.ToString('yyyy-MM-dd'))   C race (done): $($tenKDate.ToString('yyyy-MM-dd'))"
Write-Host "Rows         : $($plans.Count) plans, $($plannedRows.Count) planned, $($workoutRows.Count) completed, $($wellRows.Count) wellness days, $($events.Count) events, $($goals.Count) goals"
Write-Host ""
Write-Host "Week  Start       Kind      Target  Planned  Actual  Sessions"
for ($w = -$PreHistoryWeeks; $w -le $raceWeekIdx; $w++) {
    $ws = $historyStart.AddDays(7 * $w); $we = $ws.AddDays(7)
    $pl = 0; foreach ($q in $plannedRows) { if ($q.Date -ge $ws -and $q.Date -lt $we) { $pl += $q.Load } }
    $acRows = @($workoutRows | Where-Object { $_.Date -ge $ws -and $_.Date -lt $we })
    $ac = 0; foreach ($q in $acRows) { $ac += $q.Load }
    Write-Host ('{0,4}  {1}  {2,-8}  {3,6:N0}  {4,7:N0}  {5,6:N0}  {6,3}' -f ($w - $currentWeekIdx), $ws.ToString('yyyy-MM-dd'), (WeekKind $w), $(if ($w -ge 0) { WeekTarget $w } else { 0 }), $pl, $ac, $acRows.Count)
}
Write-Host ""
Write-Host "SQL written to $sqlPath"

if (-not $PSCmdlet.ShouldProcess("$Server/$Database", "reset and seed demo athlete $AthleteId")) { return }

if (-not $SkipBackup) {
    $bak = "Bryk-predemo-$(Get-Date -Format 'yyyyMMdd-HHmmss').bak"
    Write-Host "Backing up $Database to SQL Server's default backup folder as $bak ..."
    & sqlcmd -S $Server -E -b -Q "BACKUP DATABASE [$Database] TO DISK = N'$bak' WITH COPY_ONLY, INIT" | Out-Null
    if ($LASTEXITCODE -ne 0) { throw 'Backup failed; nothing was changed. Re-run with -SkipBackup to proceed without one.' }
}
& sqlcmd -S $Server -d $Database -E -b -I -f 65001 -i $sqlPath
if ($LASTEXITCODE -ne 0) { throw "Seeding failed (transaction rolled back). SQL: $sqlPath" }
Write-Host "Done. Demo athlete seeded."
