# VR Fear Exposure Game – "Skyline Mission" (Acrophobia) – AI Handoff README **v2**

**Version history**
- **v1 – Bug-fix pass** (see `AI_HANDOFF_README_v1.md`): collisions, window/terrace, colliders + standing planes,
  head-follow UI, multi-floor elevator, fall = death + respawn menu, feet, 3D skyline, rendering quality.
- **v2 – Immersion pass** (this file, section 9): made to match a 360° "Fear of Heights" VR reference video the
  client found genuinely frightening: generated sound (the game was silent), wind/gusts/haptics, edge awareness,
  golden-hour light + cinematic grade, birds + eagle fly-by, elevator guide rails, plank creaks.
  **This file is complete – give only this one to a new model.**

> **Give this file to any AI model (or developer) before asking it to change the project.**
> It explains what the project is, how it is built, what was broken and why, the rules every change
> must follow, and how to verify a change. Read it top to bottom once; then use the sections as reference.

---

## 0. How to brief a new model (copy-paste prompt)

```
You are working on a Unity 6 VR (Meta Quest) therapy game: "Phobia Phased – Skyline Mission" (fear of heights).
Project root: D:\Faizan-Work\Setups\VR_Fear_Exposure_Game
First read AI_HANDOFF_README.md (this file), then Assets/Scripts/Level1/SKYLINE_FIXES.txt,
then the design docs (Level_1.docx and Skyline_Mission_Level_Design_Document_Fear_of_Heights.docx).
Rules:
1. Diagnose from the real files (scripts, Level-01.unity YAML, Envirnment.gltf) before changing anything.
   State the root cause with evidence (object name, field, value) before proposing a fix.
2. Never break the public APIs listed in section 5. Keep namespace FearExposure.Level1.
3. Scene changes go into an Undo-able editor menu tool (like Editor/SkylineFixes.cs), never hand-edited YAML.
4. Respect the Quest budgets and VR comfort rules in section 7.
5. After the change, give me: what was wrong, what you changed (files), how to test it in Play mode.
Task: <describe the task>
```

---

## 1. Project facts

| Item | Value |
|---|---|
| Unity | **6000.5.2f1** (Unity 6), URP **17.5** |
| XR | XR Interaction Toolkit **3.5.1** (Starter Assets XR Origin), OpenXR + Meta OpenXR, Meta XR SDK 205 (installed, mostly unused), XR Hands |
| Input | Input System 1.19 (`ENABLE_INPUT_SYSTEM`) |
| Model import | **UnityGLTF** (Khronos) 2.24 – environment comes from Blender as `Assets/Env/mat/Envirnment.gltf` (+ .bin) |
| Build scene | `Assets/Scenes/Game-01/Level-01.unity` (only scene in Build Settings) |
| Level scripts | `Assets/Scripts/Level1/` – namespace `FearExposure.Level1`, no asmdef (compiles into Assembly-CSharp) |
| Editor tools | Menu **Level 1 > …** (`Assets/Scripts/Level1/Editor/`) |
| Version control | git (+ Plastic folder). Commit before running editor tools. |
| Target | Meta Quest, 72 Hz, Android quality level "Low" (index 1) + its URP asset |
| Editor testing | XR Device Simulator is in the scene (editor only) |
| Unity MCP | `com.ivanmurzak.unity.mcp` is installed – an AI can drive the editor if it is connected |

Design source of truth: the two .docx files. Key design rules (Skyline doc):
- Intensity is raised with **levers** (height, path width, protection, stability, transparency, wind,
  light, sound, time pressure, guidance, movement sensitivity, edge proximity) – never by taking control away.
- Level 1 = mild: railings, wide paths, no wind, no timers, strong guidance, ~8–10 min.
- Safe spot / comfort return always available; pause/exit never penalised.
- Courage Points from behaviour (look-down time, edge dwell, completing without safe spot…).
- **Deviation requested by the client:** falling = death + choose respawn floor (25/50/75). The doc says
  "never dies"; the client overrode it. Keep the wording calm and log every death as a "slip".

