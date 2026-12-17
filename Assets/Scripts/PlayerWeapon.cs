using System;
using UnityEngine;

// Laser weapons: while a gun is the selected hotbar item the cowboy raises it and turns towards the mouse.
// The pistol fires one bolt per click; the rifle is shouldered with both hands and fires while the button is held.
// Every shot uses one round of the weapon's ammo from the inventory. Recoil kicks the arms after the animation.
public class PlayerWeapon : MonoBehaviour
{
    public float muzzleHeight = 1.4f;   // height of the barrel above the feet when aiming

    /// <summary>A gun drawn and pointing at the mouse.</summary>
    public bool Aiming { get; private set; }
    public Vector3 AimPoint { get; private set; }
    /// <summary>1 right after a shot, decays to 0 (HUD crosshair and arm kick).</summary>
    public float Recoil { get; private set; }
    public int ShotsFired { get; private set; }
    /// <summary>Selected gun, or null.</summary>
    public ItemData Gun { get; private set; }
    /// <summary>The selected gun's own copy (rarity, mods), or null.</summary>
    public WeaponState State { get; private set; }
    /// <summary>Shots the ammo-saving cell paid for (tests).</summary>
    public int SavedShots { get; private set; }
    /// <summary>Rounds of the selected gun's ammo in the inventory (-1 without a gun).</summary>
    public int Ammo => Gun == null ? -1 : Gun.charges > 0 ? Mathf.FloorToInt(charge) : inventory.Count(Gun.ammo);
    /// <summary>Self-charging guns (the mythic rifle): shots left in the drum, refilling over time.</summary>
    public float Charge => charge;
    float charge = 6f;
    /// <summary>Last time the trigger was pulled on an empty gun (HUD flashes the ammo counter).</summary>
    public float EmptyClickTime { get; private set; } = -10f;

    public event Action<string> Notice;

    /// <summary>Tests can aim here instead of the mouse.</summary>
    public Vector3? ForcedAimPoint { get; set; }
    /// <summary>Tests: the trigger is held down while true (the pistol fires once per press).</summary>
    public bool ForceTrigger { get; set; }

    PlayerController controller;
    PlayerInteraction interaction;
    Inventory inventory;
    PlayerStats stats;
    CowboyAnimator anim;
    Camera cam;
    Transform upperArmR, chest, handR, upperArmL, forearmL, handL;
    bool wasArmed;
    float nextShot, queuedUntil = -1f, lastEmptyNotice = -10f;
    bool lastTrigger;
    GameObject lastHeld;
    Vector3 heldBaseLocal;

    void Start()
    {
        controller = GetComponent<PlayerController>();
        interaction = GetComponent<PlayerInteraction>();
        inventory = GetComponent<Inventory>();
        stats = GetComponent<PlayerStats>();
        anim = GetComponentInChildren<CowboyAnimator>();
        cam = Camera.main;
        foreach (var t in GetComponentsInChildren<Transform>(true))
        {
            if (t.name == "UpperArm.R") upperArmR = t;
            else if (t.name == "Chest") chest = t;
            else if (t.name == "Hand.R") handR = t;
            else if (t.name == "UpperArm.L") upperArmL = t;
            else if (t.name == "Forearm.L") forearmL = t;
            else if (t.name == "Hand.L") handL = t;
        }
    }

    void Update()
    {
        if (anim == null || !anim.Ready) return;

        var slot = inventory.SelectedSlot;
        Gun = !slot.Empty && slot.Data.use == ItemUse.Weapon ? slot.Data : null;
        State = Gun != null ? slot.gun : null;
        bool armed = Gun != null && !stats.IsDead && !interaction.Busy && !interaction.Using
                     && !GameHUD.ScreenOpen && !controller.Running && interaction.HeldId == Gun.id;
        Aiming = armed;
        anim.Aiming = armed;
        if (Gun != null) anim.AimTwoHanded = Gun.twoHanded;

        bool trigger = ForceTrigger || Input.GetMouseButton(0);
        bool pressed = trigger && !lastTrigger;
        lastTrigger = trigger;

        if (armed)
        {
            AimPoint = ForcedAimPoint ?? MouseAimPoint();
            Vector3 d = AimPoint - transform.position;
            d.y = 0f;
            controller.AimDirection = d.sqrMagnitude > 0.09f ? d.normalized : (Vector3?)null;

            // A click is remembered briefly, so a shot right after drawing the gun isn't lost.
            if (pressed) queuedUntil = Time.time + 0.35f;
            bool wantShot = Time.time <= queuedUntil || (Gun.automatic && trigger);
            if (wantShot && Time.time >= nextShot && ReadyToFire())
            {
                queuedUntil = -1f;
                if (Ammo > 0) Fire();
                else if (pressed || !Gun.automatic || Time.time - EmptyClickTime > 0.5f) DryFire();
            }
        }
        else
        {
            if (wasArmed) controller.AimDirection = null;   // (a grenade in the hand turns him itself)
            queuedUntil = -1f;
        }
        wasArmed = armed;
        Recoil = Mathf.MoveTowards(Recoil, 0f, Time.deltaTime * (Gun != null && Gun.automatic ? 10f : 7f));
        // The siren drum sings itself full again, a bit slower right after a shot.
        var mythic = Items.Get(ItemId.MythicRifle);
        if (charge < mythic.charges && Time.time > nextShot + 0.25f)
        {
            float before = charge;
            charge = Mathf.Min(mythic.charges, charge + Time.deltaTime / mythic.chargeSeconds);
            if (Mathf.Floor(charge) > Mathf.Floor(before) && Gun == mythic && Aiming) Sfx.Play(Sfx.Clink, 0.15f);
        }
    }

