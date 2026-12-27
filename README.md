# Vital Surgery

Lets CMS, Surv12, and modded surgical stimulators (such as Vital Stim) fix a blacked-out Head or Thorax in SPT.

CMS and Surv12 non-vital limbs, normal stims, out-of-raid stash healing, and AI bots stay on the vanilla path. No server mod needed.

## Downloads by SPT version

| Your SPT Version | Release | Notes |
| :--- | :--- | :--- |
| SPT `5.0.x` | [`v2.1.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v2.1.0) | BepInXDX / IL2CPP, raid-tested on SPT 5.0 |
| SPT `4.1.x` | [`v1.1.0`](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.1.0) | BepInEx 5, raid-tested on SPT 4.1.7 |

## What it does

When bleeding blacks out your Head or Thorax, you can stitch it back up with a CMS, Surv12, or modded surgical stimulator instead of playing the rest of the raid one sneeze from death.

- Works everywhere you normally use a surgical item: drag-and-drop on the Health tab, the hold-hotbar limb wheel, right-click Use, and tapping a hotbar key.
- Supports surgical stimulators (items inheriting from `Stimulator` with a `DestroyedPart` effect, optional `StimulatorBuffs`, empty `BodyPartPriority`, and single-use `MaxHpResource` `0`/`1` or multi-use `2+` charges) without affecting normal stims like Propital, SJ6, or SJ12.
- Restores the part at `1` HP so normal medkits (IFAK, Salewa, Grizzly) and healing work again right away.
- Applies normal Surgery-skill max-HP loss by default (never dropping below `1` max HP), or turn that off in F12 to keep your old max HP.
- On hotbar tap or right-click Use, fixes a blacked Thorax then Head (configurable to Head then Thorax) before limbs by default, or limbs first when `Prioritize Vitals Over Limbs` is off—consistently across CMS, Surv12, and surgical stimulators. It does not overwrite custom priority orders from other mods that already include Head and Thorax.
- Uses Prefix and Postfix hooks only (no Harmony transpilers), so it plays nicely with other medical mods.

## Using with Vital Stim

`Vital Surgery` works standalone with vanilla CMS and Surv12 kits (standard surgery times, stationary locks, and normal max-HP retention). If you also use [Vital Stim](https://github.com/TerribleTurtle/vital-stim) (`SURG`, `v2.0.0+` for SPT `5.0.x` / `v1.0.0+` for SPT `4.1.x`) for `2`-second emergency surgery (trading steeper max-HP loss and crash debuffs for speed), both install modes are supported:

- **With `Vital Stim` (client + server):** `Vital Surgery` unlocks blacked Head and Thorax repair for `SURG`, unifies `Prioritize Vitals Over Limbs` and `Vital Surgery Order` across CMS, Surv12, and `SURG`, and combines vitals and non-vital limbs in the hold-hotbar limb wheel (`Vital Stim`'s low-priority client hooks defer cleanly). `Vital Stim`'s client plugin keeps walking while injecting active for `SURG` on Head and Thorax (CMS, Surv12, leg-fracture splints, and AI bots stay stationary).
- **With `Vital Stim` (server-only, without `BepInEx/plugins/VitalStim/`):** `Vital Surgery` covers hold-hotbar limb selection, multi-use (`maxHpResource >= 2`) loop prevention, and SPT `4.1` limb targeting (with or without buffs) for `SURG`, while `SURG` injections stay stationary like a surgery kit.

## F12 settings

Press `F12` in game to open the BepInEx Configuration Manager:

| Setting | Default | What it does |
| :--- | :---: | :--- |
| `Allow Head Surgery` | `true` | Lets surgical kits and surgical stimulators repair a blacked-out Head. |
| `Allow Thorax Surgery` | `true` | Lets surgical kits and surgical stimulators repair a blacked-out Thorax. |
| `Apply Max HP Penalty` | `true` | Applies normal surgical max-HP loss adjusted by Surgery skill. Turn off to keep pre-surgery max HP (still restores at `1` current HP). |
| `Prioritize Vitals Over Limbs` | `true` | Repairs blacked Thorax/Head before Stomach, legs, and arms on quick-use or right-click Use across CMS, Surv12, and surgical stimulators. Turn off to repair blacked limbs first on all surgical items. |
| `Vital Surgery Order` | `ThoraxFirst` | Chooses whether a blacked Thorax (`ThoraxFirst`) or Head (`HeadFirst`) is repaired first when both are destroyed and enabled. |

Turning on Advanced settings in `F12` shows optional debug tools (`Verbose Diagnostic Logging` and in-raid bleed-black test buttons for your PMC and the nearest alive AI bot). They do nothing unless you click or enable them.

## Install

### SPT 5.0.x (BepInXDX / IL2CPP)

1. Download `VitalSurgery-2.1.0.zip` from [GitHub Releases (`v2.1.0`)](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v2.1.0).
2. Extract it into your SPT root folder so the files land in `<SPT_Root>/BepInEx/plugins/VitalSurgery/`:
   - `VitalSurgery.Spt50.dll`
   - `VitalSurgery.Core.dll`
   - `LICENSE`
3. Launch the game and press `F12` if you want to change any setting.

### SPT 4.1.x (BepInEx 5)

1. Download `VitalSurgery-1.1.0.zip` from [GitHub Releases (`v1.1.0`)](https://github.com/TerribleTurtle/vital-surgery/releases/tag/v1.1.0).
2. Extract it into your SPT root folder so the files land in `<SPT_Root>/BepInEx/plugins/VitalSurgery/`:
   - `VitalSurgery.Spt41.dll`
   - `VitalSurgery.Core.dll`
   - `LICENSE`
3. Launch the game and press `F12` if you want to change any setting.

To uninstall, delete `<SPT_Root>/BepInEx/plugins/VitalSurgery/`.

> [!NOTE]
> FIKA Co-op: Install `BepInEx/plugins/VitalSurgery/` on player clients (not needed on the SPT server host or Headless hosts).

## Building from source

1. Install the [.NET 10 SDK](https://dotnet.microsoft.com/download).
2. Set `SPT4_DIR` and `SPT5_DIR` (see `.env.example`) or add untracked `*.csproj.user` files with `<Spt4Dir>` / `<Spt5Dir>`.
   - If you only have one SPT version installed, build `src/VitalSurgery.Spt50/VitalSurgery.Spt50.csproj` or `src/VitalSurgery.Spt41/VitalSurgery.Spt41.csproj` directly, or package that track alone with `release.ps1 -Target Spt50|Spt41 -PackageOnly`.
   - To run the pure policy unit tests without any SPT installation (the same check CI runs), run `dotnet test tests/VitalSurgery.Core.Tests/VitalSurgery.Core.Tests.csproj -c Release`.
3. Full solution build, test, and packaging:

```powershell
dotnet build VitalSurgery.sln -c Release
dotnet test VitalSurgery.sln -c Release --no-build
pwsh -NoProfile -File release.ps1 -Target Spt50 -PackageOnly
pwsh -NoProfile -File release.ps1 -Target Spt41 -PackageOnly
```

## How this is built

AI writes the code; I handle the design, testing, and maintenance.

## License and bugs

- MIT License ([LICENSE](LICENSE))
- [Report a Bug](https://github.com/TerribleTurtle/vital-surgery/issues/new?template=bug_report.yml): include your SPT version, F12 settings, and `BepInEx/LogOutput.log`.
