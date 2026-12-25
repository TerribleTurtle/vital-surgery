using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using VitalSurgery.Spt41.Patches;

namespace VitalSurgery.Spt41;

[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class VitalSurgeryPlugin : BaseUnityPlugin
{
    internal static ManualLogSource? Log { get; private set; }
    internal static VitalSurgeryConfig? PluginConfig { get; private set; }
    internal static HealthReflection? Reflection { get; private set; }

    private Harmony? _harmony;

    private void Awake()
    {
        Log = Logger;

        try
        {
            PluginConfig = new VitalSurgeryConfig(Config);

            if (!HealthReflection.TryResolve(Logger, out HealthReflection? reflection) || reflection == null)
            {
                Logger.LogError("Vital Surgery disabled because required SPT 4.1 health targets could not be resolved.");
                return;
            }

            Reflection = reflection;
            _harmony = new Harmony(PluginInfo.Guid);

            MethodInfo restorePrefix = RequirePatchMethod(typeof(RestoreBodyPartPatch), nameof(RestoreBodyPartPatch.Prefix));
            MethodInfo medKitPriorityPostfix = RequirePatchMethod(typeof(MedKitPriorityPatch), nameof(MedKitPriorityPatch.Postfix));
            MethodInfo isInteractivePostfix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.IsInteractivePostfix));
            MethodInfo useItemPrefix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.UseItemPrefix));
            MethodInfo healthBarEnterPostfix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.HealthBarOnPointerEnterPostfix));
            MethodInfo tryGetLimbsPostfix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.TryGetLimbsToHealPostfix));
            MethodInfo setQuickSlotPrefix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.SetQuickSlotItemPrefix));
            MethodInfo applyItemPrefix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.PlayerApplyItemPrefix));
            MethodInfo doMedEffectPrefix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.DoMedEffectPrefix));
            MethodInfo haveToContinuePostfix = RequirePatchMethod(typeof(VitalSurgeryCallerPatches), nameof(VitalSurgeryCallerPatches.MedsOperationHaveToContinuePostfix));

            _harmony.Patch(reflection.RestoreBodyPartMethod, prefix: new HarmonyMethod(restorePrefix));
            _harmony.Patch(reflection.MedKitBodyPartPriorityGetter, postfix: new HarmonyMethod(medKitPriorityPostfix));
            _harmony.Patch(reflection.SwitcherIsInteractiveMethod, postfix: new HarmonyMethod(isInteractivePostfix));
            _harmony.Patch(reflection.UiContextUseItemMethod, prefix: new HarmonyMethod(useItemPrefix));
            _harmony.Patch(reflection.HealthBarOnPointerEnterMethod, postfix: new HarmonyMethod(healthBarEnterPostfix));
            _harmony.Patch(reflection.HealingSelectorTryGetLimbsMethod, postfix: new HarmonyMethod(tryGetLimbsPostfix));
            _harmony.Patch(reflection.PlayerSetQuickSlotItemMethod, prefix: new HarmonyMethod(setQuickSlotPrefix));
            _harmony.Patch(reflection.PlayerApplyItemMethod, prefix: new HarmonyMethod(applyItemPrefix));
            _harmony.Patch(reflection.DoMedEffectMethod, prefix: new HarmonyMethod(doMedEffectPrefix));
            _harmony.Patch(reflection.MedsOperationHaveToContinueMethod, postfix: new HarmonyMethod(haveToContinuePostfix));

            Logger.LogInfo($"[{PluginInfo.Name}] Ready v{PluginInfo.Version}");
        }
        catch (Exception ex)
        {
            Logger.LogError($"Failed to initialize {PluginInfo.Name}: {ex}");
            _harmony?.UnpatchSelf();
            _harmony = null;
        }
    }

    private void OnDestroy()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
    }

    private static MethodInfo RequirePatchMethod(Type type, string methodName)
    {
        return AccessTools.Method(type, methodName)
            ?? throw new MissingMethodException(type.Name, methodName);
    }
}
