using System;
using System.Reflection;
using BepInEx;
using BepInEx.Logging;
using BepInEx.Unity.IL2CPP;
using EFT;
using HarmonyLib;
using Il2CppInterop.Runtime;
using VitalSurgery.Shared;

namespace VitalSurgery.Spt50;

[BepInPlugin(PluginInfo.Guid, PluginInfo.Name, PluginInfo.Version)]
public sealed class VitalSurgeryPlugin : BasePlugin
{
    internal static ManualLogSource? PluginLog { get; private set; }
    internal static VitalSurgeryConfig? PluginConfig { get; private set; }

    private Harmony? _harmony;
    private Il2CppSystem.Action? _onGameWorldDisposed;

    public override void Load()
    {
        PluginLog = Log;

        try
        {
            PluginConfig = new VitalSurgeryConfig(
                Config,
                SelfTestHelper.DrawPlayerBleedBlackButtons,
                SelfTestHelper.DrawNearestAiBleedBlackButton);

            _onGameWorldDisposed = DelegateSupport.ConvertDelegate<Il2CppSystem.Action>(new Action(OnGameWorldDisposed));
            GameWorld.add_OnDispose(_onGameWorldDisposed);

            _harmony = new Harmony(PluginInfo.Guid);
            _harmony.PatchAll(Assembly.GetExecutingAssembly());

            Log.LogInfo($"[{PluginInfo.Name}] Ready v{PluginInfo.Version} (SPT 5.0 IL2CPP)");
        }
        catch (Exception ex)
        {
            Log.LogError($"Failed to initialize {PluginInfo.Name}: {ex}");
            Cleanup();
        }
    }

    public override bool Unload()
    {
        Cleanup();
        return base.Unload();
    }

    private void Cleanup()
    {
        if (_onGameWorldDisposed != null)
        {
            GameWorld.remove_OnDispose(_onGameWorldDisposed);
            _onGameWorldDisposed = null;
        }

        _harmony?.UnpatchSelf();
        _harmony = null;
        Patches.PlayerHealthControllerApplyItemPatch.ResetCachedDelegates();
        DiagnosticLog.Reset();
        SelfTestHelper.ResetAllState();
        PluginConfig = null;
        PluginLog = null;
    }

    private static void OnGameWorldDisposed()
    {
        SelfTestHelper.ResetRaidState();
    }
}
