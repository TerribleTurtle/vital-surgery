using System;
using Comfort.Common;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.UI;
using EFT.UI.DragAndDrop;
using EFT.UI.Health;
using UnityEngine;
using UnityEngine.EventSystems;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Inventory and Health-tab UI hooks: right-click Use interactivity, right-click Use routing,
/// and Health-tab drag-and-drop highlight for enabled destroyed Head/Thorax.
/// </summary>
internal static class InventoryUiPatches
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
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (config == null || bindings == null)
        {
            return;
        }

        try
        {
            if (bindings.Ui.SwitcherHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return;
            }

            Item? item = bindings.Ui.SwitcherItemField.GetValue(__instance) as Item;
            if (HealthContext.TryResolveVitalSurgeryTarget(ahc, item, EBodyPart.Common, config.ToOptions(), out EBodyPart target))
            {
                __result = SuccessfulResult.New;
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
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (config == null || bindings == null)
        {
            return true;
        }

        try
        {
            if (bindings.Ui.UiContextHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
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
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (config == null || bindings == null)
        {
            return;
        }

        try
        {
            if (bindings.Ui.HealthBarHealthControllerField.GetValue(__instance) is not ActiveHealthController ahc)
            {
                return;
            }

            EBodyPart bodyPart = (EBodyPart)bindings.Ui.HealthBarBodyPartField.GetValue(__instance);
            ItemView? itemView = eventData.pointerDrag.GetComponent<ItemView>();
            if (itemView == null)
            {
                return;
            }

            if (HealthContext.TryResolveVitalSurgeryTarget(ahc, itemView.Item, bodyPart, config.ToOptions(), out _))
            {
                if (bindings.Ui.HealthBarAnimatorField.GetValue(__instance) is Animator animator)
                {
                    animator.SetTrigger(bindings.Ui.HealthBarHighlightedHash);
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"HealthBarOnPointerEnterPostfix failed: {ex}");
        }
    }
}
