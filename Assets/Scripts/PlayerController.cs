using System.Collections;
using UnityEngine;

[RequireComponent(typeof(Rigidbody))]
public class PlayerController : MonoBehaviour
{
    [Header("Movement")]
    [SerializeField] private float walkSpeed = 1.8f;
    [SerializeField] private float runSpeed = 4.2f;
    [SerializeField] private float eatingSpeedFactor = 0.6f;
    [SerializeField] private float acceleration = 14f;
    [SerializeField] private float airControl = 0.45f;
    [SerializeField] private float rotationSpeed = 12f;

    [Header("Jump")]
    [SerializeField] private float jumpHeight = 1.1f;
    [SerializeField] private float fallGravityMultiplier = 1.8f;
    [SerializeField] private float shortJumpGravityMultiplier = 2.4f;
    [SerializeField] private float coyoteTime = 0.12f;
    [SerializeField] private float jumpBufferTime = 0.15f;

    const int IgnoreRaycastLayer = 2;

    public bool Grounded => grounded;
    public bool Running { get; private set; }
    /// <summary>Set while an action (like picking something up) owns the character.</summary>
    public bool InputLocked { get; set; }
    public bool Slowed { get; set; }
    /// <summary>Set while a screen like the inventory is open.</summary>
    public bool UiLocked { get; set; }
    /// <summary>While set (pistol drawn), the cowboy faces this way instead of where he walks.</summary>
    public Vector3? AimDirection { get; set; }
    public float aimTurnSpeed = 20f;

    private Rigidbody rb;
    private Camera mainCamera;
    private CowboyAnimator anim;
    private PlayerStats stats;
    Inventory inventory;
    private Vector3 horizontalVelocity;
    private bool grounded;
    private float lastGroundedTime = -10f;
    private float lastJumpPressedTime = -10f;
    private float lastJumpTime = -10f;
    private float airborneSince;
    private float lastAirVelocityY;
    private Vector3? moveTarget;
    private Quaternion? faceTarget;

    void Start()
    {
        rb = GetComponent<Rigidbody>();
        mainCamera = Camera.main;
        anim = GetComponentInChildren<CowboyAnimator>();
        stats = GetComponent<PlayerStats>();
        inventory = GetComponent<Inventory>();
        if (anim != null)
        {
            anim.walkSpeed = walkSpeed;
            anim.runSpeed = runSpeed;
        }
    }

    void Update()
    {
        if (Input.GetKeyDown(KeyCode.Space) && !Locked)
            lastJumpPressedTime = Time.time;
    }

    bool Locked => InputLocked || UiLocked || (stats != null && stats.IsDead);

    float knockUntil = -10f;

    /// <summary>Shoves the player (hits); horizontal part overrides input for a moment.</summary>
    public void Knockback(Vector3 velocity)
    {
        horizontalVelocity = new Vector3(velocity.x, 0f, velocity.z);
        knockUntil = Time.time + 0.25f;
        if (velocity.y > 0f && rb != null)
        {
            rb.velocity = new Vector3(rb.velocity.x, velocity.y, rb.velocity.z);
            lastJumpTime = Time.time;
            grounded = false;
            airborneSince = Time.time;
        }
    }

    /// <summary>Walks to a point and turns to a facing, for scripted actions. Gives up after timeout.</summary>
    public IEnumerator MoveTo(Vector3 point, Quaternion facing, float timeout)
    {
        moveTarget = point;
        for (float t = 0; t < timeout && FlatDistance(point) > 0.05f; t += Time.deltaTime)
            yield return null;
        moveTarget = null;
        faceTarget = facing;
        for (float t = 0; t < 0.35f && Quaternion.Angle(rb.rotation, facing) > 4f; t += Time.deltaTime)
            yield return null;
        faceTarget = null;
    }

    float FlatDistance(Vector3 p)
    {
        Vector3 d = p - rb.position;
        d.y = 0;
        return d.magnitude;
    }

