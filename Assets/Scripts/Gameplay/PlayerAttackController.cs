using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Owns attack timing: judges each press against the beat, applies the combo rules,
/// and opens/closes the weapon's attack window. The Weapon only detects hits.
/// </summary>
public class PlayerAttackController : MonoBehaviour
{
    #region Inspector
    [Header("Manager Refs (wired by GameManager.RegisterPlayer)")]
    public TimeManager timeManager; // queried for on-beat judgement

    [Header("Configs (ScriptableObjects)")]
    public CombatConfig combatConfig; // comboStreak, attackWindow
    public BeatConfig beatConfig;     // reset policies

    [Header("Weapon (child of the player)")]
    public Weapon weapon;

    [Header("Cooldowns")]
    [Tooltip("Seconds between button presses being accepted (prevents button mashing spam)")]
    public float attackCooldown = 0.15f;

    [Header("Attack Window Auto-Tune")]
    [Tooltip("Derive the attack window from the tempo instead of CombatConfig.attackWindow.")]
    public bool scaleAttackWindowWithTempo = true;
    [Tooltip("Shortest window the tempo can produce.")]
    public float minScaledWindow = 0.18f;
    [Tooltip("Longest window the tempo can produce.")]
    public float maxScaledWindow = 0.28f;
    [Tooltip("Seconds kept free between the end of the window and the next beat's on-beat window, to re-aim.")]
    public float reactionBuffer = 0.08f;

    [Header("Strong Attack Feedback")]
    [Tooltip("The player is scaled by this factor while a strong attack window is open.")]
    public float strongAttackScale = 2f;
    #endregion

    #region Private State
    private Entity owner;
    private Coroutine attackRoutine; // non-null while an attack window is open
    private bool isAimLocked = false;
    private Vector3? scaleBeforeStrongAttack; // set while a strong attack has enlarged the player

    private bool isPaused = false; // true outside GameState.Gameplay
    private int latestBeat = -1;   // index of the last beat that played
    private int pausedAtBeat = -1;

    private double lastPressDSP = -9999.0;
    private int onBeatStreak = 0;
    private int lastOnBeatIndex = -1; // beat index of the latest on-beat press

