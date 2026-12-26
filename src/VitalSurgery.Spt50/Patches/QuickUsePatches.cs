using System;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using HarmonyLib;
using JsonType;
using VitalSurgery.Core;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt50.Patches;

/// <summary>
/// Adds enabled destroyed Head/Thorax to the hold-hotbar limb selector wheel for surgical kits.
/// </summary>
[HarmonyPatch(
    typeof(HealingLimbSelector),
    nameof(HealingLimbSelector.TryGetLimbsToHealByItem),
    new[] { typeof(Item), typeof(IHealthController), typeof(Il2CppSystem.Collections.Generic.List<EBodyPart>) },
    new[] { ArgumentType.Normal, ArgumentType.Normal, ArgumentType.Out })]
internal static class HealingLimbSelectorTryGetLimbsPatch
{
    [HarmonyPostfix]
    public static void Postfix(
        Item? item,
        IHealthController? healthController,
        ref Il2CppSystem.Collections.Generic.List<EBodyPart>? result,
        ref bool __result)
    {
        if (item == null || healthController == null)
        {
            return;
        }

        Meds? meds = item.TryCast<Meds>();
        if (meds == null || meds.TryCast<Drugs>() != null)
        {
            return;
        }

        bool isStimulator = meds.TryCast<Stimulator>() != null;
        if (isStimulator)
        {
            HealthEffectsComponent? healthEffects = meds.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null ||
                !HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) ||
                spec == null)
            {
                return;
            }
        }

        ActiveHealthController? ahc = healthController.TryCast<ActiveHealthController>();
        if (ahc == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return;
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
                int existingCount = result.Count;
                existingOrdinals = new int[existingCount];
                for (int i = 0; i < existingCount; i++)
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
                result ??= new Il2CppSystem.Collections.Generic.List<EBodyPart>(parts.Length);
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
            VitalSurgeryPlugin.PluginLog?.LogError($"HealingLimbSelectorTryGetLimbsPatch failed: {ex}");
        }
    }
}

/// <summary>
/// Allows hotbar tap (e.g. pressing 4/5/6) to trigger a surgical kit on enabled destroyed Head/Thorax.
/// </summary>
[HarmonyPatch(
    typeof(Player),
    nameof(Player.SetQuickSlotItem),
    new[] { typeof(EBoundItem), typeof(Callback<IHandsController>) })]
internal static class PlayerSetQuickSlotItemPatch
{
    [HarmonyPrefix]
    public static bool Prefix(
        Player? __instance,
        EBoundItem quickSlot,
        Callback<IHandsController>? callback)
    {
        if (__instance == null)
        {
            return true;
        }

        ActiveHealthController? ahc = __instance.HealthController?.TryCast<ActiveHealthController>();
        if (ahc == null)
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
            Meds? meds = boundItem?.TryCast<Meds>();
            if (invController == null || meds == null || boundItem == null)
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
                return true;
            }

            if (ahc.TryTriggerTearGasCoughIfNeeded(boundItem))
            {
                return false;
            }

            if (!ahc.ApplyItem(meds, targetPart, new Il2CppSystem.Nullable<float>()))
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

            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"PlayerSetQuickSlotItemPatch failed (applied={applied}): {ex}");
            return !applied;
        }
    }
}
