# Changelog

All notable changes to Vital Surgery are documented here.

## [1.0.0]

> SPT `4.1.x` (BepInEx 5) · No server mod needed
> Extract `VitalSurgery-1.0.0.zip` into your SPT root folder so the files land in `BepInEx/plugins/VitalSurgery/`.

### Highlights
- Lets CMS and Surv12 kits repair a blacked-out Head or Thorax via drag-and-drop, the hold-hotbar limb wheel, right-click Use, and hotbar tap.
- Adds F12 settings for `Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`, and `Prioritize Vitals Over Limbs`, plus optional Advanced logging and in-raid test buttons.
- Restores blacked Head and Thorax at `1` HP so medkits and healing work normally afterward.
- Leaves Stomach, arms, legs, and AI bots on the vanilla path, using Prefix and Postfix hooks only (no Harmony transpilers).
