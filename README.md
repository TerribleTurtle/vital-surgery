# Vital Surgery

Vital Surgery is a client-side BepInEx mod for Single Player Tarkov (SPT) that lets surgical kits (CMS and Surv12) restore blacked-out Head and Thorax body parts.

Non-vital limbs (Stomach, arms, and legs) and AI bots stay on the vanilla path.

## Downloads by SPT version

| Your SPT Version | Release to Download | Notes |
| :--- | :--- | :--- |
| SPT `4.1.x` | [`v1.0.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.0) | Mono / BepInEx 5, raid-tested on SPT 4.1.7 |
| SPT `5.0.x` | Coming soon (`feat/spt50`) | IL2CPP / BepInXDX (`v1.0.0` targets SPT 4.1.x only) |

## What it does

- Restores blacked-out Head and Thorax with CMS and Surv12 kits across every vanilla interaction path: health-tab drag-and-drop, the hold-hotbar limb selector wheel, right-click Use, and quick-slot hotbar tap.
- Clears the destroyed state at `1` HP so regular medkits (IFAK, Salewa, Grizzly) and passive regeneration work normally afterward.
- Applies vanilla max-HP retention adjusted by your Surgery skill by default (clamped to a minimum of `1` max HP), with an F12 toggle to keep pre-surgery max HP on vital parts.
- Prioritizes blacked Head, then Thorax, ahead of Stomach, legs, and arms during quick-slot tap or right-click Use (configurable in F12) without mutating shared kit templates or overriding custom orders that already list Head or Thorax.
- Leaves AI bots untouched and avoids Harmony transpilers (Prefix and Postfix hooks only) for clean compatibility with medical QoL and batch-surgery mods.

## F12 settings

Press `F12` in game to open the BepInEx Configuration Manager:

| Setting | Default | What it controls |
| :--- | :---: | :--- |
| `Allow Head Surgery` | `true` | Lets CMS and Surv12 kits repair a blacked-out Head. |
| `Allow Thorax Surgery` | `true` | Lets CMS and Surv12 kits repair a blacked-out Thorax. |
| `Apply Max HP Penalty` | `true` | Applies the kit's vanilla max-HP retention adjusted by Surgery skill. Turn off to preserve pre-surgery max HP while still restoring at `1` current HP. |
| `Prioritize Vitals Over Limbs` | `true` | Targets blacked Head then Thorax before limbs on quick-use or right-click Use. Turn off to follow vanilla or modded kit priority order. |

Checking Advanced settings in `F12` also reveals optional diagnostics with zero gameplay impact when unused: `Verbose Diagnostic Logging` (`false` by default) and in-raid bleed-black self-test buttons for player parts and the nearest alive AI bot.

## Install (SPT 4.1.x)

1. Download `VitalSurgery-1.0.0.zip` from [GitHub Releases (`v1.0.0`)](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.0.0).
2. Extract the archive into your SPT root folder so the files land at `<SPT_Root>/BepInEx/plugins/VitalSurgery/`:
   - `VitalSurgery.Spt41.dll`
   - `VitalSurgery.Core.dll`
   - `LICENSE`
3. Launch the game and press `F12` if you want to adjust any toggle.

To uninstall, delete `<SPT_Root>/BepInEx/plugins/VitalSurgery/`.

## Building from source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Point the build at your local SPT 4.1.x installation using either the `SPT4_DIR` environment variable (see `.env.example`) or an untracked `src/VitalSurgery.Spt41/VitalSurgery.Spt41.csproj.user` file defining `<Spt4Dir>`.
3. Build, test, and package locally:

```powershell
dotnet build VitalSurgery.sln -c Release
dotnet test VitalSurgery.sln -c Release --no-build
pwsh -NoProfile -File release.ps1 -PackageOnly
```

## Architecture

- `src/VitalSurgery.Core/`: game-agnostic policy (`VitalSurgeryPolicy`), domain enum (`VitalBodyPart`), and config snapshot (`VitalSurgeryOptions`).
- `src/VitalSurgery.Spt41/`: SPT 4.1.x BepInEx 5 plugin with F12 config, structural reflection for obfuscated assemblies, and Prefix/Postfix Harmony patches.
- `tests/VitalSurgery.Core.Tests/`: xUnit tests for vital-part mapping, toggle gating, vanilla-parity max-HP math and clamping, surgical kit resource budgeting, and vital-priority ordering.
- `docs/RESEARCH.md`: verified hook targets, UI paths, and SPT 4.1 Mono vs. SPT 5.0 IL2CPP notes.

## How this is built

AI writes the code; I handle the design, testing, and maintenance.

## License and issues

- Licensed under the [MIT License](LICENSE).
- [Report a Bug](https://github.com/TerribleTurtle/vital-surgery/issues/new?template=bug_report.yml): include your SPT version, active F12 settings, and `BepInEx/LogOutput.log`.
