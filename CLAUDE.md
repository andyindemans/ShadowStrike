# CLAUDE.md

This file provides guidance to Claude Code (claude.ai/code) when working with code in this repository.

## Project

ShadowStrike is a first-person parkour shooter built in Unity **6000.4.4f1** (Unity 6). C# scripts are configured for `-langversion:latest` via [Assets/csc.rsp](Assets/csc.rsp). Input uses Unity's new Input System package; bindings live in [Assets/Scripts/MovementSystem/MovementSystem.inputactions](Assets/Scripts/MovementSystem/MovementSystem.inputactions) (a single generated `MovementSystem` C# class exposes both the `Movement` and `Weapon` action maps).

There is no build/lint/test tooling — open the project in the Unity Editor and use Play mode. The two scenes live in [Assets/Scenes/](Assets/Scenes/) (`SampleScene` and `DevRoom`).

## Architecture

Code is split into two top-level subsystems under [Assets/Scripts/](Assets/Scripts/):

### MovementSystem
[Movement.cs](Assets/Scripts/MovementSystem/Movement.cs) is the player controller — it owns the Rigidbody, ground/wall detection, sprint/crouch/slide/wallrun state, and camera `Look()`. Two public hooks are read by other systems:
- `Movement.recoilPitchOffset` / `recoilYawOffset` — additive Euler offsets applied on top of mouse input inside `Look()`. **WeaponRecoil writes these every frame**; recovery returns toward player intent without losing input. Pitch is inverted (looking up = more negative `xRotation`).
- `Movement.isSprinting`, `Movement.grounded`, `Movement.crouching` — read by weapon viewmodel scripts to sync with locomotion state.

[MoveCamera.cs](Assets/Scripts/MovementSystem/MoveCamera.cs), [Parkour.cs](Assets/Scripts/MovementSystem/Parkour.cs), and [SpeedFX.cs](Assets/Scripts/MovementSystem/SpeedFX.cs) are auxiliary.

### WeaponSystem
Three-layer separation under [Assets/Scripts/WeaponSystem/](Assets/Scripts/WeaponSystem/):

