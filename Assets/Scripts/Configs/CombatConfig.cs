// Assets/Scripts/Configs/CombatConfig.cs
using UnityEngine;
using UnityEngine.Serialization;

[CreateAssetMenu(fileName = "CombatConfig", menuName = "Config/Combat", order = 0)]
public class CombatConfig : ScriptableObject
{
    [Header("Damage")]
    public float basicDamage = 5f;
    public float strongDamage = 20f;

    [Header("Combo")]
    [Tooltip("On-beat hits in a combo; the last one is the strong attack")]
    [FormerlySerializedAs("comboStreak")]
    public int comboLength = 4;
    
    [Header("Attack Window (seconds)")]
    public float attackWindow = 0.25f;
}