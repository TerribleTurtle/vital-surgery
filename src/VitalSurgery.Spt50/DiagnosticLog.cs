using System;
using System.Collections.Generic;
using UnityEngine;

namespace VitalSurgery.Spt50;

/// <summary>
/// Throttled verbose diagnostic logging gated behind the F12 Advanced Verbose Diagnostic Logging toggle.
/// </summary>
internal static class DiagnosticLog
{
    private const float VerboseThrottleSeconds = 2.0f;

    private static readonly Dictionary<string, float> LastVerboseLogTimes = new(StringComparer.Ordinal);

    public static bool IsVerboseEnabled()
    {
        return VitalSurgeryPlugin.PluginConfig?.VerboseDiagnosticLogging.Value == true;
    }

    public static void LogVerbose(string message)
    {
        if (!IsVerboseEnabled())
        {
            return;
        }

        VitalSurgeryPlugin.PluginLog?.LogInfo($"[Verbose] {message}");
    }

    public static void LogVerboseThrottled(string throttleKey, string message)
    {
        if (!IsVerboseEnabled())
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

    public static void Reset()
    {
        LastVerboseLogTimes.Clear();
    }
}
