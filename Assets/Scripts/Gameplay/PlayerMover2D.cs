using UnityEngine;

/// <summary>
/// 2D movement with hysteresis dead-zone and smooth accel/decel.
/// Sole owner of weapon aiming: forwards the aim stick to the Weapon unless
/// PlayerAttackController has locked the aim (strong attack).
/// </summary>
[RequireComponent(typeof(Rigidbody2D))]
public class PlayerMover2D : MonoBehaviour
{
    [Header("Manager Refs (wired by GameManager.RegisterPlayer)")]
    public InputManager inputManager;

    [Header("Configs (optional)")]
    public MovementConfig movementConfig; // if null, falls back to GameConstants

    [Header("Components (assigned in the Player prefab)")]
    public Weapon weapon;
    public PlayerAttackController attackController;

    /// <summary>
    /// The last aim direction the weapon followed (normalized), or Vector2.zero before the first aim input.
    /// It doesn't change while a strong attack locks the aim.
    /// </summary>
    public Vector2 AimDirection { get; private set; }

    private Rigidbody2D rb;
    private Vector2 velocity;
    private bool inDeadzone = false;

    private float Speed         => movementConfig?.playerSpeed         ?? GameConstants.PLAYER_SPEED;
    private float Accel         => movementConfig?.playerAcceleration  ?? GameConstants.PLAYER_ACCELERATION;
    private float Decel         => movementConfig?.playerDeceleration  ?? GameConstants.PLAYER_DECELERATION;
    private float ReverseBrake  => movementConfig?.playerReverseBrake  ?? GameConstants.PLAYER_REVERSE_BRAKE;
    private float DeadEnter     => movementConfig?.deadzoneEnter       ?? GameConstants.PLAYER_DEADZONE_ENTER;
    private float DeadExit      => movementConfig?.deadzoneExit        ?? GameConstants.PLAYER_DEADZONE_EXIT;
    private float StopThreshold => movementConfig?.stopThreshold       ?? GameConstants.PLAYER_STOP_THRESHOLD;

    private void Awake()
    {
        rb = GetComponent<Rigidbody2D>();
    }

    private void Start()
    {
        if (!inputManager) DebugHelper.LogError("[PlayerMover2D] InputManager missing — was the player registered with GameManager?");
    }

    private void FixedUpdate()
    {
        if (!inputManager) return;

        // ----- DEAD-ZONE HYSTERESIS (recompute every tick) -----
        Vector2 raw = inputManager.Move;
        float mag = raw.magnitude;
        inDeadzone = inDeadzone ? (mag < DeadExit) : (mag < DeadEnter);

        Vector2 move = inDeadzone ? Vector2.zero : raw.normalized;

        // ----- VELOCITY MODEL -----
        Vector2 targetVel = move * Speed;
        Vector2 delta = targetVel - velocity;

        // Determine which acceleration rate to use:
        // 1. Reversing (moving opposite to target) → use ReverseBrake (hardest)
        // 2. Decelerating (slowing down) → use Decel
        // 3. Accelerating (speeding up) → use Accel
        float accel;
        if (Vector2.Dot(velocity, targetVel) < 0f)
        {
            // Moving opposite direction from input → hard brake
            accel = ReverseBrake;
        }
        else if (velocity.sqrMagnitude > targetVel.sqrMagnitude)
        {
            // Current speed is higher than target → slowing down → deceleration
            accel = Decel;
        }
        else
        {
            // Target speed is higher than current → speeding up → acceleration
            accel = Accel;
        }

        Vector2 step = Vector2.ClampMagnitude(delta, accel * Time.fixedDeltaTime);
        velocity += step;

        // Stop threshold: snap to zero when velocity is very small to prevent drift
        if (velocity.sqrMagnitude < StopThreshold * StopThreshold)
            velocity = Vector2.zero;

        rb.linearVelocity = velocity;

        // ----- AIM FORWARDING -----
        if (attackController.IsAimLocked()) return;

        Vector2 aim = inputManager.Aim;
        float threshold = GameConstants.WEAPON_AIM_THRESHOLD;
        if (aim.sqrMagnitude > threshold * threshold)
            AimDirection = aim.normalized;
        weapon.UpdateAiming(aim);
    }
}