using System;
using EFT.InventoryLogic;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using JsonType;
using VitalSurgery.Core;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt50.Patches;

/// <summary>
/// Harmony Postfix on MedKitComponent.get_BodyPartPriority().
/// Prepends enabled vital parts (in the configured VitalOrder) ahead of vanilla surgical-kit limb priorities
/// without mutating shared templates or interfering with non-surgical medkits or custom priority mods.
/// </summary>
[HarmonyPatch(typeof(MedKitComponent), nameof(MedKitComponent.BodyPartPriority), MethodType.Getter)]
internal static class MedKitPriorityPatch
{
    [HarmonyPostfix]
    [HarmonyPriority(Priority.High)]
    public static void Postfix(MedKitComponent? __instance, ref Il2CppStructArray<EBodyPart>? __result)
    {
        if (__instance == null || __result == null || __result.Length == 0)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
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
            Item? item = __instance.Item;
            HealthEffectsComponent? healthEffects = item?.GetItemComponent<HealthEffectsComponent>();
            if (healthEffects == null ||
                !HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) ||
                spec == null)
            {
                return;
            }

            int length = __result.Length;
            int[] existing = new int[length];
            for (int i = 0; i < length; i++)
            {
                existing[i] = (int)__result[i];
            }

            if (!VitalSurgeryPolicy.TryBuildPrioritizedBodyParts(existing, options, out int[] prioritized))
            {
                return;
            }

            Il2CppStructArray<EBodyPart> updated = new(prioritized.Length);
            for (int i = 0; i < prioritized.Length; i++)
            {
                updated[i] = (EBodyPart)prioritized[i];
            }

            __result = updated;

            if (DiagnosticLog.IsVerboseEnabled())
            {
                EBodyPart[] formatted = new EBodyPart[prioritized.Length];
                for (int i = 0; i < prioritized.Length; i++)
                {
                    formatted[i] = (EBodyPart)prioritized[i];
                }

                DiagnosticLog.LogVerboseThrottled(
                    "MedKitPriority:Surgical",
                    $"MedKitComponent.BodyPartPriority prioritized vitals: [{string.Join(", ", formatted)}].");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"MedKitPriorityPatch.Postfix failed: {ex}");
        }
    }
}
