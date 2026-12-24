using System;
using System.Collections.Generic;
using EFT;
using EFT.HealthSystem;
using EFT.InventoryLogic;
using HarmonyLib;
using JsonType;
using VitalSurgery.Core;
using ActiveBodyPartState = EFT.HealthSystem.BaseHealthController<EFT.HealthSystem.ActiveHealthController.Effect>.BodyPartState;
using ActiveHealHelper = EFT.HealthSystem.BaseHealthController<EFT.HealthSystem.ActiveHealthController.Effect>.BodyPartHealHelper;

namespace VitalSurgery.Spt50.Patches;

/// <summary>
/// Harmony Postfix on ActiveHealthController..ctor registering its BodyPartHealHelper native pointers.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealthController),
    MethodType.Constructor,
    new[] { typeof(Player), typeof(Profile.HealthInfo), typeof(InventoryController), typeof(SkillManager) })]
internal static class ActiveHealthControllerCtorPatch
{
    [HarmonyPostfix]
    public static void Postfix(ActiveHealthController? __instance)
    {
        if (__instance == null)
        {
            return;
        }

        try
        {
            HealthContext.RegisterHelpersForController(__instance);
            if (SelfTestHelper.IsVerboseLoggingEnabled())
            {
                bool isAi = HealthContext.IsAiController(__instance);
                SelfTestHelper.LogVerbose(
                    $"Registered BodyPartHealHelper ownership for {(isAi ? "AI" : "Player")} ActiveHealthController.");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"ActiveHealthControllerCtorPatch.Postfix failed: {ex}");
        }
    }
}

/// <summary>
/// Harmony Postfix on BaseHealthController&lt;ActiveHealthController.Effect&gt;.BodyPartHealHelper.CanApply.
/// Guards native IL2CPP ObjectClass and controller ownership against shared-generic detours (SPTIL009)
/// and leaves non-vital limbs and AI bots strictly on the vanilla path.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealHelper),
    nameof(ActiveHealHelper.CanApply),
    new[] { typeof(HealthEffectsComponent), typeof(MedKitComponent), typeof(float) })]
internal static class BodyPartHealHelperCanApplyPatch
{
    [HarmonyPostfix]
    public static void Postfix(
        ActiveHealHelper? __instance,
        HealthEffectsComponent? healthEffects,
        MedKitComponent? medKit,
        float itemResourceUsageMultiplier,
        ref bool __result)
    {
        if (__result || __instance == null || healthEffects == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return;
        }

        // Guard against IL2CPP shared-generic native detours firing for Offline/Network health controllers.
        if (!HealthContext.IsActiveHealthHelper(__instance))
        {
            return;
        }

        try
        {
            EBodyPart bodyPart = __instance.BodyPart;
            if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
            {
                return;
            }

            if (!HealthContext.TryGetHelperOwner(__instance, bodyPart, out ActiveHealthController? owner) || owner == null)
            {
                return;
            }

            if (HealthContext.IsAiController(owner))
            {
                BodyPartHealHelperLogging.LogAiSkipIfApplicable("CanApply", __instance, bodyPart, healthEffects);
                return;
            }

            if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, config.ToOptions()))
            {
                return;
            }

            ActiveBodyPartState? bodyState = __instance._bodyState;
            if (bodyState == null || !bodyState.IsDestroyed)
            {
                return;
            }

            if (!HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) || spec == null)
            {
                return;
            }

            bool hasMedKit = medKit != null;
            float resource = medKit != null ? medKit.HpResource : 0f;
            float specCost = spec.Cost;

            if (VitalSurgeryPolicy.CanAffordDestroyedPart(
                    hasDestroyedPartSpec: true,
                    hasMedKit: hasMedKit,
                    initialKitResource: resource,
                    remainingResource: resource,
                    specCost: specCost,
                    resourceUsageMultiplier: itemResourceUsageMultiplier))
            {
                __result = true;
                if (SelfTestHelper.IsVerboseLoggingEnabled())
                {
                    SelfTestHelper.LogVerboseThrottled(
                        $"CanApply:Player:{bodyPart}",
                        $"CanApply allowed vital surgery: bodyPart={bodyPart}, hasMedKit={hasMedKit}, resource={resource:0.##}, cost={specCost:0.##}, mult={itemResourceUsageMultiplier:0.###}.");
                }
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"BodyPartHealHelper.CanApplyPostfix failed: {ex}");
        }
    }
}

/// <summary>
/// Harmony Postfix on BaseHealthController&lt;ActiveHealthController.Effect&gt;.BodyPartHealHelper.UpdateCache.
/// Guards native IL2CPP ObjectClass and controller ownership against shared-generic detours (SPTIL009)
/// and injects DestroyedPart idempotently for enabled player vitals.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealHelper),
    nameof(ActiveHealHelper.UpdateCache),
    new[] { typeof(HealthEffectsComponent), typeof(MedKitComponent), typeof(float) })]
