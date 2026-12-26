using System;
using Comfort.Common;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using HarmonyLib;
using UnityEngine.EventSystems;
using VitalSurgery.Shared;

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
                if (DiagnosticLog.IsVerboseEnabled())
                {
                    DiagnosticLog.LogVerboseThrottled(
                        $"IsInteractive:{target}",
                        $"IsInteractive enabled Use for vital surgery target {target}.");
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"ItemContextInteractionsSwitcherIsInteractivePatch failed: {ex}");
        }
    }
}

/// <summary>
/// Routes right-click "Use" in raid using the unified vital/limb surgical priority policy
/// (including surgical stimulators when PrioritizeVitalsOverLimbs is disabled).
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

        try
        {
            ActiveHealthController? ahc = __instance._healthController?.TryCast<ActiveHealthController>();
            if (ahc == null)
            {
                return true;
            }

            if (!HealthContext.TryResolveSurgicalTarget(ahc, meds, EBodyPart.Common, config.ToOptions(), out EBodyPart targetPart))
            {
                return true;
            }

            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerboseThrottled(
                    $"UseItem:{targetPart}",
                    $"ItemUiContext.UseItem routed surgical item to target {targetPart}.");
            }

            ahc.ApplyItem(meds, targetPart, new Il2CppSystem.Nullable<float>());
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
