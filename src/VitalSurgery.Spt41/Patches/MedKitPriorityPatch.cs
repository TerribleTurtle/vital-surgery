using System;
using EFT.InventoryLogic;
using HarmonyLib;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Harmony Postfix on MedKitComponent.get_BodyPartPriority().
/// Prepends enabled vital parts (in the configured VitalOrder) ahead of vanilla surgical-kit limb priorities
/// without mutating shared templates or interfering with non-surgical medkits or custom priority mods.
/// </summary>
internal static class MedKitPriorityPatch
{
    [HarmonyPriority(Priority.High)]
    public static void Postfix(MedKitComponent? __instance, ref EBodyPart[]? __result)
    {
        if (__instance == null || __result == null || __result.Length == 0)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        VitalSurgeryOptions options = config.ToOptions();
        if (!options.PrioritizeVitalsOverLimbs || (!options.AllowHeadSurgery && !options.AllowThoraxSurgery))
        {
            return;
        }

        try
        {
            Item? item = reflection.GetMedKitItem(__instance);
            HealthEffectsComponent? healthEffects = item?.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null || !reflection.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }

            int[] existing = new int[__result.Length];
            for (int i = 0; i < __result.Length; i++)
            {
                existing[i] = (int)__result[i];
            }

            if (!VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(existing, options, out int[] prioritized))
            {
                return;
            }

            EBodyPart[] updated = new EBodyPart[prioritized.Length];
            for (int i = 0; i < prioritized.Length; i++)
            {
                updated[i] = (EBodyPart)prioritized[i];
            }

            __result = updated;

            if (SelfTestHelper.IsVerboseLoggingEnabled())
            {
                SelfTestHelper.LogVerboseThrottled(
                    "MedKitPriority:Surgical",
                    $"MedKitComponent.BodyPartPriority prioritized vitals: [{string.Join(", ", updated)}].");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"MedKitPriorityPatch.Postfix failed: {ex}");
        }
    }
}
