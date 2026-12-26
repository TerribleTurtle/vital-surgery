# SPT 4.1.x & SPT 5.0 Technical Research Notes

Verified directly against SPT 4.1.x Mono (`EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll`) and SPT 5.0 IL2CPP (`BepInEx/interop/Assembly-CSharp.dll` + `spt-il2cpp-doctor inspect`), plus `SPT_Data/database/templates/items.json`.

## 1. Verified Non-Generic Hook Targets

Both plugins avoid patching generic `BaseHealthController<T>` or `BaseHealthController<T>+BodyPartHealHelper` methods. On Mono (SPT 4.1.x), detouring a closed generic `BodyPartHealHelper` method corrupts Mono's shared-generic (`gshared`) ABI when `OfflineHealthController` runs out-of-raid stash checks on an injured PMC (causing an instant native crash with no managed log); on IL2CPP (SPT 5.0), `BodyPartHealHelper` shares one native body across all reference-type controllers (`SPTIL009`).

Every hook target below is a concrete non-generic `[Patchable]` method with `10/10` patches resolved and `0` `spt-il2cpp-doctor` warnings (`0` `SPTIL009`):

| Hook Target | SPT 4.1.x (Mono) | SPT 5.0 (IL2CPP) | Patch Kind |
| :--- | :--- | :--- | :--- |
| `ActiveHealthController.RestoreBodyPart` | `(EBodyPart, float)` | `[Patchable]`, `rva=0xFFFE60` | Prefix (`Priority.Low`) |
| `ActiveHealthController.DoMedEffect` | `(Item, EBodyPart, float?)` | `[Patchable]`, `rva=0x1002CD0` | Prefix (routes enabled destroyed vitals and surgical-stim non-vital limbs before vanilla `Stimulator`/`StimulatorBuffs` redirect) |
| `PlayerHealthController.ApplyItem` | `(Item, OneAndList<EBodyPart>, float?)` | `[Patchable]`, `rva=0x103E6E0` | Prefix (uses unified `TryResolveSurgicalTarget` and per-limb `CanApplyToBodyPart` checks) |
| `Player.MedsController.MedsInHandsOperation.HaveToContinue` | `() -> bool` | `[Patchable]`, `rva=0x7D3E50` | Postfix (stops multi-use surgical stim chain-injection loop) |
| `ItemContextInteractionsSwitcher.IsInteractive` | `(EItemInfoButton)` | `[Patchable]`, `rva=0x15384E0` | Postfix (only when `Use` failed) |
| `ItemUiContext.UseItem` | `(Item)` | `[Patchable]`, `rva=0x159F0E0` | Prefix (routes surgical items via unified `TryResolveSurgicalTarget`) |
| `HealthBarButton.OnPointerEnter` | `(PointerEventData)` | `[Patchable]`, `rva=0x18D7990` | Postfix (highlights Head/Thorax on drag) |
| `HealingLimbSelector.TryGetLimbsToHealByItem` | `(Item, IHealthController, out List<EBodyPart>)` | `[Patchable]`, `rva=0x14498F0` | Postfix (adds Thorax/Head in `VitalOrder` plus treatable non-vital limbs for surgical stims) |
| `Player.SetQuickSlotItem` | `(EBoundItem, Callback<IHandsController>)` | `[Patchable]`, `rva=0x25DF7D0` | Prefix (hotbar tap support, priority, tear-gas check in 5.0, post-apply double-trigger guard) |
| `MedKitComponent.get_BodyPartPriority` | `() -> EBodyPart[]` | `[Patchable]`, `rva=0x1071330` | Postfix (`Priority.High`, surgical kits with non-empty priority only) |

## 2. Restoration Math & Clamping

- Vanilla `ActiveHealthController.RestoreBodyPart(EBodyPart bodyPart, float healthPenalty)` hardcodes `if (bodyPart == EBodyPart.Head || bodyPart == EBodyPart.Chest) return false;`.
- `healthPenalty` is a **retention ratio** in `(0, 1]`:
  - CMS (`5d02778e86f774203e7dedbe`): `healthPenaltyMin = 25`, `healthPenaltyMax = 45` (`0.25..0.45`, `MaxHpResource = 3`, `hpResourceRate = 0`).
  - Surv12 (`5d02797c86f774203f38e30a`): `healthPenaltyMin = 60`, `healthPenaltyMax = 72` (`0.60..0.72`, `MaxHpResource = 9`, `hpResourceRate = 0`, also treats `Fracture`).
- Surgery skill reduction pulls retention toward `1.0f`:
  `effectiveRetention = retention + (1f - retention) * (float)skills.SurgeryReducePenalty`
