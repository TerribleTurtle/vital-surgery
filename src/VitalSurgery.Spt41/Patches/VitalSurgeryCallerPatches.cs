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

        try
        {
            if (reflection.UiContextHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return true;
            }

            if (!reflection.TryResolveSurgicalTarget(ahc, meds, EBodyPart.Common, config.ToOptions(), out EBodyPart targetPart))
            {
                return true;
            }

            SelfTestHelper.LogVerboseThrottled(
                $"UseItem:{targetPart}",
                $"ItemUiContext.UseItem routed surgical item to target {targetPart}.");
            ahc.ApplyItem(meds, targetPart);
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
        if (item is not Meds meds || meds is Drugs || healthController is not ActiveHealthController ahc)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        bool isStimulator = meds is Stimulator;
        if (isStimulator)
        {
            HealthEffectsComponent? healthEffects = meds.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null || !reflection.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }
        }

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            bool addedAny = false;
            List<EBodyPart>? targetList = result;

            EBodyPart[] orderedVitals = options.VitalOrder == VitalSurgeryOrder.HeadFirst
                ? new[] { EBodyPart.Head, EBodyPart.Chest }
                : new[] { EBodyPart.Chest, EBodyPart.Head };

            void AppendVitals(bool prepend)
            {
                int insertAt = 0;
                for (int i = 0; i < orderedVitals.Length; i++)
                {
                    EBodyPart vitalPart = orderedVitals[i];
                    if (!reflection.TryResolveVitalSurgeryTarget(ahc, meds, vitalPart, options, out _))
                    {
                        continue;
                    }

                    targetList ??= new List<EBodyPart>();
                    if (!targetList.Contains(vitalPart))
                    {
                        if (prepend)
                        {
                            targetList.Insert(insertAt++, vitalPart);
                        }
                        else
                        {
                            targetList.Add(vitalPart);
                        }

                        addedAny = true;
                    }
                }
            }

            void AppendStimLimbs()
            {
                EBodyPart[] limbs = reflection.GetTreatableNonVitalLimbs(ahc, meds);
                for (int i = 0; i < limbs.Length; i++)
                {
                    EBodyPart limbPart = limbs[i];
                    targetList ??= new List<EBodyPart>();
                    if (!targetList.Contains(limbPart))
                    {
                        targetList.Add(limbPart);
                        addedAny = true;
                    }
                }
            }

            if (isStimulator && !options.PrioritizeVitalsOverLimbs)
            {
                AppendStimLimbs();
                AppendVitals(prepend: false);
            }
            else
            {
                AppendVitals(prepend: options.PrioritizeVitalsOverLimbs);
                if (isStimulator)
                {
                    AppendStimLimbs();
                }
            }

            result = targetList;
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
            if (!reflection.TryResolveSurgicalTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart targetPart))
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
            SelfTestHelper.LogVerboseThrottled(
                $"QuickSlot:{targetPart}",
                $"Player.SetQuickSlotItem routed surgical item to part {targetPart}.");
            callback?.Invoke(default);
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"SetQuickSlotItemPrefix failed (applied={applied}): {ex}");
            return !applied;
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
                if (part == EBodyPart.Common)
                {
                    if (reflection.TryResolveSurgicalTarget(__instance, meds, EBodyPart.Common, options, out EBodyPart surgicalTarget))
                    {
                        resolvedParts.Add(surgicalTarget);
                        needsVitalOverride = true;
                        continue;
                    }

                    if (__instance.CanApplyItem(item, part))
                    {
                        resolvedParts.Add(part);
                        continue;
                    }

                    return true;
                }

                if (__instance.CanApplyItem(item, part))
                {
                    resolvedParts.Add(part);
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

    public static bool DoMedEffectPrefix(
        ActiveHealthController? __instance,
        Item? item,
        EBodyPart bodyPart,
        float? amount,
        ref IHealthEffect? __result)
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

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            if (!reflection.TryResolveSurgicalTarget(__instance, meds, bodyPart, options, out EBodyPart targetPart))
            {
                return true;
            }

            IHealthEffect? started = reflection.StartVitalMedEffect(__instance, meds, targetPart);
            if (started == null)
            {
                return true;
            }

            __result = started;
            SelfTestHelper.LogVerbose(
                $"DoMedEffect started surgical MedEffect on {targetPart} (requested={bodyPart}).");
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"DoMedEffectPrefix failed: {ex}");
            return true;
        }
    }

    public static void MedsOperationHaveToContinuePostfix(
        object? __instance,
        ref bool __result)
    {
        if (!__result || __instance == null)
        {
            return;
        }

        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (reflection == null)
        {
            return;
        }

        try
        {
            object? controller = reflection.MedsOperationControllerField.GetValue(__instance);
            if (controller == null)
            {
                return;
            }

            if (reflection.HandsControllerItemProperty.GetValue(controller) is not Item item)
            {
                return;
            }

            ActiveHealthController? ahc = reflection.HandsControllerPlayerField.GetValue(controller) is Player player
                ? player.HealthController as ActiveHealthController
                : null;
            if (ahc != null && reflection.IsAiController(ahc))
            {
                return;
            }

            HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null || !reflection.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }

            bool isStimulator = item is Stimulator;
            MedKitComponent? medKit = item.GetItemComponent<MedKitComponent>();
            bool healsBodyPartHp = medKit != null && medKit.HpResourceRate > 0f;

            bool hasNextBodyPart = false;
            int nextPartOrdinal = -1;
            bool nextPartDestroyed = false;
            bool nextPartCanApplyVanilla = false;

            if (!isStimulator &&
                ahc != null &&
                reflection.MedsOperationBodyPartQueueField.GetValue(__instance) is Queue<EBodyPart> queue &&
                queue.Count > 0)
            {
                EBodyPart nextPart = queue.Peek();
                hasNextBodyPart = true;
                nextPartOrdinal = (int)nextPart;
                nextPartDestroyed = ((IHealthController)ahc).IsBodyPartDestroyed(nextPart);
                nextPartCanApplyVanilla = reflection.CanApplyVanillaToBodyPart(ahc, item, nextPart);
            }

            if (VitalSurgeryPolicy.ShouldStopSurgicalContinuation(
                    hasDestroyedPartSpec: true,
                    isStimulator: isStimulator,
                    healsBodyPartHp: healsBodyPartHp,
                    hasNextBodyPart: hasNextBodyPart,
                    nextBodyPartEnumValue: nextPartOrdinal,
                    nextBodyPartIsDestroyed: nextPartDestroyed,
                    nextBodyPartCanApplyVanilla: nextPartCanApplyVanilla))
            {
                __result = false;
                SelfTestHelper.LogVerboseThrottled(
                    $"HaveToContinue:Stop:{item.TemplateId}",
                    $"MedsInHandsOperation.HaveToContinue stopped repeat loop for surgical item {item.TemplateId}.");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"MedsOperationHaveToContinuePostfix failed: {ex}");
        }
    }
}
