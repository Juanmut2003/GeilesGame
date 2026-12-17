using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// Space pirates of the cave, built from rigid parts (BlenderScripts/pirates.py) and animated in code.
// Grunts keep a few metres away, strafe and fire red two-shot bursts; snipers hang back, paint the player with
// a red laser sight for a second and then fire one fast bolt. Käpt'n Eisenbart (the boss) fires fans of teal bolts
// from "Sirenengesang", winds up a "Breitseite" (a ring of bolts all around him) and swings his hook at anyone
// too close; at half health he flies into a rage. Pirates only fight inside the cave and never chase the player out.
public class Pirate : MonoBehaviour, IDamageable, IEnemy
{
    public enum Kind { Grunt, Sniper, Captain }

    public const int Layer = 28;
    public static readonly List<Pirate> All = new List<Pirate>();
    public static Pirate Captain { get; private set; }
    /// <summary>Speech above a pirate's head (world point, text).</summary>
    public static event Action<Vector3, string> Shout;
    public static event Action<Pirate> Defeated;
    /// <summary>The captain dropped below half health.</summary>
    public static event Action RageStarted;

    static readonly Color BoltRed = new Color(1f, 0.3f, 0.22f);
    static readonly Color SirenTeal = new Color(0.25f, 1f, 0.85f);
    static readonly Color CannonFire = new Color(1f, 0.55f, 0.18f);
    static readonly string[] AlertLines = { "Arr! Ein Eindringling!", "Schnappt ihn!", "Für den Käpt'n!", "Hier gibt's nix zu holen!", "Landratte!", "Alle Mann an die Blaster!" };
    static readonly string[] DeathLines = { "Arrgh …", "Über Bord …", "Mein Rum …", "Uff!" };

    public Kind kind;
    public int look;
    /// <summary>Called in by the captain mid-fight (removed when the fight resets).</summary>
    public bool reinforcement;

    public bool Alive => !dead;
    public float Health { get; private set; }
    public float MaxHealth { get; private set; }
    public float LastHitTime { get; private set; } = -100f;
    public bool IsBoss => kind == Kind.Captain;
    public Vector3 BarAnchor => transform.position + Vector3.up * 2.15f * Scale;
    public bool Aware { get; private set; }
    public bool Enraged { get; private set; }
    public float DeathTime { get; private set; } = -1f;
    public Vector3 Home { get; private set; }
    /// <summary>Shots fired (tests).</summary>
    public int ShotsFired { get; private set; }
    float Scale => kind == Kind.Captain ? 1.3f : 1f;

    // Rig
    Transform model, pelvis, torso, head, hand, gun;
    readonly Transform[] shoulder = new Transform[2], elbow = new Transform[2], hip = new Transform[2], knee = new Transform[2];
    Vector3 muzzleLocal;
    readonly List<Renderer> renderers = new List<Renderer>();
    MaterialPropertyBlock block;
    LineRenderer sight, warnRing;
    Light gunGlow;
    static Material lineMaterial;

    Rigidbody rb;
    CapsuleCollider capsule;
    Transform player;
    PlayerStats playerStats;
    PlayerController playerController;

    bool dead;
    float homeYaw, seed, phase, smoothSpeed, aim, flash, flinch, recoil;
    float strafeSign = 1f, nextStrafeFlip, nextShot, nextBurstShot, nextBroadside, nextMelee, lookAround;
    float chargeT = -1f, broadsideT = -1f, meleeT = -1f;
    bool meleeLanded;
    int burstLeft;
    Vector3 desired, pushVelocity, lastSeenPos;
    Quaternion facing;

    public static Pirate Spawn(Kind kind, int look, Vector3 position, float yaw, Transform parent)
    {
        var go = new GameObject(kind == Kind.Captain ? "Käpt'n Eisenbart" : kind == Kind.Sniper ? "Pirat (Scharfschütze)" : "Pirat");
        go.layer = Layer;
        go.transform.SetParent(parent, true);
        go.transform.SetPositionAndRotation(position, Quaternion.Euler(0f, yaw, 0f));
        var p = go.AddComponent<Pirate>();
        p.kind = kind;
        p.look = look;
        p.Init(yaw);
        return p;
    }