---

## 2. World layout (real coordinates – used by tools and code)

The tower is centred at world origin. **Floors are stacked at their real heights** (≈ 4 m per floor):

| Floor | Label | Walk surface Y | Notes |
|---|---|---|---|
| Ground lobby | `G` | **1.2** | `Lobby_*`, plaza `MainTower_Plaza` at 0.0 |
| 25 | `25` | **100.0** | Observation lounge (`F25_*`) |
| 50 | `50` | **200.0** | Sky terrace – **game starts here** (`[Level1]/SpawnPoint` 10.4, 200, 0) |
| 75 | `75` | **300.0** | Construction level (`F75_*`), partly open edges |
| Roof (100) | `R` | **400.0** | `Roof_Surface`, Skydeck (glass floor/balustrade) at z ≈ 19–22 |

Floor-50 details:
- Slab x −28…28, z −24…24. Glass curtain walls `F50_North/South/East/West_Glass` (+ `_Frame`).
- **East glass has a 5.6 m opening at z −2.8…2.8** (the "big window") onto the **terrace** `F50_Terrace`
  (x −36…−28, z −9…9), glass railing `F50_TerraceGlass` at x ≈ −35.9 (1 m high), planters at z ±7–8.
- Window step stand zone `[Level1]/Step2_Window/Zone_Stand` at (−33.6, 200, 0) on the terrace.

Elevator:
- Moving cab root: **`Envirnment/Elevator`** (cab floor = cab root Y + 1.22). Cab shell `Elevator_CarShell`
  world x 11.04…13.49 (door side = min X, facing −X), z ±1.1.
- Cab stop Y (cab root): G ≈ 0.0, 25 ≈ 98.8, 50 = 198.8, 75 ≈ 298.8, R ≈ 398.8.
- Landing doors `LandingDoor_<G|25|50|75|R>_<L|R>` (aligned to x ≈ 10.97, slide ±0.55 m along Z).
- Cab doors `CarDoor_L/R` (now children of the cab, x ≈ 11.16).
- Call buttons `CallButton_<floor>` (on each landing), cab buttons `LiftButton_<floor>` (panel inside cab),
  plus generated `Btn_DoorOpen` / `Btn_DoorClose`.
- Elevator core `Core_<floor>_Shell` x 11…20.5 (doorway opening z ±0.55, h 2.2 m).
- Controller: `[Level1]/World/Elevator` (ElevatorController + SlidingDoor holders `LandingDoors_*`, `CabDoors`).

Surroundings: `Bldg_Near_01..43` (glTF, 98–262 m out, mostly below 200 m), procedural
`City_Skyline3D` (generated, 190–960 m, ~250 towers), ground ring, `SKY` dome, distance fog.

Immersion objects: `[Level1]/Systems/Immersion` (ImmersionDirector + BirdFlock, creates its audio sources at runtime),
`Elevator_ShaftRails` (generated rails/brackets/cables behind the cab glass, not part of the hide-while-riding list),
`Global Volume` + `Assets/Generated/Skyline/SkylineImmersion_Volume.asset`.
Roof plank (already modelled): `Beam_Narrow_IBeam` (x −15, z −21.4…−36) + `Ledge_FinalPlank` (z −34…−39) off the
roof's north edge through `Parapet_N_Demolished` – tagged `NarrowPath`. `Skydeck_GlassFloor` tagged `GlassBridge`.

Collision helpers: `[Collision]/StandingPlanes/Stand_*` (invisible 40 cm boxes under slabs),
`[Collision]/SafetyGround` (4 km box at y −1), the client's own invisible `Plane` (y 0, 2 km).

⚠️ Gotchas
- The root is spelled **`Envirnment`** (typo is load-bearing – scripts find it by name).
- glTF meshes often have **vertices baked near world positions** while the Transform sits elsewhere.
  **Always use `Renderer.bounds`, never `transform.position`, to know where something really is.**