- Restored state:
  `new HealthValue(1f, Mathf.Max(1f, Mathf.Ceil(oldMax * effectiveRetention)))`
- IEEE-754 `float` note: `85f * 0.60f = 51.000004f`, so `Mathf.Ceil` yields `52f`; `VitalSurgeryPolicy.ComputeRestoredMaxHealth` mirrors this `float` math directly.
- Use-time math: `VitalSurgeryPolicy.ComputeSurgicalUseTime` shares vanilla's `< 10` missing-HP `+20%` speed boost and destroyed-part `1 + SurgerySpeed` divisor across both tracks while guarding zero, negative, and non-finite inputs.

## 3. UI Interaction Paths

- **Out-of-raid stash (`OfflineHealthController`):** Every in-raid hook checks `is ActiveHealthController` (or `TryCast<ActiveHealthController>() != null` in IL2CPP) before doing anything, so out-of-raid splints, medkits, and healing stay 100% on the vanilla path.
- **Right-click Use:** `ItemContextInteractionsSwitcher.IsInteractive` enables `Use` in raid; `ItemUiContext.UseItem` uses unified `TryResolveSurgicalTarget` so `Prioritize Vitals Over Limbs` and `Vital Surgery Order` (`ThoraxFirst` default, or `HeadFirst`) apply identically to CMS/Surv12 and surgical stimulators while leaving CMS/Surv12 non-vital limbs on vanilla.
- **Health-tab drag-and-drop (`HealthBarButton`):** `OnPointerEnter` triggers the green highlight on Head/Thorax; `OnDrop` calls `ApplyItem`, which equips the kit via `PlayerHealthController.ApplyItem`.
- **Hold-hotbar limb selector (`HealingLimbSelector`):** `TryGetLimbsToHealByItem` builds the deduplicated wheel order via `VitalSurgeryPolicy.BuildLimbSelectorOrder`, combining eligible destroyed Thorax/Head (in `Vital Surgery Order`) for surgical kits and surgical stimulators plus treatable non-vital limbs for surgical stimulators (since vanilla `TryGetLimbsToHealByItem` skips `!(meds is Stimulator)`), while leaving normal stims (`Propital`, `SJ6`, `SJ12`) untouched.
- **Hotbar tap (`Player.SetQuickSlotItem`):** Routes hotbar taps on surgical kits and surgical stimulators via unified `TryResolveSurgicalTarget` (honoring `Prioritize Vitals Over Limbs` and `Vital Surgery Order` identically across kits and surgical stims, bypassing vanilla's `Common -> Head` redirect for surgical stimulators on non-vital limbs while leaving CMS/Surv12 non-vital limbs on vanilla). In SPT 5.0, pure blocked/busy paths (`CheckAction`, `IsChangingWeapon`, buffer zone) return `true` so native `ApplyQuickUseItem` invokes `callback(null)` directly without managed `Result<IHandsController>` marshaling; side-effecting `TryTriggerTearGasCoughIfNeeded` returns `false` when triggered so vanilla never runs a second check on the same frame; and `bool applied` guards `ahc.ApplyItem(...)` against post-apply double triggers.
- **Surgery execution (`ActiveHealthController.DoMedEffect`, `RestoreBodyPart`, & `MedsInHandsOperation.HaveToContinue`):** `DoMedEffect` runs as a Prefix via `TryResolveSurgicalTarget` so enabled destroyed Head/Thorax targets—and explicit or resolved non-vital limb targets on surgical stimulators (`VanillaRedirectsCommonToHead`)—are intercepted before vanilla `TryGetBodyPartToApply` overwrites the target to `Head`; `StartVitalMedEffect` mirrors vanilla's `DrugsStartDelay` / `MedKitStartDelay` / `MedicalStartDelay` / `StimulatorStartDelay` (reading the static `_settings` property on both tracks) and delegates duration math to `VitalSurgeryPolicy.ComputeSurgicalUseTime`; `PlayerHealthControllerApplyItemPatch` (SPT 5.0) caches its stateless `Callback<IMedsController>` noop delegate with `WasCollected` / unload cleanup while `HealthBindings` (SPT 4.1) caches the closed `MedEffectInitTrampoline` reflection metadata; `MedEffect.Residue()` calls `RestoreBodyPart` and applies `StimulatorBuffs`; and `HaveToContinue` Postfix returns `false` for surgical stimulators (and non-HP-healing surgical items whose queued vital part is already restored with no remaining vanilla effect to treat) so multi-use (`MaxHpResource >= 2`) stims cannot chain-inject until depleted.

## 4. Edge Cases & Mod Compatibility

- **Calling vs. patching `BaseHealthController<T>.CanApplyToBodyPart`:** Calling public `CanApplyToBodyPart(healthEffects, medKit, bodyPart[, multiplier])` across the five non-vital parts (`Stomach`, `LeftArm`, `RightArm`, `LeftLeg`, `RightLeg`) — plus `GetItemResourceUsageMultiplier(item)` in SPT 5.0 — does not detour any generic method (`0` `SPTIL009`), avoids false positives from non-destroyed Head/Thorax effects, and evaluates `BodyPartHealHelper.CanApply` without the `Stimulator`/`Drugs`/`StimulatorBuffs` unconditional `true` shortcut in `TryGetBodyPartToApply`.
- **Surgical stimulator profiles (`Vital Stim` compatibility):** Supports `Stimulator` parent items with `DestroyedPart`, optional `StimulatorBuffs` (both populated and empty), empty `BodyPartPriority` (defaults to `VitalOrder`: `Thorax` then `Head`, or `Head` then `Thorax`), non-vital limb restoration bypassing vanilla's `TryGetBodyPartToApply -> Head` overwrite, single-use `MaxHpResource = 0` (no `MedKitComponent`) or `1`, and multi-use `MaxHpResource >= 2`.
- **`Vital Stim` client + server and server-only coexistence:** All three hooks shared with `VitalStim.Client` (`HealingLimbSelector.TryGetLimbsToHealByItem`, `MedsInHandsOperation.HaveToContinue`, and SPT 4.1 `ActiveHealthController.DoMedEffect`) run at `Priority.Normal` in `VitalSurgery` and `Priority.Low` in `VitalStim.Client` (which yields on `__result` / `!__runOriginal`). Because `StartVitalMedEffect` invokes `AddEffect<ActiveHealthController.MedEffect>`, `Player.OnHealthEffectAdded` still fires so `VitalStim.Client`'s walking-while-injecting hook applies to Head and Thorax as well as non-vital limbs. When `Vital Stim` runs server-only without `VitalStim.Client`, `VitalSurgery` covers hold-hotbar limb selection, multi-use loop prevention, and SPT 4.1 buff-enabled limb targeting (leaving only walking-while-injecting exclusive to `VitalStim.Client`).
- **Symmetric AI-bot gating:** `IsAiController` is checked across `TryResolveVitalSurgeryTarget`, `RestoreBodyPart`, and `MedsInHandsOperation.HaveToContinue`, keeping AI bots (`ScavRegeneration` and `BotMedecine.SurgicalKit`) strictly on the vanilla path.
- **Post-commit error isolation:** If a downstream `BodyPartRestoredEvent` subscriber or network sync call throws after `IsDestroyed` and `Health` have already been updated, `RestoreBodyPartPatch` logs the error and preserves `__result = true` (`return false`) so `MedEffect.Residue()` still completes kit accounting cleanly.
- **Third-party mods:** Item/stat mods, UI/HUD mods, and mods calling `ApplyItem` / `DoMedEffect` / `RestoreBodyPart` work seamlessly; third-party auto-heal mods that call `IHealthController.CanApplyItem(kit, Head)` directly will receive vanilla `false` (the deliberate trade-off for zero generic patches).

## 5. Module Layout & Packaging Parity

- **Shared code without extra DLLs:** Pure domain policy lives in `VitalSurgery.Core` (`netstandard2.1`), while F12 BepInEx configuration (`VitalSurgeryConfig` and `ConfigurationManagerAttributes`) lives in `src/VitalSurgery.Shared/` and is MSBuild-linked into both plugin assemblies.
- **Subsystem split per track:** Both `VitalSurgery.Spt41` and `VitalSurgery.Spt50` organize runtime code into `DiagnosticLog`, `SelfTestHelper`, `HealthContext` (plus `HealthBindings` for SPT 4.1 reflection handles), and five focused patch files (`RestoreBodyPartPatch`, `MedKitPriorityPatch`, `InventoryUiPatches`, `QuickUsePatches`, `SurgeryExecutionPatches`).
- **Single-track packaging & CI:** `release.ps1` validates version parity against `VitalSurgery.Spt41.csproj` (`Spt41`) or `Directory.Build.props` (`Spt50`), builds and tests only the selected track plus `VitalSurgery.Core.Tests` with `-p:Version` / `-p:AssemblyVersion` / `-p:FileVersion` stamped onto both the plugin DLL and `VitalSurgery.Core.dll`, and verifies PE metadata and deterministic POSIX zip layout. `.github/workflows/ci.yml` runs `VitalSurgery.Core.Tests` on `.NET 10` (`ubuntu-24.04`) with `contents: read` permissions and SHA-pinned actions without requiring local SPT game DLLs.
