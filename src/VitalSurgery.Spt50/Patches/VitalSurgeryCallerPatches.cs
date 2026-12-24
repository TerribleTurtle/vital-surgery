using System;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.NetworkPackets;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using HarmonyLib;
using Il2CppInterop.Runtime;
using UnityEngine;
using UnityEngine.EventSystems;
using VitalSurgery.Core;

namespace VitalSurgery.Spt50.Patches;

/// <summary>
/// Enables right-click "Use" in raid inventory when a surgical kit can restore an enabled vital part.
/// Never touches OfflineHealthController (out-of-raid stash healing).
/// </summary>
[HarmonyPatch(
    typeof(ItemContextInteractionsSwitcher),
    nameof(ItemContextInteractionsSwitcher.IsInteractive),
    new[] { typeof(EItemInfoButton) })]
internal static class ItemContextInteractionsSwitcherIsInteractivePatch
{
    [HarmonyPostfix]
    public static void Postfix(
        ItemContextInteractionsSwitcher? __instance,
        EItemInfoButton button,
        ref IResult? __result)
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
        if (config == null)
        {
            return;
        }

        try
        {
            ActiveHealthController? ahc = __instance._healthController?.TryCast<ActiveHealthController>();
            if (ahc == null)
            {
                return;
            }

            if (HealthContext.TryResolveVitalSurgeryTarget(ahc, __instance._item, EBodyPart.Common, config.ToOptions(), out EBodyPart target))
            {
                __result = SuccessfulResult.New.Cast<IResult>();
                SelfTestHelper.LogVerboseThrottled(
                    $"IsInteractive:{target}",
                    $"IsInteractive enabled Use for vital surgery target {target}.");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"ItemContextInteractionsSwitcherIsInteractivePatch failed: {ex}");
        }
    }
}

/// <summary>
/// Prioritizes enabled destroyed vital parts on right-click "Use" in raid when PrioritizeVitalsOverLimbs is enabled.
/// </summary>
[HarmonyPatch(typeof(ItemUiContext), nameof(ItemUiContext.UseItem), new[] { typeof(Item) })]
internal static class ItemUiContextUseItemPatch
{
    [HarmonyPrefix]
    public static bool Prefix(ItemUiContext? __instance, Item? item)
    {
        if (__instance == null || item == null)
        {
            return true;
        }

        Meds? meds = item.TryCast<Meds>();
        if (meds == null)
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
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
            ActiveHealthController? ahc = __instance._healthController?.TryCast<ActiveHealthController>();
            if (ahc == null)
            {
                return true;
            }

            if (!HealthContext.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart vitalPart))
            {
                return true;
            }

            SelfTestHelper.LogVerboseThrottled(
                $"UseItem:{vitalPart}",
                $"ItemUiContext.UseItem prioritized vital surgery target {vitalPart}.");
            ahc.ApplyItem(meds, vitalPart, new Il2CppSystem.Nullable<float>());
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"ItemUiContextUseItemPatch failed: {ex}");
            return true;
        }
    }
}

/// <summary>
/// Highlights Head/Thorax on the Health tab when dragging a surgical kit over them.
/// </summary>
[HarmonyPatch(typeof(HealthBarButton), nameof(HealthBarButton.OnPointerEnter), new[] { typeof(PointerEventData) })]
internal static class HealthBarButtonOnPointerEnterPatch
{
    [HarmonyPostfix]
    public static void Postfix(HealthBarButton? __instance, PointerEventData? eventData)
    {
        if (__instance == null || eventData?.pointerDrag == null)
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
            ActiveHealthController? ahc = __instance._healthController?.TryCast<ActiveHealthController>();
            if (ahc == null)
            {
                return;
            }

            ItemView? itemView = eventData.pointerDrag.GetComponent<ItemView>();
            if (itemView == null)
            {
                return;
            }

            if (HealthContext.TryResolveVitalSurgeryTarget(ahc, itemView.Item, __instance._bodyPart, config.ToOptions(), out _))
            {
                __instance._animator?.SetTrigger(HealthBarButton._highlighted);
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"HealthBarButtonOnPointerEnterPatch failed: {ex}");
        }
    }
}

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
        if (meds == null || meds.TryCast<Drugs>() != null || meds.TryCast<Stimulator>() != null)
        {
            return;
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
            bool addedAny = false;

            foreach (EBodyPart vitalPart in new[] { EBodyPart.Head, EBodyPart.Chest })
            {
                if (!HealthContext.TryResolveVitalSurgeryTarget(ahc, meds, vitalPart, options, out _))
                {
                    continue;
                }

                result ??= new Il2CppSystem.Collections.Generic.List<EBodyPart>();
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
            if (!HealthContext.TryResolveVitalSurgeryTarget(ahc, meds, EBodyPart.Common, options, out EBodyPart vitalPart))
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
                callback?.Invoke(new Result<IHandsController>());
                return false;
            }

            SelfTestHelper.LogVerboseThrottled(
                $"QuickSlot:{vitalPart}",
                $"Player.SetQuickSlotItem routed surgical kit to vital part {vitalPart}.");
            ahc.ApplyItem(meds, vitalPart, new Il2CppSystem.Nullable<float>());
            callback?.Invoke(new Result<IHandsController>());
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"PlayerSetQuickSlotItemPatch failed: {ex}");
            return true;
        }
    }
}

