using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>
/// Owns attack timing: judges each press against the beat, keeps the combo and the
/// streak, and opens/closes the weapon's attack window. The Weapon only detects hits.
///
/// Combo: on-beat hits on consecutive beats. The ComboLength-th (4th) is a strong attack and
/// completes the combo. Skipping a beat or pressing off the beat sends it back to 0.
/// Streak: the number of combos completed without breaking it. Every hit, basic or strong,
/// deals (1 + streak) times its damage. Taking damage, pressing off the beat, or going
/// StreakTimeoutBeats (8) beats without completing the next combo resets it.
/// </summary>
public class PlayerAttackController : MonoBehaviour
{
    #region Inspector
    [Header("Manager Refs (wired by GameManager.RegisterPlayer)")]
    public TimeManager timeManager; // queried for on-beat judgement

    [Header("Configs (ScriptableObjects)")]
    public CombatConfig combatConfig; // comboLength, attackWindow
    public BeatConfig beatConfig;     // combo and streak reset rules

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
    [Tooltip("The player's sprite is scaled by this factor while a strong attack window is open. Visual only: colliders and the weapon keep their size.")]
    public float strongAttackScale = 2f;
    #endregion

    #region Private State
    private Entity owner;
    private Coroutine attackRoutine; // non-null while an attack window is open
    private bool isAimLocked = false;
    private BoxCollider2D bodyCollider;

    // What the strong-attack enlargement changed, so it can be put back exactly.
    private struct PoseBeforeStrongAttack
    {
        public Vector3 scale;
        public Vector2 bodySize, bodyOffset;
        public Vector3 weaponScale, weaponPosition;
    }
    private PoseBeforeStrongAttack? poseBeforeStrongAttack; // set while a strong attack has enlarged the player

    private bool isPaused = false; // true outside GameState.Gameplay
    private int latestBeat = -1;   // index of the last beat that played
    private int pausedAtBeat = -1;

    private double lastPressDSP = -9999.0;

    private int comboProgress = 0;     // on-beat hits in the current combo, 0..ComboLength-1
    private int lastOnBeatIndex = -1;  // beat the latest on-beat press counted for
    private int completedCombos = 0;   // the streak
    private int lastComboBeat = -1;    // beat on which the latest combo was completed

    /// <summary>Damage factor for the next hit: ×1 without a streak, +1 per completed combo.</summary>
    public int DamageMultiplier => 1 + completedCombos;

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
    private int ComboLength => combatConfig != null ? combatConfig.comboLength : GameConstants.COMBO_STREAK_FOR_STRONG;
    private int InactivityBeats => beatConfig != null ? beatConfig.resetOnInactivityBeats : 0;
    private bool ResetOnOffBeat => beatConfig == null || beatConfig.resetOnOffBeat;
    private int StreakTimeoutBeats => beatConfig != null ? beatConfig.streakTimeoutBeats : 8;
    #endregion

