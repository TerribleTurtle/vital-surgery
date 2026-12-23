# Vital Surgery

A lightweight client-side mod for Single Player Tarkov (SPT 4.1.x & SPT 5.0) that allows surgical kits (CMS and Surv12) to restore blacked-out Head and Thorax body parts.

## Features

- Restore blacked-out **Head** and **Thorax** with CMS and Surv12 surgical kits (drag-and-drop, right-click Use, hotbar, and hold-wheel limb selector).
- **F12 BepInEx Configuration Manager** toggles:
  - `Allow Head Surgery` (default: enabled)
  - `Allow Thorax Surgery` (default: enabled)
  - `Apply Max HP Penalty` (default: enabled; applies the kit's vanilla max-HP retention adjusted by your Surgery skill)
- Non-vital limbs (`Stomach`, arms, legs) and AI bots stay on the vanilla path for maximum compatibility with medical QoL and batch-surgery mods.
- Uses Harmony Prefix/Postfix hooks only (zero transpilers).

## Building from Source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Point the build at your local SPT 4.1.x installation using either:
   - The `SPT4_DIR` environment variable (see `.env.example`), or
   - An untracked `src/VitalSurgery.Spt41/VitalSurgery.Spt41.csproj.user` file defining `<Spt4Dir>`.
3. Build and run tests:

```powershell
dotnet build VitalSurgery.sln -c Release
dotnet test VitalSurgery.sln -c Release --no-build
```

## How this is built

AI writes the code; I handle the design, testing, and maintenance.
