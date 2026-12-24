using System;
using System.Collections.Generic;
using BepInEx.Configuration;
using Comfort.Common;
using EFT;
using EFT.Ballistics;
using EFT.HealthSystem;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using UnityEngine;

namespace VitalSurgery.Spt50;

/// <summary>
/// In-raid F12 Advanced self-test actions and throttled verbose diagnostic logging.
/// Has zero gameplay effect unless the player explicitly clicks an Advanced button or enables verbose logging.
/// </summary>
internal static class SelfTestHelper
{
    private const float VerboseThrottleSeconds = 2.0f;

    private static readonly Dictionary<string, float> LastVerboseLogTimes = new(StringComparer.Ordinal);

    private static string _lastPlayerStatus = string.Empty;
    private static string _lastAiStatus = string.Empty;
    private static nint _lastRaidControllerPtr;
    private static Il2CppReferenceArray<GUILayoutOption>? _expandWidthOption;

    public static void ResetRaidState()
    {
        _lastPlayerStatus = string.Empty;
        _lastAiStatus = string.Empty;
        _lastRaidControllerPtr = IntPtr.Zero;
    }

    public static void ResetAllState()
    {
        ResetRaidState();
        LastVerboseLogTimes.Clear();
        _expandWidthOption = null;
    }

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

            Il2CppReferenceArray<GUILayoutOption> expandWidth = CreateExpandWidthOption();

            if (GUILayout.Button("Head", expandWidth) && inRaid && playerHealth != null)
            {
                _lastPlayerStatus = BleedBlackPlayerPart(playerHealth, EBodyPart.Head);
            }

            if (GUILayout.Button("Thorax", expandWidth) && inRaid && playerHealth != null)
            {
                _lastPlayerStatus = BleedBlackPlayerPart(playerHealth, EBodyPart.Chest);
            }

            if (GUILayout.Button("LeftArm", expandWidth) && inRaid && playerHealth != null)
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
            VitalSurgeryPlugin.PluginLog?.LogError($"[SelfTest] Failed to draw player bleed-black buttons: {ex}");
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

            Il2CppReferenceArray<GUILayoutOption> expandWidth = CreateExpandWidthOption();

            if (GUILayout.Button("Bleed-Black Nearest AI Bot (Head & Thorax)", expandWidth) &&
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
            VitalSurgeryPlugin.PluginLog?.LogError($"[SelfTest] Failed to draw AI bleed-black button: {ex}");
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

        VitalSurgeryPlugin.PluginLog?.LogInfo($"[Verbose] {message}");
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
        VitalSurgeryPlugin.PluginLog?.LogInfo($"[Verbose] {message}");
    }

    private static Il2CppReferenceArray<GUILayoutOption> CreateExpandWidthOption()
    {
        if (_expandWidthOption == null || _expandWidthOption.WasCollected)
        {
            _expandWidthOption = new Il2CppReferenceArray<GUILayoutOption>(new[] { GUILayout.ExpandWidth(true) });
        }

        return _expandWidthOption;
    }

