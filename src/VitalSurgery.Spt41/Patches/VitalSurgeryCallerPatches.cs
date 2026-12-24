using System;
using System.Collections.Generic;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.NetworkPackets;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using UnityEngine;
using UnityEngine.EventSystems;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Non-generic Harmony Prefix/Postfix hooks covering every in-raid surgical kit interaction path
/// (right-click Use, Health-tab drag-and-drop, hold-hotbar limb selector, hotbar tap, ApplyItem,
/// and DoMedEffect) without ever patching generic BaseHealthController&lt;T&gt; or BodyPartHealHelper.
/// </summary>
internal static class VitalSurgeryCallerPatches
{
    public static void IsInteractivePostfix(
        ItemContextInteractionsSwitcher? __instance,
        EItemInfoButton button,
        ref IResult __result)
    {
        if (__instance == null ||
            button != EItemInfoButton.Use ||
            __result == null ||
            __result.Succeed ||
            !string.Equals(__result.Error, "Inventory/IncompatibleItem", StringComparison.Ordinal))
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        try
        {
            if (reflection.SwitcherHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return;
            }

            Item? item = reflection.SwitcherItemField.GetValue(__instance) as Item;
            if (reflection.TryResolveVitalSurgeryTarget(ahc, item, EBodyPart.Common, config.ToOptions(), out EBodyPart target))
            {
                __result = SuccessfulResult.New;
                SelfTestHelper.LogVerboseThrottled(
                    $"IsInteractive:{target}",
                    $"IsInteractive enabled Use for vital surgery target {target}.");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"IsInteractivePostfix failed: {ex}");
        }
    }

    public static bool UseItemPrefix(ItemUiContext? __instance, Item? item)
    {
        if (__instance == null || item is not Meds meds)
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return true;
        }

        VitalSurgeryOptions options = config.ToOptions();
        if (!options.PrioritizeVitalsOverLimbs)
        {
            return true;
        }

        try
        {
            if (reflection.UiContextHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return true;
            }

            if (!reflection.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart vitalPart))
            {
                return true;
            }

            SelfTestHelper.LogVerboseThrottled(
                $"UseItem:{vitalPart}",
                $"ItemUiContext.UseItem prioritized vital surgery target {vitalPart}.");
            ahc.ApplyItem(meds, vitalPart);
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"UseItemPrefix failed: {ex}");
            return true;
        }
    }

    public static void HealthBarOnPointerEnterPostfix(HealthBarButton? __instance, PointerEventData? eventData)
    {
        if (__instance == null || eventData?.pointerDrag == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        try
        {
            if (reflection.HealthBarHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return;
            }

            EBodyPart bodyPart = (EBodyPart)reflection.HealthBarBodyPartField.GetValue(__instance);
            ItemView? itemView = eventData.pointerDrag.GetComponent<ItemView>();
            if (itemView == null)
            {
                return;
            }

            if (reflection.TryResolveVitalSurgeryTarget(ahc, itemView.Item, bodyPart, config.ToOptions(), out _))
            {
                if (reflection.HealthBarAnimatorField.GetValue(__instance) is Animator animator)
                {
                    animator.SetTrigger(reflection.HealthBarHighlightedHash);
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"HealthBarOnPointerEnterPostfix failed: {ex}");
        }
    }

    public static void TryGetLimbsToHealPostfix(
        Item? item,
        IHealthController? healthController,
        ref List<EBodyPart>? result,
        ref bool __result)
    {
        if (item is not Meds meds || meds is Drugs || meds is Stimulator || healthController is not ActiveHealthController ahc)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            bool addedAny = false;

            foreach (EBodyPart vitalPart in new[] { EBodyPart.Head, EBodyPart.Chest })
            {
                if (!reflection.TryResolveVitalSurgeryTarget(ahc, meds, vitalPart, options, out _))
                {
                    continue;
                }

                result ??= new List<EBodyPart>();
                if (!result.Contains(vitalPart))
                {
                    result.Add(vitalPart);
                    addedAny = true;
                }
            }

            if (addedAny && result != null && result.Count > 0)
            {
                __result = true;
            }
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
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return true;
        }

        try
        {
            InventoryController? invController = __instance.InventoryController;
            Item? boundItem = invController?.Inventory?.FastAccess?.GetBoundItem(quickSlot);
            if (invController == null || boundItem is not Meds meds)
            {
                return true;
            }

            VitalSurgeryOptions options = config.ToOptions();
            if (!reflection.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart vitalPart))
            {
                return true;
            }

            if (!options.PrioritizeVitalsOverLimbs && ahc.CanApplyItem(meds, EBodyPart.Common))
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

            SelfTestHelper.LogVerboseThrottled(
                $"QuickSlot:{vitalPart}",
                $"Player.SetQuickSlotItem routed surgical kit to vital part {vitalPart}.");
            ahc.ApplyItem(meds, vitalPart);
            callback?.Invoke(default);
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"SetQuickSlotItemPrefix failed: {ex}");
            return true;
        }
    }

    public static bool PlayerApplyItemPrefix(
        PlayerHealthController? __instance,
        Item? item,
        OneAndList<EBodyPart> bodyParts,
        float? amount,
        ref bool __result)
    {
        if (__instance == null || item is not Meds meds || bodyParts.Length == 0)
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return true;
        }

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            bool needsVitalOverride = false;
            OneAndList<EBodyPart> resolvedParts = default;

            for (int i = 0; i < bodyParts.Length; i++)
            {
                EBodyPart part = bodyParts[i];
                if (__instance.CanApplyItem(item, part))
                {
                    if (part == EBodyPart.Common &&
                        options.PrioritizeVitalsOverLimbs &&
                        reflection.TryResolveVitalSurgeryTarget(__instance, meds, EBodyPart.Common, options, out EBodyPart prioritizedVital))
                    {
                        resolvedParts.Add(prioritizedVital);
                        needsVitalOverride = true;
                    }
                    else
                    {
                        resolvedParts.Add(part);
                    }

                    continue;
                }

                if (reflection.TryResolveVitalSurgeryTarget(__instance, meds, part, options, out EBodyPart vitalPart))
                {
                    resolvedParts.Add(vitalPart);
                    needsVitalOverride = true;
                    continue;
                }

                return true;
            }

            if (!needsVitalOverride)
            {
                return true;
            }

            if (reflection.PlayerField.GetValue(__instance) is not Player player)
            {
                return true;
            }

            int animVariant = item.GetRandomAnimationVariant();
            player.SetInHands(meds, resolvedParts, animVariant, delegate { });
            __result = true;
            SelfTestHelper.LogVerboseThrottled(
                $"ApplyItem:{resolvedParts[0]}",
                $"PlayerHealthController.ApplyItem accepted vital surgery target {resolvedParts[0]}.");
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"PlayerApplyItemPrefix failed: {ex}");
            return true;
        }
    }

    public static void DoMedEffectPostfix(
        ActiveHealthController? __instance,
        Item? item,
        EBodyPart bodyPart,
        float? amount,
        ref IHealthEffect? __result)
    {
        if (__result != null || __instance == null || item is not Meds meds)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        try
        {
            if (!reflection.TryResolveVitalSurgeryTarget(__instance, meds, bodyPart, config.ToOptions(), out EBodyPart targetPart))
            {
                return;
            }

            __result = reflection.StartVitalMedEffect(__instance, meds, targetPart);
            SelfTestHelper.LogVerbose(
                $"DoMedEffect started vital surgery MedEffect on {targetPart} (success={__result != null}).");
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"DoMedEffectPostfix failed: {ex}");
        }
    }
}
