using System;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.NetworkPackets;
using HarmonyLib;
using Il2CppInterop.Runtime;
using JsonType;
using VitalSurgery.Core;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt50.Patches;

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
            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerboseThrottled(
                    $"ApplyItem:{resolvedParts[0]}",
                    $"PlayerHealthController.ApplyItem accepted vital surgery target {resolvedParts[0]}.");
            }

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
            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerbose(
                    $"DoMedEffect started surgical MedEffect on {targetPart} (requested={bodyPart}).");
            }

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
                if (DiagnosticLog.IsVerboseEnabled())
                {
                    DiagnosticLog.LogVerboseThrottled(
                        $"HaveToContinue:Stop:{item.TemplateId}",
                        $"MedsInHandsOperation.HaveToContinue stopped repeat loop for surgical item {item.TemplateId}.");
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"MedsInHandsOperationHaveToContinuePatch failed: {ex}");
        }
    }
}
