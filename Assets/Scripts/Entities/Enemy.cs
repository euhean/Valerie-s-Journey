using System.Collections;
using UnityEngine;

/// <summary>
/// Basic enemy entity. Static target for testing combat mechanics and beat synchronization.
/// Patrols the player when on-duty and deals melee damage at range.
/// </summary>
public class Enemy : Entity
{
    private static readonly WaitForSeconds waitForTarget = new(1.0f);
    private static readonly WaitForFixedUpdate waitForFixedUpdate = new();
    
    #region Inspector: Visuals
    [Header("Enemy Visual Settings")]
    public Color aliveColor = GameConstants.ENEMY_ALIVE_COLOR;
    public Color deadColor  = GameConstants.ENEMY_DEAD_COLOR;
    public Color hitFlashColor = GameConstants.ENEMY_DAMAGE_FLASH_COLOR; // More noticeable bright yellow
    public float hitFlashDuration = GameConstants.HIT_FLASH_DURATION; // Now 0.2f for longer visibility
    #endregion

    #region Inspector: Patrol / Combat
    [Header("Patrol / Combat")]
    public Player playerTarget;
    public float patrolSpeed   = 0.75f;
    public float attackRange   = 0.6f;
    public float attackDamage  = 8f;
    public float attackCooldown = 2.5f;
    private Coroutine patrolCoroutine;
    private float lastAttackTime = -999f;
    #endregion

    #region Unity Lifecycle
    protected override void Awake()
    {  
        base.Awake();
        gameObject.tag = "Enemy";
        UpdateVisuals();
        SetDutyState(DutyState.OnDuty); // Start enemies on patrol duty
    }

    protected override void Start()
    {
        // CRITICAL: Call base.Start() for proper collider configuration
        base.Start();

        if (SpriteRenderer != null)
            DebugHelper.LogState(() => $"Enemy '{gameObject.name}' using sprite '{SpriteRenderer.sprite?.name ?? "<missing sprite>"}'.");
        else
            DebugHelper.LogState(() => $"Enemy '{gameObject.name}' missing SpriteRenderer reference.");

        // A player registered before this enemy existed; later ones arrive via PlayerSpawnedEvent.
        if (playerTarget == null) playerTarget = GameManager.Instance.MainPlayer;
        StartPatrol();
    }

    private void OnEnable()
    {
        ConfigurePhysicsBody();
        EventBus.Instance.Subscribe<PlayerSpawnedEvent>(OnPlayerSpawned);
        EventBus.Instance.Subscribe<DamageApplied>(OnDamageApplied);
    }

    private void OnDisable()
    {
        EventBus.Instance.Unsubscribe<PlayerSpawnedEvent>(OnPlayerSpawned);
        EventBus.Instance.Unsubscribe<DamageApplied>(OnDamageApplied);
    }
    #endregion

    #region Event Handlers
    private void OnPlayerSpawned(PlayerSpawnedEvent e) => playerTarget = e.player;
    #endregion

    #region Combat / Damage
    // Hit feedback comes from the hit event, which says whether the attack was strong.
    // Guessing it from the amount stopped working once the streak multiplies damage:
    // a basic hit at ×4 deals as much as a strong one.
    private void OnDamageApplied(DamageApplied e)
    {
        if (e.target != this || !IsAlive) return;

        if (e.isStrong)
            AnimationHelper.ShowStrongHitShake(transform, SpriteRenderer, hitFlashColor, hitFlashDuration, this);
        else
            AnimationHelper.ShowHitFlash(SpriteRenderer, hitFlashColor, hitFlashDuration, this);
    }
    #endregion

    #region Duty / Patrol Toggle
    protected override void OnStateChanged(EntityState from, EntityState to)
    {
        UpdateVisuals();
        if (CurrentState == EntityState.Dead)
        {
            StopPatrol();
            DebugHelper.LogState(() => $"{gameObject.name} is now off duty (static)");
            ShowDeathLabel();
        }
    }
    #endregion

    #region Visuals
    private void UpdateVisuals()
    {
        if (SpriteRenderer == null) return;
        AnimationHelper.CancelFlash(SpriteRenderer); // a running hit flash must not restore the old colour
        SpriteRenderer.color = (CurrentState == EntityState.Alive) ? aliveColor : deadColor;
        DebugHelper.LogState(() => $"Enemy '{gameObject.name}' color set to {SpriteRenderer.color} (alive={aliveColor}, dead={deadColor})");
    }

    private void ShowDeathLabel()
    {
        AnimationHelper.ShowDeath(transform.position);
    }
    #endregion

    #region Patrol / Melee
    public void StartPatrol()
    {
        if (patrolCoroutine != null) return;
        patrolCoroutine = StartCoroutine(PatrolRoutine());
    }

    public void StopPatrol()
    {
        if (patrolCoroutine == null) return;
        StopCoroutine(patrolCoroutine);
        patrolCoroutine = null;
    }

    private IEnumerator PatrolRoutine()
    {
        if (Rigidbody == null) yield break;

        while (CurrentDutyState == DutyState.OnDuty && CurrentState == EntityState.Alive)
        {
            // No living target: idle until PlayerSpawnedEvent hands us one.
            if (playerTarget == null || !playerTarget.IsAlive)
            {
                yield return waitForTarget;
                continue;
            }

            Vector2 toTarget = playerTarget.transform.position - transform.position;
            float distance = toTarget.magnitude;

            if (distance > attackRange)
            {
                Vector2 dir = toTarget.normalized;
                Vector2 next = Rigidbody.position + dir * (patrolSpeed * Time.fixedDeltaTime);
                Rigidbody.MovePosition(next);
            }
            else
            {
                TryAttack();
            }

            // MovePosition is applied on the physics step, so the loop runs once per step.
            yield return waitForFixedUpdate;
        }

        patrolCoroutine = null;
    }

    private void TryAttack()
    {
        if (playerTarget == null || !playerTarget.IsAlive) return;

        if (Time.time - lastAttackTime < attackCooldown) return;

        lastAttackTime = Time.time;

        playerTarget.TakeDamage(attackDamage);
        DebugHelper.LogCombat($"{gameObject.name} hit {playerTarget.name} for {attackDamage} damage");

        AnimationHelper.ShowHitFlash(SpriteRenderer, hitFlashColor, hitFlashDuration, this);
    }

    /// <summary>
    /// Configure Rigidbody2D properties when the object becomes active so physics settles after Unity finishes its own initialization.
    /// </summary>
    private void ConfigurePhysicsBody()
    {
        if (Rigidbody != null)
        {
            Rigidbody.bodyType = RigidbodyType2D.Kinematic;
            Rigidbody.linearVelocity = Vector2.zero;
            Rigidbody.angularVelocity = 0f;
            Rigidbody.freezeRotation = true;
        }
        else
        {
            DebugHelper.LogWarning("Enemy: Missing Rigidbody2D component — cannot disable pushback.");
        }
    }
    #endregion
}