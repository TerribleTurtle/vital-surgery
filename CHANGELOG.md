# Changelog

All notable changes to Vital Surgery are documented in this file.

## [1.0.0]

> **SPT `4.1.x` (Mono / BepInEx 5) · Client-Only**
> Extract `VitalSurgery-1.0.0.zip` into your SPT root folder so the plugin sits at `BepInEx/plugins/VitalSurgery/`.

### Added
- Shared `VitalSurgery.Core` (`netstandard2.1`) policy library for vital-part mapping, F12 toggle gating, vanilla-parity max-HP calculation/clamping, surgical kit resource budgeting, and surgical-kit vital-priority ordering.
- `VitalSurgery.Spt41` (`netstandard2.1`, BepInEx 5) client plugin with F12 toggles (`Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`, `Prioritize Vitals Over Limbs`), hidden `IsAdvanced` diagnostics/self-test tools, structural reflection for obfuscated SPT 4.1.x assemblies, and Prefix/Postfix-only Harmony patches.
- Symmetric AI-bot and shared-generic health controller guards (`ActiveHealthController..ctor` helper ownership tracking via `ConditionalWeakTable`).
- Deterministic release packager (`release.ps1`) verifying version/GUID/PE metadata parity and clean POSIX zip archives.
- `VitalSurgery.Core.Tests` (`net10.0`, xUnit) with 61 unit tests covering core policy and edge cases.
- Technical research notes (`docs/RESEARCH.md`) covering SPT 4.1.x Mono and SPT 5.0 IL2CPP hook targets and edge cases.
