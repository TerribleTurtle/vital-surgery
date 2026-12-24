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

            MethodInfo ctorPostfix = AccessTools.Method(
                typeof(BodyPartHealHelperPatches),
                nameof(BodyPartHealHelperPatches.ActiveHealthControllerCtorPostfix))
                ?? throw new MissingMethodException(
                    nameof(BodyPartHealHelperPatches),
                    nameof(BodyPartHealHelperPatches.ActiveHealthControllerCtorPostfix));
            MethodInfo restorePrefix = AccessTools.Method(typeof(RestoreBodyPartPatch), nameof(RestoreBodyPartPatch.Prefix))
                ?? throw new MissingMethodException(nameof(RestoreBodyPartPatch), nameof(RestoreBodyPartPatch.Prefix));
            MethodInfo canApplyPostfix = AccessTools.Method(typeof(BodyPartHealHelperPatches), nameof(BodyPartHealHelperPatches.CanApplyPostfix))
                ?? throw new MissingMethodException(nameof(BodyPartHealHelperPatches), nameof(BodyPartHealHelperPatches.CanApplyPostfix));
            MethodInfo updateCachePostfix = AccessTools.Method(typeof(BodyPartHealHelperPatches), nameof(BodyPartHealHelperPatches.UpdateCachePostfix))
                ?? throw new MissingMethodException(nameof(BodyPartHealHelperPatches), nameof(BodyPartHealHelperPatches.UpdateCachePostfix));
            MethodInfo medKitPriorityPostfix = AccessTools.Method(typeof(MedKitPriorityPatch), nameof(MedKitPriorityPatch.Postfix))
                ?? throw new MissingMethodException(nameof(MedKitPriorityPatch), nameof(MedKitPriorityPatch.Postfix));

            _harmony.Patch(reflection.ActiveHealthControllerCtor, postfix: new HarmonyMethod(ctorPostfix));
            _harmony.Patch(reflection.RestoreBodyPartMethod, prefix: new HarmonyMethod(restorePrefix));
            _harmony.Patch(reflection.CanApplyMethod, postfix: new HarmonyMethod(canApplyPostfix));
            _harmony.Patch(reflection.UpdateCacheMethod, postfix: new HarmonyMethod(updateCachePostfix));
            _harmony.Patch(reflection.MedKitBodyPartPriorityGetter, postfix: new HarmonyMethod(medKitPriorityPostfix));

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
}