internal static class BodyPartHealHelperUpdateCachePatch
{
    [HarmonyPostfix]
    public static void Postfix(
        ActiveHealHelper? __instance,
        HealthEffectsComponent? healthEffects,
        MedKitComponent? medKit,
        float itemResourceUsageMultiplier)
    {
        if (__instance == null || healthEffects == null)
        {
            return;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return;
        }

        // Guard against IL2CPP shared-generic native detours firing for Offline/Network health controllers.
        if (!HealthContext.IsActiveHealthHelper(__instance))
        {
            return;
        }

        try
        {
            EBodyPart bodyPart = __instance.BodyPart;
            if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
            {
                return;
            }

            if (!HealthContext.TryGetHelperOwner(__instance, bodyPart, out ActiveHealthController? owner) || owner == null)
            {
                return;
            }

            if (HealthContext.IsAiController(owner))
            {
                BodyPartHealHelperLogging.LogAiSkipIfApplicable("UpdateCache", __instance, bodyPart, healthEffects);
                return;
            }

            if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, config.ToOptions()))
            {
                return;
            }

            ActiveBodyPartState? bodyState = __instance._bodyState;
            if (bodyState == null || !bodyState.IsDestroyed)
            {
                return;
            }

            if (!HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) || spec == null)
            {
                return;
            }

            Il2CppSystem.Collections.Generic.List<EDamageEffectType>? effectsToHeal = __instance._effectsToHeal;
            Il2CppSystem.Collections.Generic.Dictionary<EDamageEffectType, DamageEffectSpecification>? specsCache =
                __instance._specsCache;
            if (effectsToHeal == null || specsCache == null)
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
                int effectCount = effectsToHeal.Count;
                List<float> existingCosts = new(effectCount);
                for (int i = 0; i < effectCount; i++)
                {
                    EDamageEffectType existingEffect = effectsToHeal[i];
                    if (specsCache.ContainsKey(existingEffect))
                    {
                        DamageEffectSpecification? existingSpec = specsCache[existingEffect];
                        if (existingSpec != null)
                        {
                            existingCosts.Add(existingSpec.Cost);
                        }
                    }
                }

                remainingResource = VitalSurgeryPolicy.ComputeRemainingResource(
                    initialResource,
                    existingCosts,
                    resourceUsageMultiplier: itemResourceUsageMultiplier);
            }

            float destroyedPartCost = spec.Cost;
            if (!VitalSurgeryPolicy.CanAffordDestroyedPart(
                    hasDestroyedPartSpec: true,
                    hasMedKit: hasMedKit,
                    initialKitResource: initialResource,
                    remainingResource: remainingResource,
                    specCost: destroyedPartCost,
                    resourceUsageMultiplier: itemResourceUsageMultiplier))
            {
                return;
            }

            effectsToHeal.Add(EDamageEffectType.DestroyedPart);
            specsCache[EDamageEffectType.DestroyedPart] = spec;
            effectsToHeal.Sort();
            __instance.CanBeHealed = true;

            if (SelfTestHelper.IsVerboseLoggingEnabled())
            {
                SelfTestHelper.LogVerboseThrottled(
                    $"UpdateCache:Player:{bodyPart}",
                    $"UpdateCache injected DestroyedPart: bodyPart={bodyPart}, initialResource={initialResource:0.##}, remainingResource={remainingResource:0.##}, cost={destroyedPartCost:0.##}, mult={itemResourceUsageMultiplier:0.###}.");
            }
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError($"BodyPartHealHelper.UpdateCachePostfix failed: {ex}");
        }
    }
}

internal static class BodyPartHealHelperLogging
{
    public static void LogAiSkipIfApplicable(
        string hookName,
        ActiveHealHelper helperInstance,
        EBodyPart bodyPart,
        HealthEffectsComponent healthEffects)
    {
        if (!SelfTestHelper.IsVerboseLoggingEnabled())
        {
            return;
        }

        ActiveBodyPartState? bodyState = helperInstance._bodyState;
        if (bodyState == null || !bodyState.IsDestroyed)
        {
            return;
        }

        if (!HealthContext.TryGetDestroyedPartSpec(healthEffects, out DamageEffectSpecification? spec) || spec == null)
        {
            return;
        }

        SelfTestHelper.LogVerboseThrottled(
            $"{hookName}:AI:{bodyPart}",
            $"AI skip in {hookName}: bodyPart={bodyPart} (destroyed vital part, surgical item left on vanilla path).");
    }
}
