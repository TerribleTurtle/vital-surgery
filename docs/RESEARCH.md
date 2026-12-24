# SPT 4.1.x & SPT 5.0 Technical Research Notes

Verified directly against SPT 4.1.x Mono (`EscapeFromTarkov_Data/Managed/Assembly-CSharp.dll`) and SPT 5.0 IL2CPP (`BepInEx/interop/Assembly-CSharp.dll` + `spt-il2cpp-doctor inspect`), plus `SPT_Data/database/templates/items.json`.

## 1. Verified Hook Targets

| Hook Target | SPT 4.1.x (Mono) | SPT 5.0 (IL2CPP) | Patch Kind |
| :--- | :--- | :--- | :--- |
| `ActiveHealthController.RestoreBodyPart` | `(EBodyPart, float)` | `(EBodyPart, float)` — `[Patchable]`, `rva=0xFFFE60`, `sharedCount=1`, `pdata=present` | Prefix (`Priority.Low`) |
| `BodyPartHealHelper.CanApply` | `(HealthEffectsComponent, MedKitComponent)` on nested obfuscated type | `(HealthEffectsComponent, MedKitComponent, float itemResourceUsageMultiplier)` on `BaseHealthController<T>+BodyPartHealHelper` — `[GenericSharedBody]` (`SPTIL009`), `rva=0x3E96410`, `sharedCount=1`, `pdata=present` | Postfix |
| `BodyPartHealHelper.UpdateCache` | `(HealthEffectsComponent, MedKitComponent)` on nested obfuscated type | `(HealthEffectsComponent, MedKitComponent, float itemResourceUsageMultiplier)` on `BaseHealthController<T>+BodyPartHealHelper` — `[GenericSharedBody]` (`SPTIL009`), `rva=0x3E96830`, `sharedCount=1`, `pdata=present` | Postfix |
| `ActiveHealthController..ctor` | `(Player, ProfileHealth, InventoryController, SkillManager)` | `(Player, HealthInfo, InventoryController, SkillManager)` | Postfix (registers `BodyPartHealHelper` -> owner controller in `ConditionalWeakTable`) |
| `MedKitComponent.get_BodyPartPriority` | `() -> EBodyPart[]` (public non-generic) | `() -> Il2CppStructArray<EBodyPart>` (public non-generic; verify RVA via `spt-il2cpp-doctor` during `VitalSurgery.Spt50`) | Postfix (`Priority.High`, prepends enabled vitals for surgical kits only) |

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
- Once `IsDestroyed` is cleared to `false` and `Health` is updated, normal medkit healing, regeneration, UI bars (`BodyPartView`), and `ApplyDamage` treat Head/Thorax as live body parts again.

## 3. UI Interaction Paths

- **Health-tab drag-and-drop (`HealthBarButton`):** `OnPointerEnter` calls `IHealthController.CanApplyItem(item, bodyPart)` -> `BodyPartHealHelper.CanApply`; `OnDrop` calls `IHealthController.ApplyItem(item, bodyPart)` -> `DoMedEffect` -> `TryGetBodyPartToApply` -> `BodyPartHealHelper.UpdateCache`.
- **Hold-hotbar limb selector (`HealingLimbSelector`):** `TryGetLimbsToHealByItem` iterates every `EBodyPart` (except `Common`) and checks `healthController.CanApplyItem(meds, part)` with no Head/Chest exclusion.
- **Right-click Use & hotbar tap (`ItemUiContext.UseItem`, `InventoryScreenQuickAccessPanel`, `Player.SetQuickSlotItem`):** Calls `BodyPartsPriority(item, continuousHealEnabled)` then `ApplyItem`.
  - Both 4.1.x and 5.0 templates define `BodyPartPriority = ['Stomach', 'RightLeg', 'LeftLeg', 'RightArm', 'LeftArm']` for CMS and Surv12.
  - With `Prioritize Vitals Over Limbs` enabled (default `true`), `MedKitPriorityPatch` (`Priority.High` Postfix on `MedKitComponent.get_BodyPartPriority()`) prepends missing enabled vitals (`Head`, then `Chest`) for surgical kits without mutating shared templates or overwriting custom orders that already list `Head`/`Chest`.
  - When disabled, quick-use leaves the vanilla/modded `BodyPartPriority` array untouched (repairing listed limbs before Head/Thorax unless targeted directly via drag-and-drop or the hold-wheel selector).

## 4. SPT 4.1 Obfuscation vs. SPT 5.0 IL2CPP Constraints

- **SPT 4.1.x (Mono):**
  - Live `Assembly-CSharp.dll` uses unicode-obfuscated identifiers for the generic base health controller, nested `BodyPartHealHelper`, fields, and private network-sync methods.
  - `HealthReflection` resolves all members structurally from `typeof(ActiveHealthController)` (unique field types, named public members, and read-only `PatchProcessor.ReadMethodBody` inspection of `RestoreBodyPart` to distinguish the private network-sync helpers from the private `Kill` helper).
  - Mono shares JIT code across reference-type generic instantiations (`ActiveHealthController`, Hideout/Offline, and Network controllers). Both `BodyPartHealHelper` postfixes guard `__instance.GetType() == reflection.ClosedHelperType` and look up the owning `ActiveHealthController` before accessing any reflected fields.
- **SPT 5.0 (IL2CPP / BepInXDX):**
  - `ActiveHealthController.RestoreBodyPart` is directly `[Patchable]` (`rva=0xFFFE60`).
  - `BaseHealthController<T>+BodyPartHealHelper.CanApply` and `UpdateCache` (as well as `BaseHealthController<T>.CanApplyItem`, `TryGetBodyPartToApply`, and `BodyPartsPriority`) are `[GenericSharedBody]` (`SPTIL009`), sharing a single native RVA across all reference-type `TEffectType` instantiations.
  - When implementing `VitalSurgery.Spt50`, patch **at most one** closed generic instantiation (`typeof(BaseHealthController<ActiveHealthController.Effect>.BodyPartHealHelper)`) with the same runtime owner/type guard—or hook non-generic callers—and verify runtime behavior in BepInXDX per the 5-item IL2CPP checklist.

## 5. Edge Cases & Mod Compatibility

- **Symmetric AI-bot gating:** Both `ActiveHealthController.ScavRegeneration.RegularUpdate` and bot surgical AI (`BotMedecine.SurgicalKit`) call into `CanApplyItem` and `RestoreBodyPart`. Gating `IsAiController` symmetrically across `CanApply`, `UpdateCache`, and `RestoreBodyPart` keeps bots on the vanilla path and prevents bots from burning surgical kit charges in a loop on bleed-blacked vitals.
- **Batch-surgery mods:** Running `RestoreBodyPartPatch.Prefix` at `Priority.Low` allows upstream prefixes to modify `healthPenalty` or veto surgery first; clearing `IsDestroyed = false` before raising `BodyPartRestoredEvent` prevents re-entrant loops; keeping `UpdateCachePostfix` idempotent (`!effectsToHeal.Contains(DestroyedPart)`) prevents duplicate effect entries.
- **Post-commit error isolation:** If a downstream `BodyPartRestoredEvent` subscriber or network sync call throws after `IsDestroyed` and `Health` have already been updated, `RestoreBodyPartPatch` logs the error and preserves `__result = true` (`return false`) so `MedEffect.Residue()` still completes kit accounting cleanly.
