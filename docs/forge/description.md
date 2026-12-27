Fix a blacked-out Head or Thorax in raid instead of playing the rest of the match one hit from death.

Vital Surgery lets CMS kits, Surv12 kits, and modded surgical stimulators stitch up a destroyed Head or Thorax in SPT. Regular limbs, normal stims, out-of-raid stash healing, and AI bots stay vanilla, with no server mod required.

> Under the Versions tab, open the latest release and pick the build matching your SPT version (SPT 5.0.x or SPT 4.1.x).

{.is-info}

## At a Glance

| Category | Default (configurable in F12) |
| :--- | :--- |
| Supported items | CMS, Surv12, and modded surgical stimulators; normal stims stay untouched |
| Restored state | Restores a destroyed Head or Thorax at 1 HP so medkits and healing work right away |
| Max-HP penalty | Applies standard Surgery-skill max-HP loss (never below 1 max HP), or turn it off to keep pre-surgery max HP |
| Auto-target priority | Repairs Thorax then Head (or Head then Thorax) before limbs on hotbar tap and right-click Use, or limbs first when toggled off |
| Trigger paths | Health-tab drag-and-drop, hold-hotbar limb wheel, right-click Use, and hotbar tap |
| Scope | Client-only (no server mod, no save-data changes); regular limbs, stash healing, and AI bots stay vanilla |

## Details {.tabset}

### How It Works

When bleeding blacks out your Head or Thorax, every normal way of using a surgical item works in raid: drag onto the part in the Health tab, hold a hotbar key to pick it on the limb wheel, right-click Use, or tap a hotbar key.

- Hotbar taps and right-click Use follow one consistent rule across CMS, Surv12, and surgical stimulators: blacked vitals first (Thorax then Head, or Head then Thorax) by default, or blacked limbs first when Prioritize Vitals Over Limbs is off. Custom vital priority orders from other medical mods are left untouched.
- Modded surgical stimulators work whether single-use or multi-use, with or without side-effect buffs, without affecting normal stims like Propital, SJ6, or SJ12.
- **Using with Vital Stim (v2.0.0+ on SPT 5.0.x, v1.0.0+ on SPT 4.1.x):** Standalone, Vital Surgery sticks to vanilla CMS and Surv12 kits with normal surgery times and max-HP retention. If you also run Vital Stim (SURG) for 2-second emergency surgery at the cost of harsher max-HP loss and crash debuffs, Vital Surgery unlocks Head and Thorax repair for SURG, shares your F12 priority order across all surgical items, and puts vitals and limbs together in the hold-hotbar wheel. Walking while injecting stays active for SURG when Vital Stim's client plugin is installed (CMS, Surv12, splints, and AI stay stationary); running Vital Stim server-only keeps SURG stationary while Vital Surgery still handles the limb wheel, multi-use repeat-use guard, and SPT 4.1 limb targeting.

### Install & Compatibility

1. Close the game client.
2. Under the **Versions** tab, download the build matching your SPT version and extract it into your SPT root folder (the folder containing `BepInEx/`, and `SPT_Runtime/` on SPT 5.0) so the files land in `BepInEx/plugins/VitalSurgery/` (`VitalSurgery.Spt50.dll` or `VitalSurgery.Spt41.dll`, `VitalSurgery.Core.dll`, and `LICENSE`).
3. Launch the game and press F12 if you want to adjust any setting.

No server mod is needed, and nothing is written to your profile or save data. Because regular CMS and Surv12 limbs, stash healing, normal stims, and AI bots stay on the vanilla path, Vital Surgery coexists cleanly with other medical mods. To uninstall, delete `BepInEx/plugins/VitalSurgery/`.

### F12 Settings

Press F12 in game and open Vital Surgery:

| Setting | Default | What it does |
| :--- | :---: | :--- |
| Allow Head Surgery | On | Lets surgical kits and surgical stimulators repair a blacked-out Head. |
| Allow Thorax Surgery | On | Lets surgical kits and surgical stimulators repair a blacked-out Thorax. |
| Apply Max HP Penalty | On | Applies normal surgical max-HP loss adjusted by Surgery skill. Turn off to keep pre-surgery max HP (still restores at 1 current HP). |
| Prioritize Vitals Over Limbs | On | Repairs blacked Thorax and Head before Stomach, legs, and arms on hotbar tap or right-click Use across CMS, Surv12, and surgical stimulators. Turn off to repair blacked limbs first on all surgical items. |
| Vital Surgery Order | Thorax first | Chooses whether a blacked Thorax or Head gets repaired first when both are destroyed and enabled. |

Turning on Advanced settings in F12 reveals optional debug tools (Verbose Diagnostic Logging and in-raid bleed-black test buttons for your PMC and the nearest alive AI bot). They do nothing unless you enable or click them.

{.endtabset}

## How This Is Built

AI writes the code; I handle the design, testing, and maintenance.