- UnityGLTF flips X when importing (glTF x → Unity −x).
- Hidden helper objects exist (renderer disabled, collider enabled), e.g. `F100_FloorSlab (2)`,
  `Plane`. `F50_FloorSlab (1)` was one too and is now disabled (it was an invisible floor in the air).

---

## 3. Runtime architecture (Assets/Scripts/Level1)

```
[Level1] (Level1Director)              runs Steps in list order, owns Instructions/Courage/Fade
 ├─ Step1_SafeRoom … Step7_Final       each a LevelStep (OnBegin → Finish()); director toggles them on/off
 ├─ World/Elevator (ElevatorController + SlidingDoor holders)
 ├─ World/RespawnPoints/Respawn_25|50|75
 ├─ World/RestArea, SafeSpot_A/B (rooftop), SafetyBoard …
 └─ Systems/ InstructionPanel(FollowPanel) · FadeOverlay · CourageScore · ComfortReturn
             · FallDeath · PlayerFeet(VRFeet) · Immersion(ImmersionDirector + BirdFlock)
             · Ambience (music slot, empty) · CompletionScreen
XR Origin (XR Rig) prefab instance + PlayerRig   ← the ONLY place other scripts get head/hands/feet from
```

| Script | Role / key facts |
|---|---|
| `Core/Level1Director` | Validates setup on Start, fades in, places player at SpawnPoint, runs steps. F6 = skip step. |
| `Core/LevelStep` | Base class: `OnBegin`, `Finish()`, `Say()`, `Award()`, `Validate()`. |
| `Player/PlayerRig` | Singleton. Head/hands/feet, `PlaceFeetAt`, **`TeleportFeetTo`** (CC-safe), `AttachTo/Detach` (cab), **`SetMovementEnabled(on, keepTurning)`**, `RaycastGround` (ignores own colliders), `EnsureCollisions()` (forces XRBodyTransformer to use the CharacterController, radius ≥ 0.2). |
| `Player/ZoneVolume` | Collider-free box test on `PlayerRig.BodyPosition`. Only runs while enabled (its step active). |
| `Player/LookTarget` | Gaze-dwell targets. |
| `Player/ComfortReturn` | Hold both grips (H in editor) → fade to nearest safe spot **on the same floor**. |
| `Player/FallDeath` | Drop > 3.5 m below last ground (or y < −15) → slip logged → fade → runtime panel "Floor 25/50/75" (draws over the fade: queue 4001, ZTest Always) → respawn. Ignores elevator rides/teleports. |
| `Player/VRFeet` | Procedural shoes + shins under the head, on layer Ignore Raycast, children of the rig. |
| `Interaction/ElevatorController` | Multi-floor queue. All buttons always work. Rider is parented to cab, CC off, movement off but **turning on**. `hideWhileRiding` renderers get `forceRenderingOff` during the ride so the glass back wall shows the city. Doors re-open if the player is in the doorway. Events: `Departed(floor,rider)`, `Arrived(floor,rider)`, legacy `RideStarted/RideFinished`. |
| `Interaction/SlidingDoor` | Panels slide by `openOffsets` (parent-local). `IsOpen/IsClosed`. |
| `Interaction/WorldButton` | XRSimpleInteractable (ray select/activate, poke via XRPokeFilter) + edge-triggered hand proximity. `alwaysInteractable` for elevator buttons; `pressWithHead` OFF. |
| `UI/FollowPanel` | Lazy-follow world canvas: yaw **and pitch** dead zones, faces the head. |
| `UI/FadeOverlay` | Black quad 0.2 m in front of the camera, render queue 4000. |
| `Steps/HallwayStep` | Call button (or any ride) → finishes. |
| `Steps/ElevatorRideStep` | Highlights R; finishes when the player **arrives at R inside the cab**; other floors allowed. |
| `Audio/ProceduralAudio` | Generates every clip in code (wind low + whistle, city, room tone, elevator hum, ding, door slide, click, whoosh, chirp, creak, heartbeat, horn). Seamless loops, cached. |
| `Audio/ImmersionDirector` | `[Level1]/Systems/Immersion`. Senses **openness** (8 head rays, glass = closed, ceiling check), height, **near edge** (no ground within 6 m at 0.9 m around the feet), **looking into the drop**, plank under feet (tag `NarrowPath`). Mixes wind/city/room, gusts (+controller buzz), creaks, optional heartbeat, distant horns, sky-dome drift; fills silent elevator/door/button sources. Exposes `Openness, NearEdge, LookingIntoDrop, LookDownSeconds, EdgeDwellSeconds, Gust`. |
| `FX/BirdFlock` | 16 procedural birds orbiting 120–430 m + an eagle-sized bird gliding past at eye level every 35–80 s (line-cast so it never crosses walls; may pass behind glass). Whoosh + chirp. |
| `FX/PlatformPostFX` | On the Global Volume: post-processing ON for PC/Link, OFF on standalone Quest unless ticked. |
| `Editor/SkylineFixes` | Menu **Level 1 > Skyline Fixes > 0–10c**. All scene fixes, Undo-able, writes `Assets/Generated/Skyline/SkylineFixReport.txt`. Re-runnable (idempotent). |
| `Editor/AddEnvironmentColliders`, `SetupLevel1Buttons`, `Level1HierarchyBuilder` | Older tools. Prefer SkylineFixes; the old collider tool only covers Y 195–425. |

