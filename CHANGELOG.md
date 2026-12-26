# Changelog

All notable changes to Vital Surgery are documented here.

## [2.1.0]

> SPT `5.0.x` (BepInXDX / IL2CPP) · No server mod needed
> Extract `VitalSurgery-2.1.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.
> Still on SPT `4.1.x`? Use [`v1.1.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.1.0).

### Added
- Added the `Vital Surgery Order` F12 setting (`ThoraxFirst` default, or `HeadFirst`) to choose whether a blacked Thorax or Head is repaired first when both are destroyed and enabled, without overriding explicit third-party `BodyPartPriority` vital orders.
- Added treatable non-vital limbs to the hold-hotbar limb selector (`HealingLimbSelector.TryGetLimbsToHealByItem`) for surgical stimulators (since vanilla skips all `Stimulator` items) with deduplicated membership across vitals and limbs in EFT's native anatomical selector layout, ensuring both vitals and limbs appear together when paired with `Vital Stim` (client + server or server-only).

### Changed
- Unified `Prioritize Vitals Over Limbs` across CMS, Surv12, and surgical stimulators: turning the toggle off now repairs blacked non-vital limbs (`Stomach`, legs, arms) before Head and Thorax on all surgical items, while keeping CMS and Surv12 non-vital limbs on the vanilla restoration path.
- Documented companion synergy with `Vital Stim` (walking while injecting works on Head and Thorax with `Vital Stim`'s client plugin, and `Vital Surgery` covers limb selection, multi-use loop prevention, and limb targeting if `Vital Stim` is run server-only).

### Fixed
- Intercepted surgical stimulator non-vital limb targets (quick-slot tap, right-click Use, drag-and-drop, and hold-hotbar limb wheel) before vanilla `TryGetBodyPartToApply` can overwrite them to `EBodyPart.Head`, ensuring blacked limbs are restored cleanly instead of wasting charges on a healthy Head.

## [1.1.0]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.1.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Added
- Added the `Vital Surgery Order` F12 setting (`ThoraxFirst` default, or `HeadFirst`) to choose whether a blacked Thorax or Head is repaired first when both are destroyed and enabled, without overriding explicit third-party `BodyPartPriority` vital orders.
- Added treatable non-vital limbs to the hold-hotbar limb selector (`HealingLimbSelector.TryGetLimbsToHealByItem`) for surgical stimulators (since vanilla skips all `Stimulator` items) with deduplicated membership across vitals and limbs in EFT's native anatomical selector layout, ensuring both vitals and limbs appear together when paired with `Vital Stim` (client + server or server-only).

### Changed
- Unified `Prioritize Vitals Over Limbs` across CMS, Surv12, and surgical stimulators: turning the toggle off now repairs blacked non-vital limbs (`Stomach`, legs, arms) before Head and Thorax on all surgical items, while keeping CMS and Surv12 non-vital limbs on the vanilla restoration path.
- Documented companion synergy with `Vital Stim` (walking while injecting works on Head and Thorax with `Vital Stim`'s client plugin, and `Vital Surgery` covers limb selection, multi-use loop prevention, and SPT `4.1` limb targeting if `Vital Stim` is run server-only).

### Fixed
- Intercepted surgical stimulator non-vital limb targets (quick-slot tap, right-click Use, drag-and-drop, and hold-hotbar limb wheel) before vanilla `TryGetBodyPartToApply` can overwrite them to `EBodyPart.Head` and aligned buff-less (`enableStimulatorBuffs: false`) multi-limb tie-break priority (`Stomach -> Legs -> Arms`) with SPT `5.0` without altering SPT `4.1`'s full-health block.

## [2.0.2]

> SPT `5.0.x` (BepInXDX / IL2CPP) · No server mod needed
> Extract `VitalSurgery-2.0.2.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.
> Still on SPT `4.1.x`? Use [`v1.0.2`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.2).

### Added
- Full support for modded surgical stimulators (such as Vital Stim: `Stimulator` items with `DestroyedPart`, optional `StimulatorBuffs`, empty `BodyPartPriority`, and `MaxHpResource` `0`, `1`, or `2+`) across hotbar tap, hold-hotbar limb wheel, right-click Use, and Health-tab drag-and-drop while keeping normal stims untouched.
- Concrete Postfix on `Player.MedsController.MedsInHandsOperation.HaveToContinue` to prevent multi-use (`MaxHpResource >= 2`) surgical stimulators from chain-injecting until depleted.

### Fixed
- Fixed the standalone SPT 5.0 hotbar quick-slot (`Player.SetQuickSlotItem`) IL2CPP callback / double-apply bug affecting CMS, Surv12, and surgical stimulators, and restored SPT 5.0's tear-gas cough check without double-triggering or bypassing tear gas.
- Converted `ActiveHealthController.DoMedEffect` from Postfix to Prefix so surgical stimulators apply directly to blacked Thorax/Head instead of vanilla's `Stimulator`/`StimulatorBuffs` fallback redirecting `Chest` to `Head`, and added vanilla `StimulatorStartDelay` / `DrugsStartDelay` handling.
- Replaced `CanApplyItem(..., Common)` limb checks with per-limb `CanApplyToBodyPart` (`HasTreatableNonVitalLimb`) plus a vanilla `Common -> Head` redirect guard so turning off `Prioritize Vitals Over Limbs` fixes blacked limbs first for surgical kits while preventing surgical stimulators from wasting charges on a healthy Head, and forwarded `GetItemResourceUsageMultiplier` into vital-target affordability checks.
- Kept zero shared-generic hooks (`10/10` patches resolved, `0` warnings and `0` `SPTIL009` findings in `spt-il2cpp-doctor`).

## [2.0.1]

> SPT `5.0.x` (BepInXDX / IL2CPP) · No server mod needed
> Extract `VitalSurgery-2.0.1.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.
> Still on SPT `4.1.x`? Use [`v1.0.1`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.1).

### Fixed
- Replaced the shared generic `BaseHealthController<T>+BodyPartHealHelper` patches with non-generic in-raid hooks so out-of-raid healing (right-clicking or using splints and medkits in your stash) never runs through Vital Surgery patches and cannot crash the game.
- Cleared all `SPTIL009` shared-generic diagnostics in `spt-il2cpp-doctor` (`9/9` patches resolved, `0` warnings).

## [2.0.0]

> SPT `5.0.x` (BepInXDX / IL2CPP) · No server mod needed
> Extract `VitalSurgery-2.0.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.
> Still on SPT `4.1.x`? Keep using [`v1.0.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.0).

### Highlights
- Adds native SPT 5.0 (`.NET 10` / BepInXDX IL2CPP) support (`VitalSurgery.Spt50.dll`) with full feature and F12 settings parity with `v1.0.0`.
- Lets CMS and Surv12 kits repair a blacked-out Head or Thorax via drag-and-drop, the hold-hotbar limb wheel, right-click Use, and hotbar tap.
- Restores blacked Head and Thorax at `1` HP with normal Surgery-skill max-HP loss by default, or keeps pre-surgery max HP when `Apply Max HP Penalty` is turned off.
- Forwards SPT 5.0's surgical kit resource multiplier into affordability checks and uses native IL2CPP class and owner guards so Hideout, Stash, and AI bots stay on the vanilla path.

## [1.0.2]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.0.2.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Added
- Full support for modded surgical stimulators (such as Vital Stim: `Stimulator` items with `DestroyedPart`, optional `StimulatorBuffs`, empty `BodyPartPriority`, and `MaxHpResource` `0`, `1`, or `2+`) across hotbar tap, hold-hotbar limb wheel, right-click Use, and Health-tab drag-and-drop while keeping normal stims untouched.
- Concrete Postfix on `Player.MedsController.MedsInHandsOperation.HaveToContinue` to prevent multi-use (`MaxHpResource >= 2`) surgical stimulators from chain-injecting until depleted.

### Fixed
- Converted `ActiveHealthController.DoMedEffect` from Postfix to Prefix so surgical stimulators apply directly to blacked Thorax/Head instead of vanilla's `StimulatorBuffs` fallback redirecting `Chest` to `Head`, and fixed SPT 4.1's static `_settings` property lookup so `StimulatorStartDelay` / `DrugsStartDelay` / `MedKitStartDelay` / `MedicalStartDelay` match vanilla.
- Replaced `CanApplyItem(..., Common)` limb checks with per-limb `CanApplyToBodyPart` (`HasTreatableNonVitalLimb`) plus a vanilla `Common -> Head` redirect guard so turning off `Prioritize Vitals Over Limbs` fixes blacked limbs first for surgical kits (and buffless surgical stimulators) while preventing `StimulatorBuffs` items from wasting charges on a healthy Head.
- Added post-apply exception isolation in `Player.SetQuickSlotItem` so a post-apply error cannot fall through and double-trigger vanilla quick-slot use.

## [1.0.1]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.0.1.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Fixed
- Fixed an instant crash when right-clicking or using splints and medkits in your stash while injured out of raid.
- Replaced the shared generic `BodyPartHealHelper` patches with non-generic in-raid hooks (`ItemContextInteractionsSwitcher`, `ItemUiContext`, `HealthBarButton`, `HealingLimbSelector`, `Player.SetQuickSlotItem`, `PlayerHealthController.ApplyItem`, and `ActiveHealthController.DoMedEffect`), keeping out-of-raid `OfflineHealthController` healing completely untouched.

## [1.0.0]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.0.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Highlights
- Lets CMS and Surv12 kits repair a blacked-out Head or Thorax via drag-and-drop, the hold-hotbar limb wheel, right-click Use, and hotbar tap.
- Adds F12 settings for `Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`, and `Prioritize Vitals Over Limbs`, plus optional Advanced logging and in-raid test buttons.
- Restores blacked Head and Thorax at `1` HP so medkits and healing work normally afterward.
- Leaves Stomach, arms, legs, and AI bots on the vanilla path, using Prefix and Postfix hooks only (no Harmony transpilers).