/// <summary>
/// Accepts enabled destroyed Head/Thorax in PlayerHealthController.ApplyItem and equips the surgical kit.
/// </summary>
[HarmonyPatch(
    typeof(PlayerHealthController),
    nameof(PlayerHealthController.ApplyItem),
    new[] { typeof(Item), typeof(OneAndList<EBodyPart>), typeof(Il2CppSystem.Nullable<float>) })]
internal static class PlayerHealthControllerApplyItemPatch
{
    [HarmonyPrefix]
    public static bool Prefix(
        PlayerHealthController? __instance,
        Item? item,
        OneAndList<EBodyPart> bodyParts,
        Il2CppSystem.Nullable<float> amount,
        ref bool __result)
    {
        if (__instance == null || item == null || bodyParts.Length == 0)
        {
            return true;
        }

        Meds? meds = item.TryCast<Meds>();
        if (meds == null)
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return true;
        }

        try
        {
            VitalSurgeryOptions options = config.ToOptions();
            bool needsVitalOverride = false;
            OneAndList<EBodyPart> resolvedParts = new();

            for (int i = 0; i < bodyParts.Length; i++)
            {
                EBodyPart part = bodyParts[i];
                if (__instance.CanApplyItem(item, part))
                {
                    if (part == EBodyPart.Common &&
                        options.PrioritizeVitalsOverLimbs &&
                        HealthContext.TryResolveVitalSurgeryTarget(__instance, meds, EBodyPart.Common, options, out EBodyPart prioritizedVital))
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

                if (HealthContext.TryResolveVitalSurgeryTarget(__instance, meds, part, options, out EBodyPart vitalPart))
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

            Player? player = __instance.Player;
            if (player == null)
            {
                return true;
            }

            int animVariant = item.GetRandomAnimationVariant();
            Callback<IMedsController>? noopCallback =
                DelegateSupport.ConvertDelegate<Callback<IMedsController>>(
                    new Action<Result<IMedsController>>(_ => { }));
            if (noopCallback == null)
            {
                return true;
            }

            player.SetInHands(meds, resolvedParts, animVariant, noopCallback);
            __result = true;
            SelfTestHelper.LogVerboseThrottled(
                $"ApplyItem:{resolvedParts[0]}",
                $"PlayerHealthController.ApplyItem accepted vital surgery target {resolvedParts[0]}.");
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"PlayerHealthControllerApplyItemPatch failed: {ex}");
            return true;
        }
    }
}

/// <summary>
/// Starts the surgical MedEffect on enabled destroyed Head/Thorax when vanilla DoMedEffect returns null.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealthController),
    nameof(ActiveHealthController.DoMedEffect),
    new[] { typeof(Item), typeof(EBodyPart), typeof(Il2CppSystem.Nullable<float>) })]
internal static class ActiveHealthControllerDoMedEffectPatch
{
    [HarmonyPostfix]
    public static void Postfix(
        ActiveHealthController? __instance,
        Item? item,
        EBodyPart bodyPart,
        Il2CppSystem.Nullable<float> amount,
        ref IHealthEffect? __result)
    {
        if (__result != null || __instance == null || item == null)
        {
            return;
        }

        Meds? meds = item.TryCast<Meds>();
        if (meds == null)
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
            if (!HealthContext.TryResolveVitalSurgeryTarget(__instance, meds, bodyPart, config.ToOptions(), out EBodyPart targetPart))
            {
                return;
            }

            __result = HealthContext.StartVitalMedEffect(__instance, meds, targetPart);
            SelfTestHelper.LogVerbose(
                $"DoMedEffect started vital surgery MedEffect on {targetPart} (success={__result != null}).");
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"ActiveHealthControllerDoMedEffectPatch failed: {ex}");
        }
    }
}
