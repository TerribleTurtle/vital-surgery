# Changelog

All notable changes to Vital Surgery are documented in this file.

## [Unreleased]

### Added
- Shared `VitalSurgery.Core` (`netstandard2.1`) policy library for vital-part mapping, F12 toggle gating, vanilla-parity max-HP calculation/clamping, and surgical kit resource budgeting.
- `VitalSurgery.Spt41` (`netstandard2.1`, BepInEx 5) client plugin with F12 toggles (`Allow Head Surgery`, `Allow Thorax Surgery`, `Apply Max HP Penalty`), structural reflection for obfuscated SPT 4.1.x assemblies, and Prefix/Postfix-only Harmony patches.
- Symmetric AI-bot and shared-generic health controller guards (`ActiveHealthController..ctor` helper ownership tracking via `ConditionalWeakTable`).
- `VitalSurgery.Core.Tests` (`net10.0`, xUnit) with 53 unit tests covering core policy and edge cases.
- Technical research notes (`docs/RESEARCH.md`) covering SPT 4.1.x Mono and SPT 5.0 IL2CPP hook targets and edge cases.