    bool ReadyToFire()
    {
        if (anim.AimWeight < 0.75f) return false;
        Vector3 d = AimPoint - transform.position;
        d.y = 0f;
        return d.sqrMagnitude < 0.09f || Vector3.Angle(transform.forward, d) < 30f;
    }

    /// <summary>Where the mouse ray crosses the horizontal plane at barrel height.</summary>
    Vector3 MouseAimPoint()
    {
        var plane = new Plane(Vector3.up, new Vector3(0f, transform.position.y + muzzleHeight, 0f));
        Ray ray = cam.ScreenPointToRay(Input.mousePosition);
        if (plane.Raycast(ray, out float enter)) return ray.GetPoint(enter);
        return transform.position + transform.forward * 5f + Vector3.up * muzzleHeight;
    }

    Vector3 Muzzle => interaction.Held != null && Gun != null
        ? interaction.Held.transform.TransformPoint(Gun.muzzle)
        : transform.position + Vector3.up * muzzleHeight + transform.forward * 0.6f;

    void Fire()
    {
        var gun = Gun;
        var st = (State ?? WeaponState.Create(gun.id)).Stats();
        nextShot = Time.time + st.fireInterval;
        if (st.ammoSave > 0f && UnityEngine.Random.value < st.ammoSave) SavedShots++;   // the saver cell pays
        else if (gun.charges > 0) charge = Mathf.Max(0f, charge - 1f);
        else
        {
            int ammoSlot = inventory.IndexOf(gun.ammo);
            if (ammoSlot >= 0) inventory.RemoveOne(ammoSlot);
        }
        ShotsFired++;

        Vector3 muzzle = Muzzle;
        Vector3 dir = AimPoint - muzzle;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.36f) dir = transform.forward;
        dir.Normalize();
        if (st.jitter > 0f)   // a little spread when hosing
            dir = Quaternion.AngleAxis(UnityEngine.Random.Range(-st.jitter, st.jitter), Vector3.up) * dir;

