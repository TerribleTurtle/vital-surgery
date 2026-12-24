using System;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using VitalSurgery.Core;
using ActiveBodyPartState = EFT.HealthSystem.BaseHealthController<EFT.HealthSystem.ActiveHealthController.Effect>.BodyPartState;

namespace VitalSurgery.Spt50.Patches;

/// <summary>
/// Harmony Prefix on ActiveHealthController.RestoreBodyPart(EBodyPart, float).
/// Leaves non-vital limbs, disabled vital parts, and AI bots strictly on the vanilla path.
/// </summary>
[HarmonyPatch(
    typeof(ActiveHealthController),
    nameof(ActiveHealthController.RestoreBodyPart),
    new[] { typeof(EBodyPart), typeof(float) })]
internal static class RestoreBodyPartPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.Low)]
    public static bool Prefix(
        ActiveHealthController? __instance,
        EBodyPart bodyPart,
        float healthPenalty,
        ref bool __result)
    {
        if (__instance == null || !VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        if (config == null)
        {
            return true;
        }

        VitalSurgeryOptions options = config.ToOptions();
        if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options))
        {
            if (SelfTestHelper.IsVerboseLoggingEnabled())
            {
                SelfTestHelper.LogVerbose($"RestoreBodyPart skipped: {bodyPart} surgery is disabled in config.");
            }

            return true;
        }

        bool stateCommitted = false;

        try
        {
            // Keep AI bots (including ScavRegeneration ticks and BotMedecine) on the vanilla path.
            if (HealthContext.IsAiController(__instance))
            {
                if (SelfTestHelper.IsVerboseLoggingEnabled())
                {
                    SelfTestHelper.LogVerboseThrottled(
                        $"Restore:AI:{bodyPart}",
                        $"AI skip in RestoreBodyPart: bodyPart={bodyPart}, healthPenalty={healthPenalty:0.###} (left on vanilla path).");
                }

                return true;
            }

            Il2CppSystem.Collections.Generic.Dictionary<EBodyPart, ActiveBodyPartState>? bodyStates = __instance._bodyState;
            if (bodyStates == null || !bodyStates.ContainsKey(bodyPart))
            {
                return true;
            }

            ActiveBodyPartState? bodyPartState = bodyStates[bodyPart];
            if (bodyPartState == null)
            {
                return true;
            }

            if (!bodyPartState.IsDestroyed)
            {
                if (SelfTestHelper.IsVerboseLoggingEnabled())
                {
                    SelfTestHelper.LogVerbose($"RestoreBodyPart skipped: {bodyPart} is not destroyed.");
                }

                __result = false;
                return false;
            }

            HealthValue? previousHealth = bodyPartState.Health;
            if (previousHealth == null)
            {
                return true;
            }

            float surgerySkillReducePenalty = HealthContext.GetSurgeryReducePenalty(__instance);

            float restoredMax = VitalSurgeryPolicy.ComputeRestoredMaxHealth(
                previousHealth.Maximum,
                healthPenalty,
                surgerySkillReducePenalty,
                options.ApplyMaxHpPenalty);

            // Clear IsDestroyed before raising events to prevent re-entrant loops in batch-surgery mods.
            bodyPartState.IsDestroyed = false;
            bodyPartState.Health = new HealthValue(1f, restoredMax);
            stateCommitted = true;

            __instance.NetworkSyncDestroyedBodyPart(bodyPart, EDamageType.Medicine);
            __instance.NetworkSyncBodyHealth(bodyPart);

            Il2CppSystem.Action<EBodyPart, ValueStruct>? restoredEvent = __instance.BodyPartRestoredEventField;
            restoredEvent?.Invoke(bodyPart, previousHealth.CurrentAndMaximum);

            if (SelfTestHelper.IsVerboseLoggingEnabled())
            {
                SelfTestHelper.LogVerbose(
                    $"RestoreBodyPart restored {bodyPart}: previousMax={previousHealth.Maximum:0.##}, " +
                    $"restoredMax={restoredMax:0.##}, kitRetention={healthPenalty:0.###}, " +
                    $"surgerySkillReduce={surgerySkillReducePenalty:0.###}, applyMaxHpPenalty={options.ApplyMaxHpPenalty}.");
            }

            __result = true;
            return false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.PluginLog?.LogError(
                $"RestoreBodyPartPrefix failed for {bodyPart} (stateCommitted={stateCommitted}): {ex}");
            if (stateCommitted)
            {
                __result = true;
                return false;
            }

            return true;
        }
    }
}
