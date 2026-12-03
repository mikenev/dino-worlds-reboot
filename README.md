# Dino Worlds (reboot)

A small, toy-like Unity WebGL game: an all-dinosaur flock raids fixed, hand-designed enemy isles.
Deploy landing craft on the shore, press Start, and watch the fight play out on its own.

Engine: **Unity 6000.3.26f1**, WebGL target, built-in render pipeline, legacy Input Manager.

## M2: home roost, 4 species, 4 isles, touch

### Loop
**Home Roost** (build, upgrade, train) -> **Map** (pick an isle) -> **Raid** (deploy, then an autonomous 2-4 min battle) -> **Result** (loot) -> back home.

- **Economy** (`Sim/Roost.cs`, `Sim/Campaign.cs`): two currencies, **Amber** (capped by the Amber Pit) and **Bone Shards**.
  Raids pay amber + shards; a first clear pays a bonus and unlocks the next isle. Spends are validated by the sim, never the view.
- **Home grid:** 10 x 7 cells of Art Dev's 2 m tile. Footprints: Roost Heart 3x3, Workshop 3x2 (long side on X, door +Z),
  Hatchery 2x2, Amber Pit 2x2, Nest 1x1. Buildings can be moved (ghost shows fit) and upgraded.
  - **Hatchery** level unlocks species (Dilophosaurus at Lv2, Tyrannosaurus at Lv3).
  - **Workshop** trains dino levels. **Nests** raise the flock size cap. **Amber Pit** raises the amber cap.
- **Species:** Velociraptor (fast swarm, nearest target), Ankylosaurus (tank, goes for towers), Dilophosaurus (ranged spitter),
  Tyrannosaurus (heavy, goes for the Roost Heart).
- **Defenses:** Roost Heart, Peck Tower (single target), Fan Spitter (cone spray, punishes swarms),
  Boulder Nest (slow lob with a minimum range, hunts tanks), Spike Hedge (walls; chewing through pricks).
- **Isles** (fixed layouts, `Sim/IsleLayout.cs`):
  1. **Driftwood Cove** - Peck Towers and a hedge ring; west and south beaches.
  2. **Coral Shallows** - Fan Spitters; south and east beaches.
  3. **Pinecrest Ridge** - a rock ridge with three passes; Boulder Nests.
  4. **Ember Caldera** - a walled crater with every defense; beaches on all sides.
- **Raid length:** the raid clock is 3:00. A sensible plan wins in about 2:20-2:45. A too-small flock is wiped out in 25-50 s,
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
| Pause / spectate speed | P or Esc / F (x1, x2) | Pause and x2 buttons |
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

**Audio:** `battle_loop` (0.5, loops) crossfades with `home_roost_loop` and ducks under stingers; species calls at 0.75
(`raptor_chirp`, `ankylosaurus_call`, `dilophosaurus_call`, `tyrannosaurus_call`); `peck_tower_shot` fire + `tower_peck` hit;
`fan_spitter_shot`, `boulder_nest_shot` / `boulder_nest_impact`, `spike_hedge_crunch`; `roost_crack` when the Heart breaks; amber and bone pickups on loot;
win/lose stingers; `craft_splash` on placing/landing. Every SFX is throttled per clip.

## Building and testing
Every Unity launch on the shared box must be guarded: `pgrep -x Unity` must be empty, check `df -h /`, and hold `flock /tmp/unity-build.lock`.

- WebGL build: `Unity -batchmode -nographics -projectPath . -buildTarget WebGL -executeMethod DinoWorlds.EditorTools.BuildWeb.Build`.
  Output defaults to `/workspace/dino-worlds-reboot-build/webgl-m2` (outside the repo); set `DW_BUILD_OUT` to override.
  The build only generates `Scenes/Main.unity` if it is missing, so it never rewrites the committed scene.
- Tests: `-runTests -testPlatform EditMode` (sim layout, determinism, outcomes, raid length, species/defenses, economy, campaign,
  input logic) and `-testPlatform PlayMode` (the real `GameController`: home spend -> raid -> loot -> retry -> home, every isle
  matching the pure sim, pause and spectate speed).
- Browser smoke: serve the build, then `NODE_PATH=<puppeteer-core dir> node Tools/qa/webgl_smoke.mjs http://localhost:8812/ <shotDir>`.
  It covers a plain load, the desktop flow (build, map, refused START, hand-built plan, pause, win, mashing, camera reset, home,
  unlock), the touch flow (taps, drag, pinch, re-centre, start, retry) and per-isle hashes, with zero console errors.

QA-only URL hooks (all inert without `?qa`): `isle=0-3`, `preset=strong|weak|rush|short`, `grant=A,S` (amber, shards),
`autostart=1`, `speed=N`, `scenery=N`. They add `DW:` console lines (screens, economy, phases, results, slots, ticks, UI button
positions, refusals, pause, camera, touch).
