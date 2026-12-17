using System.Collections.Generic;
using UnityEngine;

// Old Fenn, the fisherman at the lake in the south-west. Stands at the end of his pier with his rod out, the
// bobber twitching now and then. Turns his head when the player comes close and the whole body when spoken to.
// Gives the side quest against Käpt'n Eisenbart, or thanks the player (with a reward) if the pirates are
// already beaten. Rigid parts on the pirates' joint layout (BlenderScripts/lakeside.py).
public class Fenn : Interactable
{
    public static Fenn Instance { get; private set; }
    public static readonly Color Accent = new Color(1f, 0.78f, 0.3f);

    Transform model, pelvis, torso, head, hand, rod, bobber;
    readonly Transform[] shoulder = new Transform[2], elbow = new Transform[2], hip = new Transform[2], knee = new Transform[2];
    LineRenderer line;
    Vector3 bobberHome;
    float homeYaw, yaw, headYaw, talkBlend;
    float nibbleStart = -10f, nextNibble;
    Transform player;
    bool talking;

    public bool Talking => talking;
    public Vector3 HeadTop => head != null ? head.position + Vector3.up * 0.55f : transform.position + Vector3.up * 2.1f;
    public Vector3 BobberPosition => bobber != null ? bobber.position : bobberHome;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics() => Instance = null;

    public static Fenn Create(Vector3 position, float yaw, Vector3 bobberAt, Transform parent)
    {
        var go = new GameObject("Fenn");
        go.transform.SetParent(parent, false);
        go.transform.position = position;
        var f = go.AddComponent<Fenn>();
        f.homeYaw = f.yaw = yaw;
        f.bobberHome = bobberAt;
        var capsule = go.AddComponent<CapsuleCollider>();
        capsule.radius = 0.3f;
        capsule.height = 1.8f;
        capsule.center = new Vector3(0f, 0.9f, 0f);
        f.BuildRig();
        Instance = f;
        return f;
    }

    void BuildRig()
    {
        model = new GameObject("Model").transform;
        model.SetParent(transform, false);
        model.rotation = Quaternion.Euler(0f, yaw, 0f);
        pelvis = Joint("Pelvis", model, new Vector3(0f, 0.93f, 0f), "fisher_pelvis");
        torso = Joint("Torso", pelvis, new Vector3(0f, 0.05f, 0f), "fisher_torso");
        head = Joint("Head", torso, new Vector3(0f, 0.53f, 0f), "fisher_head");
        for (int s = 0; s < 2; s++)
        {
            float x = s == 0 ? 1f : -1f;   // 0 = right (rod hand), 1 = left
            shoulder[s] = Joint("Shoulder", torso, new Vector3(0.215f * x, 0.45f, 0f), "fisher_arm_upper");
            elbow[s] = Joint("Elbow", shoulder[s], new Vector3(0f, -0.28f, 0f), "fisher_arm_lower");
            hip[s] = Joint("Hip", pelvis, new Vector3(0.095f * x, -0.04f, 0f), "fisher_leg_upper");
            knee[s] = Joint("Knee", hip[s], new Vector3(0f, -0.43f, 0f), "fisher_leg_lower");
        }
        hand = new GameObject("Hand").transform;
        hand.SetParent(elbow[0], false);
        hand.localPosition = new Vector3(0f, -0.27f, -0.02f);
        rod = new GameObject("Rod").transform;
        rod.SetParent(transform, false);
        Fx.SpawnModel("fishing_rod", rod);
        bobber = new GameObject("Bobber").transform;
        bobber.SetParent(transform, false);
        Fx.SpawnModel("bobber", bobber);
        bobber.position = bobberHome;

        line = new GameObject("Line").AddComponent<LineRenderer>();
        line.transform.SetParent(transform, false);
        line.sharedMaterial = new Material(Shader.Find("Sprites/Default")) { name = "FishingLine" };
        line.startColor = line.endColor = new Color(0.92f, 0.95f, 1f, 0.75f);
        line.widthMultiplier = 0.012f;
        line.positionCount = 12;
        line.useWorldSpace = true;
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        nextNibble = Time.time + Random.Range(4f, 8f);
    }

