using System;
using System.Collections;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using VitalSurgery.Core;
using VitalSurgery.Shared;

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
        HealthBindings? bindings = VitalSurgeryPlugin.Bindings;
        if (config == null || bindings == null)
        {
            return true;
        }

        VitalSurgeryOptions options = config.ToOptions();
        if (!VitalSurgeryPolicy.IsVitalSurgeryEnabled(vitalPart, options))
        {
            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerbose($"RestoreBodyPart skipped: {bodyPart} surgery is disabled in config.");
            }

            return true;
        }

        bool stateCommitted = false;

        try
        {
            // Keep AI bots (including ScavRegeneration ticks and BotMedecine) on the vanilla path.
            if (HealthContext.IsAiController(__instance))
            {
                if (DiagnosticLog.IsVerboseEnabled())
                {
                    DiagnosticLog.LogVerboseThrottled(
                        $"Restore:AI:{bodyPart}",
                        $"AI skip in RestoreBodyPart: bodyPart={bodyPart}, healthPenalty={healthPenalty:0.###} (left on vanilla path).");
                }

                return true;
            }

            if (bindings.Health.BaseBodyStateDictField.GetValue(__instance) is not IDictionary bodyStates ||
                !bodyStates.Contains(bodyPart))
            {
                return true;
            }

            object? bodyPartState = bodyStates[bodyPart];
            if (bodyPartState == null)
            {
                return true;
            }

            bool isDestroyed = (bool)bindings.Health.BodyPartStateIsDestroyedField.GetValue(bodyPartState);
            if (!isDestroyed)
            {
                if (DiagnosticLog.IsVerboseEnabled())
                {
                    DiagnosticLog.LogVerbose($"RestoreBodyPart skipped: {bodyPart} is not destroyed.");
                }

                __result = false;
                return false;
            }

            if (bindings.Health.BodyPartStateHealthField.GetValue(bodyPartState) is not HealthValue previousHealth)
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
            bindings.Health.BodyPartStateIsDestroyedField.SetValue(bodyPartState, false);
            bindings.Health.BodyPartStateHealthField.SetValue(bodyPartState, new HealthValue(1f, restoredMax));
            stateCommitted = true;

            bindings.Health.NetworkSyncDestroyedBodyPartMethod.Invoke(__instance, new object[] { bodyPart, EDamageType.Medicine });
            bindings.Health.NetworkSyncBodyHealthMethod.Invoke(__instance, new object[] { bodyPart });

            if (bindings.Health.BodyPartRestoredEventField.GetValue(__instance) is Action<EBodyPart, ValueStruct> restoredEvent)
            {
                restoredEvent.Invoke(bodyPart, previousHealth.CurrentAndMaximum);
            }

            if (DiagnosticLog.IsVerboseEnabled())
            {
                DiagnosticLog.LogVerbose(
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