    /// <summary>
    /// How long an attack window stays open. Presses are ignored while it is open, so with the
    /// tempo option it ends before the next beat's on-beat window opens, minus a reaction buffer:
    /// a long window at a fast tempo would swallow the next on-beat press and break the combo.
    /// </summary>
    private float AttackWindow
    {
        get
        {
            if (!scaleAttackWindowWithTempo)
                return combatConfig != null ? combatConfig.attackWindow : GameConstants.ATTACK_VISUAL_DURATION;

            float untilNextOnBeatWindow = (float)timeManager.SecondsPerBeat - 2f * timeManager.OnBeatWindow;
            return Mathf.Clamp(untilNextOnBeatWindow - reactionBuffer, minScaledWindow, maxScaledWindow);
        }
    }
    private int ComboStreak => combatConfig != null ? combatConfig.comboStreak : GameConstants.COMBO_STREAK_FOR_STRONG;
    private int InactivityBeats => beatConfig != null ? beatConfig.resetOnInactivityBeats : 0;
    private bool ResetOnOffBeat => beatConfig == null || beatConfig.resetOnOffBeat;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        owner = GetComponent<Entity>();
    }

    // The EventBus always exists, so subscribing here needs no manager reference
    // and works the same for a player placed in the scene or spawned at runtime.
    private void OnEnable()
    {
        EventBus.Instance.Subscribe<BasicPressedEvent>(HandleBasicPressed);
        EventBus.Instance.Subscribe<BeatTickEvent>(HandleBeat);
        EventBus.Instance.Subscribe<GameStateChangedEvent>(HandleGameStateChanged);
    }

    private void OnDisable()
    {
        EventBus.Instance.Unsubscribe<BasicPressedEvent>(HandleBasicPressed);
        EventBus.Instance.Unsubscribe<BeatTickEvent>(HandleBeat);
        EventBus.Instance.Unsubscribe<GameStateChangedEvent>(HandleGameStateChanged);
        AbortAttack(); // Unity stops our coroutines on disable; don't leave a window open
    }
    #endregion

    #region Input & Combo
    // Combo rules, counted in beat indices:
    // - An on-beat press extends the streak. Reaching ComboStreak makes that attack strong.
    // - Skipping InactivityBeats or more beats between on-beat presses restarts the streak.
    // - An off-beat press still attacks, and resets the streak when ResetOnOffBeat is set.

    private void HandleBeat(BeatTickEvent e)
    {
        latestBeat = e.beatIndex;
        if (isPaused) return;

        if (onBeatStreak == 0 || InactivityBeats <= 0) return;

        // When beat N ticks, the window of beat N-1 has closed (the window of N is still open).
        int missedBeats = (e.beatIndex - 1) - lastOnBeatIndex;
        if (missedBeats >= InactivityBeats) ResetCombo("inactivity");
    }

    private void HandleBasicPressed(BasicPressedEvent e)
    {
        if (isPaused || !owner.IsAlive || !owner.IsOnDuty) return;
        if (attackRoutine != null) return; // respect the current attack window
        if (e.dspTime - lastPressDSP < attackCooldown) return; // basic anti-spam
        lastPressDSP = e.dspTime;

        bool onBeat = timeManager.TryGetBeatAt(e.dspTime, out int beatIndex);
        bool isStrong = false;

        if (onBeat && beatIndex != lastOnBeatIndex) // a second press on the same beat adds nothing
        {
            int missedBeats = beatIndex - lastOnBeatIndex - 1;
            bool streakBroken = InactivityBeats > 0 && missedBeats >= InactivityBeats;

            lastOnBeatIndex = beatIndex;
            SetStreak(streakBroken ? 1 : onBeatStreak + 1);

            if (onBeatStreak >= ComboStreak)
            {
                isStrong = true;
                SetStreak(0); // the strong attack spends the combo
            }
        }
        else if (!onBeat && ResetOnOffBeat)
        {
            ResetCombo("off-beat");
        }

        attackRoutine = StartCoroutine(DoAttackWindow(onBeat, onBeat ? beatIndex : -1, isStrong));
    }

    private void SetStreak(int value)
    {
        if (onBeatStreak == value) return;
        onBeatStreak = value;
        EventBus.Instance.Publish(new ComboChangedEvent { streak = value, streakForStrong = ComboStreak });
    }
    #endregion

    #region Pause
    // Outside Gameplay presses are ignored and the open attack is cancelled. The metronome
    // keeps playing (it runs on the audio clock), so the beats that pass while paused are
    // added to the stored beat numbers on resume: a pause doesn't count as skipped beats.
    private void HandleGameStateChanged(GameStateChangedEvent e)
    {
        bool pause = e.to != GameManager.GameState.Gameplay;
        if (pause == isPaused) return;
        isPaused = pause;

        if (isPaused)
        {
            AbortAttack();
            pausedAtBeat = latestBeat;
        }
        else
        {
            SkipPausedBeats(latestBeat - pausedAtBeat);
        }
    }

    private void SkipPausedBeats(int beats)
    {
        if (lastOnBeatIndex >= 0) lastOnBeatIndex += beats;
    }
    #endregion

    #region Attack Window
    private IEnumerator DoAttackWindow(bool onBeat, int beatIndex, bool isStrong)
    {
        // GDD: a strong attack cannot be redirected after it triggers; a basic one can.
        isAimLocked = isStrong;
        if (isStrong)
        {
            scaleBeforeStrongAttack = transform.localScale;
            transform.localScale *= strongAttackScale;
        }
        weapon.OpenAttackWindow(isStrong, onBeat);
        EventBus.Instance.Publish(new AttackStartedEvent
        {
            attacker  = owner,
            isStrong  = isStrong,
            onBeat    = onBeat,
            beatIndex = beatIndex
        });

        yield return new WaitForSeconds(AttackWindow);

        IReadOnlyList<Entity> hits = weapon.CloseAttackWindow();
        EndWindow();

        EventBus.Instance.Publish(new AttackResolved(
            attacker: owner,
            success: hits.Count > 0,
            isStrong: isStrong,
            onBeat: onBeat,
            hitTargets: hits,
            dspTime: AudioSettings.dspTime
        ));
    }
    #endregion

    #region Public API
    /// <summary>Movement/aim code asks this before steering the weapon.</summary>
    public bool IsAimLocked() => isAimLocked;

    /// <summary>Cancels the open attack window, if any. No AttackResolved is published for it.</summary>
    public void AbortAttack()
    {
        if (attackRoutine == null) return;

        StopCoroutine(attackRoutine);
        EndWindow();
        if (weapon != null) weapon.CloseAttackWindow(); // the weapon may already be destroyed on scene unload
    }

    // Shared by the normal end of a window and an abort, so neither can leave the aim locked
    // or the player enlarged.
    private void EndWindow()
    {
        attackRoutine = null;
        isAimLocked = false;
        if (scaleBeforeStrongAttack.HasValue)
        {
            transform.localScale = scaleBeforeStrongAttack.Value;
            scaleBeforeStrongAttack = null;
        }
    }

    public void ResetCombo(string reason)
    {
        if (onBeatStreak != 0) DebugHelper.LogCombat($"[PAC] Combo reset ({reason}).");
        SetStreak(0);
    }
    #endregion
}
