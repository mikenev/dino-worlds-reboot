# Dino Worlds (reboot)

A small, toy-like Unity WebGL game: an all-dinosaur flock raids fixed, hand-designed enemy isles.
Deploy landing craft on the shore, press Start, and steer the fight with a Rally Call.

Engine: **Unity 6000.3.26f1**, WebGL target, built-in render pipeline, legacy Input Manager.

## M5: focus fire

- **Rally Call is focus fire.** Tap or click a Peck Tower, Fan Spitter, Boulder Nest or the Roost Heart (or within 2 tiles of it).
  Every dino within 12 tiles of that target (`Rules.RallyRangeMilli`) switches to it, sprints at x1.2 and stays on it for the whole
  5 s window (`Rules.RallyTicks`), hitting it 50% harder (`Rules.RallyFocusDamagePct`). If the tower falls early, they pick targets
  again. The target gets a gold frame and a FOCUS FIRE tag, and the rally pill counts the window down. The cooldown is still
  30 s. The Heart is still guarded until half the defenses are down, and a tap on the sea or off the isle is refused without spending
  the cooldown. A land tap with nothing to focus rallies around that point: dinos within 12 tiles sprint but keep their own targets.
  Inputs stay tick-stamped in `Battle.Inputs` and replay to the same hash; rallied dinos are part of the hash.
- **Balance** (`Balance.HeartRally`, full flocks, seed 777, 400 plans): win rate without a rally / with a Heart rally whenever ready:
  Driftwood 63 / 64%, Coral 47 / 44%, Pinecrest 28 / 23%, Caldera 19 / 24% (M4 62 / 42 / 19 / 18, M3 87 / 93 / 57 / 36).
  The damage bonus is 50%, not the planned 15%: 15% moved nothing (62 / 43 / 18 / 20). No losing preset flips to a win.
- **HUD.** The clock shows elapsed time against the limit ("1:23 / 2:30") in the battle and on the result screen. A full Amber store
  shows "AMBER STORAGE FULL" under the wallet (home, map, deploy) and in the battle HUD. Tower tags use a short form when zoomed out
  and stack upward instead of overlapping. A click or tap on a shore number badge places a craft.

## M4: polish pass

- **Rally Call toned down.** It is ready 10 s after landing, lasts 4 s at x1.2 and recharges for 30 s (`Rules.Rally*`).
  The Roost Heart is guarded: you can rally onto it only once half its defenses are down (`Rules.RallyHeartOpensAtDefensesDownPct`).
  Before that, tapping it or pressing `E` says how many defenses are left and keeps the rally ready. Full-flock harness
  (`Balance.HeartRally`, seed 777, 400 plans per isle), win rate without a rally / with a Heart rally whenever ready:
  Driftwood 63 / 62%, Coral 47 / 42%, Pinecrest 28 / 19%, Caldera 19 / 18%. (M3 was 87 / 93 / 57 / 36% with a Heart rally.)
  The rally is now a finisher, not a shortcut. The short and weak presets and a single craft of 4 raptors no longer win because of it.
- **Rally ignores sea taps.** A tap on water, off the isle or on empty ground is refused (`Battle.WhyNotRally`). It does not
  spend the cooldown, and a forged log input is refused on replay too.
- **Shore numbers follow the beach.** Rings go anticlockwise from the north: north beach east to west, west beach north to
  south, south beach west to east, east beach south to north (`IsleLayout.ShoreNumbers`). Caldera's numbers no longer jump
  between the west and east beaches.
- **Every isle has a red ring.** A shore is also graded red when it is clearly the isle's worst, at least 5 points under the
  median survival (`Balance.WorstShoreGapPct`). Driftwood's shore 6 is red (80% vs a median of 87%).
- **Deploy layout.** The camera frames every ring above the deploy info row (zoom-out limit is now 74, so a phone fits them all), so south-shore badges and rings take clicks on
  desktop and phone. The tray reads `CRAFT a/4 · THIS CRAFT b/4 · SPACE x/y (N DINOS)` (flock *space* vs dino *count*).
  Locked Raptor/Ankylo train buttons say why ("BUILD A WORKSHOP" or "WORKSHOP LV2"). The "Leave this raid?" toast is cleared on Home.