    void Init(float yaw)
    {
        seed = UnityEngine.Random.value * 100f;
        block = new MaterialPropertyBlock();
        MaxHealth = kind == Kind.Captain ? 1300f : kind == Kind.Sniper ? 45f : 60f;
        Health = MaxHealth;
        transform.localScale = Vector3.one * Scale;
        Home = transform.position;
        homeYaw = yaw;
        facing = transform.rotation;

        rb = gameObject.AddComponent<Rigidbody>();
        rb.mass = kind == Kind.Captain ? 400f : 80f;
        rb.constraints = RigidbodyConstraints.FreezeRotation;
        rb.interpolation = RigidbodyInterpolation.Interpolate;
        capsule = gameObject.AddComponent<CapsuleCollider>();
        capsule.radius = 0.3f;
        capsule.height = 1.8f;
        capsule.center = new Vector3(0f, 0.9f, 0f);
        capsule.material = new PhysicMaterial("Pirate") { dynamicFriction = 0f, staticFriction = 0f, frictionCombine = PhysicMaterialCombine.Minimum };

        BuildRig();
        if (kind == Kind.Captain) Captain = this;
    }

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        All.Clear();
        Captain = null;
        Shout = null;
        Defeated = null;
        RageStarted = null;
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
        var pc = FindObjectOfType<PlayerController>();
        if (pc == null) return;
        player = pc.transform;
        playerStats = pc.GetComponent<PlayerStats>();
        playerController = pc;
    }

    // ------------------------------------------------------------ rig

    void BuildRig()
    {
        bool cap = kind == Kind.Captain;
        string P(string part) => cap ? "captain_" + part : $"pirate_{part}_{look}";
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        pelvis = Joint("Pelvis", model, new Vector3(0f, 0.93f, 0f), P("pelvis"));
        torso = Joint("Torso", pelvis, new Vector3(0f, 0.05f, 0f), P("torso"));
        head = Joint("Head", torso, new Vector3(0f, 0.53f, 0f), P("head"));
        for (int s = 0; s < 2; s++)
        {
            float x = s == 0 ? 1f : -1f;   // 0 = right (gun hand), 1 = left
            shoulder[s] = Joint("Shoulder", torso, new Vector3(0.215f * x, 0.45f, 0f), P("arm_upper"));
            elbow[s] = Joint("Elbow", shoulder[s], new Vector3(0f, -0.28f, 0f), cap && s == 1 ? "captain_hook" : P("arm_lower"));
            hip[s] = Joint("Hip", pelvis, new Vector3(0.095f * x, -0.04f, 0f), P("leg_upper"));
            knee[s] = Joint("Knee", hip[s], new Vector3(0f, -0.43f, 0f), cap && s == 1 ? "captain_peg" : P("leg_lower"));
        }
        hand = new GameObject("Hand").transform;
        hand.SetParent(elbow[0], false);
        hand.localPosition = new Vector3(0f, -0.29f, 0f);
        var g = Fx.SpawnModel(cap ? "item_mythic_rifle" : "pirate_blaster", hand);
        if (g != null)
        {
            gun = g.transform;
            gun.localRotation = Quaternion.Euler(90f, 0f, 0f);   // along the forearm: points ahead once the arm is raised
            if (kind == Kind.Sniper) gun.localScale = new Vector3(1.1f, 1.1f, 1.45f);
            Collect(g);
        }
        else gun = hand;
        muzzleLocal = cap ? new Vector3(0f, 0.045f, 0.76f) : new Vector3(0f, 0.03f, 0.273f);
        if (cap)
        {
            gunGlow = new GameObject("SirenGlow").AddComponent<Light>();
            gunGlow.transform.SetParent(gun, false);
            gunGlow.transform.localPosition = muzzleLocal;
            gunGlow.type = LightType.Point;
            gunGlow.color = SirenTeal;
            gunGlow.range = 3.2f;
            gunGlow.intensity = 1.2f;
            gunGlow.shadows = LightShadows.None;
            gunGlow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
            warnRing = NewLine("BroadsideRing", 0.09f);
            warnRing.positionCount = 41;
            warnRing.loop = false;
        }
        if (kind == Kind.Sniper) sight = NewLine("LaserSight", 0.025f);
        foreach (var t in GetComponentsInChildren<Transform>(true)) t.gameObject.layer = Layer;
    }

    Transform Joint(string name, Transform parent, Vector3 local, string modelName)
    {
        var j = new GameObject(name).transform;
        j.SetParent(parent, false);
        j.localPosition = local;
        var m = Fx.SpawnModel(modelName, j);
        if (m != null) Collect(m);
        return j;
    }

    void Collect(GameObject m)
    {
        foreach (var r in m.GetComponentsInChildren<Renderer>()) renderers.Add(r);
    }

    LineRenderer NewLine(string name, float width)
    {
        if (lineMaterial == null) lineMaterial = new Material(Shader.Find("Sprites/Default")) { name = "PirateLines" };
        var lr = new GameObject(name).AddComponent<LineRenderer>();
        lr.transform.SetParent(transform, false);
        lr.sharedMaterial = lineMaterial;
        lr.useWorldSpace = true;
        lr.positionCount = 2;
        lr.widthMultiplier = width;
        lr.numCapVertices = 2;
        lr.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        lr.enabled = false;
        return lr;
    }

    Vector3 Muzzle => gun.TransformPoint(muzzleLocal);

    // ------------------------------------------------------------ fight control (Dungeon.cs)

    /// <summary>The captain notices the player (boss fight starts).</summary>
    public void Alert(bool shout)
    {
        if (dead || Aware) return;
        Aware = true;
        nextShot = Time.time + (kind == Kind.Captain ? 1.6f : UnityEngine.Random.Range(0.8f, 1.3f));
        nextBroadside = Time.time + 7f;
        if (shout && kind != Kind.Captain)
        {
            Shout?.Invoke(head.position + Vector3.up * 0.55f, AlertLines[UnityEngine.Random.Range(0, AlertLines.Length)]);
            Sfx.Play(Sfx.Arr, 0.5f);
        }
        if (kind == Kind.Captain) return;
        foreach (var o in All)   // the whole room joins in
            if (o != this && o.kind != Kind.Captain && !o.Aware && (o.transform.position - transform.position).sqrMagnitude < 11f * 11f)
                o.Alert(false);
    }

    /// <summary>Back to the start (the player died or left during the boss fight).</summary>
    public void ResetFight()
    {
        if (dead) return;
        Aware = Enraged = false;
        Health = MaxHealth;
        broadsideT = chargeT = meleeT = -1f;
        burstLeft = 0;
        aim = 0f;
        pushVelocity = Vector3.zero;
        rb.velocity = Vector3.zero;
        rb.position = Home;
        transform.position = Home;
        facing = Quaternion.Euler(0f, homeYaw, 0f);
        rb.rotation = facing;
        if (warnRing != null) warnRing.enabled = false;
        if (sight != null) sight.enabled = false;
    }

    // ------------------------------------------------------------ update

    bool PlayerTargetable => player != null && playerStats != null && !playerStats.IsDead && Dungeon.PlayerInside && !Dungeon.Busy;

    Vector3 Chest => player.position + Vector3.up * 1.05f;

    bool CanSee()
    {
        Vector3 eye = transform.position + Vector3.up * 1.5f * Scale;
        int mask = ~((1 << Layer) | (1 << 2) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        return !Physics.Linecast(eye, Chest, mask, QueryTriggerInteraction.Ignore);
    }

    void Update()
    {
        if (dead) return;
        float dt = Time.deltaTime;
        flash = Mathf.MoveTowards(flash, 0f, dt * 5f);
        flinch = Mathf.MoveTowards(flinch, 0f, dt * 4f);
        recoil = Mathf.MoveTowards(recoil, 0f, dt * 6f);
        desired = Vector3.zero;

        bool targetable = PlayerTargetable;
        if (Aware && !targetable && kind != Kind.Captain)
        {
            Aware = false;
            burstLeft = 0;
            chargeT = -1f;
        }

        float dist = float.MaxValue;
        bool see = false;
        if (targetable)
        {
            Vector3 d = player.position - transform.position;
            d.y = 0f;
            dist = d.magnitude;
            if (dist < 24f) see = CanSee();
            if (see) lastSeenPos = player.position;
            if (!Aware && kind != Kind.Captain && ((see && dist < 11.5f) || dist < 3.5f)) Alert(true);
        }

        if (Aware && targetable) Fight(dt, dist, see);
        else Idle(dt);

        aim = Mathf.MoveTowards(aim, Aware && targetable ? 1f : 0f, dt * 3f);
        if (sight != null && chargeT < 0f) sight.enabled = false;
    }

    void Idle(float dt)
    {
        Vector3 toHome = Home - transform.position;
        toHome.y = 0f;
        if (toHome.magnitude > 0.6f)
        {
            desired = toHome.normalized * 1.4f;
            facing = Quaternion.LookRotation(toHome.normalized);
        }
        else
        {
            // Stand guard and look around now and then.
            lookAround += dt;
            facing = Quaternion.Euler(0f, homeYaw + 35f * Mathf.Sin(lookAround * 0.35f + seed), 0f);
        }
    }

    void Fight(float dt, float dist, bool see)
    {
        Vector3 to = player.position - transform.position;
        to.y = 0f;
        Vector3 dirTo = to.sqrMagnitude > 0.001f ? to.normalized : transform.forward;
        facing = Quaternion.LookRotation(dirTo);

        float min = kind == Kind.Sniper ? 8f : kind == Kind.Captain ? 4.5f : 4f;
        float max = kind == Kind.Sniper ? 13f : kind == Kind.Captain ? 9f : 8f;
        float speed = kind == Kind.Captain ? (Enraged ? 2.1f : 1.6f) : kind == Kind.Sniper ? 1.9f : 2.3f;

        bool busy = burstLeft > 0 || chargeT >= 0f || broadsideT >= 0f || meleeT >= 0f;
        Vector3 move = Vector3.zero;
        if (!see)
        {
            Vector3 toSeen = lastSeenPos - transform.position;
            toSeen.y = 0f;
            if (toSeen.magnitude > 0.8f) move = toSeen.normalized;
            else move = dirTo;
        }
        else if (dist > max) move = dirTo;
        else if (dist < min) move = -dirTo;
        else
        {
            if (Time.time > nextStrafeFlip)
            {
                strafeSign = UnityEngine.Random.value < 0.5f ? -1f : 1f;
                nextStrafeFlip = Time.time + UnityEngine.Random.Range(1.4f, 2.8f);
            }
            move = Vector3.Cross(Vector3.up, dirTo) * strafeSign * 0.75f;
        }
        if (move.sqrMagnitude > 0.001f && Blocked(move.normalized))
        {
            strafeSign = -strafeSign;
            nextStrafeFlip = Time.time + 1.5f;
            move = Quaternion.AngleAxis(70f * strafeSign, Vector3.up) * move;
            if (Blocked(move.normalized)) move = Vector3.zero;
        }
        if (busy && kind != Kind.Captain) move *= 0.15f;   // plant the feet while firing
        if (broadsideT >= 0f) move = Vector3.zero;
        desired = move * speed;

        switch (kind)
        {
            case Kind.Grunt: GruntFire(see, dist); break;
            case Kind.Sniper: SniperFire(dt, see, dist); break;
            default: CaptainFight(dt, see, dist); break;
        }
    }

    bool Blocked(Vector3 dir)
    {
        int mask = ~((1 << Layer) | (1 << 2) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        return Physics.SphereCast(transform.position + Vector3.up * 0.7f, 0.28f * Scale, dir, out _, 0.75f, mask, QueryTriggerInteraction.Ignore);
    }

    // ------------------------------------------------------------ shooting

    void GruntFire(bool see, float dist)
    {
        if (burstLeft > 0)
        {
            if (Time.time >= nextBurstShot)
            {
                FireAt(Chest, 3.5f, BoltRed, 8f, 17f);
                burstLeft--;
                nextBurstShot = Time.time + 0.22f;
            }
            return;
        }
        if (see && aim > 0.85f && Time.time >= nextShot && dist < 17f)
        {
            burstLeft = UnityEngine.Random.value < 0.3f ? 3 : 2;
            nextBurstShot = Time.time;
            nextShot = Time.time + UnityEngine.Random.Range(1.7f, 2.5f);
        }
    }

    void SniperFire(float dt, bool see, float dist)
    {
        if (chargeT >= 0f)
        {
            chargeT += dt;
            // The sight follows for most of the charge, then locks: step aside!
            if (chargeT < 0.75f) lastAim = Chest;
            Vector3 m = Muzzle;
            Vector3 d = (lastAim - m).normalized;
            int mask = ~((1 << Layer) | (1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
            float len = Physics.Raycast(m, d, out RaycastHit hit, 30f, mask, QueryTriggerInteraction.Ignore) ? hit.distance : 30f;
            sight.enabled = true;
            sight.SetPosition(0, m);
            sight.SetPosition(1, m + d * len);
            float blink = chargeT > 0.75f ? (Mathf.Repeat(chargeT * 14f, 1f) > 0.5f ? 1f : 0.4f) : 0.55f;
            sight.startColor = new Color(1f, 0.2f, 0.15f, 0.2f * blink);
            sight.endColor = new Color(1f, 0.25f, 0.2f, 0.85f * blink);
            if (chargeT >= 1.1f)
            {
                FireAtExact(lastAim, BoltRed, 16f, 30f, 1.25f);
                chargeT = -1f;
                nextShot = Time.time + UnityEngine.Random.Range(2.6f, 3.4f);
            }
            return;
        }
        if (see && aim > 0.85f && Time.time >= nextShot && dist < 22f)
        {
            chargeT = 0f;
            lastAim = Chest;
            Sfx.Play(Sfx.Charge, 0.25f);
        }
    }

    Vector3 lastAim;

    void CaptainFight(float dt, bool see, float dist)
    {
        if (!Enraged && Health < MaxHealth * 0.5f)
        {
            Enraged = true;
            Shout?.Invoke(head.position + Vector3.up * 0.7f, "Genug! Jetzt gibt's eine Breitseite nach der anderen!");
            Sfx.Play(Sfx.Roar, 0.8f);
            CameraFollow.Shake(0.25f, 0.7f);
            nextBroadside = Time.time + 1.2f;
            RageStarted?.Invoke();
        }

        // Hook swipe at close range.
        if (meleeT >= 0f)
        {
            meleeT += dt;
            if (!meleeLanded && meleeT > 0.22f)
            {
                meleeLanded = true;
                Vector3 d = player.position - transform.position;
                d.y = 0f;
                if (d.magnitude < 2.4f)
                {
                    playerStats.Damage(16f);
                    playerController.Knockback(d.normalized * 7f + Vector3.up * 3f);
                    CameraFollow.Shake(0.15f, 0.25f);
                    Sfx.Play(Sfx.Crack, 0.6f);
                }
            }
            if (meleeT > 0.55f) meleeT = -1f;
            return;
        }
        if (dist < 2.1f && Time.time >= nextMelee && broadsideT < 0f)
        {
            meleeT = 0f;
            meleeLanded = false;
            nextMelee = Time.time + 1.5f;
            Sfx.Play(Sfx.Whoosh, 0.5f);
            return;
        }

        if (broadsideT >= 0f)
        {
            broadsideT += dt;
            DrawWarnRing(broadsideT / 1.15f);
            if (broadsideT >= 1.15f)
            {
                Broadside();
                broadsideT = -1f;
                warnRing.enabled = false;
                nextBroadside = Time.time + (Enraged ? 6f : 9f);
                nextShot = Time.time + 1.1f;
            }
            return;
        }
        if (Time.time >= nextBroadside)
        {
            broadsideT = 0f;
            Sfx.Play(Sfx.Charge, 0.45f);
            if (UnityEngine.Random.value < 0.6f) Shout?.Invoke(head.position + Vector3.up * 0.7f, "Breitseite!");
            return;
        }
        if (see && aim > 0.85f && Time.time >= nextShot)
        {
            int n = Enraged ? 7 : 5;
            Vector3 m = Muzzle;
            Vector3 dir = Chest - m;
            dir.y = 0f;
            dir.Normalize();
            for (int i = 0; i < n; i++)
            {
                float off = (i - (n - 1) * 0.5f) * (Enraged ? 10f : 12f);
                LaserBolt.Fire(m, Quaternion.AngleAxis(off, Vector3.up) * dir, SirenTeal, 9f, 14f, 0, true, 1.3f);
            }
            ShotsFired++;
            recoil = 1f;
            Fx.Flash(m, SirenTeal, 6f, 4f, 0.12f);
            Sfx.Play(Sfx.Siren, 0.45f);
            nextShot = Time.time + (Enraged ? 1.8f : 2.4f);
        }
    }

    void DrawWarnRing(float u)
    {
        warnRing.enabled = true;
        float r = Mathf.Lerp(0.5f, 3.2f, Mathf.SmoothStep(0f, 1f, u));
        Vector3 c = transform.position + Vector3.up * 0.12f;
        for (int i = 0; i < warnRing.positionCount; i++)
        {
            float a = i * Mathf.PI * 2f / (warnRing.positionCount - 1);
            warnRing.SetPosition(i, c + new Vector3(Mathf.Cos(a), 0f, Mathf.Sin(a)) * r);
        }
        float blink = Mathf.Repeat(u * 7f, 1f) > 0.5f ? 1f : 0.45f;
        warnRing.startColor = warnRing.endColor = new Color(1f, 0.5f, 0.15f, 0.85f * blink);
        flash = Mathf.Max(flash, 0.35f * blink);
    }

    void Broadside()
    {
        int n = Enraged ? 22 : 16;
        float start = UnityEngine.Random.Range(0f, 360f);
        Vector3 from = transform.position + Vector3.up * 1.1f;
        for (int i = 0; i < n; i++)
        {
            Vector3 d = Quaternion.Euler(0f, start + i * 360f / n, 0f) * Vector3.forward;
            LaserBolt.Fire(from + d * 0.6f, d, CannonFire, 10f, 9.5f, 0, true, 1.6f);
        }
        ShotsFired++;
        Fx.Flash(from, CannonFire, 9f, 7f, 0.25f);
        Fx.Burst(from, new Color(1f, 0.55f, 0.15f, 0.1f), new Color(0.35f, 0.33f, 0.32f, 1f), 26, 4f, 0.07f, 0.4f, 1f, 0.3f);
        Sfx.Play(Sfx.Broadside, 0.8f);
        CameraFollow.Shake(0.2f, 0.4f);
    }

    void FireAt(Vector3 target, float error, Color color, float damage, float speed)
    {
        Vector3 m = Muzzle;
        Vector3 dir = target - m;
        dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-error, error), Vector3.up) * dir;
        Shoot(m, dir, color, damage, speed, 1f);
    }

    void FireAtExact(Vector3 target, Color color, float damage, float speed, float width)
    {
        Vector3 m = Muzzle;
        Shoot(m, target - m, color, damage, speed, width);
    }

    void Shoot(Vector3 m, Vector3 dir, Color color, float damage, float speed, float width)
    {
        LaserBolt.Fire(m, dir, color, damage, speed, 0, true, width);
        ShotsFired++;
        recoil = 1f;
        Fx.Flash(m, color, 3.5f, 3f, 0.07f);
        float near = player != null ? Mathf.Clamp01(1.2f - (player.position - transform.position).magnitude / 25f) : 0.5f;
        Sfx.Play(Sfx.PirateShot, 0.4f * near);
    }

    // ------------------------------------------------------------ movement and animation

    void FixedUpdate()
    {
        if (dead) return;
        pushVelocity = Vector3.MoveTowards(pushVelocity, Vector3.zero, Time.fixedDeltaTime * 6f);
        Vector3 v = desired + pushVelocity;
        rb.velocity = new Vector3(v.x, rb.velocity.y, v.z);
        rb.MoveRotation(Quaternion.RotateTowards(rb.rotation, facing, Time.fixedDeltaTime * (Aware ? 420f : 160f)));
    }

    void LateUpdate()
    {
        if (model == null) return;
        float dt = Time.deltaTime;
        Vector3 flat = rb != null && !dead ? new Vector3(rb.velocity.x, 0f, rb.velocity.z) : Vector3.zero;
        smoothSpeed = Mathf.Lerp(smoothSpeed, flat.magnitude, 1f - Mathf.Exp(-10f * dt));
        float walk = Mathf.Clamp01(smoothSpeed / 1.4f);
        phase += dt * smoothSpeed * 4.2f / Scale;
        float swing = Mathf.Sin(phase) * 34f * walk;
        float breathe = Mathf.Sin(Time.time * 1.8f + seed);

        if (!dead)
        {
            for (int s = 0; s < 2; s++)
            {
                float sign = s == 0 ? 1f : -1f;
                hip[s].localRotation = Quaternion.Euler(-swing * sign, 0f, 0f);
                float bend = Mathf.Max(0f, Mathf.Sin(phase + (s == 0 ? 0f : Mathf.PI) + 0.9f));
                knee[s].localRotation = Quaternion.Euler(48f * bend * walk, 0f, 0f);
            }
            pelvis.localPosition = new Vector3(0f, 0.93f - Mathf.Abs(Mathf.Cos(phase)) * 0.035f * walk, 0f);
            torso.localRotation = Quaternion.Euler(4f * walk - 14f * flinch + 1.2f * breathe, 5f * Mathf.Sin(phase) * walk, 0f);
            head.localRotation = Quaternion.Euler(-3f * breathe, Aware ? 0f : 18f * Mathf.Sin(Time.time * 0.6f + seed), 0f);

            // Gun arm: hangs loosely while idle, raised straight at the target while fighting.
            float a = Mathf.SmoothStep(0f, 1f, aim);
            float idlePitch = swing * 0.6f - 8f;
            float aimPitch = -90f - 12f * recoil;
            shoulder[0].localRotation = Quaternion.Euler(Mathf.Lerp(idlePitch, aimPitch, a), 0f, Mathf.Lerp(-6f, 0f, a));
            elbow[0].localRotation = Quaternion.Euler(Mathf.Lerp(-12f, 0f, a), 0f, 0f);

            // Free arm: swings; the captain props the rifle on his hook; a hook swipe overrides.
            Quaternion left = Quaternion.Euler(-swing * 0.7f - 6f, 0f, 8f);
            Quaternion leftElbow = Quaternion.Euler(-14f, 0f, 0f);
            if (kind == Kind.Captain)
            {
                left = Quaternion.Slerp(left, Quaternion.Euler(-62f, 0f, -38f), a);
                leftElbow = Quaternion.Slerp(leftElbow, Quaternion.Euler(-48f, 0f, 0f), a);
                if (meleeT >= 0f)
                {
                    float u = meleeT / 0.55f;
                    float wind = Mathf.Sin(Mathf.Clamp01(u * 2.5f) * Mathf.PI * 0.5f);
                    float strike = Mathf.SmoothStep(0f, 1f, Mathf.InverseLerp(0.3f, 0.6f, u));
                    left = Quaternion.Euler(-100f * wind + 20f * strike, 0f, 70f * wind - 120f * strike);
                    leftElbow = Quaternion.Euler(-30f, 0f, 0f);
                }
                if (broadsideT >= 0f)   // braces, rifle raised to the ceiling
                {
                    float u = Mathf.Clamp01(broadsideT / 0.4f);
                    shoulder[0].localRotation = Quaternion.Slerp(shoulder[0].localRotation, Quaternion.Euler(-160f, 0f, 0f), u);
                }
            }
            else if (kind == Kind.Sniper && a > 0f)
            {
                left = Quaternion.Slerp(left, Quaternion.Euler(-75f, 0f, -30f), a);   // steadies the long blaster
                leftElbow = Quaternion.Slerp(leftElbow, Quaternion.Euler(-40f, 0f, 0f), a);
            }
            shoulder[1].localRotation = left;
            elbow[1].localRotation = leftElbow;
        }

        // Hit flash (and a red glow while the captain rages).
        float rage = Enraged && !dead ? 0.12f + 0.1f * Mathf.Sin(Time.time * 6f) : 0f;
        float f = Mathf.Max(flash, rage);
        block.SetColor("_Flash", new Color(1f, 0.32f, 0.25f, f * 0.85f));
        foreach (var r in renderers) if (r != null) r.SetPropertyBlock(block);
        if (gunGlow != null) gunGlow.intensity = dead ? 0f : 1.1f + 0.4f * Mathf.Sin(Time.time * 3f) + (Enraged ? 0.6f : 0f);
    }

    // ------------------------------------------------------------ damage

    public void TakeDamage(float amount, Vector3 point, Vector3 direction)
    {
        if (dead) return;
        if (kind == Kind.Captain && !Aware) return;   // behind his gate until the fight starts
        Health = Mathf.Max(0f, Health - amount);
        LastHitTime = Time.time;
        flash = 1f;
        flinch = kind == Kind.Captain ? 0.3f : 1f;
        direction.y = 0f;
        pushVelocity += direction.normalized * (kind == Kind.Captain ? 0.15f : 1.2f);
        Fx.Burst(point, new Color(0.9f, 0.25f, 0.2f, 1f), new Color(0.35f, 0.3f, 0.3f, 1f), 6, 2f, 0.04f, 1.2f, 0.5f, 0.05f);
        Enemies.ReportHit(this, amount, point);
        if (!Aware) Alert(true);
        if (Health <= 0f) Die();
    }

    void Die()
    {
        dead = true;
        DeathTime = Time.time;
        desired = Vector3.zero;
        if (sight != null) sight.enabled = false;
        if (warnRing != null) warnRing.enabled = false;
        capsule.enabled = false;
        rb.isKinematic = true;
        bool cap = kind == Kind.Captain;
        Enemies.ReportKill(this, cap ? "Käpt'n besiegt!" : DeathLines[UnityEngine.Random.Range(0, DeathLines.Length)]);
        Sfx.Play(cap ? Sfx.Roar : Sfx.Arr, cap ? 0.7f : 0.4f);
        Vector3 core = transform.position + Vector3.up * 1.1f * Scale;
        Fx.Burst(core, new Color(1f, 0.4f, 0.25f, 0.1f), new Color(1f, 0.85f, 0.6f, 0.2f), cap ? 40 : 16, 3.5f, 0.05f, 0.4f, 0.9f, 0.2f);
        Fx.Flash(core, cap ? SirenTeal : BoltRed, cap ? 8f : 4f, cap ? 8f : 4f, 0.3f);
        if (!cap)
        {
            ItemDrop.DropLoot(transform.position, false);
            ItemDrop.MaybeDropRareWear(transform.position, 0.12f);
            ItemDrop.MaybeDropGun(transform.position, 0.08f, Rarity.Uncommon);   // pirates carry better guns
            ItemDrop.MaybeDropMod(transform.position, 0.12f);
        }
        else if (gun != hand) gun.gameObject.SetActive(false);   // Sirenengesang falls to the floor (Dungeon drops it)
        Defeated?.Invoke(this);
        StartCoroutine(Fall());
    }

    IEnumerator Fall()
    {
        Quaternion start = model.localRotation;
        for (float t = 0f; t < 0.55f; t += Time.deltaTime)
        {
            float u = Mathf.SmoothStep(0f, 1f, t / 0.55f);
            model.localRotation = start * Quaternion.Euler(-84f * u, 0f, 0f);
            shoulder[0].localRotation = Quaternion.Slerp(shoulder[0].localRotation, Quaternion.Euler(-150f, 0f, 20f), u);
            shoulder[1].localRotation = Quaternion.Slerp(shoulder[1].localRotation, Quaternion.Euler(-150f, 0f, -20f), u);
            yield return null;
        }
        flash = 0f;
        yield return new WaitForSeconds(kind == Kind.Captain ? 5f : 2.5f);
        for (float t = 0f; t < 1.5f; t += Time.deltaTime)
        {
            model.localPosition = Vector3.down * (t / 1.5f) * 0.7f;
            yield return null;
        }
        Destroy(gameObject);
    }
}
