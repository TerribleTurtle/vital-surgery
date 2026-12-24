# Vital Surgery

A lightweight, strictly client-side BepInEx mod for Single Player Tarkov (SPT 4.1.x & SPT 5.0) that allows surgical kits (CMS and Surv12) to restore blacked-out **Head** and **Thorax** body parts.

## Project Status

| Target | Runtime | Status |
| :--- | :--- | :--- |
| `VitalSurgery.Core` | `netstandard2.1` | Implemented & unit-tested (61 tests) |
| `VitalSurgery.Spt41` | SPT 4.1.x (Mono / BepInEx 5) | Implemented & raid-tested on SPT 4.1.7 |
| `VitalSurgery.Spt50` | SPT 5.0 (IL2CPP / BepInXDX) | Researched & verified via `spt-il2cpp-doctor` (implementation next) |

## Features

- **Restore blacked-out Head and Thorax** with CMS and Surv12 surgical kits across all vanilla interaction paths:
  - Health-tab drag-and-drop onto Head or Thorax
  - Hold-hotbar limb selector wheel
  - Right-click **Use** and quick-slot hotbar tap
- **F12 BepInEx Configuration Manager toggles:**
  - `Allow Head Surgery` (default: `true`)
  - `Allow Thorax Surgery` (default: `true`)
  - `Apply Max HP Penalty` (default: `true`) — applies the kit's vanilla max-HP retention adjusted by your Surgery skill (`>= 1` max HP floor). Disabling keeps pre-surgery max HP on vital parts while still restoring them at `1` current HP so normal medkit healing is required.
  - `Prioritize Vitals Over Limbs` (default: `true`) — when using a surgical kit via quick-slot tap or right-click **Use**, prioritizes blacked Head then Thorax ahead of Stomach, legs, and arms (without mutating shared templates or overriding custom mod orders that already place Head/Thorax). Disable to leave vanilla/modded kit priority untouched.
  - **Advanced diagnostics & in-raid self-test tools** (hidden unless **Advanced settings** is checked in F12; zero gameplay effect when unused):
    - `Verbose Diagnostic Logging` (default: `false`) — logs vital-surgery decisions and AI-bot skips to `BepInEx/LogOutput.log`.
    - `Bleed-Black Player Part` (in-raid only) — clickable buttons to bleed-black player `Head`, `Thorax`, or `LeftArm` via vanilla `DestroyBodyPart(..., LightBleeding)`.
    - `Bleed-Black Nearest AI Bot` (in-raid only) — clickable button to bleed-black the nearest alive AI bot's Head and Thorax to verify bots remain on the vanilla path.
- **Vanilla-friendly & compatible:**
  - Non-vital limbs (`Stomach`, arms, legs) and AI bots remain untouched on the vanilla path.
  - Uses Harmony Prefix/Postfix hooks only (zero Harmony transpilers).
  - Compatible with medical QoL and batch-surgery mods.

## Gameplay Notes

- By default (`Prioritize Vitals Over Limbs = true`), quick-use and right-click **Use** with a surgical kit target blacked **Head**, then **Thorax**, then vanilla limbs (`Stomach`, legs, arms). Disabling that toggle falls back to the vanilla/modded `BodyPartPriority` array, where limbs are repaired before Head/Thorax unless targeted directly via drag-and-drop or the hold-hotbar limb wheel.
- Restoring a vital part clears its destroyed state at `1` HP so standard medkits (IFAK, Salewa, Grizzly) and regeneration work normally afterward.

## Installation (SPT 4.1.x)

1. Download `VitalSurgery-1.0.0.zip` from the latest GitHub Release (or package it locally with `pwsh -File release.ps1 -PackageOnly`).
2. Extract the archive into your SPT root folder so the files sit at:
   `<SPT_Root>/BepInEx/plugins/VitalSurgery/`
   (`VitalSurgery.Spt41.dll`, `VitalSurgery.Core.dll`, and `LICENSE`)
3. Launch the game and press `F12` to adjust toggles if desired.

## Building from Source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Point the build at your local SPT 4.1.x installation using either:
   - The `SPT4_DIR` environment variable (see `.env.example`), or
   - An untracked `src/VitalSurgery.Spt41/VitalSurgery.Spt41.csproj.user` file defining `<Spt4Dir>`.
3. Build and run unit tests:

```powershell
dotnet build VitalSurgery.sln -c Release
dotnet test VitalSurgery.sln -c Release --no-build
```

## Architecture

- `src/VitalSurgery.Core/` — game-agnostic policy (`VitalSurgeryPolicy`), domain enum (`VitalBodyPart`), and config snapshot (`VitalSurgeryOptions`) shared across SPT 4.1 and SPT 5.0.
- `src/VitalSurgery.Spt41/` — SPT 4.1.x BepInEx 5 plugin with F12 config, structural reflection for obfuscated assemblies, and Harmony Prefix/Postfix patches.
- `tests/VitalSurgery.Core.Tests/` — xUnit tests for vital-part mapping, toggle gating, vanilla-parity max-HP math/clamping, surgical kit resource budgeting, and vital-priority ordering.
- `docs/RESEARCH.md` — verified hook targets, UI paths, and SPT 4.1 Mono vs. SPT 5.0 IL2CPP technical notes.

## How this is built

AI writes the code; I handle the design, testing, and maintenance.

## License

Licensed under the [MIT License](LICENSE).
