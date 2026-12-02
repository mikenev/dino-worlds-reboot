# Dino Worlds (reboot)

A small, toy-like Unity WebGL game: an all-dinosaur flock raids fixed, hand-designed enemy isles.
Deploy landing craft on the shore, press Start, and watch the fight play out on its own.

Engine: **Unity 6000.3.26f1**, WebGL target, built-in render pipeline, legacy Input Manager.

## M1: deploy and autonomous fight

- **One fixed isle, Sunscale Cove** (`IsleLayout.SunscaleCove`, ASCII map in code). Its terrain, defenses and
  shore slots never change. Only cosmetic scenery (palms, pebbles, flowers) varies between visits, and the sim never reads it.
- **Defenses:** a 2x2 **Roost Heart** (destroy it to win), 6 **Peck Towers** (they peck the nearest dino in range),
  and **Spike Hedges** (walls that paths go around; dinos that chew through them get pricked).
- **Units:** **Velociraptor** (lime: fast and fragile, claws the nearest building) and **Ankylosaurus**
  (slate: slow and tough, goes for the nearest Peck Tower first). Both use Art Dev's Checkpoint 2 meshes.
- **Deployment:** click a glowing shore ring to beach a landing craft (up to 4 craft, 3 dinos each, 12 total). Then press **Start**.
- **Autonomous battle:** there are no orders after Start. Esc only pauses.
- **Result:** you win when the Roost Heart falls. You lose when every dino is down, or when the 4:00 raid clock runs out.
  **Retry** goes straight back to deployment with your last plan kept.
- A sensible full deployment wins in about 2.5 minutes. An under-strength one runs out of dinos in about 2.3 minutes.

### Determinism

`Assets/DinoWorlds/Scripts/Sim` is engine-free C# (`noEngineReferences`):

- integer math only (milli-tiles and ticks)
- a fixed 10 Hz tick
- a deterministic 8-way Dijkstra with a fixed neighbour order and ties broken by tile index
- iteration by stable ids
- no randomness at all

The view runs the sim from a frame-time accumulator. Frame rate only changes how many ticks run per frame, never what a tick does.
`Battle.StateHash()` hashes the full state.

### Controls (desktop)

| Action | Input |
|---|---|
| Pan | Right/middle-drag, WASD or arrow keys |
| Zoom | Mouse wheel, or `+` / `-` |
| Place / select landing craft | Left-click a shore ring (Tab cycles craft) |
| Add Velociraptor / Ankylosaurus | `1` / `2`, or the tray buttons |
| Undo last dino / pull craft | Backspace / Delete |
| Start raid | Space, Enter or **START** |
| Pause (battle) | Esc or P |
| Retry (result) | R, Space or **RETRY** |

The camera matches Art Dev's style frame:
- rotation (52, 0, 0)
- position = target + (0, 29.94, -23.40), so 38 m back
- a 35 mm physical lens on a 36 mm sensor

There is no yaw or orbit. Pan moves the target and zoom changes the distance (14–48 m).

## Assets (reboot sample pack, approved at Checkpoint 2)

| What | Source | Where |
|---|---|---|
| Velociraptor and Ankylosaurus meshes (static FBX, metre scale, face +Z) | Art Dev | `Assets/DinoWorlds/Art/Models/` |
| Tray card art (crops of the 3/4 turnaround renders) | Art Dev | `Assets/DinoWorlds/Art/UI/` |
| Look and tray layout | Art Dev's `DW_Isle_StyleFrame.png` and `DW_DeployTray_UIMock.png` | Rebuilt in code (`IsleView.cs`, `GameController.cs`) |
| `home_roost_loop.ogg`, `craft_splash.ogg`, `raptor_chirp.ogg`, `tower_peck.ogg` | Audio Dev (original) | `Assets/DinoWorlds/Audio/` |
| Luckiest Guy (headings) | Astigmatic, Google Fonts, **Apache License 2.0** | `Assets/DinoWorlds/Fonts/LuckiestGuy/` (+ `LICENSE.txt`) |
| Baloo 2 (body) | Ek Type, Google Fonts, **SIL OFL 1.1** | `Assets/DinoWorlds/Fonts/Baloo2/` (+ `OFL.txt`) |

**How they're used:**
- The meshes are scaled to fit the 1 m tile grid: the raptor at 0.5 and the ankylosaur at 0.42. They're static, so motion is a code-driven trot bob, tilt and attack hop.
- The Roost Heart, Peck Tower, Spike Hedge, isle and scenery are still code-built primitives, coloured to the style frame. The enemy colour is coral red.

**Audio wiring:**
- The music loop plays throughout.
- The splash plays when you place a craft and when each craft lands.
- The chirp plays when raptors land or strike, throttled.
- The peck plays on Peck Tower shots, throttled.

## Building and testing

Every Unity launch on the shared box must be guarded: `pgrep -x Unity` must be empty, check `df -h /`, and hold `flock /tmp/unity-build.lock`.

- WebGL build: `Unity -batchmode -nographics -projectPath . -buildTarget WebGL -executeMethod DinoWorlds.EditorTools.BuildWeb.Build`.
  The output defaults to `/workspace/dino-worlds-reboot-build/webgl-m1`, outside the repo. Set `DW_BUILD_OUT` to override it.
  The build regenerates `Assets/DinoWorlds/Scenes/Main.unity` and `Materials/ToyBase.mat` from code.
- Tests: `-runTests -testPlatform EditMode` covers the sim's determinism, outcomes, raid length and flow.
  `-testPlatform PlayMode` drives the real `GameController` and views through win, retry and lose.
- Browser smoke: serve the build, then run `NODE_PATH=<puppeteer-core dir> node Tools/qa/webgl_smoke.mjs http://localhost:8811/`.
  It checks for console errors, the real click-and-keyboard deployment, win, lose and retry, and that the hash matches across scenery and speed.
  It also saves screenshots.

QA-only URL hooks (all inert without `?qa`): `preset=strong|weak|rush|short`, `autostart=1`, `speed=N` (spectator fast-forward), `scenery=N`.
They also add `DW:` console lines for phases, results, slots and ticks.
