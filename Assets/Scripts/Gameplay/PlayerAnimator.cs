using System.Collections;
using UnityEngine;

/// <summary>
/// Drives the player's Animator: idle and four-way movement from the rigidbody's velocity,
/// and a four-way attack animation, facing the aim direction, for every attack the combat
/// system accepts (AttackStartedEvent).
/// </summary>
[RequireComponent(typeof(Animator), typeof(Rigidbody2D), typeof(PlayerMover2D))]
public class PlayerAnimator : MonoBehaviour
{
    [Header("Settings")]
    [SerializeField] private float moveThreshold = 0.1f;
    [Tooltip("How long the attack animation overrides the movement animation.")]
    [SerializeField] private float attackDuration = 0.25f;

    [Header("Idle State")]
    [SerializeField] private string idleState = "Player_idle_";

    [Header("Movement States")]
    [SerializeField] private string moveRight = "Player_right_";
    [SerializeField] private string moveLeft = "Player_left_";
    [SerializeField] private string moveUp = "Player_up_";
    [SerializeField] private string moveDown = "Player_down_";

    [Header("Attack States")]
    [SerializeField] private string attackRight = "Player_hit_right";
    [SerializeField] private string attackLeft = "Player_hit_left_";
    [SerializeField] private string attackUp = "Player_hit_up_";
    [SerializeField] private string attackDown = "Player_hit_down_";

    private Animator animator;
    private Rigidbody2D rb;
    private PlayerMover2D mover;
    private Entity owner;

    private string currentState;
    private bool isAttacking;
    private Vector2 facingDir = Vector2.down; // last cardinal movement direction

    private void Awake()
    {
        animator = GetComponent<Animator>();
        rb = GetComponent<Rigidbody2D>();
        mover = GetComponent<PlayerMover2D>();
        owner = GetComponent<Entity>();
    }

    private void OnEnable()
    {
        EventBus.Instance.Subscribe<AttackStartedEvent>(HandleAttackStarted);
    }

    private void OnDisable()
    {
        EventBus.Instance.Unsubscribe<AttackStartedEvent>(HandleAttackStarted);
        isAttacking = false; // Unity stops this component's coroutines on disable
    }

    private void Update()
    {
        // An attack animation plays to the end before movement takes over again.
        if (isAttacking) return;

        Vector2 vel = rb.linearVelocity;
        bool isMoving = vel.sqrMagnitude > moveThreshold * moveThreshold;

        // Facing snaps to the dominant axis, so diagonals pick one of the four animations.
        if (isMoving)
            facingDir = ToCardinal(vel);

        PlayAnimation(isMoving ? MoveState(facingDir) : idleState);
    }

    // Plays only for attacks the combat system accepted, not for every button press.
    private void HandleAttackStarted(AttackStartedEvent e)
    {
        if (e.attacker != owner || isAttacking) return;
        StartCoroutine(AttackRoutine());
    }

    private IEnumerator AttackRoutine()
    {
        isAttacking = true;

        // The swing faces where the weapon points; before the first aim input, where the player faces.
        Vector2 attackDir = mover.AimDirection == Vector2.zero ? facingDir : mover.AimDirection;
        PlayAnimation(AttackState(ToCardinal(attackDir)));

        yield return new WaitForSeconds(attackDuration);

        isAttacking = false; // the next Update switches back to idle/movement
    }

    private static Vector2 ToCardinal(Vector2 dir)
    {
        if (Mathf.Abs(dir.x) > Mathf.Abs(dir.y))
            return dir.x > 0f ? Vector2.right : Vector2.left;
        return dir.y > 0f ? Vector2.up : Vector2.down;
    }

    private string MoveState(Vector2 cardinal)
    {
        if (cardinal == Vector2.right) return moveRight;
        if (cardinal == Vector2.left) return moveLeft;
        if (cardinal == Vector2.up) return moveUp;
        return moveDown;
    }

    private string AttackState(Vector2 cardinal)
    {
        if (cardinal == Vector2.right) return attackRight;
        if (cardinal == Vector2.left) return attackLeft;
        if (cardinal == Vector2.up) return attackUp;
        return attackDown;
    }

    private void PlayAnimation(string newState)
    {
        if (currentState == newState) return; // don't restart the clip that is already playing
        animator.Play(newState);
        currentState = newState;
    }
}
