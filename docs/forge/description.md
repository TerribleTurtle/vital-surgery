Stitch up a blacked-out Head or Thorax in raid instead of playing the rest of the match one hit from death.

`Vital Surgery` lets CMS kits, Surv12 kits, and modded surgical stimulators (including companion mod `Vital Stim`) restore destroyed Head and Thorax body parts in SPT. CMS and Surv12 non-vital limbs, normal stimulators, out-of-raid stash healing, and AI bots stay on the vanilla path, and no server mod is needed.

> Pick the release matching your SPT minor version under the Versions tab (`~5.0.0` for SPT `5.0.x` or `~4.1.0` for SPT `4.1.x`).
{.is-info}

## At a Glance

| Category | Default (`F12` configurable) |
| :--- | :--- |
| Supported items | CMS, Surv12, and modded surgical stimulators such as `Vital Stim` (`SURG`); normal stims stay untouched |
| Restored state | Restores a destroyed Head or Thorax at `1` HP so normal medkits and healing work again immediately |
| Max-HP penalty | Applies normal Surgery-skill max-HP loss (never below `1` max HP), or toggle off to keep pre-surgery max HP |
| Auto-target priority | Fixes Thorax then Head (`ThoraxFirst` default, or `HeadFirst`) before limbs on hotbar tap and right-click `Use`, or limbs first when toggled off |
| Interaction paths | Works with Health-tab drag-and-drop, hold-hotbar limb wheel, right-click `Use`, and hotbar tap |
| Companion pairing | Built to pair with `Vital Stim` (`v2.0.0+` for SPT `5.0.x`, `v1.0.0+` for SPT `4.1.x`) in client + server or server-only mode |

## Details {.tabset}

### Behavior & Pairing

- All surgical triggers work: Drag-and-drop onto a blacked Head or Thorax in the Health tab, hold a hotbar key to pick a part on the limb wheel, right-click `Use`, or tap a hotbar key.
- Unified priority across items: On hotbar tap or right-click `Use`, `Vital Surgery` fixes a blacked Thorax then Head (configurable to Head then Thorax) before limbs by default, or limbs first when `Prioritize Vitals Over Limbs` is off, consistently across CMS, Surv12, and surgical stimulators. Custom priority orders from other mods that already include Head and Thorax are left intact.
- Surgical stimulator support: Supports items inheriting from `Stimulator` with a `DestroyedPart` effect, optional buffs, empty `BodyPartPriority`, and single-use or multi-use charges, without affecting normal stims such as Propital, SJ6, or SJ12.
- `Vital Stim` pairing (client + server, recommended): `Vital Surgery` unlocks blacked Head and Thorax repair for `SURG`, unifies `Prioritize Vitals Over Limbs` and `Vital Surgery Order` across CMS, Surv12, and `SURG`, and combines vitals and non-vital limbs in the hold-hotbar limb wheel (`Vital Stim`'s low-priority client hooks defer cleanly). `Vital Stim`'s client plugin still lets you walk while injecting `SURG` into a blacked Head or Thorax, while CMS, Surv12, leg-fracture splints, and AI bots stay stationary.
- `Vital Stim` pairing (server-only, without `BepInEx/plugins/VitalStim/`): `Vital Surgery` automatically covers hold-hotbar limb selection, multi-use (`maxHpResource >= 2`) loop prevention, and SPT `4.1` limb targeting (with or without buffs) for `SURG`, leaving walking while injecting as the only feature exclusive to `BepInEx/plugins/VitalStim/`.
- Safe boundaries and mod compatibility: Uses Prefix and Postfix hooks only (zero Harmony transpilers and zero generic health-controller patches). CMS and Surv12 non-vital limbs, out-of-raid stash healing, normal stims, and AI bots always stay on the vanilla path.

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
