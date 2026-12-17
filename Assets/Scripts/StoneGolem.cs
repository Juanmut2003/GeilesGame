using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

public interface IDamageable
{
    void TakeDamage(float amount, Vector3 point, Vector3 direction);
}

// A stone creature that behaves like a zombie: sleeps under a rubble mound and climbs out of the ground
// when the player comes close (or already roams around), shambles after him with its arms reaching out,
// and slams both fists down when it gets close. Built from rock chunks (environment.py golem_*) and animated
// in code; on death it crumbles into its pieces. Comes back as a new mound a while later.
public class StoneGolem : MonoBehaviour, IDamageable, IEnemy
{
    public static readonly List<StoneGolem> All = new List<StoneGolem>();
    public static int Kills { get; private set; }
    /// <summary>Golem, damage, hit point.</summary>
    public static event Action<StoneGolem, float, Vector3> Hit;
    public static event Action<StoneGolem> Killed;

    public enum State { Dormant, Emerging, Wander, Chase, Attack, Dead }

    [Header("Tuning")]
    public float maxHealth = 60f;
    public float wakeRadius = 6.5f;
    public float sightRadius = 12f;
    public float loseRadius = 19f;
    public float chaseSpeed = 1.35f;
    public float wanderSpeed = 0.6f;
    public float attackRange = 1.55f;
    public float attackDamage = 14f;
    public float respawnSeconds = 90f;
    public bool startAwake;
    public bool big;

    public State Current { get; private set; } = State.Dormant;
    public float Health { get; private set; }
    public float LastHitTime { get; private set; } = -100f;
    public bool Alive => Current != State.Dead && Current != State.Dormant;
    public Vector3 BarAnchor => transform.position + Vector3.up * (2.15f * transform.localScale.y);
    public float MaxHealth => maxHealth;
    public bool IsBoss => false;

    const float Stride = 1.0f;
    const int PlayerLayer = 2;
    /// <summary>Golem bodies render on their own layer so the top-down map camera can leave them out.</summary>
    public const int BodyLayer = 29;

    Rigidbody rb;
    CapsuleCollider capsule;
    Transform player;
    PlayerStats playerStats;
    PlayerController playerController;
    Vector3 home;
    float seed;

    // Rig
    Transform body, pelvis, torso, head, mound;
    readonly Transform[] upperArm = new Transform[2], lowerArm = new Transform[2], thigh = new Transform[2], shin = new Transform[2];
    readonly List<GameObject> pieces = new List<GameObject>();
    readonly List<Renderer> renderers = new List<Renderer>();
    MaterialPropertyBlock block;
    Renderer[] moundRenderers;

    // Motion
    Vector3 wanderTarget;
    float nextWanderPick, phase, smoothSpeed, reach, flinch, flash, emergeT, attackT = -1f, nextAttack, growlAt;
    float avoidUntil, avoidSign = 1f;
    bool attackLanded;
    Vector3 pushVelocity;

    public static StoneGolem Spawn(Vector3 position, float yaw, bool awake, bool big, Transform parent)
    {
        var go = new GameObject(big ? "StoneGolem (groß)" : "StoneGolem");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        go.transform.rotation = Quaternion.Euler(0f, yaw, 0f);
        var g = go.AddComponent<StoneGolem>();
        g.startAwake = awake;
        g.big = big;
        return g;
    }