    void FixedUpdate()
    {
        bool wasGrounded = grounded;
        grounded = Time.time - lastJumpTime > 0.1f && CheckGround();
        if (grounded)
            lastGroundedTime = Time.time;

        if (grounded && !wasGrounded && Time.time - airborneSince > 0.15f)
        {
            if (anim != null) anim.Land(-lastAirVelocityY);
            if (stats != null) stats.OnLanded(-lastAirVelocityY);
        }
        if (!grounded && wasGrounded)
            airborneSince = Time.time;

        Vector3 targetVelocity = Vector3.zero;
        Running = false;
        if (moveTarget.HasValue)
        {
            Vector3 to = moveTarget.Value - rb.position;
            to.y = 0;
            targetVelocity = to.normalized * Mathf.Min(walkSpeed, to.magnitude * 5f);
        }
        else if (!Locked)
        {
            Vector3 input = Vector3.ClampMagnitude(
                new Vector3(Input.GetAxisRaw("Horizontal"), 0f, Input.GetAxisRaw("Vertical")), 1f);
            Vector3 camForward = Vector3.ProjectOnPlane(mainCamera.transform.forward, Vector3.up).normalized;
            Vector3 camRight = Vector3.ProjectOnPlane(mainCamera.transform.right, Vector3.up).normalized;
            Vector3 moveDir = camForward * input.z + camRight * input.x;

            bool wantsRun = (Input.GetKey(KeyCode.LeftShift) || Input.GetKey(KeyCode.RightShift)) && input.sqrMagnitude > 0.01f;
            Running = wantsRun && !Slowed && (stats == null || stats.CanRun);
            float speed = Running ? runSpeed : walkSpeed;
            if (Slowed) speed *= eatingSpeedFactor;
            targetVelocity = moveDir * speed;
        }

        if (Time.time < knockUntil) targetVelocity = horizontalVelocity;
        float accel = acceleration * (grounded ? 1f : airControl);
        horizontalVelocity = Vector3.MoveTowards(horizontalVelocity, targetVelocity, accel * Time.fixedDeltaTime);
        if (Running && grounded && stats != null && horizontalVelocity.magnitude > walkSpeed)
            stats.SpendRunning(Time.fixedDeltaTime);

        float vy = rb.velocity.y;
        bool jumpBuffered = Time.time - lastJumpPressedTime <= jumpBufferTime;
        bool canJump = Time.time - lastGroundedTime <= coyoteTime && !Locked && !Slowed;
        if (jumpBuffered && canJump)
        {
            lastJumpPressedTime = -10f;
            if (stats == null || stats.TrySpend(stats.jumpCost))
            {
                float boost = inventory != null ? inventory.JumpBonus : 0f;
                vy = Mathf.Sqrt(2f * -Physics.gravity.y * jumpHeight * (1f + boost));
                if (boost > 0f)   // rocket boots: a puff of fire under the heels
                    Fx.Burst(transform.position + Vector3.up * 0.08f, new Color(1f, 0.55f, 0.15f, 0.8f), new Color(1f, 0.85f, 0.5f, 0f), 18, 2.6f, 0.05f, 0f, 0.3f, 0.02f);
                lastJumpTime = Time.time;
                lastGroundedTime = -10f;
                grounded = false;
                airborneSince = Time.time;
                Sfx.Play(Sfx.Whoosh, 0.35f);
            }
        }

        if (!grounded)
        {
            float multiplier = vy < 0f ? fallGravityMultiplier
                : !Input.GetKey(KeyCode.Space) ? shortJumpGravityMultiplier : 1f;
            vy += Physics.gravity.y * (multiplier - 1f) * Time.fixedDeltaTime;
            lastAirVelocityY = vy;
        }

        rb.velocity = new Vector3(horizontalVelocity.x, vy, horizontalVelocity.z);

        if (faceTarget.HasValue)
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, faceTarget.Value, 16f * Time.fixedDeltaTime));
        else if (AimDirection.HasValue && AimDirection.Value.sqrMagnitude > 0.0001f)
        {
            Quaternion aimRot = Quaternion.LookRotation(AimDirection.Value);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, aimRot, aimTurnSpeed * Time.fixedDeltaTime));
        }
        else if (horizontalVelocity.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(horizontalVelocity);
            rb.MoveRotation(Quaternion.Slerp(rb.rotation, targetRot, rotationSpeed * Time.fixedDeltaTime));
        }

        if (anim != null)
        {
            anim.Speed = horizontalVelocity.magnitude;
            // Backing away while aiming: run the gait in reverse.
            float along = horizontalVelocity.sqrMagnitude > 0.01f ? Vector3.Dot(horizontalVelocity.normalized, rb.rotation * Vector3.forward) : 1f;
            anim.MoveSign = along < -0.25f ? -1f : 1f;
            anim.Grounded = grounded;
            anim.VerticalSpeed = vy;
        }
    }

    bool CheckGround()
    {
        const float radius = 0.3f;
        Vector3 origin = rb.position + Vector3.up * 0.5f;
        return Physics.SphereCast(origin, radius, Vector3.down, out RaycastHit hit, 0.5f - radius + 0.12f,
                   ~(1 << IgnoreRaycastLayer), QueryTriggerInteraction.Ignore)
               && hit.normal.y > 0.5f;
    }
}