    Transform Joint(string name, Transform parent, Vector3 local, string modelName)
    {
        var j = new GameObject(name).transform;
        j.SetParent(parent, false);
        j.localPosition = local;
        Fx.SpawnModel(modelName, j);
        return j;
    }

    void Start()
    {
        var pc = FindObjectOfType<PlayerController>();
        if (pc != null) player = pc.transform;
        Pirate.Defeated += OnPirateDefeated;
    }

    void OnDestroy()
    {
        Pirate.Defeated -= OnPirateDefeated;
        if (Instance == this) Instance = null;
    }

    static void OnPirateDefeated(Pirate p)
    {
        if (p.IsBoss) Quests.CaptainDefeated();
    }

    // ------------------------------------------------------------ talking (E)

    public override bool Available => !talking && !GameHUD.DialogOpen;
    public override float ExtraReach => 0.8f;
    public override Vector3 PromptAnchor => head.position + Vector3.up * 0.75f;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return "Mit Fenn sprechen";
    }

    public override bool Use(PlayerInteraction who)
    {
        var hud = GameHUD.Instance;
        if (hud == null) return false;
        talking = true;
        if (!hud.StartDialog("Fenn", "Fischer am Spiegelsee", Accent, BuildDialog(who), () => talking = false, transform))
        {
            talking = false;
            return false;
        }
        return true;
    }

    static DialogNode Say(string text, DialogNode next = null, System.Action onShow = null) =>
        new DialogNode { text = text, next = next, onShow = onShow };

    DialogNode BuildDialog(PlayerInteraction who)
    {
        bool first = !Quests.MetFenn;
        Quests.MeetFenn();
        string hello = first
            ? "Na sieh mal einer an – Besuch! Hier draußen am Spiegelsee verirrt sich sonst nur der Nebel. Ich bin <b>Fenn</b>."
            : "Ah, du schon wieder! Setz dich, die Fische laufen eh nicht weg.";

        if (Quests.Pirates == Quests.PirateState.Done)
            return Say(first ? hello : IdleLine(), Say(ShipLine()));

        if (Quests.FennWaiting)
        {
            DialogNode reward = Say("Hier, nimm das. Hab ich vor Jahren aus dem See gezogen – poliert und geölt, die tut noch ihren Dienst. Und ein Teil von meinem Werkzeug, das die Halunken geklaut hatten.",
                Say("Komm wieder vorbei, wenn du magst. Die Fische beißen endlich wieder!", Say(ShipLine())),
                () => GiveReward(who));
            if (Quests.Pirates == Quests.PirateState.Active)
                return Say("Du hast es tatsächlich geschafft! Ich hab den Krach bis hierher gehört. Eisenbart ist erledigt – endlich Ruhe am See!", reward);
            return Say(hello, Say("Moment mal … <b>du</b> bist das, der Käpt'n Eisenbart erledigt hat? Die ganze Gegend redet von nichts anderem!",
                Say("Die Bande hat mir jahrelang die Fische gestohlen, meine Netze zerschnitten, sogar meinen Kochtopf geklaut. Ohne dich hätte ich hier bald zusammengepackt. Danke, Fremder!", reward)));
        }

        if (Quests.Pirates == Quests.PirateState.Active)
            return Say("Eisenbart treibt immer noch sein Unwesen? Die Höhle liegt ganz oben am <b>Ende des Nordpfads</b>. Pass auf die Scharfschützen hinter den Fässern auf!",
                Say(ShipLine()));

        // Pirates still around, quest not taken yet: offer it.
        var offer = new DialogNode
        {
            text = "Käpt'n <b>Eisenbart</b> und seine Raumpiraten hausen in der Höhle am Ende des Nordpfads. Sie stehlen meine Fische, mein Werkzeug – einfach alles! Könntest du … ihnen eine Lektion erteilen?",
        };
        var accept = Say("Du würdest das tun? Dann sei vorsichtig: Eisenbart trägt eine Flinte, die singt wie eine Sirene. Bring sie zum Schweigen – und komm danach zu mir zurück. Ich hab was für dich!",
            null, Quests.AcceptPirates);
        var later = Say("Überleg's dir in Ruhe. Ich bin hier – wo sollte ich auch sonst sein?");
        var info = new DialogNode
        {
            text = "Ein gutes Dutzend Halunken. Scharfschützen hinter Rumfässern, Kanonen … und ganz hinten, hinter einem Eisengitter, sitzt Eisenbart auf seinem Thron und zählt mein Geld. Sein Bart ist aus genieteten Eisenplatten, sagt man.",
        };
        var choices = new List<(string, System.Func<DialogNode>)>
        {
            ("Ich kümmere mich um Eisenbart.", () => accept),
            ("Erzähl mir mehr über die Piraten.", () => info),
            ("Vielleicht später.", () => later),
        };
        offer.choices = choices;
        info.choices = choices;
        if (first)
            return Say(hello, Say("Mein ganzes Leben hab ich an diesem See geangelt. Ruhig war's hier … bis diese Raumpiraten aufgetaucht sind.", offer));
        return Say(hello, offer);
    }

    static string ShipLine()
    {
        switch (Quests.Main)
        {
            case Quests.MainStage.RepairShip:
                return "Dein Schiff beim Lager ist noch kaputt? Die Ersatzteile liegen über die Wiese verstreut – schau auf deine Karte (M), da sind die Suchkreise.";
            case Quests.MainStage.OpenStarMap:
            case Quests.MainStage.Travel:
                return "Dein Schiff läuft wieder? Dann ab ins Cockpit und wirf einen Blick auf die Sternenkarte. Bring mir von Kryos einen Eisfisch mit!";
            default:
                return $"Na, wie war's da draußen bei {Quests.LastTrip ?? "den Sternen"}? Erzähl's mir irgendwann bei einem gegrillten Fisch.";
        }
    }

    static readonly string[] Idle =
    {
        "Weißt du, was das Schönste am Angeln ist? Die Fische erzählen nichts weiter.",
        "Seit Eisenbart weg ist, schlafe ich wieder wie ein Stein. Wie ein Steinwesen, haha!",
        "Der Spiegelsee heißt so, weil man bei Windstille die Sterne darin sieht. Manchmal auch Raumschiffe.",
    };

    static string IdleLine() => Idle[Random.Range(0, Idle.Length)];

    /// <summary>Thanks for beating Eisenbart: an epic gun, a mod and some bars.</summary>
    void GiveReward(PlayerInteraction who)
    {
        if (Quests.Pirates == Quests.PirateState.Done) return;
        Quests.FinishPirates();
        var inv = who != null ? who.GetComponent<Inventory>() : null;
        ItemId gunId = Random.value < 0.5f ? ItemId.LaserRifle : ItemId.LaserPistol;
        var gun = WeaponState.Create(gunId, Rarity.Epic);
        ItemId mod = WeaponMods.Roll();
        Vector3 at = who != null ? who.transform.position : transform.position;
        void Give(ItemId id, int n, WeaponState g = null)
        {
            int put = inv != null ? inv.Add(id, n, g) : 0;
            if (put < n) ItemDrop.Spawn(id, n - put, at + Vector3.up * 1.2f, at + Random.insideUnitSphere.normalized * 0.8f, g);
        }
        Give(gunId, 1, gun);
        Give(mod, 1);
        Give(ItemId.Snack, 3);
        Sfx.Play(Sfx.Fanfare, 0.5f);
        GameHUD.Instance?.Announce($"Auftrag erfüllt: Piratenplage  –  Fenn schenkt dir: {Rarities.Name(Rarity.Epic).ToUpperInvariant()} {gun.Name}, {Items.Get(mod).name}, 3 Kosmo-Riegel");
    }

    // ------------------------------------------------------------ animation

    void Update()
    {
        float t = Time.time, dt = Time.deltaTime;
        if (player == null)
        {
            var pc = FindObjectOfType<PlayerController>();
            if (pc == null) return;
            player = pc.transform;
        }
        Vector3 to = player.position - transform.position;
        to.y = 0f;
        float dist = to.magnitude;
        if (dist > 60f) return;
        float toYaw = Mathf.Atan2(to.x, to.z) * Mathf.Rad2Deg;

        talkBlend = Mathf.MoveTowards(talkBlend, talking ? 1f : 0f, dt * 2.5f);
        float k = Mathf.SmoothStep(0f, 1f, talkBlend);
        yaw = Mathf.MoveTowardsAngle(yaw, talking ? toYaw : homeYaw, dt * 160f);
        model.rotation = Quaternion.Euler(0f, yaw, 0f);

        // Head follows the player when close, otherwise watches the bobber.
        float look = dist < 7f || talking ? Mathf.Clamp(Mathf.DeltaAngle(yaw, toYaw), -75f, 75f) : 0f;
        headYaw = Mathf.LerpAngle(headYaw, look, 1f - Mathf.Exp(-5f * dt));
        bool typing = talking && GameHUD.DialogTyping;
        float nod = typing ? Mathf.Sin(t * 7f) * 4f : 0f;
        head.localRotation = Quaternion.Euler(Mathf.Lerp(12f, -4f, k) + nod, headYaw * 0.65f, 0f);

        float breathe = Mathf.Sin(t * 1.7f);
        pelvis.localPosition = new Vector3(0f, 0.93f + breathe * 0.004f, 0f);
        torso.localRotation = Quaternion.Euler(Mathf.Lerp(7f, 2f, k) + breathe * 1.2f, headYaw * 0.35f, 0f);
        for (int s = 0; s < 2; s++)
        {
            float x = s == 0 ? 1f : -1f;
            hip[s].localRotation = Quaternion.Euler(-4f, 0f, 2f * x);
            knee[s].localRotation = Quaternion.Euler(6f, 0f, 0f);
        }

        // Arms: both on the rod while fishing; talking he holds it upright and gestures with the left hand.
        float g = typing ? 1f : 0f;
        gesture = Mathf.MoveTowards(gesture, g, dt * 3f);
        shoulder[0].localRotation = Quaternion.Euler(Mathf.Lerp(-52f, -22f, k), 0f, Mathf.Lerp(6f, 10f, k));
        elbow[0].localRotation = Quaternion.Euler(Mathf.Lerp(-38f, -70f, k), 0f, 0f);
        float wave = Mathf.Sin(t * 4.2f) * gesture;
        shoulder[1].localRotation = Quaternion.Euler(Mathf.Lerp(-48f, -28f - 22f * gesture, k), 0f, Mathf.Lerp(-24f, -12f, k));
        elbow[1].localRotation = Quaternion.Euler(Mathf.Lerp(-50f, -65f + 25f * wave, k), Mathf.Lerp(0f, 25f * wave, k), 0f);

        // Rod in the right hand; the tip dips when a fish nibbles.
        float nibble = t - nibbleStart;
        float dip = nibble < 1.3f ? Mathf.Abs(Mathf.Sin(nibble * 17f)) * (1f - nibble / 1.3f) : 0f;
        if (t > nextNibble && !talking)
        {
            nibbleStart = t;
            nextNibble = t + Random.Range(6f, 12f);
            Fx.Burst(bobberHome + Vector3.up * 0.03f, new Color(0.7f, 0.85f, 0.95f, 1f), new Color(1f, 1f, 1f, 1f), 8, 1.1f, 0.035f, 2.4f, 0.55f, 0.06f);
            if (dist < 14f) Sfx.Play(Sfx.Splash, Mathf.Lerp(0.35f, 0.05f, dist / 14f));
        }
        rod.position = hand.position;
        rod.rotation = model.rotation * Quaternion.Euler(Mathf.Lerp(-28f + dip * 9f, -76f, k), Mathf.Lerp(-6f, 0f, k), 0f);

        Vector3 bob = bobberHome + Vector3.up * (Mathf.Sin(t * 2.1f) * 0.015f - dip * 0.07f);
        bobber.position = bob;
        Vector3 tip = rod.TransformPoint(new Vector3(0f, 0f, 2.1f));
        float sag = Mathf.Lerp(0.35f, 0.15f, k);
        for (int i = 0; i < line.positionCount; i++)
        {
            float s = i / (line.positionCount - 1f);
            line.SetPosition(i, Vector3.Lerp(tip, bob + Vector3.up * 0.06f, s) + Vector3.down * sag * 4f * s * (1f - s));
        }
    }

    float gesture;
}
