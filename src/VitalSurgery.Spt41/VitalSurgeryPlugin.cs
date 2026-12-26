using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using HarmonyLib;
using VitalSurgery.Shared;
using VitalSurgery.Spt41.Patches;

namespace VitalSurgery.Spt41;

[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class VitalSurgeryPlugin : BaseUnityPlugin
{
    internal static ManualLogSource? Log { get; private set; }
    internal static VitalSurgeryConfig? PluginConfig { get; private set; }
    internal static HealthBindings? Bindings { get; private set; }

    private Harmony? _harmony;

    private void Awake()
    {
        Log = Logger;

        try
        {
            PluginConfig = new VitalSurgeryConfig(
                Config,
                SelfTestHelper.DrawPlayerBleedBlackButtons,
                SelfTestHelper.DrawNearestAiBleedBlackButton);

            if (!HealthBindings.TryResolve(Logger, out HealthBindings? bindings) || bindings == null)
            {
                Logger.LogError("Vital Surgery disabled because required SPT 4.1 health targets could not be resolved.");
                return;
            }

            Bindings = bindings;
            _harmony = new Harmony(PluginInfo.Guid);

            MethodInfo restorePrefix = RequirePatchMethod(typeof(RestoreBodyPartPatch), nameof(RestoreBodyPartPatch.Prefix));
            MethodInfo medKitPriorityPostfix = RequirePatchMethod(typeof(MedKitPriorityPatch), nameof(MedKitPriorityPatch.Postfix));
            MethodInfo isInteractivePostfix = RequirePatchMethod(typeof(InventoryUiPatches), nameof(InventoryUiPatches.IsInteractivePostfix));
            MethodInfo useItemPrefix = RequirePatchMethod(typeof(InventoryUiPatches), nameof(InventoryUiPatches.UseItemPrefix));
            MethodInfo healthBarEnterPostfix = RequirePatchMethod(typeof(InventoryUiPatches), nameof(InventoryUiPatches.HealthBarOnPointerEnterPostfix));
            MethodInfo tryGetLimbsPostfix = RequirePatchMethod(typeof(QuickUsePatches), nameof(QuickUsePatches.TryGetLimbsToHealPostfix));
            MethodInfo setQuickSlotPrefix = RequirePatchMethod(typeof(QuickUsePatches), nameof(QuickUsePatches.SetQuickSlotItemPrefix));
            MethodInfo applyItemPrefix = RequirePatchMethod(typeof(SurgeryExecutionPatches), nameof(SurgeryExecutionPatches.PlayerApplyItemPrefix));
            MethodInfo doMedEffectPrefix = RequirePatchMethod(typeof(SurgeryExecutionPatches), nameof(SurgeryExecutionPatches.DoMedEffectPrefix));
            MethodInfo haveToContinuePostfix = RequirePatchMethod(typeof(SurgeryExecutionPatches), nameof(SurgeryExecutionPatches.MedsOperationHaveToContinuePostfix));

            _harmony.Patch(bindings.Patches.RestoreBodyPartMethod, prefix: new HarmonyMethod(restorePrefix));
            _harmony.Patch(bindings.Patches.MedKitBodyPartPriorityGetter, postfix: new HarmonyMethod(medKitPriorityPostfix));
            _harmony.Patch(bindings.Patches.SwitcherIsInteractiveMethod, postfix: new HarmonyMethod(isInteractivePostfix));
            _harmony.Patch(bindings.Patches.UiContextUseItemMethod, prefix: new HarmonyMethod(useItemPrefix));
            _harmony.Patch(bindings.Patches.HealthBarOnPointerEnterMethod, postfix: new HarmonyMethod(healthBarEnterPostfix));
            _harmony.Patch(bindings.Patches.HealingSelectorTryGetLimbsMethod, postfix: new HarmonyMethod(tryGetLimbsPostfix));
            _harmony.Patch(bindings.Patches.PlayerSetQuickSlotItemMethod, prefix: new HarmonyMethod(setQuickSlotPrefix));
            _harmony.Patch(bindings.Patches.PlayerApplyItemMethod, prefix: new HarmonyMethod(applyItemPrefix));
            _harmony.Patch(bindings.Patches.DoMedEffectMethod, prefix: new HarmonyMethod(doMedEffectPrefix));
            _harmony.Patch(bindings.Patches.MedsOperationHaveToContinueMethod, postfix: new HarmonyMethod(haveToContinuePostfix));

            Logger.LogInfo($"[{PluginInfo.Name}] Ready v{PluginInfo.Version}");
        }
        catch (Exception ex)
        {
            Logger.LogError($"Failed to initialize {PluginInfo.Name}: {ex}");
            Cleanup();
        }
    }

    private void OnDestroy()
    {
        Cleanup();
    }

    private void Cleanup()
    {
        _harmony?.UnpatchSelf();
        _harmony = null;
        DiagnosticLog.Reset();
        SelfTestHelper.ResetAllState();
        Bindings = null;
        PluginConfig = null;
        Log = null;
    }

    private static MethodInfo RequirePatchMethod(Type type, string methodName)
    {
        return AccessTools.Method(type, methodName)
            ?? throw new MissingMethodException(type.Name, methodName);
    }
}
