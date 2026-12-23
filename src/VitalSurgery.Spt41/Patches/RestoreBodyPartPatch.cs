using System;
using System.Collections;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using VitalSurgery.Core;

namespace VitalSurgery.Spt41.Patches;

/// <summary>
/// Harmony Prefix on ActiveHealthController.RestoreBodyPart(EBodyPart, float).
/// Leaves non-vital limbs, disabled vital parts, and AI bots strictly on the vanilla path.
/// </summary>
internal static class RestoreBodyPartPatch
{
    [HarmonyPriority(Priority.Low)]
    public static bool Prefix(
        ActiveHealthController __instance,
        EBodyPart bodyPart,
        float healthPenalty,
        ref bool __result)
    {
        if (!VitalSurgeryPolicy.TryMapVitalBodyPart((int)bodyPart, out VitalBodyPart vitalPart))
        {
            return true;
        }

        VitalSurgeryConfig? config = VitalSurgeryPlugin.PluginConfig;
        HealthReflection? reflection = VitalSurgeryPlugin.Reflection;
        if (config == null || reflection == null)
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
            if (reflection.IsAiController(__instance))
            {
                if (SelfTestHelper.IsVerboseLoggingEnabled())
                {
                    SelfTestHelper.LogVerboseThrottled(
                        $"Restore:AI:{bodyPart}",
                        $"AI skip in RestoreBodyPart: bodyPart={bodyPart}, healthPenalty={healthPenalty:0.###} (left on vanilla path).");
                }

                return true;
            }

            if (reflection.BaseBodyStateDictField.GetValue(__instance) is not IDictionary bodyStates ||
                !bodyStates.Contains(bodyPart))
            {
                return true;
            }

            object? bodyPartState = bodyStates[bodyPart];
            if (bodyPartState == null)
            {
                return true;
            }

            bool isDestroyed = (bool)reflection.BodyPartStateIsDestroyedField.GetValue(bodyPartState);
            if (!isDestroyed)
            {
                if (SelfTestHelper.IsVerboseLoggingEnabled())
                {
                    SelfTestHelper.LogVerbose($"RestoreBodyPart skipped: {bodyPart} is not destroyed.");
                }

                __result = false;
                return false;
            }

            if (reflection.BodyPartStateHealthField.GetValue(bodyPartState) is not HealthValue previousHealth)
            {
                return true;
            }

            float surgerySkillReducePenalty = 0f;
            if (reflection.BaseSkillManagerField.GetValue(__instance) is SkillManager skills)
            {
                surgerySkillReducePenalty = (float)skills.SurgeryReducePenalty;
            }

            float restoredMax = VitalSurgeryPolicy.ComputeRestoredMaxHealth(
                previousHealth.Maximum,
                healthPenalty,
                surgerySkillReducePenalty,
                options.ApplyMaxHpPenalty);

            // Clear IsDestroyed before raising events to prevent re-entrant loops in batch-surgery mods.
            reflection.BodyPartStateIsDestroyedField.SetValue(bodyPartState, false);
            reflection.BodyPartStateHealthField.SetValue(bodyPartState, new HealthValue(1f, restoredMax));
            stateCommitted = true;

            reflection.NetworkSyncDestroyedBodyPartMethod.Invoke(__instance, new object[] { bodyPart, EDamageType.Medicine });
            reflection.NetworkSyncBodyHealthMethod.Invoke(__instance, new object[] { bodyPart });

            if (reflection.BodyPartRestoredEventField.GetValue(__instance) is Action<EBodyPart, ValueStruct> restoredEvent)
            {
                restoredEvent.Invoke(bodyPart, previousHealth.CurrentAndMaximum);
            }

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
            VitalSurgeryPlugin.Log?.LogError($"RestoreBodyPartPrefix failed for {bodyPart} (stateCommitted={stateCommitted}): {ex}");
            if (stateCommitted)
            {
                __result = true;
                return false;
            }

            return true;
        }
    }
}
