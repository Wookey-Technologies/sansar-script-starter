# Sansar Platform Constraints and Gotchas

Hard facts about the Sansar scripting environment, verified against the Sansar client
(47.10.0, November 2026 build) and its script import pipeline. When old forum posts, tutorials or
even comments in the example scripts disagree with this document, trust this document —
and when in doubt, trust the assemblies and API docs in this repository over everything.

## Compilation environment

Sansar compiles your `.cs` files itself when you import them (you never upload DLLs).
The importer uses:

| Setting | Value |
|---|---|
| Compiler | Roslyn (C# compiler), invoked with `-langversion:latest` |
| Effective max C# version | **C# 7.3** (the bundled Roslyn is 2.8.x) |
| Target framework | .NET Framework 4.7.2, class library |
| Preprocessor define | `SERVERSCRIPT_1_1` |
| Referenced assemblies | `Sansar.Script.dll`, `Sansar.Simulation.dll`, `Mono.Simd.dll`, `System.ComponentModel.DataAnnotations.dll` + the standard library (subject to the whitelist below) |

Practical consequences:

- String interpolation (`$"..."`), expression-bodied members, tuples, pattern matching,
  local functions, `out var` — all fine (C# 6/7 features).
- No C# 8+ features: no nullable reference types (`string?`), no ranges (`a[1..2]`),
  no switch expressions, no default interface methods, no `await using`.
- Old advice saying "Sansar only supports C# 5" is obsolete. It dated from people
  validating locally with the legacy .NET 4.0 `csc.exe`, which is C# 5 only.
  `tools/check.ps1` uses a modern compiler with the settings above.

## The API whitelist

After compiling, Sansar runs an IL-level *Enforcer* over your assembly. Only
whitelisted .NET types and methods may be used; anything else fails the import even
though it compiled. The human-readable whitelist ships in this repo:
[`../api-docs/access.html`](../api-docs/access.html).

Notes on commonly-questioned APIs (current whitelist):

- `System.DateTime.Now` / `.UtcNow` / `.Today` — **allowed** (old advice claiming
  otherwise is obsolete). `System.Diagnostics.Stopwatch` is also allowed and is still
  the best choice for measuring intervals.
- `System.Random`, `System.Math`, `System.Linq`, generic collections — allowed.
- The `System.Math` entry in `access.html` is incomplete in practice: it omits
  trigonometry, `Sqrt`, `Pow`, and other members used in shipped and community
  scripts. If an import rejects a Math member, check that entry first.
- .NET reflection, file I/O, sockets and threads — not available. Use the Sansar APIs
  instead: `ScenePrivate.HttpClient` for HTTP, coroutines instead of threads, and
  Sansar's own `Reflective` mechanism (`[RegisterReflective]` / `FindReflective`) for
  calling into other scripts.
- `System.Text.RegularExpressions` — not whitelisted.

## Execution model

- Scripts run as cooperatively-scheduled **microthreads**; the import pipeline injects
  yield points into your code. There is **no per-frame `Update()`** — use events
  (subscriptions) and coroutines with `Wait(...)` instead.
- Your script's entry point is `public override void Init()`.
- `Wait(TimeSpan)`, `Wait(double seconds)`, `WaitFor(...)`, `StartCoroutine(...)` are
  the scheduling primitives (`Sansar.Script.ScriptBase`).
- A script can be **preempted at almost any point**, including between an `IsValid`
  check and the next line. Code touching agents (players) must expect exceptions —
  an agent can log out at any moment (see Gotchas below).

## Things that kill your script

1. **Any unhandled exception terminates the script permanently.** Wrap agent
   interactions and other volatile operations in `try/catch`.
2. **Throttle exceptions.** Rate-limited functions throw `ThrottleException` when
   called too fast. Known throttle rates:

   | Function | Rate |
   |---|---|
   | `AgentPrivate.SendChat` | 64 calls / 2 sec |
   | `AgentPrivate.OverrideAudioStream` | 5 calls / 10 sec |
   | `AgentPrivate.OverrideMediaSource` | 5 calls / 10 sec |
   | `AgentPrivate.PerformMediaAction` | 5 calls / 10 sec |
   | `AgentPublic.SendChat` | 32 calls / 2 sec |
   | `ScenePrivate.Chat.MessageAllUsers` | 32 calls / 2 sec |
   | `ScenePrivate.CreateCluster` | 100 calls / sec |
   | `ScenePrivate.HttpClient.Request` | 10 calls / sec |
   | `ScenePrivate.OverrideAudioStream` | 5 calls / 10 sec |
   | `ScenePrivate.OverrideMediaSource` | 5 calls / 10 sec |
   | `ScenePrivate.PerformMediaAction` | 5 calls / 10 sec |

   This table is the authoritative copy — worked retry patterns are in the
   [scripting guide's Gotchas chapter](scripting-guide.md#throttle-exceptions).
   When spawning many objects (`CreateCluster`), use a queue/coroutine and catch
   `ThrottleException` with retry — see the
   [spawning guide](spawning-and-grid-guide.md).
3. **Memory limits.** Script memory is tracked per pool: all scene scripts share one
   (large) pool. Subscribe to `Memory` events and see
   `examples/official/MemoryExample.cs`.

## Deferred setters

Most `Set...` functions do not apply immediately; the system batches them. Reading a
value straight after setting it will usually return the old value:

```csharp
rigidBody.SetMass(2.0f);
float mass = rigidBody.GetMass();   // very likely still the old mass!
```

Use `WaitFor(rigidBody.SetMass, 2.0f)` when you must observe the applied value, but
don't wrap every setter in `WaitFor` — it serializes execution and each call waits a
frame or more.

## Editor-facing properties

- Public fields on your script class become editable properties in the scene editor.
  Supported types: `bool`, `int`, `float`, `double`, `string`, `Vector`, `Quaternion`,
  `Color`, `Interaction`, `ClusterResource`, `SoundResource`, and `List<T>` of these.
- Limits: **20 properties** for `SceneObjectScript`, **10** for `ObjectScript`.
  Use `List<T>` properties to pack more data in.
- Metadata attributes: `[DefaultValue(...)]`, `[Range(min,max)]`, `[Tooltip("...")]`,
  `[DisplayName("...")]`.

## Object configuration matters

Many APIs silently require the object to be configured correctly in the editor:

- **Lights**: the light's "Scriptable" flag must be On (`lightComp.IsScriptable`).
- **Meshes** (visibility/materials): the mesh must be scriptable
  (`mesh.IsScriptable`).
- **Movers** (non-physical movement): "Movable From Script" must be On; physics
  objects additionally need motion type "keyframed".
- **Motion types** can only be changed from script toward *more restrictive*
  (dynamic → keyframed), never the other way.
- **Animations**: imported FBX animations are resampled to 30 fps.

Always code the failure path (`TryGetFirstComponent` returning false etc.) with a
`Log.Write` so misconfiguration is diagnosable in the debug console (Ctrl+D in world).

## API evolution notes

The API moves. Heed compiler warnings from `tools/check.ps1` — `[Obsolete]` warnings
tell you the current replacement. Known changes you may hit in older community code:

- `InterruptibleWait(...)` — removed; use `Wait(...)`.
- `StreamChannel.AudioChannel1` — renamed to `StreamChannel.AudioChannel`.
- `Vector.Up` (and friends) — obsolete in favor of `ObjectUp` etc.

New in **48.8.0**:

- Purchases and prizes: `Client.PromptPurchase` opens the Sansar checkout for one
  of the world owner's in-world listings (check `Client.SupportsPromptPurchase`
  first), `ScenePrivate.GetPurchases` looks up a player's purchases of a listing
  over the past 30 days, and `ScenePrivate.PayReward` pays a player from a game
  wallet. `PayReward` works only after the wallet's owner links the world and
  approves the script. None of the three work in edit mode. `PromptPurchase` and
  `PayReward` move real S$: only `PromptPurchaseStatus.Purchased` and
  `PayRewardStatus.Ok` mean the money moved. After `Pending`, call again with the
  same attempt ID or idempotency key and the same inputs; a new one can charge or
  pay twice. Repeating a paid attempt returns `Purchased` with the original
  receipt, so save each receipt's `TransactionId` and grant its item only once. Use
  `SceneInfo.TransactionExperienceId` to tie saved prizes to their world. See
  `examples/official/ScriptTransactionsArcade.cs`.
- Batch motion: `ScenePrivate.Motion` (scene scripts only) spins, orbits, swings
  and places up to 16,384 objects per call with `SetMotions`, `SetPoses`, `GetPoses`
  and `MoveMany`. Build rows with the `MotionSpec` and `MoveSegment` factory
  methods. To be moved, objects need Movable From Script and either no rigid body
  or a keyframed one; `GetPoses` reads any object. `WatchSphere` returns a
  `MotionWatch` that reports objects entering and leaving a sphere.
- Directed hops: `Client.HopTo` throws a player along a `HopPath` of one to four
  `HopLeg`s, and `Client.SetHopChoices` lets the player pick the next hop.
  `SetHopControlStyle`, `SubscribeToHop` and `ClearHops` complete the set. Check
  `Client.SupportsHops` first: both calls throw `NotSupportedException` on older
  clients. See `examples/official/ScriptHopsExample.cs`.
- Script cameras: `ScriptCameraAgentHeadingMode.FaceCursor` turns the avatar to
  the mouse cursor. It is desktop only and needs `FreeDesktopCursor`,
  `ScriptCameraControlMode.AgentControlOnly` and
  `Client.SupportsScriptCameraCursorAim`.
  `ScriptCameraFollowSettings.ContinueFromActive` changes a follow camera that is
  already showing without a jump (`Client.SupportsScriptCameraFollowContinue`).
  Compare `Client.ActiveCameraSelectionId` before a delayed update, so you don't
  take the camera back from another script.
- Combat: shields (`CombatSchemaDefinition.ShieldRoutes`), lasting zones
  (`CombatArena.CreateZone`), sweep attacks (`Sweep`, `SweepBox`, `SweepCapsule`
  and `BeginSweepWindow`), knockback (`CombatApplication.Impulse`), and speed
  changes and movement, jump or fire blocks while an effect lasts
  (`DefineEngineBindings`). `BindTargets` adds targets without hit volumes. See
  `CombatShieldExample.cs`, `CombatSlowZoneExample.cs` and
  `CombatMeleeStunExample.cs` in `examples/official/`.
- Game NPCs (**beta**, so expect changes in later updates):
  `ScenePrivate.SubscribeToEncounterChanged` follows boss fights,
  `ScenePrivate.RaiseStimulus` makes nearby NPCs notice something,
  `ScenePrivate.SetWorldFact` sets a fact that NPC lines and routines can use, and
  `CombatArena.IncludeNpcs` brings combat NPCs into a script's arena. See
  `EncounterExample.cs`, `NpcAlarmBellExample.cs`, `CombatNpcArenaExample.cs` and
  `CombatNpcWeaponExample.cs` in `examples/official/`.
- Snow: `PrecipitationType.Snow` with `PrecipitationProperties.FlakeSize`.
  `PrecipitationFields.All` now includes `FlakeSize`. A script recompiled with
  `All` and no `FlakeSize` selects the finest flakes (0); the scene default is 0.3.
- Script HUDs: private layers get `HudLayer.HideModeChip`, `PointerOnly` and
  `DismissBehavior` (`HudDismissBehavior`). Each script can now show a player 64
  different images.
- `AnimationBoneSubset.Face` plays only the face part of an animation. The
  animation needs face motion made for the avatar's head.
- `assemblies/Sansar.Simulation.xml` and `api-docs/` also list
  `ScriptTransactionsArcade`. Like the other example classes there, it is not
  script API, and the shipped assembly leaves it out.

New in **48.2.0**:

- Script camera heading lock: `ScriptCameraOptions.AgentHeading` takes a
  `ScriptCameraAgentHeadingSettings` (`Mode`, `Forward`). With
  `ScriptCameraAgentHeadingMode.FaceCamera` the avatar faces the camera's
  horizontal forward; with `Fixed` it faces a fixed horizontal world `Forward`
  (XY length must be nonzero). Movement then strafes relative to the camera
  instead of turning the avatar. `Free` or null keeps the user's normal facing.
  Yaw only: avatars stay upright, and in VR only body/locomotion yaw is locked.
  It needs `ScriptCameraControlMode.AgentControlOnly` or `FullControl`, and
  `Client.SupportsScriptCameraHeading`; check that flag before relying on it.
  See `examples/official/ScriptCameraHeadingExample.cs`.
- `CommandAction.Held`: opt in (for example `CommandAction.All |
  CommandAction.Held`) to receive desktop cursor-ray updates while a command is
  held: one when the hold starts, then only when the target or ray direction
  changes, at most 20 Hz per client. On a miss, `TargetingComponent` is
  `ComponentId.Invalid` and `TargetingPosition` is 1000 m along the ray, so
  `(TargetingPosition - TargetingOrigin).Normalized()` is the aim direction.
  Desktop only: VR and gamepad never send `Held`. `CommandAction.All` still
  means `Pressed | Released`, so existing scripts get no extra events. See
  `examples/official/CommandHeldExample.cs`.
- Aircraft are usable. Planes and helicopters can now be imported and built,
  so the 48.1.0 aircraft members (below) have something to act on. There are no
  new aircraft API members in 48.2.0. Use `SetType(VehicleDriveType.Rotor,
  VehicleWheelType.Airframe)` to fly a rig with both wings and a main rotor as a
  helicopter, and `FixedWing` to switch back; aircraft always use `Airframe`.
  Tunables are SI (m/s, rad/s, newtons) even where the editor shows km/h or
  degrees. `examples/official/ScriptLibrary/Scene/AirRaceGate.cs` is a ring-gate
  lap timer for planes.

New in **48.1.0**:

- Vehicle passengers: `VehicleComponent.SeatCount` (driver seat 0 included) and
  `GetOccupant(seat)`, which returns null for an empty or invalid seat. Seat events
  carry `VehicleEventData.SeatIndex`: 0 for the driver, 1 to `SeatCount - 1` for
  passengers.
- `VehicleComponent.ResetTo` overloads taking a world velocity, and
  `ResetToWithVelocity`, which sets pose and velocity in one server step.
- `VehicleComponent.EffectiveTopSpeed`: the solved level top speed in metres per
  second.
- Aircraft members: the `FixedWing` and `Rotor` drive types, the `Airframe` wheel
  type, flight tunables (`StallSpeed`, `PitchRate`, `MaxLift` and others),
  `VehicleSetting.FlightAssist` with `VehicleFlightAssist`, the `Stalled` and
  `StallRecovered` events, and flight readouts (`Airspeed`, `Altitude`,
  `VerticalSpeed`, `Throttle`, `HeightAboveGround`, `IsStalled`, `Support` with
  `VehicleSupport`). In 48.1.0 aircraft couldn't be authored or imported, so
  these members had nothing to act on; they work from 48.2.0 (see above).

New since **47.10.0** (added in 47.11.0, 47.12.0 and 48.0.0):

- Script HUDs: `ScenePrivate.Hud` (broadcast to all current players and late
  joiners) and `Client.UI.Hud` (one player only) give a `HudService`. Build retained
  `HudLayer`s from `HudPanel`, `HudStack`, `HudGrid`, `HudScroll`, `HudText`,
  `HudImage`, `HudButton`, `HudSlider` and `HudProgress`, styled with `HudTheme`.
  Player input arrives as requests through `SubscribeToHudClick`,
  `SubscribeToHudDrag`, `SubscribeToHudValueChanged`,
  `SubscribeToHudSelectionChanged` and `SubscribeToHudDismissed`; validate your
  game rules before acting on one.
- Physics joints: `JointComponent` (`ComponentType.JointComponent`) controls an
  authored or runtime joint. `RigidBodyComponent.CreateJoint` creates one at runtime
  to another rigid body, the world, or an avatar bone, using `JointType`,
  `JointFrame` and `JointSettings`. `JointComponent.SubscribeToJoint` reports
  `JointEventType` events with `JointData`.
- Ropes: `RopeComponent` (`ComponentType.RopeComponent`) controls an authored or
  runtime rope, chain, cable or invisible tether. Create one with
  `ScenePrivate.CreateRope` (`RopeSettings` and two `RopeAttachment` ends) and find
  one by name with `ScenePrivate.FindRope`.
- Vehicles: `VehicleComponent` (`ComponentType.VehicleComponent`) controls and
  inspects a native vehicle (`VehicleInput`, `VehicleSetting`, `VehicleTunable`,
  `VehicleContactState`). `VehicleComponent.Subscribe` reports `VehicleEventType`
  events with `VehicleEventData`.
- Water and weather for the scene instance, as sparse patches with a transition
  time: `SetWater`, `GetWaterAt`, `SetWaterLookZone` and `SetWaterDryVolumes`;
  `SetAtmosphere` (also per agent on `AgentPrivate`); `SetClouds`;
  `SetPrecipitation` and `SetPrecipitationExclusions`; `SetLightning` and
  `AddLightningEvents`; `SetSurfaceWetness` and `SetSurfaceWetnessRegions`; and
  `SetWeatherSound`. The property setters (`SetWater`, `SetWaterLookZone`,
  `SetAtmosphere`, `SetClouds`, `SetPrecipitation`, `SetLightning`,
  `SetSurfaceWetness`, `SetWeatherSound`) have a matching `Clear...` method, and
  most have a `Get...Override`. The list setters have no `Clear...` method:
  pass an empty array to `SetPrecipitationExclusions`, `SetSurfaceWetnessRegions`
  or `SetWaterDryVolumes` to remove every box. `AddLightningEvents` queues
  one-shot strikes, so there is nothing to clear.
- Combat: `ScenePrivate.Combat` (scene scripts only) manages `CombatArena`s with
  attributes, effects, statuses, hit volumes, queries and native projectiles.
- Runtime attachments: `ObjectPrivate.AttachTo`, `Detach`, `GetAttachment` and
  `GetAttachedObjects` with `AttachOptions`; `AgentPrivate.GetBoneTransform`,
  `HasBone` and `GetAttachedObjects` with `AvatarBone`.
- Shared media: `ScenePrivate.PlayMedia`, `StopMedia`, `GetMediaState` and
  `SubscribeToMediaChanged` with `MediaOptions`, and personal playback with
  `AgentPrivate.PlayMedia` and `StopMedia`. Both also add
  `OverrideIndexedMediaSource` and `PerformIndexedMediaAction`.
- Script cameras and input mode: a `Client.SetActiveCamera` overload taking
  `ScriptCameraOptions` (follow settings and world bounds), `SetCameraAutoCenter`,
  `SupportsScriptCameraFollow` and `SupportsScriptCameraPlayMode`.
  `Client.InputMode` and `SubscribeToInputModeChanged` report the headset
  presentation mode (`ClientInputMode`).
- Mesh rendering: `MeshComponent.SetRenderScale` / `GetRenderScale` and
  `SetRenderStretchToHit` / `ClearRenderStretchToHit`
  (`RenderStretchToHitOptions`); scripted UV transform and scrolling on
  `MaterialProperties` (`UvMode`, `UvScale`, `UvOffset`, `ScrollSpeed`).
- Smaller additions: `Interaction.SetDistanceRange` and `ResetDistanceRange`
  (`MinDistance`, `MaxDistance`); new `UIMenu.Show` and `ShowStyled` overloads; a
  `ScenePrivate.SetMegaphone` overload with `MegaphoneFeedback`; and
  `FoldComponent` (`ComponentType.FoldComponent`).
- `assemblies/Sansar.Simulation.xml` and `api-docs/` also list seven example
  classes, such as `JointComponentExample` and `VehicleComponentExample`, because
  the client compiles its documentation examples. They are not script API, and the
  shipped assembly leaves them out. Their sources are in `examples/official/`.

New in **47.10.0**:

- Time-of-day control on `ScenePrivate`: `GetTimeOfDay` / `SetTimeOfDay` (hours,
  0 to 24) and `GetTimeOfDayMode` / `SetTimeOfDayMode` with `TimeOfDayMode`
  (`Off`, `Fixed`, `Cycle`). Scenes built with `Off` keep their baked sunlight.
- Color LUT overrides using `TextureResource` script properties (`ResourceId`):
  `ScenePrivate.SetColorLut`, `ScenePrivate.ClearColorLut`,
  `ScenePrivate.ClearColorLutOverrideForAgent`, `ScenePrivate.ClearColorLutOverrides`,
  and per-agent `AgentPrivate.SetColorLut` / `AgentPrivate.ClearColorLutOverride`.
  Overrides are per-instance; PostFX volumes with their own LUT still take precedence.
- Flight control (per-instance): `GetAllowFlight` / `SetAllowFlight` on
  `ScenePrivate` (instance default) and `AgentPrivate` (per-agent override), with
  `AgentPrivate.ClearAllowFlightOverride`,
  `ScenePrivate.ClearAllowFlightOverrideForAgent`, and
  `ScenePrivate.ClearAllowFlightOverrides`.
- Camera shake: `Client.ShakeCamera` (per player) and
  `ScenePrivate.ShakeCameraAtPosition` (distance falloff), returning a
  `CameraShakeHandle` (`Stop`), plus `StopAllCameraShakes` on `Client` and
  `ScenePrivate`. Configure with `CameraShakeSettings` (`Pattern`, `Magnitude`,
  `Frequency`, `Duration`, `Direction`, `FadeOut`), `CameraShakePattern`
  (`Rumble`, `Jitter`, `Sway`, `Impact`), or presets `Explosion`, `Earthquake`,
  `EngineRumble`, and `Impact`. Player comfort settings and VR limits can reduce
  or suppress playback.
- `Mover.AddMove` and `Mover.AddMoveOffset` overloads taking separate translation
  and rotation `MoveMode` arguments (one shared duration and completion event).
  When recompiling scripts that pass a bare `default` as the fifth argument, use
  `handler: default`, `null`, or an explicitly typed callback to avoid an ambiguous
  overload call.
- Fur and grass `MaterialProperties` fields with matching capability properties on
  `RenderMaterial` (such as `HasFurLength` and `HasGrassLength`): `FurLength`,
  `FurDensity`, `FurThickness`, `FurRootColor`, `FurTipColor`, `GrassLength`,
  `GrassDensity`, `GrassThickness`, `GrassRootColor`, `GrassTipColor`,
  `GrassDirtColor`, `DirtRoughness`, `ShellHeight`, `BladeHeight`, `BladeWidth`,
  `BladeDensity`, `UseCustomBladeShape`, `WindStrength`, `WindFlowScale`,
  `ApplyGlobalWind`, `GravityStrength`, `SelfShadowStrength`, `Roughness`,
  `RenderShells`, `RenderFins`, and `RenderBlades`.

New in **47.7.0**:

- Ragdoll control on `AgentPrivate`: `SetRagdollEnabled` / `GetRagdollEnabled`,
  `SetRagdollBounce` / `GetRagdollBounce`, `ApplyRagdollImpulse` and
  `ApplyRagdollImpulseToRegions`, with `RagdollRegion` flags for body regions.
- `MirrorComponent` (`ComponentType.MirrorComponent`): `GetIsEnabled` reads the global
  state; `SetIsEnabled` sets it globally or for an individual user.
- Scene library on `ScenePrivate`: `AddToSceneLibrary`, `RemoveFromSceneLibrary`,
  `ClearSceneLibrary` and their `AddToSceneLibraryForAgent`,
  `RemoveFromSceneLibraryForAgent`, `ClearSceneLibraryForAgent` variants.
- On-screen menus via `AgentPrivate.Client.UI.Menu` (`UIMenu`): `Show`, `ShowStyled`,
  `Hide`, `Title` / `Subtitle` / `Footer`, `SelectedIndex` / `SelectedItem`, and
  the item limit `cMaxItems`.
- Seated vehicle input uses existing keypad commands for WASD and the VR/gamepad
  left stick. These are digital press/release events, not analog axis values — see
  [vehicle / seated driving input](scripting-guide.md#vehicle--seated-driving-input).

## Iteration workflow

1. Write your script (start from `templates/NewScript.cs` or an example).
2. Compile-check locally: `powershell -File tools\check.ps1 MyScript.cs`.
   This catches syntax and API-signature errors in seconds instead of a full
   import round-trip. It cannot catch whitelist violations or runtime behavior.
3. In Sansar: **Import → Script**, pick the `.cs` file (or a `.json` script assembly),
   then attach the script to an object and build the scene.
4. Use `Log.Write(...)` and the debug console (Ctrl+D) in the built scene.
   Note: log output is throttled too — keep it lean.
