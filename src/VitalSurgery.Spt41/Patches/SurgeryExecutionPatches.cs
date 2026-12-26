using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using EFT.NetworkPackets;
using VitalSurgery.Core;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Surgery execution hooks: equip/apply acceptance, MedEffect startup, and continuation guard.
/// </summary>
internal static class SurgeryExecutionPatches
{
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
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (config == null || bindings == null)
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

            if (bindings.Health.PlayerField.GetValue(__instance) is not Player player)
            {
                return true;
            }

            int animVariant = item.GetRandomAnimationVariant();
            player.SetInHands(meds, resolvedParts, animVariant, delegate { });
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

        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (bindings == null)
        {
            return;
        }

        try
        {
            object? controller = bindings.Ui.MedsOperationControllerField.GetValue(__instance);
            if (controller == null)
            {
                return;
            }

            if (bindings.Ui.HandsControllerItemProperty.GetValue(controller) is not Item item)
            {
                return;
            }

            ActiveHealthController? ahc = bindings.Ui.HandsControllerPlayerField.GetValue(controller) is Player player
                ? player.HealthController as ActiveHealthController
                : null;
            if (ahc != null && HealthContext.IsAiController(ahc))
            {
                return;
            }

            HealthEffectsComponent? healthEffects = item.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null || !HealthContext.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }

            bool isStimulator = item is Stimulator;
            MedKitComponent? medKit = item.GetItemComponent<MedKitComponent>();
            bool healsBodyPartHp = medKit != null && medKit.HpResourceRate > 0f;

            bool hasNextBodyPart = false;
            int nextPartOrdinal = VitalSurgeryPolicy.InvalidBodyPartOrdinal;
            bool nextPartDestroyed = false;
            bool nextPartCanApplyVanilla = false;

            if (!isStimulator &&
                ahc != null &&
                bindings.Ui.MedsOperationBodyPartQueueField.GetValue(__instance) is Queue<EBodyPart> queue &&
                queue.Count > 0)
            {
                EBodyPart nextPart = queue.Peek();
                hasNextBodyPart = true;
                nextPartOrdinal = (int)nextPart;
                nextPartDestroyed = ((IHealthController)ahc).IsBodyPartDestroyed(nextPart);
                nextPartCanApplyVanilla = HealthContext.CanApplyVanillaToBodyPart(ahc, item, nextPart);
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
            VitalSurgeryPlugin.Log?.LogError($"MedsOperationHaveToContinuePostfix failed: {ex}");
        }
    }
}