- **Data/** — `ScriptableObject` configs ([WeaponData](Assets/Scripts/WeaponSystem/Data/WeaponData.cs), [AmmoType](Assets/Scripts/WeaponSystem/Data/AmmoType.cs), [AttachmentData](Assets/Scripts/WeaponSystem/Data/AttachmentData.cs) + `Barrel`/`Muzzle`/`Scope` subclasses, [RecoilProfile](Assets/Scripts/WeaponSystem/Data/RecoilProfile.cs), [ADSProfile](Assets/Scripts/WeaponSystem/Data/ADSProfile.cs), [SprintPoseProfile](Assets/Scripts/WeaponSystem/Data/SprintPoseProfile.cs)). Authored assets live in [Assets/WeaponAssets/](Assets/WeaponAssets/). The `CreateAssetMenu` path is `ShadowStrike/Weapons/...`.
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
Each weapon is authored once as a self-contained prefab (`Weapon_Pistol`, `Weapon_Shotgun` under [Assets/WeaponAssets/](Assets/WeaponAssets/)`<Category>/Prefabs/`). To add a weapon:
1. Create its `WeaponData` asset (and `AmmoType` if new).
2. Create a prefab whose root has the `Weapon` component (`data` assigned), with a `Muzzle` child wired to `Weapon.muzzle` and the model as a child.
3. Set the root's **local position/rotation to the hold pose** — the prefab is instantiated under `WeaponHolder` with its local transform kept.
4. Tune per-weapon defaults on the prefab's `Weapon` (`attachments`, `currentAmmo`; leave `magCount` at 0 to start with a full mag).
5. For part animations, add an `Animator` then a `WeaponViewModel` to the root, and give the `Animator` an Animator Override Controller of `WeaponParts.controller` with the weapon's five clips (see "Weapon part animations").
6. Reference the prefab from `PlayerInventory.startingLoadout` or pass it to `PickUp`.

[WeaponController](Assets/Scripts/WeaponSystem/Runtime/WeaponController.cs) is the input bridge. It also drives camera FOV lerp and applies `aimMoveSpeedMultiplier` to `Movement.maxSpeed` (caching/restoring base speed) on aim in/out.

#### Transform ownership (important)
The viewmodel rig has a chain of intermediate transforms, and **each transform has exactly one writer**. Do not have multiple scripts modify the same transform's local pose:

| Transform                | Owner                                                                                                                  |
| ------------------------ | ---------------------------------------------------------------------------------------------------------------------- |
| `PlayerCam` rotation     | [Movement.Look()](Assets/Scripts/MovementSystem/Movement.cs) (mouse + recoil offsets)                                  |
| `AimRig` local pose      | [WeaponADSPose](Assets/Scripts/WeaponSystem/Runtime/WeaponADSPose.cs) (lerps to `ADSProfile` while aiming)              |
| `SprintRig` local pose   | [WeaponSprintPose](Assets/Scripts/WeaponSystem/Runtime/WeaponSprintPose.cs) (lerps to `SprintPoseProfile` while sprinting & not allowed to fire) |
| `SlideRig` local pose    | [WeaponSlidePose](Assets/Scripts/WeaponSystem/Runtime/WeaponSlidePose.cs) (cants to `SlidePoseProfile` around its `tiltPivot` while sliding & not aiming) |
| `MotionRig` local pose   | [WeaponMotion](Assets/Scripts/WeaponSystem/Runtime/WeaponMotion.cs) (procedural walk bob, idle breathing, look-delay sway)  |
| `WeaponHolder` local pose| [WeaponRecoil](Assets/Scripts/WeaponSystem/Runtime/WeaponRecoil.cs) (visual gun kick offsets)                          |
| `Camera.fieldOfView`     | [WeaponController](Assets/Scripts/WeaponSystem/Runtime/WeaponController.cs) (ADS FOV lerp)                              |
| Weapon part transforms (slide, bolt, trigger, magazine) inside a weapon prefab | That prefab's `Animator` (clips driven through `WeaponViewModel`)                |

The hierarchy is `PlayerCam → AimRig → SprintRig → SlideRig → MotionRig → WeaponHolder → viewmodel` so the effects compose. When adding a new pose driver, insert a new rig transform with its own owner rather than sharing.

[WeaponViewModel](Assets/Scripts/WeaponSystem/Runtime/WeaponViewModel.cs) is the animation/FX bridge — it subscribes to `Weapon` events and fires animator triggers/bools. Animator parameter names are constants on that class (`ParamFire`, `ParamReload`, etc.); reuse them rather than re-stringifying. On enable it also pushes `FireRate`, `ReloadSpeed` (`1 / reloadDuration`) and the current `Empty` state, because a holstered weapon's `Animator` resets.

#### Weapon part animations
One shared state machine, [WeaponParts.controller](Assets/WeaponAssets/Animation/WeaponParts.controller), animates the moving parts of every weapon. Each weapon supplies its own clips through an Animator Override Controller (`Pistol_Parts`, `Shotgun_Parts` under `<Category>/Animation/`) assigned on the prefab's `Animator` — do not duplicate the state machine per weapon.

| State         | Entered when                         | Shows                                              |
| ------------- | ------------------------------------ | -------------------------------------------------- |
| `Idle`        | default                              | rest pose (no clip, Write Defaults)                |
| `Fire`        | `Fire` and not `Empty`               | slide/bolt cycle, trigger pull                     |
| `FireLast`    | `Fire` and `Empty` (last round)      | slide/bolt goes back and locks                     |
| `Empty`       | after `FireLast`, or equipped empty  | slide/bolt held back                               |
| `Reload`      | `Reload` and not `Empty`             | magazine out/in, slide stays forward               |
| `ReloadEmpty` | `Reload` and `Empty`                 | magazine out/in, then slide/bolt release           |

- **Clips are exactly 1 second long.** Fire states play at speed `FireRate` (one clip = one shot interval) and reload states at `ReloadSpeed` (one clip = `WeaponData.reloadDuration`), so key times are fractions of those durations.
- `ReloadEmpty` leaves on `Empty == false` (the ammo event), not on clip end, so finish the release before the last frame.
- Weapon prefab `Animator`s need **Write Default Values On Disable** on. Holstering deactivates the weapon; without it a locked-back slide becomes the Animator's new rest pose on re-equip.

## Conventions

- Field grouping uses banner comments like `//Refs #=======================#` / `//Runtime #====================#` / `//Config #=====================#`. Keep this style when adding fields.
- `MonoBehaviour` references default to `GetComponentInParent<...>()` in `Awake` so prefabs work without manually wiring every slot — public fields are a fallback, not required wiring.
- Keep `WeaponStats.Resolve` allocation-free: it returns a struct and is called on every attachment change, but `FireContext` carries the resolved struct so per-shot firing is also alloc-free.
- Recoil/sway profile fields use `Mathf.Exp(-speed * dt)` framerate-independent lerp — match that pattern for new smoothed pose drivers rather than naive `Lerp(a, b, dt * speed)`.

## Out of scope (Unity-managed)

`Library/`, `Temp/`, `Logs/`, `UserSettings/`, and `*.csproj`/`*.sln*` are Unity-regenerated and gitignored — never edit them. The `.slnx` file ([ShadowStrike.slnx](ShadowStrike.slnx)) is the only solution file tracked.
