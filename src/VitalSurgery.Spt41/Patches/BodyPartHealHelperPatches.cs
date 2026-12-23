using System;
using System.Collections;
using System.Collections.Generic;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Harmony Postfixes on ActiveHealthController..ctor and nested BodyPartHealHelper.CanApply / UpdateCache.
/// Leaves non-vital limbs, non-ActiveHealthController instances, and AI bots strictly on the vanilla path.
/// </summary>
internal static class BodyPartHealHelperPatches
{
    public static void ActiveHealthControllerCtorPostfix(ActiveHealthController __instance)
    {
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (reflection == null || __instance == null)
        {
            return;
        }

        try
        {
            reflection.RegisterHelpersForController(__instance);
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"ActiveHealthControllerCtorPostfix failed: {ex}");
        }
    }

    public static void CanApplyPostfix(
        object? __instance,
        HealthEffectsComponent? healthEffects,
        MedKitComponent? medKit,
        ref bool __result)
    {
        if (__result || __instance == null || healthEffects == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        // Guard against Mono shared-generic JIT detours firing for Hideout/Menu/Network health controllers.
        if (__instance.GetType() != reflection.ClosedHelperType)
        {
            return;
        }

        try
        {
            if (!reflection.TryGetHelperOwner(__instance, out ActiveHealthController? owner) ||
                owner == null ||
                reflection.IsAiController(owner))
            {
                return;
            }

            EBodyPart bodyPart = (EBodyPart)reflection.HelperBodyPartField.GetValue(__instance);
            if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
            {
                return;
            }

            if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, config.ToOptions()))
            {
                return;
            }

            object? bodyState = reflection.HelperBodyStateField.GetValue(__instance);
            if (bodyState == null || !(bool)reflection.BodyPartStateIsDestroyedField.GetValue(bodyState))
            {
                return;
            }

            if (!reflection.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }

            bool hasMedKit = medKit != null;
            float resource = medKit != null ? medKit.HpResource : 0f;
            float specCost = reflection.GetSpecCost(spec);

            if (VitalSurgeryPolicy.CanAffordDestroyedPart(
                    hasDestroyedPartSpec: true,
                    hasMedKit: hasMedKit,
                    initialKitResource: resource,
                    remainingResource: resource,
                    specCost: specCost))
            {
                __result = true;
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"BodyPartHealHelper.CanApplyPostfix failed: {ex}");
        }
    }

    public static void UpdateCachePostfix(
        object? __instance,
        HealthEffectsComponent? healthEffects,
        MedKitComponent? medKit)
    {
        if (__instance == null || healthEffects == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
        {
            return;
        }

        // Guard against Mono shared-generic JIT detours firing for Hideout/Menu/Network health controllers.
        if (__instance.GetType() != reflection.ClosedHelperType)
        {
            return;
        }

        try
        {
            if (!reflection.TryGetHelperOwner(__instance, out ActiveHealthController? owner) ||
                owner == null ||
                reflection.IsAiController(owner))
            {
                return;
            }

            EBodyPart bodyPart = (EBodyPart)reflection.HelperBodyPartField.GetValue(__instance);
            if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
            {
                return;
            }

            if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, config.ToOptions()))
            {
                return;
            }

            object? bodyState = reflection.HelperBodyStateField.GetValue(__instance);
            if (bodyState == null || !(bool)reflection.BodyPartStateIsDestroyedField.GetValue(bodyState))
            {
                return;
            }

            if (!reflection.TryGetDestroyedPartSpec(healthEffects, out object? spec) || spec == null)
            {
                return;
            }

            if (reflection.HelperEffectsToHealField.GetValue(__instance) is not List<EDamageEffectType> effectsToHeal ||
                reflection.HelperSpecsCacheField.GetValue(__instance) is not IDictionary specsCache)
            {
                return;
            }

            if (effectsToHeal.Contains(EDamageEffectType.DestroyedPart))
            {
                return;
            }

            bool hasMedKit = medKit != null;
            float initialResource = medKit != null ? medKit.HpResource : 0f;
            float remainingResource = initialResource;
            if (medKit != null)
            {
                List<float> existingCosts = new(effectsToHeal.Count);
                foreach (EDamageEffectType existingEffect in effectsToHeal)
                {
                    if (specsCache.Contains(existingEffect))
                    {
                        object? existingSpec = specsCache[existingEffect];
                        if (existingSpec != null)
                        {
                            existingCosts.Add(reflection.GetSpecCost(existingSpec));
                        }
                    }
                }

                remainingResource = VitalSurgeryPolicy.ComputeRemainingResource(initialResource, existingCosts);
            }

            float destroyedPartCost = reflection.GetSpecCost(spec);
            if (!VitalSurgeryPolicy.CanAffordDestroyedPart(
                    hasDestroyedPartSpec: true,
                    hasMedKit: hasMedKit,
                    initialKitResource: initialResource,
                    remainingResource: remainingResource,
                    specCost: destroyedPartCost))
            {
                return;
            }

            effectsToHeal.Add(EDamageEffectType.DestroyedPart);
            specsCache[EDamageEffectType.DestroyedPart] = spec;
            effectsToHeal.Sort();
            reflection.HelperCanBeHealedSetter.Invoke(__instance, new object[] { true });
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"BodyPartHealHelper.UpdateCachePostfix failed: {ex}");
        }
    }
}
