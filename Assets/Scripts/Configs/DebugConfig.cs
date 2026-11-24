using UnityEngine;

/// <summary>
/// Log categories for the Editor and development builds. Load path: Resources/DebugConfig.
/// Warnings and errors are always shown.
/// </summary>
[CreateAssetMenu(fileName = "DebugConfig", menuName = "Config/Debug", order = 99)]
public class DebugConfig : ScriptableObject
{
    [Tooltip("Scene wiring, game state changes, spawns, death and restart")]
    public bool enableManagerLogs = true;

    [Tooltip("Combos completed or broken, streak changes, strong hits, kills, damage taken")]
    public bool enableCombatLogs = true;
}