Level 1 flow (Level_1.docx): Safe room (50) → big window observation → hallway arrows → elevator →
rooftop arrival → find 3 coloured rooftop objects + collectibles → final look-down → completion screen.

---

## 4. What was broken and the root causes (Nov 2026 pass)

| Symptom reported | Root cause found | Fix |
|---|---|---|
| Player passes through 50th-floor glass ("mirrors") and falls; falls through ground | Scene override on XR Origin > Locomotion > `XRBodyTransformer.m_UseCharacterControllerIfExists = 0` → no collisions at all; gravity provider sphere-cast tunnels at speed | Forced ON (scene + runtime), capsule radius 0.2, standing planes, SafetyGround |
| Can't reach the big window | `F50_Terrace` had a **convex** MeshCollider = solid 4 m hull over the terrace | Convex → exact; invisible air floor `F50_FloorSlab (1)` disabled |
| Lobby has no collider | Old collider tool only did Y 195–425 | All floors get colliders + standing planes; static flags |
| UI doesn't float when looking up/down | FollowPanel followed yaw only, fixed at eye height | Pitch follow with dead zone |
| Elevator buttons only work when UI says | Steps called `SetInteractable(false)` on all panel buttons | `alwaysInteractable`, multi-floor queue |
| Doors open/close by themselves | Proximity press re-fired every 0.6 s (hand **or head** within 22 cm; keys 12 cm apart) | Edge-triggered, head off, 6 cm radius, open/close buttons, doorway safety |
| Doors don't open at 25/50/75/100 | Only 2 SlidingDoors; floor-50 landing doors were children of the cab; roof doors inactive; cab doors left at ground | All five floors wired; doors re-parented/aligned; cab doors moved into cab |
| No view / no free look in elevator | Cab inside a closed core; `SetLocomotionEnabled(false)` deactivated the whole Locomotion object (no turning) | Glass back wall (mesh split → generated asset), hide-while-riding list, turning kept on |
| Fall should be death + choose 25/50/75 | – | `FallDeath` |
| Feet not visible | No body | `VRFeet` |
| Surrounding buildings not 3D | Floor-50 windows showed the flat `SKY` image; near buildings are below 200 m | Procedural skyline rings + ground ring + fog |
| Environment looks worse than Blender | Quality "Low": no shadows, render scale 0.8, MSAA off, aniso 1. glTF has only ~82k tris → Blender modifiers not applied on export | Quality/URP/texture fixes; re-export instructions |
| (found) Comfort return to rooftop from any floor | Nearest spot ignored height | Same-floor spot or floor respawn point |