- **Battle mix.** The peck hit and hedge crunch clips were reshaped: +3 dB presence at 2.8 kHz, +4 dB, then a look-ahead
  limiter, so `tower_peck` peaks at -3.1 dBTP and `spike_hedge_crunch` at -4.5 dBTP. Peck-shot, fan and boulder volumes came down
  (0.7 / 0.75 / 0.7 / 0.8). Only one landing call plays per 0.15 s, because a full craft landing stacked four calls past 0 dBFS.
  `python3 Tools/qa/battle_mix.py` renders a battle segment from a real sim event timeline and measures it. Per hit, the
  400 ms level of the peck hit went from +3.7 to +7.5 dB over the bed and the hedge crunch from +3.9 to +7.4 dB
  (K-weighted: +6.4 to +10.2 LU and +7.1 to +10.7 LU). Mix true peak stays at or below -1.4 dBTP on every isle, with the
  bed unchanged. This was an analysed check of rendered clips, not a listening test. Note: in the current isles,
  paths always go around hedges (`HedgePathPenalty` 140), so the crunch rarely plays.

## M3: fun pass

- **Gentle first isle, then a ramp.** Each isle has a Roost Heart HP and a defense damage scale (`IsleInfo.DefensePct`):
  Driftwood 3200 HP / 55%, Coral 4500 / 75%, Pinecrest 6000 / 90%, Caldera 7000 / 100%. On QA's plan-variation harness
  (`Balance.QaNearFull`: seed 4242, 1500 random plans, near-full flocks) Driftwood went from 6% to 71% wins. On the full-flock
  harness (`Balance.FullFlock`) the four isles win 63 / 47 / 28 / 19% without rallies.
- **Deploy hints.** Each shore ring is coloured by a *measured* landing grade (`IsleInfo.Landings`). Green means at least 85%
  of a craft's dinos are still up 20 s after landing, over random full-flock plans (`Balance.LandingSurvival`); red means
  under 70%. A test re-measures the grades so they can't drift from the layouts. Rings are numbered 1..N in order along
  the beaches (M4: anticlockwise from the north, see above), and craft pills show the same shore number.
  Every defense shows a tag with its range in tiles and its threat (e.g. "PECK 4.5 · 1 at a time"), plus its dashed
  range ring. A legend pill above the tray explains the ring colours and never blocks a tap on a ring.
- **Readable losses.** The result screen says why you lost (`Sim/Insight.cs`): "Your craft at shore 3 landed into a Peck
  Tower and a Boulder Nest.", "Ran out of time: the Roost Heart still had 46% left.", or "Boulder Nests knocked out 6 of
  your 10 dinos.". It always adds one tip, and it shows the elapsed raid time.
- **Rally Call (the one mid-battle action).** Tap or click the isle, or press `E` for the Roost Heart. The whole flock
  sprints at the structure nearest that point (M3: x1.4 for 5 s, ready 5 s after landing, 25 s recharge; M4 values above).
  It is deterministic: every rally is a tick-stamped input in `Battle.Inputs` (`InputLog`, e.g. `112:R:15500,9500`),
  applied at the start of a tick, and in the state hash. `new Battle(isle, plan, roster, log)` replays a log tick for tick.
  In M3, rallying the Heart roughly doubled the win rate (87 / 93 / 57 / 36%). M4 removed that (see above).
- **Feel.** The raid clock is 2:30 and winning plans take about 1:45-2:00. Hits punch harder, sparks are bigger,
  structure kills shake the camera, and the battle music sits under the combat SFX (levels below).
- **Touch.** In WebGL, taps are judged on the browser's clock: `Plugins/WebGL/DwTouch.jslib` timestamps touches with
  the event's own `Event.timeStamp` (the `performance.now()` clock) and `Game/Logic/RealTimeTaps.cs` turns them into taps, so slow frames no longer drop taps. On a phone
  (touch plus a short side under 600 CSS px), the UI is sized in CSS pixels at about 0.9x the desktop layout per CSS
  pixel, instead of about 0.5x. Taps finished in one slow frame are handled one per frame, and a lost `touchend` cannot
  leave a finger stuck. A phone held upright gets a "turn your phone sideways" overlay, and a running raid pauses.
- **QA hooks compiled out of the shipped build.** `?qa` works only in the editor and in the QA build (define `DW_QA`).

## M2: home roost, 4 species, 4 isles, touch

### Loop
**Home Roost** (build, upgrade, train) -> **Map** (pick an isle) -> **Raid** (deploy, then a 1:30-2:30 battle you can steer with a Rally) -> **Result** (loot) -> back home.

- **Economy** (`Sim/Roost.cs`, which holds `Roost` and `Campaign`): two currencies, **Amber** (capped by the Amber Pit) and **Bone Shards**.
  Raids pay amber + shards; a first clear pays a bonus and unlocks the next isle. Spends are validated by the sim, never the view.
