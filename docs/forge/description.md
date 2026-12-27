Fix a blacked-out Head or Thorax in raid instead of playing the rest of the match one hit from death.

`Vital Surgery` lets CMS kits, Surv12 kits, and modded surgical stimulators patch a destroyed Head or Thorax in SPT. Everything else (regular limbs, normal stims, out-of-raid stash healing, and AI bots) stays vanilla, with no server mod required.

> Pick the release matching your SPT minor version under the Versions tab (`~5.0.0` for SPT `5.0.x` or `~4.1.0` for SPT `4.1.x`).

{.is-info}

## At a Glance

| Category | Default (`F12` configurable) |
| :--- | :--- |
| Supported items | CMS, Surv12, and modded surgical stimulators; normal stims stay untouched |
| Restored state | Restores a destroyed Head or Thorax at `1` HP so medkits and healing work again immediately |
| Max-HP penalty | Applies standard Surgery-skill max-HP loss (never below `1` max HP), or toggle off to keep pre-surgery max HP |
| Auto-target priority | Fixes Thorax then Head (`ThoraxFirst` default, or `HeadFirst`) before limbs on hotbar tap and right-click `Use`, or limbs first when toggled off |
| Interaction paths | Works with Health-tab drag-and-drop, hold-hotbar limb wheel, right-click `Use`, and hotbar tap |
| Scope & hooks | Client-only (no server mod); Prefix and Postfix hooks only, with zero Harmony transpilers |

## Details {.tabset}

### Behavior & Compatibility

- All surgical triggers work: Drag-and-drop onto a blacked Head or Thorax in the Health tab, hold a hotbar key to pick a part on the limb wheel, right-click `Use`, or tap a hotbar key.
- Consistent auto-target priority: On hotbar tap or right-click `Use`, `Vital Surgery` fixes a blacked Thorax then Head (or Head then Thorax) before limbs by default, or limbs first when `Prioritize Vitals Over Limbs` is off, across CMS, Surv12, and surgical stimulators. Custom priority orders from other mods that already include Head and Thorax are left untouched.
- Surgical stimulator support: Works with modded surgical stimulators (single-use or multi-use, with or without side-effect buffs) while leaving normal stims like Propital, SJ6, and SJ12 alone.
- Using with `Vital Stim` (`v2.0.0+` on SPT `5.0.x`, `v1.0.0+` on SPT `4.1.x`): On its own, `Vital Surgery` uses vanilla CMS and Surv12 kits with normal surgery times and max-HP retention. If you also run `Vital Stim` (`SURG`) for `2`-second emergency surgery at the cost of harsher max-HP loss and crash debuffs, `Vital Surgery` lets `SURG` fix a blacked Head or Thorax, shares your F12 priority order across all surgical items, and puts vitals and limbs together in the hold-hotbar wheel. Walking while injecting stays active for `SURG` when `Vital Stim`'s client plugin is installed (CMS, Surv12, splints, and AI stay stationary); if you run `Vital Stim` server-only, `Vital Surgery` still handles the limb wheel, multi-use loop guard, and SPT `4.1` targeting while `SURG` stays stationary.
- Lightweight compatibility: Uses only Prefix and Postfix hooks (no Harmony transpilers or generic health-controller patches) and leaves non-vital CMS/Surv12 limbs, stash healing, normal stims, and AI bots on the vanilla path.

### Install & Compatibility

1. Close the game client.
2. Download the archive matching your SPT version from the Versions tab and extract it into your SPT root folder (the folder containing `SPT_Runtime/`) so the files land in `BepInEx/plugins/VitalSurgery/` (`VitalSurgery.Spt50.dll` or `VitalSurgery.Spt41.dll`, `VitalSurgery.Core.dll`, and `LICENSE`).
3. Launch the game and press `F12` if you want to adjust any setting.

No server mod is needed, and nothing is written to your profile or save data. To uninstall, delete `BepInEx/plugins/VitalSurgery/`.

For FIKA co-op, install `BepInEx/plugins/VitalSurgery/` on player clients (not needed on the SPT server host or Headless hosts).

### F12 Configuration

Press `F12` in game and open `Vital Surgery`:

| Setting | Default | What it does |
| :--- | :---: | :--- |
| `Allow Head Surgery` | `true` | Lets surgical kits and surgical stimulators repair a blacked-out Head. |
| `Allow Thorax Surgery` | `true` | Lets surgical kits and surgical stimulators repair a blacked-out Thorax. |
| `Apply Max HP Penalty` | `true` | Applies normal surgical max-HP loss adjusted by Surgery skill. Turn off to keep pre-surgery max HP (still restores at `1` current HP). |
| `Prioritize Vitals Over Limbs` | `true` | Repairs blacked Thorax and Head before Stomach, legs, and arms on hotbar tap or right-click `Use` across CMS, Surv12, and surgical stimulators. Turn off to repair blacked limbs first on all surgical items. |
| `Vital Surgery Order` | `ThoraxFirst` | Chooses whether a blacked Thorax (`ThoraxFirst`) or Head (`HeadFirst`) is repaired first when both are destroyed and enabled. |

Turning on Advanced settings in `F12` reveals optional debug tools (`Verbose Diagnostic Logging` and in-raid bleed-black test buttons for your PMC and the nearest alive AI bot). They do nothing unless you enable or click them.

{.endtabset}

## How This Is Built

AI writes the code; I handle the design, testing, and maintenance.
