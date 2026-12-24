# Changelog

All notable changes to Vital Surgery are documented here.

## [2.0.0]

> SPT `5.0.x` (BepInXDX / IL2CPP) · No server mod needed
> Extract `VitalSurgery-2.0.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.
> Still on SPT `4.1.x`? Keep using [`v1.0.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.0).

### Highlights
- Adds native SPT 5.0 (`.NET 10` / BepInXDX IL2CPP) support (`VitalSurgery.Spt50.dll`) with full feature and F12 settings parity with `v1.0.0`.
- Lets CMS and Surv12 kits repair a blacked-out Head or Thorax via drag-and-drop, the hold-hotbar limb wheel, right-click Use, and hotbar tap.
- Restores blacked Head and Thorax at `1` HP with normal Surgery-skill max-HP loss by default, or keeps pre-surgery max HP when `Apply Max HP Penalty` is turned off.
- Forwards SPT 5.0's surgical kit resource multiplier into affordability checks and uses native IL2CPP class and owner guards so Hideout, Stash, and AI bots stay on the vanilla path.

## [1.0.0]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.0.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Highlights
- Lets CMS and Surv12 kits repair a blacked-out Head or Thorax via drag-and-drop, the hold-hotbar limb wheel, right-click Use, and hotbar tap.
- Adds F12 settings for `Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`, and `Prioritize Vitals Over Limbs`, plus optional Advanced logging and in-raid test buttons.
- Restores blacked Head and Thorax at `1` HP so medkits and healing work normally afterward.
- Leaves Stomach, arms, legs, and AI bots on the vanilla path, using Prefix and Postfix hooks only (no Harmony transpilers).
