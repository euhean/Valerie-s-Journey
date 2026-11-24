// Assets/Scripts/Configs/BeatConfig.cs
using UnityEngine;

[CreateAssetMenu(fileName = "BeatConfig", menuName = "Config/Beat", order = 1)]
public class BeatConfig : ScriptableObject
{
    [Tooltip("Half-window in seconds considered 'on beat' (mirrors TimeManager)")]
    public float onBeatWindowSec = 0.07f;

    [Header("Combo Reset Rules")]
    [Tooltip("An off-beat attack resets both the combo and the streak")]
    public bool resetOnOffBeat = true;

    [Tooltip("Skipping this many beats in a row resets the combo (0 = never). 1: every beat must be hit")]
    public int resetOnInactivityBeats = 1;

    [Header("Streak Reset Rules")]
    [Tooltip("The next combo must be completed within this many beats of the previous one, or the streak resets. 8 = two bars of 4/4")]
    public int streakTimeoutBeats = 8;
}