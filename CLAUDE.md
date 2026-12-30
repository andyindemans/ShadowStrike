# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

ShadowStrike is a first-person parkour shooter built in Unity **6000.4.4f1** (Unity 6). C# scripts are configured for `-langversion:latest` via [Assets/csc.rsp](Assets/csc.rsp). Input uses Unity's new Input System package; bindings live in [Assets/Scripts/MovementSystem/MovementSystem.inputactions](Assets/Scripts/MovementSystem/MovementSystem.inputactions) (a single generated `MovementSystem` C# class exposes both the `Movement` and `Weapon` action maps).

There is no build/lint/test tooling — open the project in the Unity Editor and use Play mode. The two scenes live in [Assets/Scenes/](Assets/Scenes/) (`SampleScene` and `DevRoom`).

## Architecture

Code is split into three top-level subsystems under [Assets/Scripts/](Assets/Scripts/):

### MovementSystem
[Movement.cs](Assets/Scripts/MovementSystem/Movement.cs) is the player controller — it owns the Rigidbody, ground/wall detection, sprint/crouch/slide/wallrun state, and camera `Look()`. Two public hooks are read by other systems:
- `Movement.recoilPitchOffset` / `recoilYawOffset` — additive Euler offsets applied on top of mouse input inside `Look()`. **WeaponRecoil writes these every frame**; recovery returns toward player intent without losing input. Pitch is inverted (looking up = more negative `xRotation`).
- `Movement.isSprinting`, `Movement.grounded`, `Movement.crouching` — read by weapon viewmodel scripts to sync with locomotion state.

[MoveCamera.cs](Assets/Scripts/MovementSystem/MoveCamera.cs), [Parkour.cs](Assets/Scripts/MovementSystem/Parkour.cs), and [SpeedFX.cs](Assets/Scripts/MovementSystem/SpeedFX.cs) are auxiliary.

### WeaponSystem
Three-layer separation under [Assets/Scripts/WeaponSystem/](Assets/Scripts/WeaponSystem/):