    #region Unity Lifecycle
    private void Awake()
    {
        owner = GetComponent<Entity>();
        bodyCollider = GetComponent<BoxCollider2D>();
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

    #region Input, Combo & Streak
    private void HandleBeat(BeatTickEvent e)
    {
        latestBeat = e.beatIndex;
        if (isPaused) return;

        // When beat N ticks, the on-beat window of beat N-1 has closed (N's is still open),
        // so N-1 is the latest beat that can no longer be hit, and N the earliest that still can.
        int lastClosedBeat = e.beatIndex - 1;

        if (comboProgress > 0 && InactivityBeats > 0 && lastClosedBeat - lastOnBeatIndex >= InactivityBeats)
            ResetCombo("skipped a beat");

        ExpireStreakIfDue(e.beatIndex);
    }

    private void HandleBasicPressed(BasicPressedEvent e)
    {
        if (isPaused || !owner.IsAlive || !owner.IsOnDuty) return;
        if (attackRoutine != null) return; // respect the current attack window
        if (e.dspTime - lastPressDSP < attackCooldown) return; // basic anti-spam
        lastPressDSP = e.dspTime;

        bool onBeat = timeManager.TryGetBeatAt(e.dspTime, out int beatIndex);
        bool isStrong = false;

        if (onBeat)
        {
            ExpireStreakIfDue(beatIndex); // a press counted for a beat past the deadline is too late
            if (beatIndex != lastOnBeatIndex) // a second press on the same beat adds nothing
                isStrong = AdvanceCombo(beatIndex);
        }
        else if (ResetOnOffBeat)
        {
            ResetCombo("off-beat");
            ResetStreak("off-beat");
        }

        // Taken before a strong hit raises the streak: the new multiplier applies from the next hit.
        int damageMultiplier = DamageMultiplier;
        if (isStrong) CompleteCombo(beatIndex);

        attackRoutine = StartCoroutine(DoAttackWindow(onBeat, onBeat ? beatIndex : -1, isStrong, damageMultiplier));
    }

    /// <summary>Counts an on-beat hit; returns true when it completes the combo (a strong attack).</summary>
    private bool AdvanceCombo(int beatIndex)
    {
        int skippedBeats = beatIndex - lastOnBeatIndex - 1;
        bool comboBroken = InactivityBeats > 0 && skippedBeats >= InactivityBeats;
        lastOnBeatIndex = beatIndex;

        SetComboProgress(comboBroken ? 1 : comboProgress + 1);
        return comboProgress >= ComboLength;
    }

    private void CompleteCombo(int beatIndex)
    {
        SetComboProgress(0); // the strong attack spends the combo
        lastComboBeat = beatIndex;
        SetCompletedCombos(completedCombos + 1);
        DebugHelper.LogCombat($"Combo complete on beat {beatIndex}: streak {completedCombos}, next hits ×{DamageMultiplier}");
    }

    /// <summary>
    /// Resets the streak when a combo completed on beatIndex would come too late: the next
    /// combo must be completed at most StreakTimeoutBeats beats after the previous one.
    /// </summary>
    private void ExpireStreakIfDue(int beatIndex)
    {
        if (completedCombos > 0 && beatIndex - lastComboBeat > StreakTimeoutBeats)
            ResetStreak($"no combo within {StreakTimeoutBeats} beats");
    }

    private void SetComboProgress(int value)
    {
        if (comboProgress == value) return;
        comboProgress = value;
        EventBus.Instance.Publish(new ComboChangedEvent { progress = value, length = ComboLength });
    }

    private void SetCompletedCombos(int value)
    {
        if (completedCombos == value) return;
        completedCombos = value;
        EventBus.Instance.Publish(new StreakChangedEvent { completedCombos = value, damageMultiplier = DamageMultiplier });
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
        if (lastComboBeat >= 0) lastComboBeat += beats;
    }
    #endregion

    #region Attack Window
    private IEnumerator DoAttackWindow(bool onBeat, int beatIndex, bool isStrong, int damageMultiplier)
    {
        // GDD: a strong attack cannot be redirected after it triggers; a basic one can.
        isAimLocked = isStrong;
        if (isStrong) EnlargeForStrongAttack();
        weapon.OpenAttackWindow(isStrong, onBeat, damageMultiplier);
        EventBus.Instance.Publish(new AttackStartedEvent
        {
            attacker  = owner,
            isStrong  = isStrong,
            onBeat    = onBeat,
            beatIndex = beatIndex,
            damageMultiplier = damageMultiplier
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
        RestoreAfterStrongAttack();
    }

    /// <summary>
    /// Grows the player's sprite. Scaling the transform also scales everything under it, so the
    /// body collider and the weapon (sprite and hitbox) are shrunk by the same factor: they keep
    /// their size and position in the world, and only the look changes.
    /// </summary>
    private void EnlargeForStrongAttack()
    {
        Transform weaponTransform = weapon.transform;
        poseBeforeStrongAttack = new PoseBeforeStrongAttack
        {
            scale          = transform.localScale,
            bodySize       = bodyCollider.size,
            bodyOffset     = bodyCollider.offset,
            weaponScale    = weaponTransform.localScale,
            weaponPosition = weaponTransform.localPosition
        };

        float factor = strongAttackScale;
        transform.localScale *= factor;
        bodyCollider.size /= factor;
        bodyCollider.offset /= factor;
        weaponTransform.localScale /= factor;
        weaponTransform.localPosition /= factor;
    }

    private void RestoreAfterStrongAttack()
    {
        if (!poseBeforeStrongAttack.HasValue) return;
        PoseBeforeStrongAttack pose = poseBeforeStrongAttack.Value;
        poseBeforeStrongAttack = null;

        transform.localScale = pose.scale;
        bodyCollider.size = pose.bodySize;
        bodyCollider.offset = pose.bodyOffset;
        if (weapon != null) // already destroyed when this runs during a scene unload
        {
            weapon.transform.localScale = pose.weaponScale;
            weapon.transform.localPosition = pose.weaponPosition;
        }
    }

    /// <summary>Ends the streak (the damage multiplier goes back to ×1). The combo in progress is kept.</summary>
    public void ResetStreak(string reason)
    {
        if (completedCombos != 0) DebugHelper.LogCombat($"Streak lost ({reason}): ×{DamageMultiplier} → ×1");
        SetCompletedCombos(0);
    }

    private void ResetCombo(string reason)
    {
        if (comboProgress != 0) DebugHelper.LogCombat($"Combo broken at {comboProgress}/{ComboLength} ({reason})");
        SetComboProgress(0);
    }
    #endregion
}
