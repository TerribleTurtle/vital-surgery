# SPT 4.1.x & SPT 5.0 Technical Research Notes

Verified directly against SPT 4.1.x Mono (`EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll`) and SPT 5.0 IL2CPP (`BepInEx/interop/Assembly-CSharp.dll` + `spt-il2cpp-doctor inspect`), plus `SPT_Data/database/templates/items.json`.

## 1. Verified Non-Generic Hook Targets

Both plugins avoid patching generic `BaseHealthController<T>` or `BaseHealthController<T>+BodyPartHealHelper` methods. On Mono (SPT 4.1.x), detouring a closed generic `BodyPartHealHelper` method corrupts Mono's shared-generic (`gshared`) ABI when `OfflineHealthController` runs out-of-raid stash checks on an injured PMC (causing an instant native crash with no managed log); on IL2CPP (SPT 5.0), `BodyPartHealHelper` shares one native body across all reference-type controllers (`SPTIL009`).

Every hook target below is a concrete non-generic `[Patchable]` method with `0` `spt-il2cpp-doctor` warnings:

| Hook Target | SPT 4.1.x (Mono) | SPT 5.0 (IL2CPP) | Patch Kind |
| :--- | :--- | :--- | :--- |
| `ActiveHealthController.RestoreBodyPart` | `(EBodyPart, float)` | `[Patchable]`, `rva=0xFFFE60` | Prefix (`Priority.Low`) |
| `ActiveHealthController.DoMedEffect` | `(Item, EBodyPart, float?)` | `[Patchable]`, `rva=0x1002CD0` | Postfix (only when `__result == null`) |
| `PlayerHealthController.ApplyItem` | `(Item, OneAndList<EBodyPart>, float?)` | `[Patchable]`, `rva=0x103E6E0` | Prefix |
| `ItemContextInteractionsSwitcher.IsInteractive` | `(EItemInfoButton)` | `[Patchable]`, `rva=0x15384E0` | Postfix (only when `Use` failed) |
| `ItemUiContext.UseItem` | `(Item)` | `[Patchable]`, `rva=0x159F0E0` | Prefix (prioritizes vitals when enabled) |
| `HealthBarButton.OnPointerEnter` | `(PointerEventData)` | `[Patchable]`, `rva=0x18D7990` | Postfix (highlights Head/Thorax on drag) |
| `HealingLimbSelector.TryGetLimbsToHealByItem` | `(Item, IHealthController, out List<EBodyPart>)` | `[Patchable]`, `rva=0x14498F0` | Postfix (adds eligible Head/Thorax) |
| `Player.SetQuickSlotItem` | `(EBoundItem, Callback<IHandsController>)` | `[Patchable]`, `rva=0x25DF7D0` | Prefix (hotbar tap support + priority) |
| `MedKitComponent.get_BodyPartPriority` | `() -> EBodyPart[]` | `[Patchable]`, `rva=0x1071330` | Postfix (`Priority.High`, surgical kits only) |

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

## 3. UI Interaction Paths

- **Out-of-raid stash (`OfflineHealthController`):** Every in-raid hook checks `is ActiveHealthController` (or `TryCast<ActiveHealthController>() != null` in IL2CPP) before doing anything, so out-of-raid splints, medkits, and healing stay 100% on the vanilla path.
- **Right-click Use:** `ItemContextInteractionsSwitcher.IsInteractive` enables `Use` in raid; `ItemUiContext.UseItem` routes directly to an eligible vital part when `Prioritize Vitals Over Limbs` is enabled, or lets vanilla pick limbs first and falls back through `PlayerHealthController.ApplyItem` when only vitals are blacked.
- **Health-tab drag-and-drop (`HealthBarButton`):** `OnPointerEnter` triggers the green highlight on Head/Thorax; `OnDrop` calls `ApplyItem`, which equips the kit via `PlayerHealthController.ApplyItem`.
- **Hold-hotbar limb selector (`HealingLimbSelector`):** `TryGetLimbsToHealByItem` appends eligible destroyed Head/Thorax to the wheel; selecting one calls `ApplyItem`.
- **Hotbar tap (`Player.SetQuickSlotItem`):** Routes hotbar taps on surgical kits to eligible destroyed Head/Thorax while honoring `Prioritize Vitals Over Limbs`.
- **Surgery execution (`ActiveHealthController.DoMedEffect` & `RestoreBodyPart`):** When vanilla `DoMedEffect` returns `null` for a blacked Head/Thorax, the postfix starts `MedEffect` using vanilla's start-delay and `SurgerySpeed` formula; `MedEffect.Residue()` then calls `RestoreBodyPart`.

## 4. Edge Cases & Mod Compatibility

- **Symmetric AI-bot gating:** `IsAiController` is checked across `TryResolveVitalSurgeryTarget` and `RestoreBodyPart`, keeping AI bots (`ScavRegeneration` and `BotMedecine.SurgicalKit`) strictly on the vanilla path.
- **Post-commit error isolation:** If a downstream `BodyPartRestoredEvent` subscriber or network sync call throws after `IsDestroyed` and `Health` have already been updated, `RestoreBodyPartPatch` logs the error and preserves `__result = true` (`return false`) so `MedEffect.Residue()` still completes kit accounting cleanly.
- **Third-party mods:** Item/stat mods, UI/HUD mods, and mods calling `ApplyItem` / `DoMedEffect` / `RestoreBodyPart` work seamlessly; third-party auto-heal mods that call `IHealthController.CanApplyItem(kit, Head)` directly will receive vanilla `false` (the deliberate trade-off for zero generic patches).