- **Data/** — `ScriptableObject` configs ([WeaponData](Assets/Scripts/WeaponSystem/Data/WeaponData.cs), [AmmoType](Assets/Scripts/WeaponSystem/Data/AmmoType.cs), [AttachmentData](Assets/Scripts/WeaponSystem/Data/AttachmentData.cs) + `Barrel`/`Muzzle`/`Scope`/`Grip`/`Stock` subclasses, [RecoilProfile](Assets/Scripts/WeaponSystem/Data/RecoilProfile.cs), [ADSProfile](Assets/Scripts/WeaponSystem/Data/ADSProfile.cs), [SprintPoseProfile](Assets/Scripts/WeaponSystem/Data/SprintPoseProfile.cs)). `AttachmentData.modelPrefab` is the optional model shown on the weapon while the attachment is equipped. Authored assets live in [Assets/WeaponAssets/](Assets/WeaponAssets/). The `CreateAssetMenu` path is `ShadowStrike/Weapons/...`.
- **Firing/** — strategy pattern. [IFirer](Assets/Scripts/WeaponSystem/Firing/IFirer.cs) takes a [FireContext](Assets/Scripts/WeaponSystem/Firing/FireContext.cs) struct; [HitscanFirer](Assets/Scripts/WeaponSystem/Firing/HitscanFirer.cs) and [ProjectileFirer](Assets/Scripts/WeaponSystem/Firing/ProjectileFirer.cs) are the implementations, picked from `WeaponData.firingMode`. Damage flows through [IDamageable](Assets/Scripts/WeaponSystem/Firing/IDamageable.cs). [Spread.Apply](Assets/Scripts/WeaponSystem/Firing/Spread.cs) randomizes direction by degrees.
- **Runtime/** — `MonoBehaviour` components composed on prefabs.

#### Stat resolution
At weapon init / attachment change / ammo swap, [Weapon.RebuildStats](Assets/Scripts/WeaponSystem/Runtime/Weapon.cs) calls [WeaponStats.Resolve](Assets/Scripts/WeaponSystem/Runtime/WeaponStats.cs), which:
1. Seeds from `WeaponData` + selected `AmmoType`.
2. Applies attachments **additively first, multiplicatively second** (predictable scaling).
3. Returns a plain struct (zero-alloc per shot — `FireContext` carries it by value).

Anything that reads weapon stats at runtime (recoil, spread, ADS pose, FOV, move-speed multiplier) reads `Weapon.EffectiveStats`, **not** `WeaponData` directly.

#### Event bus on Weapon
[Weapon.cs](Assets/Scripts/WeaponSystem/Runtime/Weapon.cs) exposes events (`OnFired`, `OnReloadStart/Finish`, `OnEquip/Holster`, `OnAimIn/Out`, `OnInspect`, `OnAmmoChanged`, `OnAttachmentChanged`). Everything else (recoil, viewmodel/animator bridge, UI) subscribes — there is no central tick loop coordinating them. When adding a new visual/audio/UI reaction, subscribe to events; do not poll `Weapon` state.

[PlayerInventory](Assets/Scripts/WeaponSystem/Runtime/PlayerInventory.cs) holds two slots and **spawns weapons from prefabs** — no weapon lives on the player object. `startingLoadout` is a list of weapon prefabs instantiated under `weaponHolder` at `Start`; `PickUp(weaponPrefab)` does the same at runtime (first empty slot, otherwise it replaces and destroys the active weapon). It calls `Initialize` while the instance is inactive (so `OnEnable` fires `OnEquip`/`OnAmmoChanged` cleanly on the active weapon), raises `OnWeaponChanged(old, new)`, and `Equip` ignores empty slots. Read slots through `Active` / `GetSlot(i)`.

#### Weapon prefabs
Each weapon is authored once as a self-contained prefab (`Weapon_Pistol`, `Weapon_Shotgun`, `Weapon_AR` under [Assets/WeaponAssets/](Assets/WeaponAssets/)`<Category>/Prefabs/`). To add a weapon:
1. Create its `WeaponData` asset (and `AmmoType` if new).
2. Create a prefab whose root has the `Weapon` component (`data` assigned), with a `Muzzle` child wired to `Weapon.muzzle` and the model as a child.
3. Set the root's **local position/rotation to the hold pose** — the prefab is instantiated under `WeaponHolder` with its local transform kept.
4. Tune per-weapon defaults on the prefab's `Weapon` (`attachments`, `currentAmmo`; leave `magCount` at 0 to start with a full mag).
5. For part animations, add an `Animator` then a `WeaponViewModel` to the root, and give the `Animator` an Animator Override Controller of `WeaponParts.controller` with the weapon's clips (see "Weapon part animations").
6. For arms, add `RightHandTarget` and `LeftHandTarget` children to the root (wrist poses: +z toward the knuckles, +y back of the hand) and nest `Assets/WeaponAssets/Arms/Arms.prefab` under the root (see "First-person arms").
7. For attachments, add an empty `AttachPoint_<Slot>` child to the root for every slot in `WeaponData.allowedAttachmentSlots`, and list the selectable attachments in `WeaponData.availableAttachments`. If any of them has a `modelPrefab`, add a `WeaponAttachmentModels` to the root (see "Attachment customization").
8. For ejected casings and a dropped magazine, add an `EjectionPort` child and a `WeaponDebris` to the root (see "Weapon debris").
9. Reference the prefab from `PlayerInventory.startingLoadout` or pass it to `PickUp`.

[WeaponController](Assets/Scripts/WeaponSystem/Runtime/WeaponController.cs) is the input bridge. It also drives camera FOV lerp and applies `aimMoveSpeedMultiplier` to `Movement.maxSpeed` (caching/restoring base speed) on aim in/out.

#### Transform ownership (important)
The viewmodel rig has a chain of intermediate transforms, and **each transform has exactly one writer**. Do not have multiple scripts modify the same transform's local pose:

| Transform                | Owner                                                                                                                  |
| ------------------------ | ---------------------------------------------------------------------------------------------------------------------- |
| `PlayerCam` rotation     | [Movement.Look()](Assets/Scripts/MovementSystem/Movement.cs) (mouse + recoil offsets)                                  |
| `AimRig` local pose      | [WeaponADSPose](Assets/Scripts/WeaponSystem/Runtime/WeaponADSPose.cs) (lerps to `ADSProfile` while aiming, or blends into an every-frame lock on the mounted scope's `AimPoint` that follows the recoil kick on a damped spring, with a soft limit on how close the sight may come; `LateUpdate`, execution order 50) |
| `SprintRig` local pose   | [WeaponSprintPose](Assets/Scripts/WeaponSystem/Runtime/WeaponSprintPose.cs) (lerps to `SprintPoseProfile` while sprinting & not allowed to fire) |
| `SlideRig` local pose    | [WeaponSlidePose](Assets/Scripts/WeaponSystem/Runtime/WeaponSlidePose.cs) (cants to `SlidePoseProfile` around its `tiltPivot` while sliding & not aiming) |
| `CustomizeRig` local pose | [WeaponCustomizePose](Assets/Scripts/WeaponSystem/Runtime/WeaponCustomizePose.cs) (turns to `CustomizePoseProfile` around its `tiltPivot` while the attachment menu is open) |
| `MotionRig` local pose   | [WeaponMotion](Assets/Scripts/WeaponSystem/Runtime/WeaponMotion.cs) (procedural walk bob, idle breathing, look-delay sway)  |
| `WeaponHolder` local pose| [WeaponRecoil](Assets/Scripts/WeaponSystem/Runtime/WeaponRecoil.cs) (visual gun kick offsets)                          |
| `Camera.fieldOfView`     | [WeaponController](Assets/Scripts/WeaponSystem/Runtime/WeaponController.cs) (ADS FOV lerp)                              |
| Weapon part transforms (slide, bolt, trigger, magazine) and hand targets (`RightHandTarget`, `LeftHandTarget`, `Shell`) inside a weapon prefab | That prefab's `Animator` (clips driven through `WeaponViewModel`)                |
| Weapon prefab root local pose | Static hold pose from the prefab; that prefab's `Animator` tilts it during reload clips (curve path `""`) and Write Defaults returns it |
| Arm bones (`*Arm`, `*Forearm`, `*Hand`) under a weapon prefab's `Arms` | [FirstPersonArms](Assets/Scripts/WeaponSystem/Runtime/FirstPersonArms.cs) (two-bone IK onto the hand targets, in `LateUpdate`; the left wrist blends toward `ThrowHandTarget` by `TacticalThrower.LeftHandWeight`) |
| `ThrowHandTarget` (created under the view camera) and the held tactical under it | [TacticalThrower](Assets/Scripts/WeaponSystem/Runtime/TacticalThrower.cs) (keyed left-wrist throw path, camera space) |
| Thrown sticky bombs (unparented, in the world) | Physics until they stick; [StickyBomb](Assets/Scripts/WeaponSystem/Runtime/StickyBomb.cs) then pins them (kinematic, or a `FixedJoint` to a moving body) |
| Attachment model under a weapon prefab's `AttachPoint_<Slot>` | Spawned and destroyed by [WeaponAttachmentModels](Assets/Scripts/WeaponSystem/Runtime/WeaponAttachmentModels.cs); static pose from the attachment's `modelPrefab` root |
| Active state of the gun model's iron sights listed in `WeaponAttachmentModels.ironSights` | [WeaponAttachmentModels](Assets/Scripts/WeaponSystem/Runtime/WeaponAttachmentModels.cs) (hidden while a scope is equipped, when `hideSightsWithScope` is on) |
| `ScopeCamera` under a magnified scope model (FOV, target texture) and its `Lens` material properties | [ScopeOptic](Assets/Scripts/WeaponSystem/Runtime/ScopeOptic.cs) on that scope model (created on first aim; pose fixed at the `Lens`) |
| Ejected casings and dropped magazines (unparented, in the world) | Physics, after [WeaponDebris](Assets/Scripts/WeaponSystem/Runtime/WeaponDebris.cs) places and launches them |

The hierarchy is `PlayerCam → AimRig → SprintRig → SlideRig → CustomizeRig → MotionRig → WeaponHolder → viewmodel` so the effects compose. When adding a new pose driver, insert a new rig transform with its own owner rather than sharing.

[WeaponViewModel](Assets/Scripts/WeaponSystem/Runtime/WeaponViewModel.cs) is the animation/FX bridge — it subscribes to `Weapon` events and fires animator triggers/bools. Animator parameter names are constants on that class (`ParamFire`, `ParamReload`, etc.); reuse them rather than re-stringifying. On enable it also pushes `FireRate`, `PerRoundReload` and the current `Empty` state, because a holstered weapon's `Animator` resets. `ReloadSpeed` is set at the start of each reload phase to `1 / that phase's duration`.

#### Attachment customization
`B` (the `Customize` action in the `Weapon` map) toggles a customize session owned by [WeaponController](Assets/Scripts/WeaponSystem/Runtime/WeaponController.cs). Opening it cancels aim, sets `Weapon.IsCustomizing`, sets `Movement.lookInputLocked` and unlocks the cursor; closing it (`B` again, or any weapon change) reverses that. It cannot be opened during a reload. While `IsCustomizing`, `Weapon` refuses `TryFire`, `StartReload` and `StartAim`, the sprint and slide poses stand down, and movement stays live.

- **Slots** are the `AttachmentSlot` flags: `Muzzle`, `Barrel`, `Rails` (top of the handguard, e.g. lasers), `Scope` (shown as "Sights"), `Stock`, `Grip` (shown as "Undergrip"). A slot is offered when `WeaponData.allowedAttachmentSlots` includes it **and** the weapon root has an `AttachPoint_<Slot>` child (found by name, like the hand targets).
- **Options** per slot are the entries of `WeaponData.availableAttachments` with that slot, plus "None" to unequip. `Weapon.CanAccept` still only checks the slot mask.
- [WeaponAttachmentMenu](Assets/Scripts/WeaponSystem/Runtime/WeaponAttachmentMenu.cs) subscribes to `WeaponController.OnCustomizeOpened(weapon)` / `OnCustomizeClosed` and to that weapon's `OnAttachmentChanged`. It builds a placeholder uGUI canvas in code (plus an `EventSystem` with `InputSystemUIInputModule` if the scene has none — IMGUI does not receive input with the Input System package) Selecting goes through `Weapon.AddAttachment` / `RemoveAttachment`, so stats rebuild as usual.
- **Menu layout** is a callout: each slot is a square box in a row above the weapon (`Muzzle`, `Barrel`, `Rails`, `Scope`) or below it (`Grip`, `Stock`), ordered front-to-back from the left, with a guide line to a dot on its anchor. Rows are centred on the anchors' on-screen average, which the boxes only follow once it drifts more than `layoutSlack`, so weapon sway moves the line ends and not the boxes. Clicking a box opens a grid of square option tiles growing away from the weapon. Every box and tile has an empty preview square reserved for the attachment model preview. `boxSize`, `boxGap`, `rowOffset` are tunable on the component.
- **Nothing is drawn outside `screenMargin`.** Placement is by available space, recomputed every `LateUpdate`: a row that does not fit on its preferred side stacks on the other side, outside the row already there; a row wider than the screen wraps into stacked rows; the open option grid wraps to the screen width, opens toward the weapon when the far side has no room, and is clamped on both axes. Keep new menu elements inside `SafeBounds()` rather than positioning them by fixed offsets.
- The pose is `WeaponData.customizePoseProfile` (read through `EffectiveStats`).
- **Models.** [WeaponAttachmentModels](Assets/Scripts/WeaponSystem/Runtime/WeaponAttachmentModels.cs) on the weapon root subscribes to `OnAttachmentChanged` (and re-syncs on enable) and instantiates each equipped attachment's `modelPrefab` under that slot's `AttachPoint_<Slot>`, keeping the prefab root's local pose — so author the model prefab's root pose as the mount pose (mount base on the attach point, +z toward the muzzle). With `hideSightsWithScope` ticked it also deactivates the `ironSights` objects (the gun model's own sights) while any `Scope` attachment is equipped; the AR has it on for `M4_8/Sight` and `M4_8/Rear_Sight`. Only the AR's `Scope_ELCAN` has a model so far.
- **Aiming through a scope.** Give the scope's model prefab an `AimPoint` child at the eyepiece centre on the optical axis, +z along the line of sight. While aiming with that scope, [WeaponADSPose](Assets/Scripts/WeaponSystem/Runtime/WeaponADSPose.cs) ignores the weapon's `ADSProfile` offsets and poses `AimRig` so the camera sits `ScopeAttachment.eyeRelief` behind the `AimPoint`, looking down its +z. The eye pose comes from `WeaponAttachmentModels.TryGetScopeEyePose` (in `WeaponHolder` space at the prefab hold pose, so the reload tilt still moves the scope). `WeaponHolder`'s rest pose under `AimRig` and its own local rest pose are cached at `Start`; every frame the head follows `WeaponHolder`'s live recoil offset on a damped spring (`recoilFollow` share, `recoilFollowStiffness`, `recoilFollowDampingRatio` on the component; same semi-implicit spring as `WeaponRecoil`, reset on weapon switch), so the sight kicks in view and is caught again, while sway (`MotionRig`) still moves the scope and the view still kicks from camera recoil. A soft (tanh) limit pushes the gun forward so the sight never comes more than `maxSightIntrusion` closer than its aimed distance, which keeps large kicks (the shotgun) out of the camera. Only the blend into the lock (`scopeWeight`, at `adsLerpSpeed`) is smoothed at the ADS rate. `WeaponADSPose` runs in `LateUpdate` at execution order 50 — after `WeaponRecoil`/`WeaponMotion`, before `ScopeOptic` (60) and `FirstPersonArms` (100). Scopes without an `AimPoint` keep the iron-sight `ADSProfile`. `overrideAimFOV` / `aimFOVOverride` still set the aimed FOV (the ELCAN uses 25).
- **Magnified scopes (picture-in-picture).** A scope with `ScopeAttachment.magnification` above 1 shows a magnified view in its glass while the main camera keeps the normal aim FOV (leave `overrideAimFOV` off). The model prefab needs a [ScopeOptic](Assets/Scripts/WeaponSystem/Runtime/ScopeOptic.cs) on its root and a `Lens` child: a Quad with `ScopeLens.mat` (`Attachments/Scopes/`, shader `ShadowStrike/ScopeLens`), centred in the eyepiece opening, +z along the line of sight, x/y scale = the glass diameter, no shadows. On aim in, `ScopeOptic` enables a camera at the `Lens` (created in code on first aim; copies the main camera, `nearClip` skips the tube and gun) rendering into a `textureSize`² texture; each `LateUpdate` it sizes that camera's FOV from the eye's position and the magnification. The shader maps every eye ray through the glass to 1/magnification of its angle, so the picture follows the eye; it also draws the exit-pupil shadow (designed eye distance = `AimPoint` depth behind the glass + `eyeRelief`; size and softness on the material), rim darkening and a duplex reticle (reticle colour alpha 0 hides it). Out of aim the glass is `Glass Colour` and the camera is off. The TAN_LR (8x, shotgun) is set up this way.
- **Reflex (red dot) sights.** A 1x scope (`magnification` 1, `overrideAimFOV` off) whose model has an `AimPoint` at the window centre and a window Quad (+z along the line of sight, x/y scale = window size, no shadows) using a material with shader `ShadowStrike/ReflexSight`. The shader draws a see-through tinted pane and a collimated dot where the eye ray through the glass runs parallel to the line of sight, so the dot sits at infinity: it stays on target while the window sways and only shows when looking through the glass. No script or extra camera. `RedDot.prefab` (`Attachments/Scopes/`, a primitive blockout with `RedDot_Body.mat` / `RedDot_Glass.mat`) with `Scope_RedDot` (`eyeRelief` 0.1) is offered on the AR and shotgun; tune dot colour, size and glow on `RedDot_Glass.mat`.

#### Reload modes
`WeaponData.reloadMode` picks how [Weapon](Assets/Scripts/WeaponSystem/Runtime/Weapon.cs) reloads:
- `Magazine` — one timer of `reloadDuration`, then the magazine is filled (`OnReloadStart` → `OnReloadFinish`).
- `PerRound` (tube magazines) — `reloadStartDuration`, then one round per `reloadRoundDuration` (`OnReloadRound` when a round starts going in, `OnAmmoChanged` when it is in), then `reloadEndDuration` (`OnReloadEnding` → `OnReloadFinish`). It stops early when the magazine is full, the reserve is empty, or `TryFire` was called during the reload (fire input interrupts after the current round).

#### First-person arms
[Arms.prefab](Assets/WeaponAssets/Arms/Arms.prefab) is a blockout arm rig (primitive meshes, no colliders) nested in every weapon prefab, so arms holster with the weapon and no scene wiring is needed. [FirstPersonArms](Assets/Scripts/WeaponSystem/Runtime/FirstPersonArms.cs) anchors the shoulders in the parent `Camera`'s space and solves each arm onto the weapon's `RightHandTarget` / `LeftHandTarget` (found by name under the `Weapon` root), so clips only key where a hand is — never the arm bones. The targets' prefab poses are the idle hold (both weapons are held two-handed). The shoulder slides when a target is out of reach, so a wrist always lands on its target. To replace the blockout, swap the mesh children under the bones; bone lengths are read from the `*Forearm` / `*Hand` local z offsets.

#### Weapon part animations
One shared state machine, [WeaponParts.controller](Assets/WeaponAssets/Animation/WeaponParts.controller), animates the moving parts of every weapon. Each weapon supplies its own clips through an Animator Override Controller (`Pistol_Parts`, `Shotgun_Parts`, `AR_Parts` under `<Category>/Animation/`) assigned on the prefab's `Animator` — do not duplicate the state machine per weapon.

| State         | Entered when                         | Shows                                              |
| ------------- | ------------------------------------ | -------------------------------------------------- |
| `Idle`        | default                              | rest pose (no clip, Write Defaults)                |
| `Fire`        | `Fire` and not `Empty`               | slide/bolt cycle, trigger pull                     |
| `FireLast`    | `Fire` and `Empty` (last round)      | slide/bolt goes back and locks                     |
| `Empty`       | after `FireLast`, or equipped empty  | slide/bolt held back                               |
| `Reload`      | `Reload` and not `Empty`             | magazine out/in, slide stays forward               |
| `ReloadEmpty` | `Reload` and `Empty`                 | magazine out/in, then slide/bolt release           |
| `ReloadRound` | `ReloadRound` (re-enters itself)     | `PerRound` only: left hand brings one round to the port |
| `ReloadEnd`   | `ReloadEnd`                          | `PerRound` only: left hand returns to the hold     |

- **Clips are exactly 1 second long.** Fire states play at speed `FireRate` (one clip = one shot interval) and reload states at `ReloadSpeed` (one clip = the duration of that reload phase), so key times are fractions of those durations.
- For `PerRound` weapons `Reload` / `ReloadEmpty` are only the opening (hand leaves the hold; `ReloadEmpty` also releases the bolt). `Reload → Idle` is gated on `PerRoundReload == false`, so the opening holds its last frame until the first `ReloadRound` trigger. Opening, round and end clips must share the same hand pose where they meet — transitions have no blend.
- Reload clips key `LeftHandTarget` (and `LeftHandTarget/Shell` active state); states that do not key a hand target fall back to the prefab hold pose through Write Defaults.
- Reload clips also tilt the gun by keying the weapon root itself (path `""`, position + rotation, starting and ending on the prefab hold pose). Hand targets are children of the root, so they are keyed in the tilted gun's space. `ReloadRound` keys the tilted root as a constant — a reload state that does not key the root snaps the gun back to the hold pose. Keep **Apply Root Motion** off on weapon `Animator`s, or these curves turn into root motion.
- `ReloadEmpty` leaves on `Empty == false` (the ammo event), not on clip end, so finish the release before the last frame.
- Weapon prefab `Animator`s need **Write Default Values On Disable** on. Holstering deactivates the weapon; without it a locked-back slide becomes the Animator's new rest pose on re-equip.
- **AR reloads.** `Reload` is the partial reload: the left hand pulls the magazine, carries it down out of view to the hip and comes back from the gear with a fresh one. `ReloadEmpty` is the empty reload: the magazine is flicked away, a fresh one goes in and the thumb presses the bolt catch. The in-gun `M4_8/Mag` follows the hand by the same position delta (x and z negated — the model is yawed 180°) and is hidden with an `m_IsActive` curve while it is "on the body"; toggle it only while the hand is out of view. The M4 part named `Bolt` is the charging-handle mesh, animated as the reciprocating part.
- The AR clips were generated by a script, not keyed by hand; edit them in the Animation window like any other clip.

#### Weapon debris
[WeaponDebris](Assets/Scripts/WeaponSystem/Runtime/WeaponDebris.cs) on the weapon root spawns what the weapon leaves behind. Only the AR is wired so far.

- **Casings.** It subscribes to `Weapon.OnFired` and launches one casing per shot from the root's `EjectionPort` child (found by name; `casingVelocity` is in that transform's space). Casings come from a ring pool of `casingPoolSize` built in `Awake`, so firing does not allocate; the oldest casing is recycled, and the pool is destroyed with the weapon.
- **Dropped magazine.** `DropMagazine()` is called by an **Animation Event** in `AR_ReloadEmpty.anim` — the component must sit on the same GameObject as the `Animator`. It instantiates `droppedMagazinePrefab` at the in-gun `magazine` transform's pose and destroys it after `droppedMagazineLifetime`. Move the event together with the key that hides the magazine.
- **Debris never touches the player.** The ejection port and magwell are inside the player's capsule, so every launch calls `Physics.IgnoreCollision` against `Movement`'s colliders (a contact there would shove the debris away and ground the player mid-air). Debris also inherits the player's velocity. `Movement` is found like `WeaponMotion` does (`GetComponentInParent`, then `FindFirstObjectByType`).
- Debris prefabs (`Casing_556`, `M4_Mag_Dropped` under `ARs/Prefabs/`) are a `Rigidbody` + one collider on layer `Ignore Raycast`, so the parkour ledge scan skips them. Hitscan (`Weapon.hitMask = ~0`) can still hit them.

#### Penetration
Surfaces implementing [IPenetrable](Assets/Scripts/WeaponSystem/Firing/IPenetrable.cs) do not stop rounds. `HitscanFirer` re-casts from 2 mm past the hit (up to 4 times) and `Projectile` ignores that object's colliders and keeps its pre-impact velocity (up to `maxPenetrations`); each pass scales the damage by `PenetrationDamageMultiplier`. Only drywall implements it so far.

#### Tactical slot (sticky bomb)
- **Third slot.** `PlayerInventory.tacticals` (a list of [TacticalData](Assets/Scripts/WeaponSystem/Data/TacticalData.cs), `activeTactical`) is the tactical slot. Each entry starts Play with `maxCarried` (read through `ActiveTactical` / `TacticalCount` / `TryConsumeTactical`). There is no key to switch tacticals yet; the sticky bomb (`WeaponAssets/Tactical/StickyBomb.asset`) is the only one.
- **`G` (the `Tactical` action in the `Weapon` map)** goes through `WeaponController` to `TacticalThrower.Use()`. With no charge out it throws one; with a charge out it detonates it, so only one is out at a time. It refuses to throw while reloading, customizing or already throwing.
- **The throw.** [TacticalThrower](Assets/Scripts/WeaponSystem/Runtime/TacticalThrower.cs) (on `PlayerModel`) plays `keys`: wrist poses in camera space with knuckle and back-of-hand directions, Catmull-Rom between them. The hand drops from the grip to the left hip, takes the charge (`grabTime`, spawned under the hand target at `heldOffset`), winds back and swings underhand, releasing at `releaseTime`. The gun stays in the right hand. Firing, ADS, reload and customize are blocked while `IsThrowing`; ADS drops on `OnThrowStarted` and comes back on `OnThrowFinished` if still held.
- **Range.** It aims at the surface under the crosshair within `throwRange` (5 m), else at the ground below the 5 m point, and launches on a ballistic arc reaching it in `flightTimeBase + flightTimePerMeter × distance`. Player velocity is not added.
- **The bomb.** [StickyBomb](Assets/Scripts/WeaponSystem/Runtime/StickyBomb.cs) (`Tactical/Prefabs/StickyBomb.prefab`: a primitive green brick with tape bands, detonator, blinking LED, antenna and sticky pad; layer `Ignore Raycast`) ignores the player's colliders and sticks pad-first to the first thing it hits. On detonation it overlaps `blastRadius`: [IBlastable](Assets/Scripts/WeaponSystem/Firing/IBlastable.cs) targets get `TakeBlast(center, breachRadius, breachDamage)`, other `IDamageable`s get `blastDamage` with linear falloff, and loose rigidbodies (not the player) get `blastForce` as a velocity change. [ExplosionFX](Assets/Scripts/WeaponSystem/Runtime/ExplosionFX.cs) is a lazy scene host like `DrywallFX`: fireball and sparks (`ShadowStrike/ExplosionGlow`, additive), smoke (`ShadowStrike/DrywallDust`) and a point-light flash.
- **Drywall breach.** `DrywallPanel.TakeBlast` damages the disc where the blast sphere cuts the sheet's mid-plane, with ±35 % per-cell jitter for a ragged edge, and throws up to `maxChunksPerBlast` chunks away from the blast at 2.5× speed. With the defaults, a bomb on a stud wall opens about 1.5 m through both sheets and cuts a stud within about 30 cm.
- Known gap: a stuck bomb whose drywall is later shot away stays where it was.

### DestructionSystem
Destructible building materials under [Assets/Scripts/DestructionSystem/](Assets/Scripts/DestructionSystem/); authored assets live in [Assets/EnvironmentAssets/](Assets/EnvironmentAssets/). The `CreateAssetMenu` path is `ShadowStrike/Destruction/...`.

#### Drywall
- **A panel is a scaled Cube.** Add [DrywallPanel](Assets/Scripts/DestructionSystem/Runtime/DrywallPanel.cs) to a Cube whose scale is (width, height, sheet thickness, 0.0127 for ½") and give it `Drywall.mat` and the `Drywall.asset` [DrywallMaterial](Assets/Scripts/DestructionSystem/Data/DrywallMaterial.cs). The front face looks down local -z. Keep the panel's parents unscaled, and do not mark it Batching Static: the shader addresses the damage mask by object-space position.
- **Prefabs** (`EnvironmentAssets/Drywall/Prefabs/`): `Drywall_Sheet` (one 1.2 × 2.4 m sheet) and `Drywall_StudWall` (a 4.0 × 2.7 m partition, pivot bottom-centre: two sheets on 2×4 studs at 40 cm, room faces painted, cavity faces bare paper). DevRoom has two stud walls in an L and one bare sheet ahead of the spawn.
- **Studs break too.** Each stud is a `DrywallPanel` with the wood-tuned `Stud_Wood.asset` (a `DrywallMaterial`). Each 8 cm section has `cellHealth` 150, against 40 for drywall. Rounds pass through studs but keep only half their damage (`penetrationDamageMultiplier` 0.5). Studs are anchored `Bottom | Top` only (the plates), so one cut leaves both halves standing and two cuts drop the piece between. `Stud_Wood.mat` uses the drywall shader with `Sides Use Surface` and `Wood Grain` on. The top and bottom plates share that material but have no panel, so they stay solid.
- **Structure.** [DrywallCellGrid](Assets/Scripts/DestructionSystem/Runtime/DrywallCellGrid.cs) (plain C#) splits the sheet into `cellSize` cells with `cellHealth`. Hit damage falls off over `damageRadius`. A cell stays up while intact cells link it to an anchored one: the `anchoredEdges`, plus every column on a stud line when `studSpacing` > 0. Unsupported islands drop out. After a break, the panel's `BoxCollider`s are rebuilt in `LateUpdate` as a rectangle cover of the intact cells, so holes are real for movement, rounds and debris.
- **Visuals.** [DrywallDamageMask](Assets/Scripts/DestructionSystem/Runtime/DrywallDamageMask.cs) is a per-panel RGBA texture, created on the first hit (R bullet holes, G/B front/back spall craters, A broken cells). It is stamped on the CPU and uploaded at most once per frame. Each hit stamps a small through-hole, a ring on the entry face and a larger irregular crater on the exit face, sized by `sqrt(damage / referenceDamage)`. The `ShadowStrike/Drywall` surface shader clips holes with noisy edges (shadows too) and draws torn paper, exposed gypsum, crater shading from the mask gradient and dark hole rims; colours and thresholds are on `Drywall.mat`.
- **Debris.** [DrywallFX](Assets/Scripts/DestructionSystem/Runtime/DrywallFX.cs) is created by the first damaged panel and configured from its material. It owns a dust and a grit `ParticleSystem` built in code (`Emit`, `ShadowStrike/DrywallDust`, no texture) and a ring pool of `chunkPoolSize` chunk rigidbodies with procedural shard meshes. Chunks sit on `Ignore Raycast` and ignore `Movement`'s colliders, like weapon debris. Broken cells throw chunks out of the exit side; detached islands fall as fewer, larger chunks.

## Conventions

- Field grouping uses banner comments like `//Refs #=======================#` / `//Runtime #====================#` / `//Config #=====================#`. Keep this style when adding fields.
- `MonoBehaviour` references default to `GetComponentInParent<...>()` in `Awake` so prefabs work without manually wiring every slot — public fields are a fallback, not required wiring.
- Keep `WeaponStats.Resolve` allocation-free: it returns a struct and is called on every attachment change, but `FireContext` carries the resolved struct so per-shot firing is also alloc-free.
- Recoil/sway profile fields use `Mathf.Exp(-speed * dt)` framerate-independent lerp — match that pattern for new smoothed pose drivers rather than naive `Lerp(a, b, dt * speed)`.

## Out of scope (Unity-managed)

`Library/`, `Temp/`, `Logs/`, `UserSettings/`, and `*.csproj`/`*.sln*` are Unity-regenerated and gitignored — never edit them. The `.slnx` file ([ShadowStrike.slnx](ShadowStrike.slnx)) is the only solution file tracked.