- **Home grid:** 10 x 7 cells of Art Dev's 2 m tile. Footprints: Roost Heart 3x3, Workshop 3x2 (long side on X, door +Z),
  Hatchery 2x2, Amber Pit 2x2, Nest 1x1. Buildings can be moved (ghost shows fit) and upgraded.
  - **Hatchery** level unlocks species (Dilophosaurus at Lv2, Tyrannosaurus at Lv3).
  - **Workshop** trains dino levels. Each **Nest** adds +1 flock space (up to 16, four full craft). **Amber Pit** raises the amber cap.
- **Species:** Velociraptor (fast swarm, nearest target), Ankylosaurus (tank, goes for towers), Dilophosaurus (ranged spitter),
  Tyrannosaurus (heavy, goes for the Roost Heart).
- **Defenses:** Roost Heart, Peck Tower (single target), Fan Spitter (cone spray, punishes swarms),
  Boulder Nest (slow lob with a minimum range, hunts tanks), Spike Hedge (walls; chewing through pricks).
- **Isles** (fixed layouts, `Sim/IsleLayout.cs`):
  1. **Driftwood Cove** - Peck Towers and a hedge ring; west and south beaches.
  2. **Coral Shallows** - Fan Spitters; south and east beaches.
  3. **Pinecrest Ridge** - a rock ridge with three passes; Boulder Nests.
  4. **Ember Caldera** - a walled crater with every defense; beaches on all sides.
- **Raid length:** the raid clock is 2:30. A sensible plan wins in about 1:05-2:10. A too-small flock is wiped out in 25-80 s,
  and a stalled raid (no structure damaged for 25 s) ends early as a loss instead of running the clock.