---

## 5. Public APIs other code relies on (do not break)

- `PlayerRig.Instance`, `.Head`, `.LeftHand/.RightHand`, `.RigRoot`, `.FeetPosition`, `.BodyPosition`, `.HeadYaw`,
  `.HeadPitchDown`, `.InputLocked`, `.IsAttached`, `PlaceFeetAt`, `TeleportFeetTo`, `AttachTo`, `Detach`,
  `SetLocomotionEnabled`, `SetMovementEnabled`, `IsWithinReach`, `Pulse`, `RaycastGround`.
- `ElevatorController`: `OpenCabDoor()`, `CabDoorOpen`, `StartRide()`, `IsRiding/IsMoving`, `RideStarted`,
  `RideFinished`, `Departed`, `Arrived`, `Request(int)`, `RequestFloor(string)`, `IndexOf`, `Floors`,
  `CurrentFloor`, `PlayerFloorIndex()`, `IsPlayerInsideCab()`, `GetRespawnPoint(int)`, `Validate`.
- `WorldButton`: `Pressed`, `onPressed`, `SetInteractable`, `SetAttention`, `SetAlwaysInteractable`.
- `SlidingDoor`: `Open/Close/IsOpen/IsClosed`, events `Opened/Closed`.
- `LevelStep` lifecycle and `Level1Director.Current` (`.Instructions`, `.Courage`, `.Fade`).
- `FallDeath.Instance`, `Died`, `Respawned`, `Slips`, `RespawnPointNear`.
- `ImmersionDirector` read-only state + `PlayOneShot`, static `PlayAt(clip, pos, vol, minDistance)`;
  `ProceduralAudio.<Clip>`; `SlidingDoor.SetSoundsIfMissing`, `WorldButton.SetPressSoundIfMissing`.
- Serialized field **names** must not be renamed (scene data would be lost). Add new fields with safe defaults.

---

## 6. How to make changes (the reasoning method used so far)

1. **Reproduce from data, not guesses.** Read the script, then the scene YAML (`Level-01.unity`) for the
   real serialized values and overrides (prefab instance `m_Modifications` matter – that is where
   `m_UseCharacterControllerIfExists = 0` was hiding). Read `Envirnment.gltf` JSON/bin for real geometry
   (bounds, triangle counts, openings). Compute world bounds = scene world matrix × glTF mesh vertices (x flipped).
2. **Name the root cause** with evidence before writing code.
3. **Fix at the right layer:** runtime behaviour → script; scene wiring → an Undo-able `[MenuItem]` in
   `Editor/SkylineFixes.cs` (idempotent, logs FIXED/OK/WARN to the report); project settings →
   SerializedObject on the settings asset. Do not hand-edit .unity YAML.
4. **Keep APIs and serialized names**; add `EditorConfigure(...)` methods under `#if UNITY_EDITOR`
   when a tool needs to set private fields.
5. **Think about interactions:** elevator ↔ FallDeath (riding is not falling), teleports ↔ fall detection
   (big jump = teleport), CC on ↔ teleport (use `TeleportFeetTo`), new visuals ↔ ground raycasts
   (put them on Ignore Raycast), buttons ↔ proximity (edge-trigger).
6. **Look for neighbours of the bug** (e.g. the fix for doors revealed cab doors at ground level and the
   ComfortReturn height bug).
7. **Verify** (section 8) and report what changed and how to test.

---

## 7. Rules every change must follow

VR comfort (vr skill + design doc)
- Never move the camera without the player's intent except the elevator; no camera shake, no forced
  acceleration; snap turn available; vignette during movement; fades ≤ 1 s; keep a stable horizon.
