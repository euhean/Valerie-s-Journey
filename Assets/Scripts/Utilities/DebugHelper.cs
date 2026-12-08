using System;
using System.Diagnostics;

/// <summary>
/// Project logging, in three kinds:
/// - LogManager / LogCombat: one line per meaningful event (a scene wired, a state change,
///   a combo completed or broken, the streak changing, a kill). Switched on and off by
///   category in Resources/DebugConfig, and compiled out of release builds.
/// - LogWarning: something is set up wrong. Always shown in the Editor and development builds.
/// - LogError / LogException: always shown, release builds included.
/// Routine events that repeat the same way every second (each beat, each press, each basic hit,
/// each flash) are deliberately not logged.
/// </summary>
public static class DebugHelper
{
    private static DebugConfig config;

    // A missing DebugConfig asset means every category is on.
    private static DebugConfig Config
    {
        get
        {
            if (config == null) config = UnityEngine.Resources.Load<DebugConfig>("DebugConfig");
            return config;
        }
    }

    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void LogManager(string message)
    {
        if (Config == null || Config.enableManagerLogs) UnityEngine.Debug.Log("[Manager] " + message);
    }

    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void LogCombat(string message)
    {
        if (Config == null || Config.enableCombatLogs) UnityEngine.Debug.Log("[Combat] " + message);
    }

    [Conditional("UNITY_EDITOR"), Conditional("DEVELOPMENT_BUILD")]
    public static void LogWarning(string message) => UnityEngine.Debug.LogWarning(message);

    public static void LogError(string message) => UnityEngine.Debug.LogError(message);

    public static void LogException(Exception ex) => UnityEngine.Debug.LogException(ex);
}
