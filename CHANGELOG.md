# Changelog

All notable changes to Vital Surgery are documented in this file.

## [1.0.0]

> SPT `4.1.x` (Mono / BepInEx 5) · Client-Only
> Extract `VitalSurgery-1.0.0.zip` into your SPT root folder so the plugin sits at `BepInEx/plugins/VitalSurgery/`.

### Highlights
- Lets CMS and Surv12 surgical kits restore blacked-out Head and Thorax across drag-and-drop, the hold-hotbar limb wheel, right-click Use, and quick-slot hotbar tap.
- Adds F12 Configuration Manager toggles for `Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`, and `Prioritize Vitals Over Limbs`, plus optional Advanced diagnostics and in-raid self-test buttons.
- Keeps non-vital limbs (`Stomach`, arms, legs) and AI bots on the vanilla path using Prefix and Postfix Harmony hooks only (zero transpilers).
- Ships a deterministic release packager (`release.ps1`) and 61 xUnit policy tests in `VitalSurgery.Core.Tests`.