        Color c = gun.boltColor;
        float width = gun.mythic ? 1.4f : 1f;
        for (int i = 0; i < st.pellets; i++)
        {
            float off = (i - (st.pellets - 1) * 0.5f) * st.fan;
            float dmg = st.damage * (1f + inventory.DamageBonus);
            bool crit = st.crit > 0f && UnityEngine.Random.value < st.crit;
            if (crit) dmg *= 2f;   // bounty sight: a fat golden bolt
            LaserBolt.Fire(muzzle, Quaternion.AngleAxis(off, Vector3.up) * dir, crit ? Color.Lerp(c, new Color(1f, 0.85f, 0.3f), 0.6f) : c,
                           dmg, st.boltSpeed, st.pierce, false, crit ? width * 1.5f : width, st.burn);
        }
        Recoil = gun.automatic ? Mathf.Min(1f, Recoil + 0.55f) : 1f;
        Fx.Flash(muzzle + dir * 0.05f, c, gun.mythic ? 8f : 5f, gun.mythic ? 5f : 3.5f, gun.mythic ? 0.14f : 0.08f);
        Fx.Burst(muzzle + dir * 0.04f, new Color(c.r, c.g, c.b, 0.05f), new Color(0.9f, 0.95f, 1f, 0.1f), gun.mythic ? 16 : 6, 1.6f, 0.025f, 0f, 0.14f, 0.01f);
        if (gun.mythic)
        {
            Sfx.Play(Sfx.Siren, 0.55f);
            CameraFollow.Shake(0.06f, 0.15f);
        }
        else if (gun.automatic) Sfx.Play(Sfx.RifleShot, 0.42f);
        else Sfx.Play(Sfx.Laser, 0.5f);
    }

    void DryFire()
    {
        nextShot = Time.time + 0.25f;
        EmptyClickTime = Time.time;
        Sfx.Play(Sfx.DryClick, 0.6f);
        if (Time.time - lastEmptyNotice > 2.5f)
        {
            lastEmptyNotice = Time.time;
            Notice?.Invoke(Gun.charges > 0 ? $"{(State != null ? State.Name : Gun.name)} lädt sich auf …" : $"Keine {Items.Get(Gun.ammo).name} – durchsuche Kisten");
        }
    }

    void LateUpdate()
    {
        if (anim == null || !anim.Ready) return;
        float w = anim.AimWeight;
        Vector3 right = transform.right;
        bool rifle = Gun != null && Gun.twoHanded;

        // Kick: the pistol arm snaps up a little and the chest rocks back, then settle.
        float kick = Recoil * Recoil * w;
        if (kick > 0f)
        {
            if (chest != null) chest.rotation = Quaternion.AngleAxis((rifle ? -2.5f : -3.5f) * kick, right) * chest.rotation;
            if (!rifle && upperArmR != null) upperArmR.rotation = Quaternion.AngleAxis(-9f * kick, right) * upperArmR.rotation;
        }

        // The aim clips point the gun straight ahead; line it up with the actual aim.
        var held = interaction.Held;
        if (held == null || Gun == null || interaction.HeldId != Gun.id) return;
        if (held != lastHeld) { lastHeld = held; heldBaseLocal = held.transform.localPosition; }
        held.transform.localPosition = heldBaseLocal;   // undo last frame's recoil slide
        // Aiming, the gun sits straight in the fist (the rifle only hangs barrel-down while carried).
        held.transform.localRotation = Quaternion.Slerp(Gun.holdRotation, Quaternion.identity, Mathf.SmoothStep(0f, 1f, w));
        if (w <= 0f) return;
        Vector3 dir = AimPoint - held.transform.position;
        dir.y = 0f;
        if (dir.sqrMagnitude < 0.36f) dir = transform.forward;
        Quaternion aim = Quaternion.LookRotation(dir.normalized, Vector3.up) * Quaternion.Euler((rifle ? -6f : -14f) * kick, 0f, 0f);
        // Turn the wrist, not the gun in the hand: the fist stays closed around the grip.
        Quaternion delta = aim * Quaternion.Inverse(held.transform.rotation);
        Quaternion bend = Quaternion.Slerp(Quaternion.identity, delta, Mathf.SmoothStep(0f, 1f, w));
        if (handR != null) handR.rotation = bend * handR.rotation;
        else held.transform.rotation = bend * held.transform.rotation;
        if (rifle)   // the rifle slides back into the shoulder
        {
            held.transform.position -= held.transform.forward * 0.035f * kick;
            SupportHand(held.transform.TransformPoint(Gun.supportGrip), held.transform, w);
        }
    }

    /// <summary>Last support-hand miss in metres (tests).</summary>
    public float SupportError { get; private set; }

    /// <summary>Two-bone IK: the left fist closes around the rifle's foregrip from below.</summary>
    void SupportHand(Vector3 grip, Transform gun, float w)
    {
        var socket = anim.LeftGrip;
        if (socket == null || upperArmL == null || forearmL == null || handL == null) return;
        Vector3 back = (-gun.up + -transform.right * 0.55f).normalized;
        Quaternion fist = Quaternion.LookRotation(gun.forward, back) * Quaternion.Inverse(socket.localRotation);
        fist = Quaternion.Slerp(handL.rotation, fist, w);
        Quaternion keep = handL.rotation;
        handL.rotation = fist;
        Vector3 wrist = Vector3.Lerp(handL.position, grip - (socket.position - handL.position), w);
        handL.rotation = keep;

        Vector3 a = upperArmL.position, b = forearmL.position, c = handL.position;
        float ab = (b - a).magnitude, bc = (c - b).magnitude;
        Vector3 to = wrist - a;
        float dist = Mathf.Clamp(to.magnitude, Mathf.Abs(ab - bc) + 0.01f, ab + bc - 0.001f);
        Vector3 dirT = to.normalized;
        Vector3 pole = -transform.up * 0.8f - transform.right * 0.45f;
        Vector3 bendDir = Vector3.ProjectOnPlane(pole, dirT).normalized;
        float cosA = Mathf.Clamp((ab * ab + dist * dist - bc * bc) / (2f * ab * dist), -1f, 1f);
        Vector3 elbow = a + dirT * (cosA * ab) + bendDir * (Mathf.Sqrt(1f - cosA * cosA) * ab);
        upperArmL.rotation = Quaternion.FromToRotation(b - a, elbow - a) * upperArmL.rotation;
        b = forearmL.position;
        forearmL.rotation = Quaternion.FromToRotation(handL.position - b, a + dirT * dist - b) * forearmL.rotation;
        handL.rotation = fist;
        SupportError = (socket.position - grip).magnitude;
    }
}