- Player must stay in control: pause/exit/comfort return always available.

VR UI (Meta `hz-unity-meta-quest-ui` skill)
- World Space canvases, **scale 0.001** (1 unit = 1 mm), no CanvasScaler, children scale 1 and z 0.
- Distance 1.5–3 m (≥ 0.5 m). Body text ≥ 40–48 pt at 0.001 scale (≈ 40 mm+). Buttons ≥ 250×100 units,
  ≥ 50 units apart. TextMeshPro only. `raycastTarget` off on non-interactive graphics.
- Interactive canvases need `TrackedDeviceGraphicRaycaster` (XRI) and the scene `XR UI Input Module`.
- Prefer lazy-follow (FollowPanel) over head-locked HUDs.

Performance (Quest, unity-developer skill + design doc §12)
- 72 Hz minimum. Aim < ~750k visible tris, < ~150 draw calls. Baked lighting; LOD/impostors for far city;
  static flags on everything that doesn't move; one material per far-city chunk; no realtime point lights.
- Texture compression ASTC, aniso on ground/facades, render scale 1.0, MSAA 4x, HDR off, 1 shadow cascade.
- Avoid per-frame allocations (no LINQ/`new` in Update), cache components.

Physics
- Player = CharacterController driven by XRI (`useCharacterControllerIfExists` ON). Walkable slabs use
  thick invisible boxes; other static geometry uses non-convex MeshColliders; **never convex** for
  static architecture. Moving parts (cab, doors, buttons) are not static.

Blender → Unity pipeline
- Export glTF 2.0 with **Apply Modifiers ON**, normals + tangents, +Y up; bake procedural materials to
  textures; keep object names (scripts find many objects by name); apply scale/rotation.
- After re-import: run **Level 1 > Skyline Fixes > 0. RUN ALL FIXES** again (it is idempotent).

---

## 8. Verify checklist (Play mode, XR Device Simulator or Quest Link)

1. Console: no red errors; `[Level1 setup]` shows no errors.
2. Walk into the floor-50 glass – you stop. Walk through the big east opening onto the terrace – allowed;
   railing stops you.
3. Look up/down – instruction panel glides back into view.
4. Elevator: call from 50 → doors open; ride to 25, 75, G, R and back; doors (landing + cab) open at each;
   OPEN/CLOSE work; standing in the doorway re-opens doors; turning works while riding; the back glass
   shows the city.
5. Jump off the roof/terrace (or right-click FallDeath > *Die (test)*) → panel → pick 25/50/75 → you stand
   there, facing away from the elevator.
6. Look down – shoes visible, step when moving, ride the elevator with you.
7. From floor 50 windows you see 3D towers at and above eye level.
8. Profiler on device: frame time < 13.8 ms.
9. Sound: indoors = low muffled wind + room hum; step onto the terrace/roof = loud, bright, wide wind; gusts every
   8–20 s with a light controller buzz; the elevator hums and dings; doors slide; buttons click.
10. Ride the elevator: rails and brackets stream past the glass, the city and low sun outside.
11. Within ~1 min outdoors a large bird glides past at eye level with a whoosh; small birds circle above and below.
12. Walk the roof beam/plank (north edge): creaks + buzz underfoot. Step off = fall = respawn menu.

---

## 9. v2 – Immersion pass (from the reference video)

**Reference:** "360 FEAR OF HEIGHTS – Are you brave enough? (VR)", 2:36, rendered 360°. Timeline: street level →
open window-cleaner lift rising along a tower (big cable winch beside you, ground dropping away) → step out onto a
narrow wooden plank sticking out past a roof edge between skyscrapers, pipe railing beside → eagle flies past →
sunset → night/aurora → outro. Audio (measured): loud low-frequency rumble during the ascent (≈57 % of energy below
200 Hz), then broadband wind with gusts at the top, a high-pitched spike at the eagle, quieter later.

**Why it feels real → what we did**