    void Awake()
    {
        seed = UnityEngine.Random.value * 100f;
        block = new MaterialPropertyBlock();
        rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = 120f;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.radius = 0.42f;
        capsule.height = 1.9f;
        capsule.center = new Vector3(0f, 0.95f, 0f);
        capsule.material = new PhysicMaterial("Golem") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicMaterialCombine.Minimum };
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Kills = 0;
        Hit = null;
        Killed = null;
    }

    void OnEnable()
    {
        All.Add(this);
        Enemies.All.Add(this);
    }

    void OnDisable()
    {
        All.Remove(this);
        Enemies.All.Remove(this);
    }

    void Start()
    {
        if (big)
        {
            transform.localScale = Vector3.one * 1.3f;
            maxHealth = 120f;
            attackDamage = 22f;
            chaseSpeed = 1.15f;
            attackRange = 1.9f;
        }
        else chaseSpeed *= UnityEngine.Random.Range(0.9f, 1.12f);
        home = transform.position;
        var pc = FindObjectOfType<PlayerController>();
        if (pc != null)
        {
            player = pc.transform;
            playerStats = pc.GetComponent<PlayerStats>();
            playerController = pc;
        }
        Build(startAwake);
    }

    // ------------------------------------------------------------ building

    void Build(bool awake)
    {
        pieces.Clear();
        renderers.Clear();
        Health = maxHealth;
        pushVelocity = Vector3.zero;
        flash = flinch = 0f;
        attackT = -1f;
        body = new GameObject("Body").transform;
        body.SetParent(transform, false);

        pelvis = Joint("Pelvis", body, new Vector3(0f, 0.95f, 0f), "golem_pelvis");
        torso = Joint("Torso", pelvis, new Vector3(0f, 0.08f, 0f), "golem_torso");
        head = Joint("Head", torso, new Vector3(0f, 0.68f, 0.2f), "golem_head");
        for (int i = 0; i < 2; i++)
        {
            float s = i == 0 ? -1f : 1f;
            upperArm[i] = Joint("UpperArm", torso, new Vector3(0.43f * s, 0.56f, 0.02f), "golem_arm_upper");
            lowerArm[i] = Joint("LowerArm", upperArm[i], new Vector3(0f, -0.43f, 0f), "golem_arm_lower");
            thigh[i] = Joint("Thigh", pelvis, new Vector3(0.18f * s, -0.02f, 0f), "golem_leg_upper");
            shin[i] = Joint("Shin", thigh[i], new Vector3(0f, -0.43f, 0f), "golem_leg_lower");
        }

        if (mound != null) Destroy(mound.gameObject);
        mound = null;
        if (!awake)
        {
            var m = Fx.SpawnModel("golem_mound", transform);
            if (m != null)
            {
                mound = m.transform;
                mound.localRotation = Quaternion.Euler(0f, UnityEngine.Random.Range(0f, 360f), 0f);
                moundRenderers = m.GetComponentsInChildren<Renderer>();
            }
        }

        if (awake)
        {
            Current = State.Wander;
            body.localPosition = Vector3.zero;
            SetPhysical(true);
        }
        else
        {
            Current = State.Dormant;
            body.localPosition = new Vector3(0f, -2.3f, 0f);
            body.gameObject.SetActive(false);
            SetPhysical(false);
        }
        PickWanderTarget();
    }

    Transform Joint(string name, Transform parent, Vector3 localPos, string model)
    {
        var j = new GameObject(name).transform;
        j.SetParent(parent, false);
        j.localPosition = localPos;
        var m = Fx.SpawnModel(model, j);
        if (m != null)
        {
            pieces.Add(m);
            foreach (var t in m.GetComponentsInChildren<Transform>()) t.gameObject.layer = BodyLayer;
            foreach (var r in m.GetComponentsInChildren<Renderer>()) renderers.Add(r);
        }
        return j;
    }

    void SetPhysical(bool on)
    {
        capsule.enabled = on;
        rb.isKinematic = !on;
        if (on) rb.velocity = Vector3.zero;
    }

    // ------------------------------------------------------------ brain

    // Inside the ship the cowboy is out of reach.
    bool PlayerAlive => player != null && playerStats != null && !playerStats.IsDead && !ShipInterior.PlayerInside && !Dungeon.PlayerInside;

    float FlatDistanceToPlayer()
    {
        if (player == null) return float.MaxValue;
        Vector3 d = player.position - transform.position;
        d.y = 0f;
        return d.magnitude;
    }

    void Update()
    {
        float dt = Time.deltaTime;
        float dist = FlatDistanceToPlayer();

        switch (Current)
        {
            case State.Dormant:
                if (mound != null) Glow(moundRenderers, new Color(1f, 0.45f, 0.12f), 0.05f + 0.05f * Mathf.Sin(Time.time * 2.2f + seed));
                if (PlayerAlive && dist < wakeRadius) StartCoroutine(Emerge());
                return;
            case State.Emerging:
            case State.Dead:
                break;
            case State.Wander:
                if (PlayerAlive && dist < sightRadius) StartChase();
                break;
            case State.Chase:
                if (!PlayerAlive || dist > loseRadius) Current = State.Wander;
                else if (dist < attackRange && Time.time >= nextAttack && FacingPlayer(50f)) StartAttack();
                if (Time.time > growlAt)
                {
                    growlAt = Time.time + UnityEngine.Random.Range(4f, 8f);
                    if (dist < 14f) Sfx.Play(Sfx.Growl, Mathf.Lerp(0.35f, 0.08f, dist / 14f));
                }
                break;
            case State.Attack:
                UpdateAttack(dt);
                break;
        }

        flinch = Mathf.MoveTowards(flinch, 0f, dt * 3.5f);
        flash = Mathf.MoveTowards(flash, 0f, dt * 5f);
        if (Current != State.Dead) Glow(renderers, new Color(1f, 0.75f, 0.5f), flash * 0.9f);
        Animate(dt);
    }

    void StartChase()
    {
        Current = State.Chase;
        growlAt = Time.time + 0.2f;
    }

    bool FacingPlayer(float maxAngle)
    {
        Vector3 d = player.position - transform.position;
        d.y = 0f;
        return Vector3.Angle(transform.forward, d) < maxAngle;
    }

    void PickWanderTarget()
    {
        Vector2 r = UnityEngine.Random.insideUnitCircle * 6f;
        wanderTarget = home + new Vector3(r.x, 0f, r.y);
        nextWanderPick = Time.time + UnityEngine.Random.Range(4f, 9f);
    }

    void FixedUpdate()
    {
        if (rb.isKinematic) return;
        Vector3 desired = Vector3.zero;
        float speed = 0f;
        Vector3 pos = rb.position;

        if (Current == State.Chase && player != null)
        {
            desired = player.position - pos;
            speed = chaseSpeed;
        }
        else if (Current == State.Wander)
        {
            if (Time.time > nextWanderPick || (wanderTarget - pos).sqrMagnitude < 0.5f) PickWanderTarget();
            desired = wanderTarget - pos;
            // Stand around now and then, like a lost zombie.
            speed = Mathf.Sin(Time.time * 0.35f + seed) > -0.3f ? wanderSpeed : 0f;
        }
        desired.y = 0f;

        if (desired.sqrMagnitude > 0.01f)
        {
            Vector3 dir = desired.normalized;
            dir = Avoid(dir);
            dir += Separation();
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.0001f)
            {
                dir.Normalize();
                Quaternion look = Quaternion.LookRotation(dir);
                rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, look, 140f * Time.fixedDeltaTime));
            }
            // Shamble: move mostly where the body points, surging with each heavy step.
            float surge = 0.75f + 0.45f * Mathf.Max(0f, Mathf.Sin(phase * Mathf.PI * 4f));
            Vector3 forward = rb.rotation * Vector3.forward;
            float along = Mathf.Clamp01(Vector3.Dot(forward, dir) * 1.2f);
            Vector3 v = forward * speed * surge * along;
            if (Current == State.Chase && FlatDistanceToPlayer() < attackRange * 0.75f) v = Vector3.zero;
            SetFlatVelocity(v);
        }
        else SetFlatVelocity(Vector3.zero);
    }

    void SetFlatVelocity(Vector3 v)
    {
        pushVelocity = Vector3.MoveTowards(pushVelocity, Vector3.zero, 6f * Time.fixedDeltaTime);
        v += pushVelocity;
        rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
    }

    Vector3 Avoid(Vector3 dir)
    {
        if (Time.time < avoidUntil)
            return Quaternion.Euler(0f, 65f * avoidSign, 0f) * dir;
        Vector3 origin = rb.position + Vector3.up * 0.8f;
        int mask = ~((1 << PlayerLayer) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        if (Physics.SphereCast(origin, 0.35f, dir, out RaycastHit hit, 1.3f, mask, QueryTriggerInteraction.Ignore)
            && hit.normal.y < 0.5f && hit.rigidbody != rb && hit.collider.GetComponentInParent<StoneGolem>() == null)
        {
            Vector3 left = Quaternion.Euler(0f, -65f, 0f) * dir, right = Quaternion.Euler(0f, 65f, 0f) * dir;
            bool leftFree = !Physics.Raycast(origin, left, 1.8f, mask, QueryTriggerInteraction.Ignore);
            bool rightFree = !Physics.Raycast(origin, right, 1.8f, mask, QueryTriggerInteraction.Ignore);
            avoidSign = leftFree && !rightFree ? -1f : rightFree && !leftFree ? 1f : (UnityEngine.Random.value < 0.5f ? -1f : 1f);
            avoidUntil = Time.time + 0.7f;
            return Quaternion.Euler(0f, 65f * avoidSign, 0f) * dir;
        }
        return dir;
    }

    Vector3 Separation()
    {
        Vector3 push = Vector3.zero;
        foreach (var g in All)
        {
            if (g == this || !g.Alive) continue;
            Vector3 d = transform.position - g.transform.position;
            d.y = 0f;
            float m = d.magnitude;
            if (m > 0.01f && m < 1.6f) push += d / m * (1.6f - m);
        }
        return push * 0.8f;
    }

    // ------------------------------------------------------------ emerging

    IEnumerator Emerge()
    {
        Current = State.Emerging;
        body.gameObject.SetActive(true);
        if (player != null)
        {
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f) transform.rotation = Quaternion.LookRotation(d);
        }
        Sfx.Play(Sfx.Rumble, 0.7f);
        CameraFollow.Shake(0.12f, 0.6f);
        const float duration = 2.3f;
        float nextDust = 0f;
        Vector3 moundStart = mound != null ? mound.localPosition : Vector3.zero;
        for (emergeT = 0f; emergeT < 1f; emergeT += Time.deltaTime / duration)
        {
            // Rises in heavy jerks, shaking.
            if (Current == State.Dead) yield break;
            float u = emergeT;
            float stepped = u + 0.06f * Mathf.Sin(u * Mathf.PI * 7f);
            float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(stepped), 2.2f);
            body.localPosition = new Vector3(Mathf.Sin(Time.time * 47f) * 0.03f * (1f - u), -2.3f * (1f - rise), Mathf.Sin(Time.time * 39f) * 0.03f * (1f - u));
            if (emergeT >= nextDust)
            {
                nextDust += 0.12f;
                Vector3 p = transform.position + Vector3.up * 0.15f;
                Fx.Burst(p, new Color(0.45f, 0.34f, 0.24f, 1f), new Color(0.6f, 0.55f, 0.5f, 1f), 10, 2.6f, 0.09f, 0.9f, 1.0f, 0.5f);
                Fx.Burst(p, new Color(1f, 0.5f, 0.15f, 0.15f), new Color(1f, 0.75f, 0.3f, 0.2f), 4, 2f, 0.035f, 0.4f, 0.7f, 0.4f);
            }
            if (mound != null)
            {
                mound.localPosition = moundStart + Vector3.down * 0.45f * Mathf.SmoothStep(0f, 1f, (u - 0.15f) / 0.85f);
                Glow(moundRenderers, new Color(1f, 0.5f, 0.15f), 0.4f * (1f - u));
            }
            if (u > 0.6f && !capsule.enabled) SetPhysical(true);
            Animate(Time.deltaTime);
            yield return null;
        }
        emergeT = 1f;
        body.localPosition = Vector3.zero;
        if (mound != null) Destroy(mound.gameObject);
        mound = null;
        SetPhysical(true);
        if (Current == State.Emerging)
        {
            Sfx.Play(Sfx.Growl, 0.45f);
            if (PlayerAlive) StartChase(); else Current = State.Wander;
        }
    }

    // ------------------------------------------------------------ attacking

    const float WindUp = 0.62f, Slam = 0.14f, Hold = 0.22f, Recover = 0.5f;

    void StartAttack()
    {
        Current = State.Attack;
        attackT = 0f;
        attackLanded = false;
        SetFlatVelocity(Vector3.zero);
        Sfx.Play(Sfx.Growl, 0.35f);
    }

    void UpdateAttack(float dt)
    {
        attackT += dt;
        if (attackT < WindUp && player != null)
        {
            // Keep turning towards the target during the wind-up.
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            if (d.sqrMagnitude > 0.01f)
                transform.rotation = Quaternion.RotateTowards(transform.rotation, Quaternion.LookRotation(d), 120f * dt);
        }
        if (!attackLanded && attackT >= WindUp + Slam)
        {
            attackLanded = true;
            Vector3 front = transform.position + transform.forward * 1.0f * transform.localScale.x;
            Fx.Burst(front + Vector3.up * 0.1f, new Color(0.45f, 0.34f, 0.24f, 1f), new Color(0.62f, 0.58f, 0.52f, 1f), 16, 3.2f, 0.08f, 1.2f, 0.8f, 0.3f);
            Fx.Burst(front + Vector3.up * 0.1f, new Color(1f, 0.5f, 0.15f, 0.1f), new Color(1f, 0.8f, 0.4f, 0.2f), 8, 2.5f, 0.035f, 0.6f, 0.5f, 0.2f);
            Sfx.Play(Sfx.Thud, 0.8f);
            float dist = FlatDistanceToPlayer();
            CameraFollow.Shake(dist < 4f ? 0.22f : 0.08f, 0.35f);
            if (PlayerAlive && dist < attackRange + 0.35f && FacingPlayer(75f))
            {
                playerStats.Damage(attackDamage);
                Vector3 away = player.position - transform.position;
                away.y = 0f;
                playerController.Knockback(away.normalized * 5.5f + Vector3.up * 3f);
            }
        }
        if (attackT >= WindUp + Slam + Hold + Recover)
        {
            attackT = -1f;
            nextAttack = Time.time + 0.6f;
            Current = PlayerAlive ? State.Chase : State.Wander;
        }
    }

    // ------------------------------------------------------------ damage

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (Current == State.Dead || Current == State.Dormant) return;
        Health = Mathf.Max(0f, Health - amount);
        LastHitTime = Time.time;
        flash = 1f;
        flinch = 1f;
        direction.y = 0f;
        pushVelocity += direction.normalized * (big ? 0.6f : 1.1f);
        Fx.Burst(point, new Color(0.42f, 0.41f, 0.43f, 1f), new Color(0.6f, 0.58f, 0.56f, 1f), 9, 2.4f, 0.06f, 1.4f, 0.8f, 0.05f);
        Sfx.Play(Sfx.Crack, 0.55f);
        Hit?.Invoke(this, amount, point);
        Enemies.ReportHit(this, amount, point);
        if (Current == State.Wander) StartChase();
        if (Health <= 0f) Die(direction);
    }

    void Die(Vector3 direction)
    {
        Current = State.Dead;
        Kills++;
        Killed?.Invoke(this);
        Enemies.ReportKill(this, "Zerbröckelt!");
        Sfx.Play(Sfx.Crumble, 0.85f);
        CameraFollow.Shake(0.1f, 0.3f);
        Vector3 core = torso.position + Vector3.up * 0.4f * transform.localScale.y;
        Fx.Burst(core, new Color(1f, 0.5f, 0.15f, 0.05f), new Color(1f, 0.85f, 0.5f, 0.15f), 24, 4f, 0.05f, 0.5f, 0.9f, 0.2f);
        Fx.Burst(core, new Color(0.45f, 0.43f, 0.44f, 1f), new Color(0.62f, 0.6f, 0.58f, 1f), 20, 3f, 0.08f, 1.3f, 1.2f, 0.4f);
        Fx.Flash(core, new Color(1f, 0.55f, 0.2f), 5f, 6f, 0.35f);
        ItemDrop.DropLoot(new Vector3(core.x, transform.position.y, core.z), big);
        ItemDrop.MaybeDropRareWear(new Vector3(core.x, transform.position.y, core.z), big ? 0.12f : 0.04f);
        ItemDrop.MaybeDropGun(new Vector3(core.x, transform.position.y, core.z), big ? 0.07f : 0.02f);
        ItemDrop.MaybeDropMod(new Vector3(core.x, transform.position.y, core.z), big ? 0.1f : 0.04f);

        // Break apart: every rock chunk becomes its own physics piece.
        foreach (var piece in pieces)
        {
            if (piece == null) continue;
            var t = piece.transform;
            t.SetParent(null, true);
            piece.layer = PlayerLayer;
            var col = piece.AddComponent<BoxCollider>();
            var mf = piece.GetComponentInChildren<MeshFilter>();
            if (mf != null && mf.gameObject != piece)
            {
                var b = mf.sharedMesh.bounds;
                col.center = t.InverseTransformPoint(mf.transform.TransformPoint(b.center));
                col.size = Vector3.Scale(b.size, mf.transform.lossyScale) * 0.8f / Mathf.Max(0.001f, t.lossyScale.x);
            }
            var prb = piece.AddComponent<Rigidbody>();
            prb.mass = 8f;
            Vector3 outward = (t.position - core).normalized;
            prb.velocity = outward * UnityEngine.Random.Range(1.5f, 3.5f) + Vector3.up * UnityEngine.Random.Range(1.5f, 3.5f) + direction.normalized * 1.5f;
            prb.angularVelocity = UnityEngine.Random.insideUnitSphere * 6f;
            foreach (var r in piece.GetComponentsInChildren<Renderer>()) r.SetPropertyBlock(new MaterialPropertyBlock());
            StartCoroutine(SinkAndRemove(piece, UnityEngine.Random.Range(3.5f, 4.5f)));
        }
        pieces.Clear();
        renderers.Clear();
        Destroy(body.gameObject);
        SetPhysical(false);
        StartCoroutine(Respawn());
    }

    static IEnumerator SinkAndRemove(GameObject piece, float delay)
    {
        yield return new WaitForSeconds(delay);
        if (piece == null) yield break;
        var prb = piece.GetComponent<Rigidbody>();
        if (prb != null) Destroy(prb);
        foreach (var c in piece.GetComponents<Collider>()) Destroy(c);
        Vector3 start = piece.transform.position;
        for (float t = 0f; t < 1.6f && piece != null; t += Time.deltaTime)
        {
            piece.transform.position = start + Vector3.down * 0.6f * (t / 1.6f);
            yield return null;
        }
        if (piece != null) Destroy(piece);
    }

    IEnumerator Respawn()
    {
        yield return new WaitForSeconds(respawnSeconds);
        while (player != null && (player.position - home).sqrMagnitude < 15f * 15f)
            yield return new WaitForSeconds(3f);
        transform.position = home;
        Build(false);
    }

    // ------------------------------------------------------------ look

    void Glow(IList<Renderer> list, Color color, float amount)
    {
        if (list == null) return;
        block.SetColor("_Flash", new Color(color.r, color.g, color.b, Mathf.Max(0f, amount)));
        foreach (var r in list)
            if (r != null) r.SetPropertyBlock(block);
    }

    void Animate(float dt)
    {
        if (body == null || Current == State.Dead) return;
        float t = Time.time + seed;

        Vector3 v = rb.isKinematic ? Vector3.zero : rb.velocity;
        v.y = 0f;
        smoothSpeed = Mathf.Lerp(smoothSpeed, v.magnitude / transform.localScale.x, 1f - Mathf.Exp(-8f * dt));
        phase = Mathf.Repeat(phase + smoothSpeed / Stride * dt, 1f);
        float walk = Mathf.Clamp01(smoothSpeed / 0.5f);
        float s = Mathf.Sin(phase * Mathf.PI * 2f), c = Mathf.Cos(phase * Mathf.PI * 2f);
        reach = Mathf.MoveTowards(reach, Current == State.Chase || Current == State.Attack ? 1f : 0.15f, dt * 1.5f);

        // Legs: a heavy shuffle, the left one dragging a little.
        float[] amp = { 16f, 24f };
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1f : -1f;
            float swing = s * side;
            thigh[i].localRotation = Quaternion.Euler(-amp[i] * swing * walk, 0f, 3f * side);
            float lift = Mathf.Max(0f, c * side);
            shin[i].localRotation = Quaternion.Euler((6f + 34f * lift) * walk + 4f, 0f, 0f);
        }
        pelvis.localPosition = new Vector3(0f, 0.95f - 0.035f * Mathf.Abs(s) * walk, 0f);
        pelvis.localRotation = Quaternion.Euler(0f, 7f * s * walk, 5f * s * walk);

        // Upper body: hunched, swaying, arms reaching out like a zombie when it hunts.
        float breathe = Mathf.Sin(t * 1.3f);
        float torsoPitch = 16f + 6f * reach + 2f * breathe + 3f * Mathf.Abs(s) * walk;
        float torsoYaw = -9f * s * walk;
        float torsoRoll = 4f * Mathf.Sin(t * 0.7f) - 4f * s * walk;
        float headPitch = -18f + 6f * Mathf.Sin(t * 0.9f);
        float headRoll = 14f + 6f * Mathf.Sin(t * 0.55f);
        float headYaw = 10f * Mathf.Sin(t * 0.4f);
        float[] armPitch = new float[2], armRoll = new float[2], elbow = new float[2];
        for (int i = 0; i < 2; i++)
        {
            float side = i == 0 ? 1f : -1f;
            float sway = Mathf.Sin(phase * Mathf.PI * 2f + (i == 0 ? 0.4f : 2.6f)) * walk;
            armPitch[i] = Mathf.Lerp(-14f, -104f + 6f * Mathf.Sin(t * 1.7f + i), reach) + 9f * sway;
            armRoll[i] = side * Mathf.Lerp(6f, -4f, reach);
            elbow[i] = Mathf.Lerp(-18f, -14f, reach) + 4f * sway;
        }

        if (Current == State.Emerging)
        {
            float u = emergeT;
            float k = 1f - Mathf.SmoothStep(0.55f, 1f, u);
            torsoPitch = Mathf.Lerp(torsoPitch, 40f, k);
            headPitch = Mathf.Lerp(headPitch, -35f, k);
            for (int i = 0; i < 2; i++)
            {
                // Arms push up out of the ground first, clawing.
                float claw = Mathf.Sin(t * 6f + i * 2f) * 12f;
                armPitch[i] = Mathf.Lerp(armPitch[i], -165f + claw, k);
                elbow[i] = Mathf.Lerp(elbow[i], -25f, k);
            }
        }
        else if (Current == State.Attack && attackT >= 0f)
        {
            float a = attackT;
            float up = Mathf.SmoothStep(0f, 1f, a / WindUp);
            float down = Mathf.SmoothStep(0f, 1f, (a - WindUp) / Slam);
            float back = Mathf.SmoothStep(0f, 1f, (a - WindUp - Slam - Hold) / Recover);
            float pitchArms = Mathf.Lerp(Mathf.Lerp(armPitch[0], -168f, up), -84f, down);
            float pitchTorso = Mathf.Lerp(Mathf.Lerp(torsoPitch, -10f, up), 42f, down);
            for (int i = 0; i < 2; i++)
            {
                armPitch[i] = Mathf.Lerp(pitchArms, armPitch[i], back);
                armRoll[i] = Mathf.Lerp(armRoll[i] - (i == 0 ? 1f : -1f) * 14f * up * (1f - down), armRoll[i], back);
                elbow[i] = Mathf.Lerp(Mathf.Lerp(elbow[i], -35f, up * (1f - down)), elbow[i], back);
            }
            torsoPitch = Mathf.Lerp(pitchTorso, torsoPitch, back);
            headPitch = Mathf.Lerp(Mathf.Lerp(headPitch, -30f, up), 5f, down * (1f - back));
            body.localPosition = new Vector3(0f, -0.12f * down * (1f - back), 0f);
        }
        else body.localPosition = Vector3.MoveTowards(body.localPosition, Vector3.zero, dt);

        torsoPitch -= 16f * flinch;
        headPitch -= 20f * flinch;
        torso.localRotation = Quaternion.Euler(torsoPitch, torsoYaw, torsoRoll);
        head.localRotation = Quaternion.Euler(headPitch, headYaw, headRoll);
        for (int i = 0; i < 2; i++)
        {
            upperArm[i].localRotation = Quaternion.Euler(armPitch[i], 0f, armRoll[i]);
            lowerArm[i].localRotation = Quaternion.Euler(elbow[i], 0f, 0f);
        }
    }
}
