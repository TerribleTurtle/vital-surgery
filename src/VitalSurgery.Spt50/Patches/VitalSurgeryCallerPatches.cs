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
using JsonType;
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

            SelfTestHelper.LogVerboseThrottled(
                $"UseItem:{targetPart}",
                $"ItemUiContext.UseItem routed surgical item to target {targetPart}.");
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

            int[] ordered = VitalSurgeryPolicy.BuildLimbSelectorOrder(
                existingOrdinals,
                canHealHead,
                canHealThorax,
                isStimulator,
                treatableNonVitalOrdinals,
                options);
            if (ordered.Length == 0)
            {
                return;
            }

            bool changed = result == null || result.Count != ordered.Length;
            if (!changed && result != null)
            {
                for (int i = 0; i < ordered.Length; i++)
                {
                    if ((int)result[i] != ordered[i])
                    {
                        changed = true;
                        break;
                    }
                }
            }

            if (!changed)
            {
                return;
            }

            result ??= new Il2CppSystem.Collections.Generic.List<EBodyPart>(ordered.Length);
            result.Clear();
            for (int i = 0; i < ordered.Length; i++)
            {
                result.Add((EBodyPart)ordered[i]);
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
            SelfTestHelper.LogVerboseThrottled(
                $"QuickSlot:{targetPart}",
                $"Player.SetQuickSlotItem routed surgical item to part {targetPart}.");
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"PlayerSetQuickSlotItemPatch failed (applied={applied}): {ex}");
            return !applied;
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
    private static readonly Action<Result<IMedsController>> NoopMedsAction = static _ => { };
    private static Callback<IMedsController>? _cachedNoopCallback;

    internal static void ResetCachedDelegates()
    {
        _cachedNoopCallback = null;
    }

    private static Callback<IMedsController>? GetNoopCallback()
    {
        Callback<IMedsController>? callback = _cachedNoopCallback;
        if (callback == null || callback.WasCollected)
        {
            callback = DelegateSupport.ConvertDelegate<Callback<IMedsController>>(NoopMedsAction);
            _cachedNoopCallback = callback;
        }

        return callback;
    }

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
                if (part == EBodyPart.Common)
                {
                    if (HealthContext.TryResolveSurgicalTarget(__instance, meds, EBodyPart.Common, options, out EBodyPart surgicalTarget))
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
            Callback<IMedsController>? noopCallback = GetNoopCallback();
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
/// Intercepts DoMedEffect before vanilla TryGetBodyPartToApply so surgical items (including
/// surgical stimulators whose Stimulator/StimulatorBuffs fallback would redirect Chest to Head)
/// start MedEffect directly on the enabled destroyed vital part.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealthController),
    nameof(ActiveHealthController.DoMedEffect),
    new[] { typeof(Item), typeof(EBodyPart), typeof(Il2CppSystem.Nullable<float>) })]
internal static class ActiveHealthControllerDoMedEffectPatch
{
    [HarmonyPrefix]
    public static bool Prefix(
        ActiveHealthController? __instance,
        Item? item,
        EBodyPart bodyPart,
        Il2CppSystem.Nullable<float> amount,
        ref IHealthEffect? __result)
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
            VitalSurgeryOptions options = config.ToOptions();
            if (!HealthContext.TryResolveSurgicalTarget(__instance, meds, bodyPart, options, out EBodyPart targetPart))
            {
                return true;
            }

            IHealthEffect? started = HealthContext.StartVitalMedEffect(__instance, meds, targetPart);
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
            VitalSurgeryPlugin.PluginLog?.LogError($"ActiveHealthControllerDoMedEffectPatch failed: {ex}");
            return true;
        }
    }
}

/// <summary>
/// Stops multi-use surgical stimulators (and non-HP-healing surgical items whose queued vital
/// part is already restored) from chain-injecting until HpResource reaches zero.
/// </summary>
[HarmonyPatch(
    typeof(Player.MedsController.MedsInHandsOperation),
    nameof(Player.MedsController.MedsInHandsOperation.HaveToContinue))]
internal static class MedsInHandsOperationHaveToContinuePatch
{
    [HarmonyPostfix]
    public static void Postfix(
        Player.MedsController.MedsInHandsOperation? __instance,
        ref bool __result)
    {
        if (!__result || __instance == null)
        {
            return;
        }

        try
        {
            Player.MedsController? controller = __instance._controller;
            Item? item = controller?.Item;
            if (controller == null || item == null)
            {
                return;
            }

            ActiveHealthController? ahc = controller._player?.HealthController?.TryCast<ActiveHealthController>();
            if (ahc != null && HealthContext.IsAiController(ahc))
            {
                return;
            }

            HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null ||
                !HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) ||
                spec == null)
            {
                return;
            }

            bool isStimulator = item.TryCast<Stimulator>() != null;
            MedKitComponent? medKit = item.GetItemComponent<MedKitComponent>();
            bool healsBodyPartHp = medKit != null && medKit.HpResourceRate > 0f;

            bool hasNextBodyPart = false;
            int nextPartOrdinal = VitalSurgeryPolicy.InvalidBodyPartOrdinal;
            bool nextPartDestroyed = false;
            bool nextPartCanApplyVanilla = false;

            if (!isStimulator)
            {
                Il2CppSystem.Collections.Generic.Queue<EBodyPart>? queue = __instance._bodyPartQueue;
                if (queue != null && queue.Count > 0 && ahc != null && !ahc.WasCollected)
                {
                    EBodyPart nextPart = queue.Peek();
                    hasNextBodyPart = true;
                    nextPartOrdinal = (int)nextPart;
                    nextPartDestroyed = ahc.IsBodyPartDestroyed(nextPart);
                    nextPartCanApplyVanilla = HealthContext.CanApplyVanillaToBodyPart(ahc, item, nextPart);
                }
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
            VitalSurgeryPlugin.PluginLog?.LogError($"MedsInHandsOperationHaveToContinuePatch failed: {ex}");
        }
    }
}
