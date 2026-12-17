using UnityEngine;

// The holo pedestal in the cockpit: a tiny hologram of the Ashara system turns above it, E opens the star map.
// Without power (ship not repaired yet) the pedestal stays dark and the map can't be opened.
public class StarMapConsole : Interactable
{
    static readonly Color Holo = new Color(0.35f, 0.9f, 1f);

    Transform spin;
    readonly Transform[] planets = new Transform[4];
    Light glow;

    public static StarMapConsole Create(Transform ship, Vector3 local)
    {
        var go = new GameObject("StarMapConsole");
        go.transform.SetParent(ship, false);
        go.transform.localPosition = local;
        var c = go.AddComponent<StarMapConsole>();

        c.spin = new GameObject("Hologram").transform;
        c.spin.SetParent(go.transform, false);
        c.spin.localPosition = new Vector3(0f, 1.32f, 0f);
        Piece(c.spin, Vector3.zero, new Vector3(0.09f, 0.09f, 0.09f), new Color(1f, 0.8f, 0.35f, 0.1f), 45f);   // the sun
        for (int k = 0; k < 24; k++)   // dotted orbit rings
        {
            float a = k / 24f * Mathf.PI * 2f;
            float r = k % 2 == 0 ? 0.17f : 0.27f;
            Piece(c.spin, new Vector3(Mathf.Cos(a) * r, 0f, Mathf.Sin(a) * r), Vector3.one * 0.012f, new Color(Holo.r, Holo.g, Holo.b, 0.35f), 0f);
        }
        Color[] cols = { new Color(1f, 0.45f, 0.2f, 0.25f), new Color(0.4f, 1f, 0.5f, 0.25f), new Color(0.75f, 0.9f, 1f, 0.25f), new Color(1f, 0.75f, 0.45f, 0.25f) };
        for (int i = 0; i < 4; i++)
        {
            var p = new GameObject("Planet").transform;
            p.SetParent(c.spin, false);
            Piece(p, new Vector3(0.12f + i * 0.055f, 0f, 0f), Vector3.one * (0.03f + 0.008f * i), cols[i], 30f);
            p.localRotation = Quaternion.Euler(0f, i * 97f, 0f);
            c.planets[i] = p;
        }
        c.glow = new GameObject("HoloLight").AddComponent<Light>();
        c.glow.transform.SetParent(go.transform, false);
        c.glow.transform.localPosition = new Vector3(0f, 1.35f, 0f);
        c.glow.type = LightType.Point;
        c.glow.color = Holo;
        c.glow.range = 2.2f;
        c.glow.intensity = 0.9f;
        c.glow.shadows = LightShadows.None;
        c.glow.cullingMask = ~((1 << ItemIcons.Layer) | (1 << CharacterPreview.Layer));
        return c;
    }

    static void Piece(Transform parent, Vector3 pos, Vector3 size, Color color, float tilt)
    {
        var go = new GameObject("Holo");
        go.transform.SetParent(parent, false);
        go.transform.localPosition = pos;
        go.transform.localRotation = Quaternion.Euler(tilt, tilt, 0f);
        go.AddComponent<MeshFilter>().sharedMesh = Fx.ColoredBox(size, color);
        var r = go.AddComponent<MeshRenderer>();
        r.sharedMaterial = Fx.PropMaterial;
        r.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
    }

    public override bool Available => ShipInterior.PlayerInside && !GameHUD.StarMapOpen;
    public override float ExtraReach => 0.7f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 1.75f;

    static bool Powered => Quests.ShipRepaired;
    float power;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = !Powered;
        return Powered ? "Sternenkarte öffnen" : "Sternenkarte – kein Strom";
    }

    public override bool Use(PlayerInteraction who)
    {
        var hud = GameHUD.Instance;
        if (hud == null) return false;
        if (!Powered)
        {
            who.Notify("Ohne Energie bleibt die Sternenkarte dunkel – repariere zuerst das Schiff");
            Sfx.Play(Sfx.Denied, 0.4f);
            Fx.Burst(transform.position + Vector3.up * 1.2f, new Color(1f, 0.6f, 0.2f, 0.05f), new Color(1f, 0.95f, 0.6f, 0.1f), 6, 1.6f, 0.025f, 1.2f, 0.35f, 0.05f);
            return true;
        }
        hud.SetStarMapOpen(true);
        return GameHUD.StarMapOpen;
    }

    void Update()
    {
        if (!ShipInterior.PlayerInside) return;
        float t = Time.time;
        // Powers up with a flicker once the ship is repaired.
        power = Mathf.MoveTowards(power, Powered ? 1f : 0f, Time.deltaTime * 0.8f);
        float flick = power > 0f && power < 1f ? (Mathf.PerlinNoise(t * 18f, 3f) > 0.45f ? 1f : 0.15f) : 1f;
        spin.gameObject.SetActive(power > 0.01f && flick > 0.5f);
        spin.localScale = Vector3.one * Mathf.SmoothStep(0.3f, 1f, power);
        glow.enabled = power > 0.01f;
        if (power <= 0.01f) return;
        spin.localRotation = Quaternion.Euler(0f, t * 12f, 0f);
        spin.localPosition = new Vector3(0f, 1.32f + 0.02f * Mathf.Sin(t * 1.6f), 0f);
        for (int i = 0; i < planets.Length; i++)
            planets[i].localRotation = Quaternion.Euler(0f, i * 97f + t * (60f - i * 12f), 0f);
        glow.intensity = ((targeted ? 1.4f : 0.9f) + 0.12f * Mathf.Sin(t * 5.3f)) * power * flick;
    }
}