    private static void ResetStaleStatusIfRaidChanged(ActiveHealthController? currentController)
    {
        if (currentController == null || currentController.WasCollected || currentController.Pointer == IntPtr.Zero)
        {
            ResetRaidState();
            return;
        }

        if (_lastRaidControllerPtr != currentController.Pointer)
        {
            _lastPlayerStatus = string.Empty;
            _lastAiStatus = string.Empty;
            _lastRaidControllerPtr = currentController.Pointer;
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
        if (world == null || world.TryCast<HideoutGameWorld>() != null)
        {
            return false;
        }

        Player? player = world.MainPlayer;
        if (player == null || player.TryCast<HideoutPlayer>() != null)
        {
            return false;
        }

        ActiveHealthController? health = player.ActiveHealthController;
        if (health == null || !health.IsAlive)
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
        if (!playerHealth.IsAlive)
        {
            string deadMsg = $"Skipped Player {bodyPart}: player is not alive.";
            VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {deadMsg}");
            return deadMsg;
        }

        if (playerHealth.IsBodyPartDestroyed(bodyPart))
        {
            string alreadyMsg = $"Player {bodyPart} is already blacked.";
            VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {alreadyMsg}");
            return alreadyMsg;
        }

        BleedBlackBodyPart(playerHealth, bodyPart);

        ValueStruct afterHealth = playerHealth.GetBodyPartHealth(bodyPart, rounded: false);
        bool destroyed = playerHealth.IsBodyPartDestroyed(bodyPart);
        string msg =
            $"Player {bodyPart} bleed-blacked (HP {afterHealth.Current:0.#}/{afterHealth.Maximum:0.#}, Destroyed={destroyed}, Alive={playerHealth.IsAlive}).";
        VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {msg}");
        return msg;
    }

    private static string BleedBlackNearestAiVitals(GameWorld gameWorld, Player mainPlayer)
    {
        Il2CppSystem.Collections.Generic.List<Player>? alivePlayers = gameWorld.AllAlivePlayersList;
        if (alivePlayers == null || alivePlayers.Count == 0)
        {
            const string emptyMsg = "No alive players found in raid.";
            VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {emptyMsg}");
            return emptyMsg;
        }

        Player? nearestBot = null;
        ActiveHealthController? nearestHealth = null;
        float bestSqrDistance = float.MaxValue;
        Vector3 playerPos = mainPlayer.Position;

        int count = alivePlayers.Count;
        for (int i = 0; i < count; i++)
        {
            Player? candidate = alivePlayers[i];
            if (candidate == null || candidate == mainPlayer || candidate.IsYourPlayer)
            {
                continue;
            }

            if (candidate.AIData == null || !candidate.AIData.IsAI)
            {
                continue;
            }

            ActiveHealthController? candidateHealth = candidate.ActiveHealthController;
            if (candidateHealth == null || !candidateHealth.IsAlive)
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
            VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {noneMsg}");
            return noneMsg;
        }

        bool headApplied = TryBleedBlackIfIntact(nearestHealth, EBodyPart.Head);
        bool chestApplied = TryBleedBlackIfIntact(nearestHealth, EBodyPart.Chest);

        Profile? botProfile = nearestBot.Profile;
        string botName = botProfile?.Nickname ?? botProfile?.Id ?? "AI";
        float distanceMeters = Mathf.Sqrt(bestSqrDistance);
        ValueStruct headHp = nearestHealth.GetBodyPartHealth(EBodyPart.Head, rounded: false);
        ValueStruct chestHp = nearestHealth.GetBodyPartHealth(EBodyPart.Chest, rounded: false);

        string msg =
            $"AI '{botName}' ({distanceMeters:0.0}m): " +
            $"Head {(headApplied ? "bleed-blacked" : "already blacked")} ({headHp.Current:0.#}/{headHp.Maximum:0.#}), " +
            $"Thorax {(chestApplied ? "bleed-blacked" : "already blacked")} ({chestHp.Current:0.#}/{chestHp.Maximum:0.#}), " +
            $"Alive={nearestHealth.IsAlive}.";
        VitalSurgeryPlugin.PluginLog?.LogInfo($"[SelfTest] {msg}");
        return msg;
    }

    private static bool TryBleedBlackIfIntact(ActiveHealthController controller, EBodyPart bodyPart)
    {
        if (!controller.IsAlive || controller.IsBodyPartDestroyed(bodyPart))
        {
            return false;
        }

        BleedBlackBodyPart(controller, bodyPart);
        return true;
    }

    private static void BleedBlackBodyPart(ActiveHealthController controller, EBodyPart bodyPart)
    {
        ValueStruct current = controller.GetBodyPartHealth(bodyPart, rounded: false);
        if (current.Current > 0f)
        {
            DamageInfo damageInfo = new()
            {
                DamageType = EDamageType.LightBleeding
            };
            controller.ChangeHealth(bodyPart, -current.Current, damageInfo);
        }

        controller.DestroyBodyPart(bodyPart, EDamageType.LightBleeding);
    }
}
