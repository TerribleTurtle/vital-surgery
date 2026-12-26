using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using VitalSurgery.Core;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Hotbar quick-use hooks: hold-hotbar limb selector wheel and hotbar tap routing.
/// </summary>
internal static class QuickUsePatches
{
    public static void TryGetLimbsToHealPostfix(
        Item? item,
        IHealthController? healthController,
        ref List<EBodyPart>? result,
        ref bool __result)
    {
        if (item is not Meds meds || meds is Drugs || healthController is not ActiveHealthController ahc)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return;
        }

        bool isStimulator = meds is Stimulator;
        if (isStimulator)
        {
            HealthEffectsComponent? healthEffects = meds.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null || !HealthContext.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }
        }

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            bool canHealHead = HealthContext.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Head, options, out _);
            bool canHealThorax = HealthContext.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Chest, options, out _);
            int[]? treatableNonVitalOrdinals = isStimulator
                ? HealthContext.GetTreatableNonVitalLimbOrdinals(ahc, meds)
                : null;

            if (!canHealHead &&
                !canHealThorax &&
                (treatableNonVitalOrdinals == null || treatableNonVitalOrdinals.Length == 0))
            {
                return;
            }

            int[]? existingOrdinals = null;
            if (result != null && result.Count > 0)
            {
                existingOrdinals = new int[result.Count];
                for (int i = 0; i < result.Count; i++)
                {
                    existingOrdinals[i] = (int)result[i];
                }
            }

            int[] parts = VitalSurgeryPolicy.BuildLimbSelectorParts(
                existingOrdinals,
                canHealHead,
                canHealThorax,
                isStimulator,
                treatableNonVitalOrdinals,
                options);
            if (parts.Length == 0)
            {
                return;
            }

            bool changed = result == null || result.Count != parts.Length;
            if (!changed && result != null)
            {
                for (int i = 0; i < parts.Length; i++)
                {
                    if ((int)result[i] != parts[i])
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed && __result)
            {
                return;
            }

            if (changed)
            {
                result ??= new List<EBodyPart>(parts.Length);
                result.Clear();
                for (int i = 0; i < parts.Length; i++)
                {
                    result.Add((EBodyPart)parts[i]);
                }
            }

            __result = true;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"TryGetLimbsToHealPostfix failed: {ex}");
        }
    }

    public static bool SetQuickSlotItemPrefix(
        Player? __instance,
        EBoundItem quickSlot,
        Callback<IHandsController>? callback)
    {
        if (__instance == null || __instance.HealthController is not ActiveHealthController ahc)
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return true;
        }

        bool applied = false;

        try
        {
            InventoryController? invController = __instance.InventoryController;
            Item? boundItem = invController?.Inventory?.FastAccess?.GetBoundItem(quickSlot);
            if (invController == null || boundItem is not Meds meds)
            {
                return true;
            }

            VitalSurgeryOptions options = config.ToOptions();
            if (!HealthContext.TryResolveSurgicalTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart targetPart))
            {
                return true;
            }

            if (!boundItem.CheckAction(null).Succeeded ||
                invController.IsChangingWeapon ||
                (__instance.IsInBufferZone && !__instance.CanManipulateWithHandsInBufferZone && !ahc.IsItemForHealing(boundItem)))
            {
                callback?.Invoke(default);
                return false;
            }

            if (!ahc.ApplyItem(meds, targetPart))
            {
                return true;
            }

            applied = true;
            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerboseThrottled(
                    $"QuickSlot:{targetPart}",
                    $"Player.SetQuickSlotItem routed surgical item to part {targetPart}.");
            }

            callback?.Invoke(default);
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"SetQuickSlotItemPrefix failed (applied={applied}): {ex}");
            return !applied;
        }
    }
}
