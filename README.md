# Vital Surgery

A lightweight, strictly client-side BepInEx mod for Single Player Tarkov (SPT 4.1.x & SPT 5.0) that allows surgical kits (CMS and Surv12) to restore blacked-out **Head** and **Thorax** body parts.

## Project Status

| Target | Runtime | Status |
| :--- | :--- | :--- |
| `VitalSurgery.Core` | `netstandard2.1` | Implemented & unit-tested (53 tests) |
| `VitalSurgery.Spt41` | SPT 4.1.x (Mono / BepInEx 5) | Implemented & building cleanly (ready for in-raid testing) |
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
  - **Advanced diagnostics & in-raid self-test tools** (hidden unless **Advanced settings** is checked in F12; zero gameplay effect when unused):
    - `Verbose Diagnostic Logging` (default: `false`) — logs vital-surgery decisions and AI-bot skips to `BepInEx/LogOutput.log`.
    - `Bleed-Black Player Part` (in-raid only) — clickable buttons to bleed-black player `Head`, `Thorax`, or `LeftArm` via vanilla `DestroyBodyPart(..., LightBleeding)`.
    - `Bleed-Black Nearest AI Bot` (in-raid only) — clickable button to bleed-black the nearest alive AI bot's Head and Thorax to verify bots remain on the vanilla path.
- **Vanilla-friendly & compatible:**
  - Non-vital limbs (`Stomach`, arms, legs) and AI bots remain untouched on the vanilla path.
  - Uses Harmony Prefix/Postfix hooks only (zero Harmony transpilers).
  - Compatible with medical QoL and batch-surgery mods.

## Gameplay Notes

- Vanilla CMS and Surv12 templates list `Stomach`, legs, and arms in `BodyPartPriority` (omitting `Head` and `Chest`). If **only** Head or Thorax is blacked, quick-use and right-click **Use** automatically target Head then Thorax. If a limb is also blacked, quick-use prioritizes the listed limb first unless you drag the kit directly onto Head/Thorax or choose it in the hold-hotbar limb selector.
- Restoring a vital part clears its destroyed state at `1` HP so standard medkits (IFAK, Salewa, Grizzly) and regeneration work normally afterward.

## Installation (SPT 4.1.x)

1. Build in Release mode (or grab a future release zip).
2. Copy both `VitalSurgery.Spt41.dll` and `VitalSurgery.Core.dll` from `src/VitalSurgery.Spt41/bin/Release/netstandard2.1/` into:
   `<SPT_Root>/BepInEx/plugins/VitalSurgery/`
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
- `tests/VitalSurgery.Core.Tests/` — xUnit tests for vital-part mapping, toggle gating, vanilla-parity max-HP math/clamping, and surgical kit resource budgeting.
- `docs/RESEARCH.md` — verified hook targets, UI paths, and SPT 4.1 Mono vs. SPT 5.0 IL2CPP technical notes.

## How this is built

AI writes the code; I handle the design, testing, and maintenance.