### Controls
| Action | Desktop | Touch |
|---|---|---|
| Pan | Right/middle-drag, WASD / arrows | One-finger drag |
| Zoom | Mouse wheel, `+` / `-` | Pinch |
| Re-centre camera | `C` or `Home`, or **RE-CENTRE** (also automatic on Retry) | **RE-CENTRE** |
| Home: build / upgrade / move | Tray buttons, click a building, `U` upgrade, Esc cancel | Tap |
| Open map | `M` / Enter or **RAID!** | Tap **RAID!** |
| Map: pick isle | `1`-`4` or click a card | Tap a card |
| Place / select craft | Click a shore ring (Tab cycles) | Tap a ring |
| Add dino | `1`-`4` or the card `+` | Tap card / `+` |
| Undo dino / pull craft | Backspace / Delete, or `-` | `-` |
| Start | Space, Enter or **START** (refusals shake START and explain why) | Tap **START** |
| Rally Call, focus fire (mid-battle) | Click a tower, or `E` for the Roost Heart once half its defenses are down; sea clicks are ignored; empty land sprints around the point | Tap a target |
| Pause / spectate speed | P or Esc / F (x1, x2; resets to x1 each raid) | Pause and x2 buttons |
| Leave deployment | `H` / Esc / **HOME**, then press again to confirm | Tap **HOME** twice |
| Result | `R` retry, `H` / Esc home (Space/Enter are ignored so mashing can't skip it) | **RETRY** / **HOME** |

The camera is Art Dev's style frame (rotation 52, 35 mm lens); pan moves the target inside the isle's bounds and zoom is 16-46 m.

### Determinism

`Assets/DinoWorlds/Scripts/Sim` is engine-free C# (`noEngineReferences`):

- integer math only (milli-tiles and ticks)
- a fixed 10 Hz tick
- a deterministic 8-way Dijkstra with a fixed neighbour order and ties broken by tile index
- iteration by stable ids
- no randomness at all

The view runs the sim from a frame-time accumulator. Frame rate only changes how many ticks run per frame, never what a tick does.
`Battle.StateHash()` hashes the full state.

Spectate speed (x2) and the QA `speed` hook only change how many ticks run per second, so every isle produces the same
`StateHash` at any speed, scenery seed or input device (the browser smoke checks this against the pure sim).

## Assets
| What | Source | Where | Use |
|---|---|---|---|
| Velociraptor, Ankylosaurus (Checkpoint 2), Dilophosaurus, Tyrannosaurus (M2) FBX | Art Dev | `Art/Models/`, `Art/Models/M2/` | All dinos at one scale (0.7) |
| Roost Heart, Peck Tower, Fan Spitter, Boulder Nest, Spike Hedge segment | Art Dev M2 | `Art/Models/M2/` | Defenses at 0.34; hedge segments tile every 1.45 m (2 per tile) |
| 12 isle props (shore, coral, ridge, caldera) | Art Dev M2 | `Art/Models/M2/` | Per-isle scenery themes (cosmetic only) |
| Home kit: tile, Roost Heart, Hatchery, Amber Pit, Workshop, 3 nests | Art Dev M2 home | `Art/Models/Home/` | Home grid at 0.5 (one 2 m tile = one cell) |
| Amber / Bone Shard icons; card art (crops of the turnaround renders) | Art Dev | `Art/UI/` | HUD, tray, result screen |
| 14 M2 OGGs + M1 audio | Audio Dev | `Audio/` | See below |
| Luckiest Guy (headings) | Astigmatic, Google Fonts, **Apache License 2.0** | `Assets/DinoWorlds/Fonts/LuckiestGuy/` (+ `LICENSE.txt`) |
| Baloo 2 (body) | Ek Type, Google Fonts, **SIL OFL 1.1** | `Assets/DinoWorlds/Fonts/Baloo2/` (+ `OFL.txt`) |

Terrain, water and VFX are built in code (the art drop has no terrain export or VFX). There is no per-level building art yet,
so levels show as a small height bump.

**Audio:** `battle_loop` (0.25 since M3, loops) crossfades with `home_roost_loop` and ducks under stingers; species calls at 0.75
(`raptor_chirp`, `ankylosaurus_call`, `dilophosaurus_call`, `tyrannosaurus_call`); `peck_tower_shot` fire + `tower_peck` hit;
`fan_spitter_shot`, `boulder_nest_shot` / `boulder_nest_impact`, `spike_hedge_crunch`; `roost_crack` when the Heart breaks; amber and bone pickups on loot;
win/lose stingers; `craft_splash` on placing/landing. Every SFX is throttled per clip.
M3 mix (`python3 Tools/qa/audio_levels.py`, defaults to the shipped volumes; needs ffmpeg + numpy): this compares each clip's loudest 100 ms at its in-game volume with the battle loop's RMS.
Peck hits went from -8.2 to +3.8 dB against the bed, tower shots from -2.7 to +6.5 dB, and hedge crunch from -4.2 to +6.3 dB.

## Building and testing
Every Unity launch on the shared box must be guarded: `pgrep -x Unity` must be empty, check `df -h /`, and hold `flock /tmp/unity-build.lock`.

- WebGL build: `Unity -batchmode -nographics -projectPath . -buildTarget WebGL -executeMethod DinoWorlds.EditorTools.BuildWeb.Build`.
  Output defaults to `/workspace/dino-worlds-reboot-build/webgl-m3` (outside the repo); set `DW_BUILD_OUT` to override.
  `DW_BUILD_QA=1` builds the QA build (`DW_QA` define, default `webgl-m3-qa`), which is the only build that honours `?qa`.
  The build only generates `Scenes/Main.unity` if it is missing, so it never rewrites the committed scene.
- Tests: `-runTests -testPlatform EditMode` (sim layout, determinism, outcomes, raid length, species/defenses, economy, campaign,
  input logic) and `-testPlatform PlayMode` (the real `GameController`: home spend -> raid -> loot -> retry -> home, every isle
  matching the pure sim, pause and spectate speed).
- Browser smoke: serve both builds, then `SHIP=http://localhost:8813/ NODE_PATH=<puppeteer-core dir> node Tools/qa/webgl_smoke.mjs http://localhost:8814/ <shotDir>`.
  It checks that the shipped build ignores `?qa`. On the QA build it covers:
  - the desktop flow (build, map, refused START, a hand-built plan with hints, pause, win, mashing, camera reset, home, unlock)
  - a click Rally that replays to the same hash, plus refused sea and guarded-Heart taps that keep the cooldown (M4)
  - M4 deploy checks: every ring above the info row, south-shore badges clickable (desktop and phone), ring order, red rings, wording, Home toast
  - the touch flow with 300 ms presses (taps, drag, pinch, re-centre, start, retry, confirmed HOME)
  - a 844x390 phone viewport (bigger UI, tap to Rally, portrait overlay + pause)
  - per-isle hashes and loss reasons
  Every section must log zero console errors.

QA-only URL hooks (QA build and editor only; compiled out of the shipped build; inert without `?qa`): `replay=<input log>`, `isle=0-3`, `preset=strong|weak|rush|short`, `grant=A,S` (amber, shards),
`autostart=1`, `speed=N`, `scenery=N`. They add `DW:` console lines (screens, economy, phases, results, slots, ticks, UI button
positions, refusals, pause, camera, touch).
