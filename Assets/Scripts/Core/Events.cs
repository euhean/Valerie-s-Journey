using System.Collections.Generic;

// ---- Entity lifecycle ----

public class PlayerSpawnedEvent {
    public Player player;
}

public class PlayerDiedEvent {
    public Player player;
}

public class EnemySpawnedEvent {
    public Enemy enemy;
}

// ---- Game flow (published by GameManager) ----

public struct GameStateChangedEvent
{
    public GameManager.GameState from;
    public GameManager.GameState to;
}

// ---- Player requests from the UI (published by UIManager) ----

/// <summary>Play the level again.</summary>
public struct RestartRequestedEvent { }

/// <summary>Quit the game.</summary>
public struct QuitRequestedEvent { }

// ---- Input edges (published by InputManager) ----

/// <summary>The basic-action button went down. dspTime is the audio clock at the press.</summary>
public struct BasicPressedEvent
{
    public double dspTime;
}

public struct SubmitPressedEvent { }
public struct CancelPressedEvent { }

// ---- Tempo (published by TimeManager) ----

/// <summary>One metronome beat. dspTime is the beat's scheduled time on the audio clock.</summary>
public struct BeatTickEvent
{
    public int beatIndex;
    public double dspTime;
    public float onBeatWindow; // a press within ± this many seconds of dspTime counts for this beat
}

// ---- Combat ----

/// <summary>
/// An attack window just opened (the press was accepted). Subscribe for swing
/// animation, swing sound and beat feedback.
/// </summary>
public struct AttackStartedEvent
{
    public Entity attacker;
    public bool   isStrong;
    public bool   onBeat;
    public int    beatIndex;        // the beat the press counted for; -1 when off the beat
    public int    damageMultiplier; // streak multiplier applied to this attack's hits
}

/// <summary>Combo progress changed: on-beat hits so far out of `length`. 0 = reset or completed.</summary>
public struct ComboChangedEvent
{
    public int progress;
    public int length;
}

/// <summary>The streak changed: combos completed in a row, and the damage multiplier it gives.</summary>
public struct StreakChangedEvent
{
    public int completedCombos;
    public int damageMultiplier;
}

/// <summary>
/// Fired once per swing when its attack window closes, with everything the swing hit.
/// Subscribe for scoring and swing-level effects.
/// </summary>
public struct AttackResolved
{
    public Entity attacker;
    public bool   success;
    public bool   isStrong;
    public bool   onBeat;
    public IReadOnlyList<Entity> hitTargets;
    public double dspTime;

    public AttackResolved(Entity attacker, bool success, bool isStrong, bool onBeat, IReadOnlyList<Entity> hitTargets, double dspTime)
    {
        this.attacker   = attacker;
        this.success    = success;
        this.isStrong   = isStrong;
        this.onBeat     = onBeat;
        this.hitTargets = hitTargets;
        this.dspTime    = dspTime;
    }
}

/// <summary>
/// Fired at the moment of impact, once per target. A swing that hits N targets
/// produces N DamageApplied and then one AttackResolved.
/// </summary>
public struct DamageApplied
{
    public Entity attacker;
    public Entity target;
    public float  amount;
    public bool   killingBlow;
    public bool   isStrong;
    public bool   onBeat;
    public int    damageMultiplier; // streak multiplier already included in amount

    public DamageApplied(Entity attacker, Entity target, float amount, bool killingBlow, bool isStrong, bool onBeat, int damageMultiplier)
    {
        this.attacker         = attacker;
        this.target           = target;
        this.amount           = amount;
        this.killingBlow      = killingBlow;
        this.isStrong         = isStrong;
        this.onBeat           = onBeat;
        this.damageMultiplier = damageMultiplier;
    }
}