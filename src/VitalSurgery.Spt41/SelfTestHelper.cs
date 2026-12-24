using System;
using System.Collections.Generic;
using System.Reflection;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.HealthSystem;
using HarmonyLib;
using UnityEngine;

namespace VitalSurgery.Spt41;

/// <summary>
/// In-raid F12 Advanced self-test actions and throttled verbose diagnostic logging.
/// Has zero gameplay effect unless the player explicitly clicks an Advanced button or enables verbose logging.
/// </summary>
internal static class SelfTestHelper
{
    private const float VerboseThrottleSeconds = 2.0f;

    private static readonly Dictionary<string, float> LastVerboseLogTimes = new(StringComparer.Ordinal);

    private static bool _changeHealthResolved;
    private static MethodInfo? _changeHealthMethod;
    private static Type? _damageInfoType;
    private static FieldInfo? _damageInfoTypeField;

    private static string _lastPlayerStatus = string.Empty;
    private static string _lastAiStatus = string.Empty;
    private static WeakReference<ActiveHealthController>? _lastRaidController;

    public static void DrawPlayerBleedBlackButtons(ConfigEntryBase entry)
    {
        bool previousEnabled = GUI.enabled;
        bool verticalOpen = false;
        bool horizontalOpen = false;
        try
        {
            bool inRaid = TryGetRaidContext(out _, out _, out ActiveHealthController? playerHealth);
            ResetStaleStatusIfRaidChanged(playerHealth);

            GUILayout.BeginVertical();
            verticalOpen = true;
            GUILayout.BeginHorizontal();
            horizontalOpen = true;
            GUI.enabled = previousEnabled && inRaid;

            if (GUILayout.Button("Head", GUILayout.ExpandWidth(true)) && inRaid && playerHealth != null)
            {
                _lastPlayerStatus = BleedBlackPlayerPart(playerHealth, EBodyPart.Head);
            }

            if (GUILayout.Button("Thorax", GUILayout.ExpandWidth(true)) && inRaid && playerHealth != null)
            {
                _lastPlayerStatus = BleedBlackPlayerPart(playerHealth, EBodyPart.Chest);
            }

            if (GUILayout.Button("LeftArm", GUILayout.ExpandWidth(true)) && inRaid && playerHealth != null)
            {
                _lastPlayerStatus = BleedBlackPlayerPart(playerHealth, EBodyPart.LeftArm);
            }

            GUI.enabled = previousEnabled;
            GUILayout.EndHorizontal();
            horizontalOpen = false;

            if (!inRaid)
            {
                GUILayout.Label("In-raid only (enter an alive raid to enable).");
            }
            else if (!string.IsNullOrEmpty(_lastPlayerStatus))
            {
                GUILayout.Label(_lastPlayerStatus);
            }

            GUILayout.EndVertical();
            verticalOpen = false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"[SelfTest] Failed to draw player bleed-black buttons: {ex}");
        }
        finally
        {
            GUI.enabled = previousEnabled;
            if (horizontalOpen)
            {
                GUILayout.EndHorizontal();
            }

            if (verticalOpen)
            {
                GUILayout.EndVertical();
            }
        }
    }

    public static void DrawNearestAiBleedBlackButton(ConfigEntryBase entry)
    {
        bool previousEnabled = GUI.enabled;
        bool verticalOpen = false;
        try
        {
            bool inRaid = TryGetRaidContext(out GameWorld? gameWorld, out Player? mainPlayer, out ActiveHealthController? playerHealth);
            ResetStaleStatusIfRaidChanged(playerHealth);

            GUILayout.BeginVertical();
            verticalOpen = true;
            GUI.enabled = previousEnabled && inRaid;

            if (GUILayout.Button("Bleed-Black Nearest AI Bot (Head & Thorax)", GUILayout.ExpandWidth(true)) &&
                inRaid &&
                gameWorld != null &&
                mainPlayer != null)
            {
                _lastAiStatus = BleedBlackNearestAiVitals(gameWorld, mainPlayer);
            }

            GUI.enabled = previousEnabled;

            if (!inRaid)
            {
                GUILayout.Label("In-raid only (enter an alive raid to enable).");
            }
            else if (!string.IsNullOrEmpty(_lastAiStatus))
            {
                GUILayout.Label(_lastAiStatus);
            }

            GUILayout.EndVertical();
            verticalOpen = false;
        }
        catch (Exception ex)
        {
            VitalSurgeryPlugin.Log?.LogError($"[SelfTest] Failed to draw AI bleed-black button: {ex}");
        }
        finally
        {
            GUI.enabled = previousEnabled;
            if (verticalOpen)
            {
                GUILayout.EndVertical();
            }
        }
    }

    public static bool IsVerboseLoggingEnabled()
    {
        return VitalSurgeryPlugin.PluginConfig?.VerboseDiagnosticLogging.Value == true;
    }

    public static void LogVerbose(string message)
    {
        if (!IsVerboseLoggingEnabled())
        {
            return;
        }

        VitalSurgeryPlugin.Log?.LogInfo($"[Verbose] {message}");
    }

    public static void LogVerboseThrottled(string throttleKey, string message)
    {
        if (!IsVerboseLoggingEnabled())
        {
            return;
        }

        float now = Time.realtimeSinceStartup;
        if (LastVerboseLogTimes.TryGetValue(throttleKey, out float lastTime) &&
            now - lastTime < VerboseThrottleSeconds)
        {
            return;
        }

        LastVerboseLogTimes[throttleKey] = now;
        VitalSurgeryPlugin.Log?.LogInfo($"[Verbose] {message}");
    }

    private static void ResetStaleStatusIfRaidChanged(ActiveHealthController? currentController)
    {
        if (currentController == null)
        {
            _lastPlayerStatus = string.Empty;
            _lastAiStatus = string.Empty;
            _lastRaidController = null;
            return;
        }

        if (_lastRaidController == null ||
            !_lastRaidController.TryGetTarget(out ActiveHealthController? previousController) ||
            !ReferenceEquals(previousController, currentController))
        {
            _lastPlayerStatus = string.Empty;
            _lastAiStatus = string.Empty;
            _lastRaidController = new WeakReference<ActiveHealthController>(currentController);
        }
    }

    private static bool TryGetRaidContext(
        out GameWorld? gameWorld,
        out Player? mainPlayer,
        out ActiveHealthController? playerHealth)
    {
        gameWorld = null;
        mainPlayer = null;
        playerHealth = null;

        if (!Singleton<GameWorld>.Instantiated)
        {
            return false;
        }

        GameWorld? world = Singleton<GameWorld>.Instance;
        if (world == null || string.Equals(world.GetType().Name, "HideoutGameWorld", StringComparison.Ordinal))
        {
            return false;
        }

        Player? player = world.MainPlayer;
        if (player == null || player is HideoutPlayer)
        {
            return false;
        }

        ActiveHealthController? health = player.ActiveHealthController;
        if (health == null || !((IHealthController)health).IsAlive)
        {
            return false;
        }

        gameWorld = world;
        mainPlayer = player;
        playerHealth = health;
        return true;
    }

    private static string BleedBlackPlayerPart(ActiveHealthController playerHealth, EBodyPart bodyPart)
    {
        IHealthController healthView = playerHealth;
        if (!healthView.IsAlive)
        {
            string deadMsg = $"Skipped Player {bodyPart}: player is not alive.";
            VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {deadMsg}");
            return deadMsg;
        }

        if (healthView.IsBodyPartDestroyed(bodyPart))
        {
            string alreadyMsg = $"Player {bodyPart} is already blacked.";
            VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {alreadyMsg}");
            return alreadyMsg;
        }

        BleedBlackBodyPart(playerHealth, bodyPart);

        ValueStruct afterHealth = healthView.GetBodyPartHealth(bodyPart, rounded: false);
        bool destroyed = healthView.IsBodyPartDestroyed(bodyPart);
        string msg =
            $"Player {bodyPart} bleed-blacked (HP {afterHealth.Current:0.#}/{afterHealth.Maximum:0.#}, Destroyed={destroyed}, Alive={healthView.IsAlive}).";
        VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {msg}");
        return msg;
    }

    private static string BleedBlackNearestAiVitals(GameWorld gameWorld, Player mainPlayer)
    {
        List<Player>? alivePlayers = gameWorld.AllAlivePlayersList;
        if (alivePlayers == null || alivePlayers.Count == 0)
        {
            const string emptyMsg = "No alive players found in raid.";
            VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {emptyMsg}");
            return emptyMsg;
        }

        Player? nearestBot = null;
        ActiveHealthController? nearestHealth = null;
        float bestSqrDistance = float.MaxValue;
        Vector3 playerPos = mainPlayer.Position;

        foreach (Player? candidate in alivePlayers)
        {
            if (candidate == null || candidate == mainPlayer || candidate.IsYourPlayer)
            {
                continue;
            }

            if (candidate.AIData == null || !candidate.AIData.IsAI)
            {
                continue;
            }

            ActiveHealthController? candidateHealth = candidate.ActiveHealthController;
            if (candidateHealth == null || !((IHealthController)candidateHealth).IsAlive)
            {
                continue;
            }

            float sqrDist = (candidate.Position - playerPos).sqrMagnitude;
            if (sqrDist < bestSqrDistance)
            {
                bestSqrDistance = sqrDist;
                nearestBot = candidate;
                nearestHealth = candidateHealth;
            }
        }

        if (nearestBot == null || nearestHealth == null)
        {
            const string noneMsg = "No alive AI bots found in raid.";
            VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {noneMsg}");
            return noneMsg;
        }

        bool headApplied = TryBleedBlackIfIntact(nearestHealth, EBodyPart.Head);
        bool chestApplied = TryBleedBlackIfIntact(nearestHealth, EBodyPart.Chest);

        IHealthController botHealthView = nearestHealth;
        string botName = nearestBot.Profile?.Nickname ?? nearestBot.Profile?.Id ?? "AI";
        float distanceMeters = Mathf.Sqrt(bestSqrDistance);
        ValueStruct headHp = botHealthView.GetBodyPartHealth(EBodyPart.Head, rounded: false);
        ValueStruct chestHp = botHealthView.GetBodyPartHealth(EBodyPart.Chest, rounded: false);

        string msg =
            $"AI '{botName}' ({distanceMeters:0.0}m): " +
            $"Head {(headApplied ? "bleed-blacked" : "already blacked")} ({headHp.Current:0.#}/{headHp.Maximum:0.#}), " +
            $"Thorax {(chestApplied ? "bleed-blacked" : "already blacked")} ({chestHp.Current:0.#}/{chestHp.Maximum:0.#}), " +
            $"Alive={botHealthView.IsAlive}.";
        VitalSurgeryPlugin.Log?.LogInfo($"[SelfTest] {msg}");
        return msg;
    }

    private static bool TryBleedBlackIfIntact(ActiveHealthController controller, EBodyPart bodyPart)
    {
        IHealthController healthView = controller;
        if (!healthView.IsAlive || healthView.IsBodyPartDestroyed(bodyPart))
        {
            return false;
        }

        BleedBlackBodyPart(controller, bodyPart);
        return true;
    }

    private static void BleedBlackBodyPart(ActiveHealthController controller, EBodyPart bodyPart)
    {
        ZeroBodyPartHealthForBleed(controller, bodyPart);
        controller.DestroyBodyPart(bodyPart, EDamageType.LightBleeding);
    }

    private static void ZeroBodyPartHealthForBleed(ActiveHealthController controller, EBodyPart bodyPart)
    {
        ValueStruct current = ((IHealthController)controller).GetBodyPartHealth(bodyPart, rounded: false);
        if (current.Current <= 0f)
        {
            return;
        }

        EnsureChangeHealthResolved();
        if (_changeHealthMethod == null || _damageInfoType == null)
        {
            return;
        }

        object? damageInfo = Activator.CreateInstance(_damageInfoType);
        if (damageInfo == null)
        {
            return;
        }

        if (_damageInfoTypeField != null)
        {
            _damageInfoTypeField.SetValue(damageInfo, EDamageType.LightBleeding);
        }

        _changeHealthMethod.Invoke(controller, new object[] { bodyPart, -current.Current, damageInfo });
    }

    private static void EnsureChangeHealthResolved()
    {
        if (_changeHealthResolved)
        {
            return;
        }

        _changeHealthResolved = true;

        foreach (MethodInfo method in typeof(ActiveHealthController).GetMethods(
                     BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic))
        {
            if (method.Name != nameof(ActiveHealthController.ChangeHealth))
            {
                continue;
            }

            ParameterInfo[] parameters = method.GetParameters();
            if (parameters.Length == 3 &&
                parameters[0].ParameterType == typeof(EBodyPart) &&
                parameters[1].ParameterType == typeof(float) &&
                parameters[2].ParameterType.IsValueType)
            {
                _changeHealthMethod = method;
                _damageInfoType = parameters[2].ParameterType;
                _damageInfoTypeField = AccessTools.Field(_damageInfoType, "DamageType");
                return;
            }
        }

        VitalSurgeryPlugin.Log?.LogWarning(
            "[SelfTest] Could not resolve ActiveHealthController.ChangeHealth; DestroyBodyPart will run without pre-zeroing HP.");
    }
}