| Reference cue | Implementation |
|---|---|
| Sound carries half the fear: rumble on the way up, wind that swells at the top | `ProceduralAudio` + `ImmersionDirector` (the scene's sources had no clips) |
| Wind depends on exposure | Openness rays: behind glass = muffled (low-pass 600 Hz) and quiet; open air = bright (5.5 kHz), loud, stereo-wide; scales with height |
| Gusts | Every 8–20 s, whistle layer, controller buzz when outside |
| Open ascent with things passing close | Glass back wall (v1) + `Elevator_ShaftRails` (rails, bracket every 4 m, cables) |
| Low golden sun, long shadows, warm haze | `ApplyLighting(true)`: sun 16° elevation toward the elevator glass side, warm colour, trilight ambient, warm linear fog |
| Film look | ACES tonemapping, warm grade, soft bloom, light vignette – PC/Link only by default |
| Plank past the edge | Already modelled on the roof – tagged `NarrowPath`: creaks + haptics. Not yet a Level 1 task. |
| Living world | Birds above and below the player, eagle fly-by, sky-dome drift, distant horns from the street |
| Edge fear in the body | Near-edge / look-down detection → wind closer, optional heartbeat, metrics for Courage Points |

**Tuning knobs (Inspector on `[Level1]/Systems/Immersion`):** `windOutside/windInside/cityAtGround/roomTone`,
`extraWindClip` (auto-set to `Assets/Audio/wind…mp3`), `gustEverySeconds`, `gustHaptics`, `edgeDropMeters`,
`heartbeatNearEdges` (OFF – design doc says heartbeat off in Level 1, on in L2/L3), `awardCourageForLooking`
(OFF – turn on to award 1 point / 5 s of look-down, capped 15), `skyDegreesPerSecond`, `distantHorns`.
BirdFlock: `birdCount`, `orbitRadius/Height`, `flyByEverySeconds`, `flyByDistance`, `eagleWingspan`.

**Design-doc deviations (client's choice, keep them switchable):**
- Golden hour instead of Level 1 "bright daylight" → menu **10b** restores bright day, **10c** golden hour.
- Fall = death (v1).

**Not reproducible on Quest 1:1:** the reference is an offline-rendered video (path-traced light, volumetric clouds,
photoreal assets). On Quest we get the same *cues* (sound, motion, scale, light direction, haze, near-field
parallax, haptics), which matter more for presence than pixel quality. Stereo depth and head-tracked parallax in our
game are actually stronger than in a 360 video.

---

## 10. Known limits / next steps

- Scripts were syntax-checked outside Unity; first compile happens on the client's machine – check the Console.
- The glass-wall mesh split picks triangles on the cab's back plane; if the cab model changes, re-run step 3.
- Level 2 / Level 3 (construction site, summit, glass bridge, wind, drone "Skye") are designed in the doc
  but not built. Build them with a **lever ScriptableObject** per level (design doc §12) and reuse
  PlayerRig / FallDeath / ElevatorController / FollowPanel / WorldButton.
- Adaptive scaling, data logging (look-down time, edge dwell, slips → CSV), therapist override: not yet built.
- Optional: full-body avatar from `Assets/VR Body` (Ch32 + IK scripts) – heavier; feet-only chosen on purpose.
- From the reference, still to build: (1) start the experience at **street level** and ride up (G → 50) so the
  player feels the climb; (2) an **open construction lift / the existing `Gondola_Cradle`** on the south facade as an
  outside ride (Level 2 per the doc); (3) the **roof plank** as a guided task (walk out, look down, return);
  (4) moving **traffic** on the streets (City_Vehicles is one static mesh – needs road splines);
  (5) **wind push** on the plank in L2/L3 (doc §5.2: telegraphed, capped, never pushes off).
- Procedural sounds are deliberately simple; swap in recorded clips any time (ImmersionDirector mixes `extraWindClip`;
  assign clips directly to the elevator `Rumble`/`Ding` sources and they are kept).
