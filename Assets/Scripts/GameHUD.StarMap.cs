using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The star map (holo pedestal in the cockpit): the Ashara system seen at an angle. A glowing sun, dotted
// elliptical orbits and six worlds painted procedurally (lava, meadow, ice, an asteroid belt, a ringed gas giant,
// a dark world), each lit from the sun. Planets sit dimmed until the mouse moves over them: then they brighten,
// grow a little, glow and show their name. A click opens their page on the right.
public partial class GameHUD
{
    public static bool StarMapOpen { get; private set; }
    /// <summary>Tests: treat this planet as hovered (there is no mouse in batch mode).</summary>
    public static string ForceHover;

    const float StarPanelW = 1760f, StarPanelH = 940f, OrbitTilt = 0.4f;
    static readonly Vector2 OrbitCenter = new Vector2(-235f, -14f);

    class Planet
    {
        public string name, kind, info, temp, status;
        public int danger;
        public float orbit, speed, size, phase, angle, hover, select, scale = 1f;
        public Color color;
        public bool home, belt;
        public Texture2D texture;
        public RectTransform rect, moon;
        public RawImage body, shade, ring, moonImg;
        public Image glow, selectRing, homeRing;
        public Text label;
        public Vector2 pos;
        public readonly List<(RectTransform rect, float a, float r, float size)> rocks = new List<(RectTransform, float, float, float)>();
    }

    readonly List<Planet> planets = new List<Planet>();
    CanvasGroup starGroup;
    RectTransform starPanel, orbitRoot, backLayer, frontLayer, sunRect;
    Image sunGlowA, sunGlowB;
    readonly List<Image> twinkle = new List<Image>();
    Planet hoverPlanet, selectedPlanet;
    float starFade;
    bool starBuilt;
    int starOpenedFrame = -1, stashOpenedFrame = -1;

    // Info page
    Text infoName, infoKind, infoDesc, infoStats, infoStatus;
    RawImage infoBody, infoShade, infoRing;
    Image infoAccent, infoGlow;

    static Texture2D shadeTexture;

    // ------------------------------------------------------------ open / close

    public void SetStarMapOpen(bool open)
    {
        if (open == StarMapOpen) return;
        if (open && (stats.IsDead || interaction.Busy || interaction.Using || DialogOpen || Traveling || !Quests.ShipRepaired)) return;
        if (open)
        {
            Quests.OpenedStarMap();
            SetInventoryOpen(false);
            SetMapOpen(false);
            if (!starBuilt) BuildStarMap();
            if (selectedPlanet == null) Select(planets.Find(p => p.home));
        }
        StarMapOpen = open;
        starOpenedFrame = Time.frameCount;
        controller.UiLocked = open;
        inventory.SelectionLocked = open;
        starGroup.blocksRaycasts = open;
        starGroup.interactable = open;
        hoverPlanet = null;
        Sfx.Play(open ? Sfx.Whoosh : Sfx.Tick, open ? 0.3f : 0.35f);
    }

    // ------------------------------------------------------------ building

    void BuildStarMap()
    {
        starBuilt = true;
        var screen = NewRect("StarMapScreen", root, Center, Center, Vector2.zero, Vector2.zero);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.offsetMin = screen.offsetMax = Vector2.zero;
        screen.SetSiblingIndex(fade.rectTransform.GetSiblingIndex());   // under the black fade
        starGroup = screen.gameObject.AddComponent<CanvasGroup>();
        starGroup.alpha = 0f;

        var dim = NewImage("Dim", screen, null, new Color(0f, 0.005f, 0.02f, 0.75f), Center, Center, Vector2.zero, Vector2.zero);
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;
        dim.raycastTarget = true;

        var panel = NewImage("Panel", screen, UiSprites.Rounded, new Color(0.015f, 0.02f, 0.045f, 0.98f), Center, Center, new Vector2(0, 20), new Vector2(StarPanelW, StarPanelH));
        panel.raycastTarget = true;
        starPanel = panel.rectTransform;
        var space = NewRect("Space", starPanel, Center, Center, Vector2.zero, new Vector2(StarPanelW, StarPanelH));
        space.gameObject.AddComponent<RectMask2D>();
        // Nebulae and stars.
        var rng = new System.Random(77);
        float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
        Color[] neb = { new Color(0.45f, 0.2f, 0.75f, 0.13f), new Color(0.1f, 0.55f, 0.7f, 0.1f), new Color(0.75f, 0.25f, 0.4f, 0.08f), new Color(0.2f, 0.35f, 0.9f, 0.1f) };
        for (int i = 0; i < 7; i++)
        {
            float s = R(380f, 760f);
            NewImage("Nebula", space, UiSprites.Glow, neb[i % neb.Length], Center, Center, new Vector2(R(-820f, 820f), R(-420f, 420f)), new Vector2(s * R(1.1f, 1.8f), s), Image.Type.Simple)
                .rectTransform.localRotation = Quaternion.Euler(0, 0, R(0f, 180f));
        }
        for (int i = 0; i < 260; i++)
        {
            float s = R(1.5f, 3.6f);
            float warm = R(0f, 1f);
            var c = warm < 0.2f ? new Color(1f, 0.85f, 0.7f) : warm < 0.4f ? new Color(0.7f, 0.85f, 1f) : Color.white;
            c.a = R(0.25f, 0.9f);
            var star = NewImage("Star", space, UiSprites.Circle, c, Center, Center, new Vector2(R(-StarPanelW / 2f, StarPanelW / 2f), R(-StarPanelH / 2f, StarPanelH / 2f)), new Vector2(s, s), Image.Type.Simple);
            if (i % 5 == 0) twinkle.Add(star);
        }
        NewImage("Rim", starPanel, UiSprites.Outline, new Color(0.35f, 0.9f, 1f, 0.25f), Center, Center, Vector2.zero, new Vector2(StarPanelW, StarPanelH));

        var title = NewText("Title", starPanel, "STERNENKARTE", 32, new Color(0.55f, 0.95f, 1f), TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(36, -24), new Vector2(500, 40));
        title.fontStyle = FontStyle.Bold;
        NewText("Sub", starPanel, "Ashara-System  ·  6 Himmelskörper  ·  Holo-Projektion deines Schiffs", 16, new Color(1f, 1f, 1f, 0.55f), TextAnchor.UpperLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(38, -64), new Vector2(700, 24));
        var close = NewText("Close", starPanel, "Maus über einen Planeten  ·  Klick: Details  ·  REISEN: Kurs setzen  ·  E / Esc: schließen", 15, new Color(1f, 1f, 1f, 0.45f), TextAnchor.LowerLeft,
                            new Vector2(0, 0), new Vector2(0, 0), new Vector2(38, 22), new Vector2(700, 22));
        close.fontStyle = FontStyle.Italic;

        orbitRoot = NewRect("Orbits", starPanel, Center, Center, OrbitCenter, Vector2.zero);
        backLayer = NewRect("Back", orbitRoot, Center, Center, Vector2.zero, Vector2.zero);

        // The sun: soft glows around a granulated disc.
        sunRect = NewRect("Sun", orbitRoot, Center, Center, Vector2.zero, Vector2.zero);
        sunGlowA = NewImage("GlowA", sunRect, UiSprites.Glow, new Color(1f, 0.5f, 0.15f, 0.45f), Center, Center, Vector2.zero, new Vector2(420, 420), Image.Type.Simple);
        sunGlowB = NewImage("GlowB", sunRect, UiSprites.Glow, new Color(1f, 0.85f, 0.45f, 0.7f), Center, Center, Vector2.zero, new Vector2(200, 200), Image.Type.Simple);
        var sunBody = new GameObject("Body", typeof(RectTransform)).AddComponent<RawImage>();
        sunBody.rectTransform.SetParent(sunRect, false);
        sunBody.rectTransform.sizeDelta = new Vector2(92, 92);
        sunBody.texture = SunTexture();
        sunBody.raycastTarget = false;
        var sunName = NewText("Name", sunRect, "ASHARA", 15, new Color(1f, 0.85f, 0.5f, 0.85f), TextAnchor.UpperCenter, Center, new Vector2(0.5f, 1f), new Vector2(0, -56), new Vector2(200, 22));
        sunName.fontStyle = FontStyle.Bold;

        frontLayer = NewRect("Front", orbitRoot, Center, Center, Vector2.zero, Vector2.zero);

        AddPlanet("Pyra", "Lavawelt", 150f, 30f, 0.11f, 0.6f, new Color(1f, 0.48f, 0.2f), 0, "430 °C", 4, "Unerforscht – zu heiß zum Landen",
                  "Glühende Lavaseen und Schwefelstürme. Die Kruste bricht ständig auf – hier landet niemand freiwillig.");
        AddPlanet("Verdania", "Wiesenwelt  ·  deine Heimat", 235f, 40f, 0.075f, 2.0f, new Color(0.45f, 1f, 0.55f), 1, "18 °C", 2, "Du bist hier",
                  "Grüne Hügel, leuchtende Pilze und uralte Steinwesen. Hier steht dein Schiff – und unter dem Nordhügel hausen Piraten.");
        AddPlanet("Kryos", "Eiswelt  ·  1 Mond", 320f, 34f, 0.055f, 4.1f, new Color(0.75f, 0.92f, 1f), 2, "−180 °C", 3, "Unerforscht",
                  "Ewiges Eis, so weit das Auge reicht. Unter dem Eis sollen Ruinen einer alten Zivilisation liegen. Ihr Mond heißt Frostbiss.");
        AddPlanet("Tharsis-Gürtel", "Asteroidengürtel", 398f, 0f, 0.035f, 0f, new Color(0.9f, 0.75f, 0.55f), 3, "−90 °C", 4, "Unerforscht",
                  "Tausende Felsbrocken voller Erz. Ein beliebtes Versteck für Schmuggler – und für Käpt'n Eisenbarts Bande.");
        AddPlanet("Goliath", "Gasriese mit Ringen", 478f, 66f, 0.03f, 5.3f, new Color(1f, 0.78f, 0.45f), 4, "−140 °C", 5, "Unerforscht",
                  "Ein gewaltiger Sturmriese mit goldenen Ringen. Ein einziger seiner Stürme ist größer als ganz Verdania.");
        AddPlanet("Umbra", "Schattenwelt", 560f, 26f, 0.02f, 1.0f, new Color(0.72f, 0.45f, 1f), 5, "unbekannt", -1, "Unbekannt – seltsame Signale",
                  "Ein schwarzer Planet am Rand des Systems. Von dort kommen seltsame Signale … Was dort wohl wartet?");

        BuildPlanetInfo();
    }

    void AddPlanet(string name, string kind, float orbit, float size, float speed, float phase, Color color, int look,
                   string temp, int danger, string status, string info)
    {
        var p = new Planet { name = name, kind = kind, orbit = orbit, size = size, speed = speed, phase = phase, color = color,
                             temp = temp, danger = danger, status = status, info = info, home = look == 1, belt = look == 3 };
        // Dotted orbit.
        int dots = Mathf.RoundToInt(orbit / 3.2f);
        for (int i = 0; i < dots; i++)
        {
            float a = i * Mathf.PI * 2f / dots;
            var d = NewImage("Orbit", backLayer, UiSprites.Circle, new Color(color.r, color.g, color.b, p.belt ? 0.05f : 0.16f), Center, Center,
                             new Vector2(Mathf.Cos(a) * orbit, Mathf.Sin(a) * orbit * OrbitTilt), new Vector2(2.4f, 2.4f), Image.Type.Simple);
            d.rectTransform.SetAsFirstSibling();
        }
        p.rect = NewRect(name, frontLayer, Center, Center, Vector2.zero, Vector2.zero);
        if (p.belt)
        {
            var rng = new System.Random(31);
            float R(float a, float b) => a + (float)rng.NextDouble() * (b - a);
            for (int i = 0; i < 240; i++)
            {
                float s = R(2f, 5.5f);
                var c = Color.Lerp(new Color(0.55f, 0.5f, 0.47f), new Color(0.85f, 0.7f, 0.5f), R(0f, 1f));
                var rock = NewImage("Rock", backLayer, UiSprites.Rounded, c, Center, Center, Vector2.zero, new Vector2(s, s * R(0.6f, 1f)), Image.Type.Simple);
                rock.rectTransform.localRotation = Quaternion.Euler(0, 0, R(0f, 90f));
                p.rocks.Add((rock.rectTransform, R(0f, Mathf.PI * 2f), orbit + R(-20f, 20f) * R(0.3f, 1f), s));
            }
            p.label = NewText("Label", orbitRoot, name, 16, Color.white, TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(240, 24));
            p.label.fontStyle = FontStyle.Bold;
            planets.Add(p);
            return;
        }
        p.glow = NewImage("Glow", p.rect, UiSprites.Glow, new Color(color.r, color.g, color.b, 0f), Center, Center, Vector2.zero, new Vector2(size * 3f, size * 3f), Image.Type.Simple);
        if (p.home)
            p.homeRing = NewImage("Home", p.rect, UiSprites.Ring, new Color(Gold.r, Gold.g, Gold.b, 0.8f), Center, Center, Vector2.zero, new Vector2(size * 1.7f, size * 1.7f), Image.Type.Simple);
        p.texture = PlanetTexture(look, 3 + planets.Count * 7);
        p.body = Raw(p.rect, p.texture, size);
        p.shade = Raw(p.rect, ShadeTexture, size + 1f);
        if (look == 4)
        {
            p.ring = Raw(p.rect, RingTexture(size), size * 2.35f);
            p.ring.rectTransform.sizeDelta = new Vector2(size * 2.35f, size * 0.85f);
            p.ring.rectTransform.localRotation = Quaternion.Euler(0, 0, -12f);
        }
        if (look == 2)
        {
            p.moonImg = Raw(p.rect, PlanetTexture(6, 99), size * 0.32f);
            p.moon = p.moonImg.rectTransform;
        }
        p.selectRing = NewImage("Selected", p.rect, UiSprites.Ring, new Color(0.55f, 0.95f, 1f, 0f), Center, Center, Vector2.zero, new Vector2(size * 1.45f, size * 1.45f), Image.Type.Simple);
        p.label = NewText("Label", p.rect, name, 16, Color.white, TextAnchor.UpperCenter, Center, new Vector2(0.5f, 1f), new Vector2(0, -size * 0.62f - 6f), new Vector2(240, 44));
        p.label.fontStyle = FontStyle.Bold;
        p.label.supportRichText = true;
        if (p.home) p.label.text = name + "\n<size=13><color=#FFD261>Du bist hier</color></size>";
        planets.Add(p);
    }

    static RawImage Raw(RectTransform parent, Texture tex, float size)
    {
        var img = new GameObject("Img", typeof(RectTransform)).AddComponent<RawImage>();
        img.rectTransform.SetParent(parent, false);
        img.rectTransform.sizeDelta = new Vector2(size, size);
        img.texture = tex;
        img.raycastTarget = false;
        return img;
    }

    void BuildPlanetInfo()
    {
        const float w = 440f, h = 800f;
        var box = NewImage("Info", starPanel, UiSprites.Rounded, new Color(0.03f, 0.05f, 0.09f, 0.92f), Center, Center,
                           new Vector2(StarPanelW / 2f - 34f - w / 2f, -10f), new Vector2(w, h)).rectTransform;
        NewImage("Rim", box, UiSprites.Outline, new Color(0.35f, 0.9f, 1f, 0.2f), Center, Center, Vector2.zero, new Vector2(w, h));
        infoAccent = NewImage("Accent", box, UiSprites.Rounded, Color.white, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -30), new Vector2(5, 60));
        infoGlow = NewImage("Glow", box, UiSprites.Glow, Color.white, new Vector2(0.5f, 1f), Center, new Vector2(0, -260), new Vector2(360, 360), Image.Type.Simple);
        var holder = NewRect("Planet", box, new Vector2(0.5f, 1f), Center, new Vector2(0, -260), Vector2.zero);
        infoBody = Raw(holder, null, 170f);
        infoShade = Raw(holder, ShadeTexture, 171f);
        infoShade.rectTransform.localRotation = Quaternion.Euler(0, 0, 150f);
        infoRing = Raw(holder, null, 170f * 2.35f);
        infoRing.rectTransform.sizeDelta = new Vector2(170f * 2.35f, 170f * 0.85f);
        infoRing.rectTransform.localRotation = Quaternion.Euler(0, 0, -12f);
        infoName = NewText("Name", box, "", 32, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(26, -24), new Vector2(390, 40));
        infoName.fontStyle = FontStyle.Bold;
        infoKind = NewText("Kind", box, "", 17, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -64), new Vector2(390, 24));
        infoKind.fontStyle = FontStyle.Italic;
        infoDesc = NewText("Desc", box, "", 17, new Color(1f, 1f, 1f, 0.88f), TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -460), new Vector2(384, 120));
        infoDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        infoDesc.lineSpacing = 1.15f;
        infoStats = NewText("Stats", box, "", 17, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(28, -600), new Vector2(384, 120));
        infoStats.supportRichText = true;
        infoStats.lineSpacing = 1.3f;
        infoStatus = NewText("Status", box, "", 18, Gold, TextAnchor.LowerLeft, new Vector2(0, 0), new Vector2(0, 0), new Vector2(28, 26), new Vector2(384, 26));
        infoStatus.fontStyle = FontStyle.Bold;
        BuildTravelButton(box);
    }

    void Select(Planet p)
    {
        if (p == null) return;
        selectedPlanet = p;
        infoName.text = p.name.ToUpperInvariant();
        infoName.color = Color.Lerp(p.color, Color.white, 0.35f);
        infoKind.text = p.kind;
        infoKind.color = p.color;
        infoDesc.text = p.info;
        string danger = p.danger < 0 ? "???" : new string('●', p.danger) + new string('○', 5 - p.danger);
        int index = planets.IndexOf(p) + 1;
        infoStats.text = $"<color=#FFFFFF88>Umlaufbahn</color>   {index}. von 6\n" +
                         $"<color=#FFFFFF88>Temperatur</color>   {p.temp}\n" +
                         $"<color=#FFFFFF88>Gefahr</color>          <color=#FF7A5A>{danger}</color>";
        infoStatus.text = (p.home ? "◆ " : "") + "Status: " + (StarTravel.Visited.Contains(p.name) ? "Besucht – Landung folgt bald" : p.status);
        infoStatus.color = p.home ? Gold : new Color(1f, 1f, 1f, 0.6f);
        infoAccent.color = p.color;
        infoGlow.color = new Color(p.color.r, p.color.g, p.color.b, 0.22f);
        bool belt = p.belt;
        infoBody.texture = belt ? BeltTexture() : p.texture;
        infoShade.enabled = !belt;
        infoRing.enabled = p.ring != null;
        if (p.ring != null) infoRing.texture = RingTexture(170f);
        infoBody.rectTransform.sizeDelta = belt ? new Vector2(300f, 170f) : new Vector2(170f, 170f);
    }

    // ------------------------------------------------------------ update

    void UpdateStarMap(float dt)
    {
        if (!starBuilt) return;
        bool eClose = Input.GetKeyDown(KeyCode.E) && Time.frameCount != starOpenedFrame;
        if (StarMapOpen && (Input.GetKeyDown(KeyCode.Escape) || eClose || stats.IsDead || !ShipInterior.PlayerInside))
            SetStarMapOpen(false);
        starFade = Mathf.MoveTowards(starFade, StarMapOpen ? 1f : 0f, dt * 6f);
        starGroup.alpha = starFade;
        starPanel.localScale = Vector3.one * Mathf.Lerp(0.95f, 1f, Mathf.SmoothStep(0f, 1f, starFade));
        if (starFade <= 0f) return;
        if (StarMapOpen) Cursor.visible = true;
        UpdateTravelButton();

        float t = Time.unscaledTime;
        for (int i = 0; i < twinkle.Count; i++)
        {
            var c = twinkle[i].color;
            c.a = 0.35f + 0.35f * Mathf.Sin(t * (1.3f + i * 0.17f) + i);
            twinkle[i].color = c;
        }
        float pulse = 1f + 0.04f * Mathf.Sin(t * 2.1f);
        sunGlowA.rectTransform.localScale = Vector3.one * (pulse + 0.05f * Mathf.Sin(t * 0.7f));
        sunGlowB.rectTransform.localScale = Vector3.one * pulse;

        // Which planet is under the mouse?
        Planet over = null;
        if (StarMapOpen)
        {
            var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(orbitRoot, Input.mousePosition, uiCam, out Vector2 mouse);
            float best = float.MaxValue;
            foreach (var p in planets)
            {
                if (p.belt) continue;
                float d = (p.pos - mouse).magnitude;
                if (d < p.size * p.scale * 0.5f + 12f && d < best) { best = d; over = p; }
            }
            if (over == null)
            {
                var belt = planets.Find(p => p.belt);
                float r = Mathf.Sqrt(mouse.x * mouse.x + (mouse.y / OrbitTilt) * (mouse.y / OrbitTilt));
                if (belt != null && Mathf.Abs(r - belt.orbit) < 26f) over = belt;
            }
            if (ForceHover != null) over = planets.Find(p => p.name == ForceHover);
            if (over != hoverPlanet)
            {
                hoverPlanet = over;
                if (over != null) Sfx.Play(Sfx.Tick, 0.35f);
            }
            if (Input.GetMouseButtonDown(0) && over != null && over != selectedPlanet)
            {
                Select(over);
                Sfx.Play(Sfx.Pop, 0.4f);
            }
        }

        foreach (var p in planets)
        {
            p.hover = Mathf.MoveTowards(p.hover, p == hoverPlanet ? 1f : 0f, dt * 6f);
            p.select = Mathf.MoveTowards(p.select, p == selectedPlanet ? 1f : 0f, dt * 5f);
            float h = Mathf.SmoothStep(0f, 1f, p.hover);
            p.angle = p.phase + t * p.speed;
            if (p.belt)
            {
                float bright = 0.55f + 0.45f * Mathf.Max(h, p.select * 0.6f);
                foreach (var (rect, a, r, s) in p.rocks)
                {
                    float aa = a + t * p.speed * (398f / r);
                    rect.anchoredPosition = new Vector2(Mathf.Cos(aa) * r, Mathf.Sin(aa) * r * OrbitTilt);
                    rect.localScale = Vector3.one * (1f + 0.4f * h);
                    var img = rect.GetComponent<Image>();
                    var c = img.color;
                    img.color = new Color(c.r, c.g, c.b, bright);
                }
                p.pos = new Vector2(0f, -p.orbit * OrbitTilt - 26f);
                p.label.rectTransform.anchoredPosition = p.pos;
                p.label.color = new Color(1f, 0.9f, 0.75f, 0.35f + 0.65f * Mathf.Max(h, p.select));
                continue;
            }
            p.pos = new Vector2(Mathf.Cos(p.angle) * p.orbit, Mathf.Sin(p.angle) * p.orbit * OrbitTilt);
            p.rect.anchoredPosition = p.pos;
            // Further away (up on the screen) = a little smaller, and behind the sun.
            float depth = 1f - 0.12f * Mathf.Sin(p.angle);
            p.scale = depth * (1f + 0.22f * h);
            p.rect.localScale = Vector3.one * p.scale;
            var layer = p.pos.y > 0f ? backLayer : frontLayer;
            if (p.rect.parent != layer) p.rect.SetParent(layer, false);

            // Dim until hovered (or selected); the dark side always faces away from the sun.
            float lit = Mathf.Lerp(0.5f, 1f, Mathf.Max(h, p.select * 0.75f));
            p.body.color = new Color(lit, lit, lit, 1f);
            if (p.ring != null) p.ring.color = new Color(lit, lit, lit, 1f);
            p.shade.rectTransform.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(-p.pos.y, -p.pos.x) * Mathf.Rad2Deg);
            p.glow.color = new Color(p.color.r, p.color.g, p.color.b, 0.12f * p.select + 0.55f * h);
            p.glow.rectTransform.localScale = Vector3.one * (0.85f + 0.25f * h + 0.04f * Mathf.Sin(t * 3f));
            p.selectRing.color = new Color(0.55f, 0.95f, 1f, 0.75f * p.select);
            p.selectRing.rectTransform.localScale = Vector3.one * (1f + 0.06f * Mathf.Sin(t * 4f));
            p.label.color = new Color(1f, 1f, 1f, 0.3f + 0.7f * Mathf.Max(h, p.select));
            if (p.homeRing != null)
            {
                float k = Mathf.Repeat(t * 0.7f, 1f);
                p.homeRing.rectTransform.localScale = Vector3.one * (1f + 0.6f * k);
                p.homeRing.color = new Color(Gold.r, Gold.g, Gold.b, 0.8f * (1f - k));
            }
            if (p.moon != null)
            {
                float ma = t * 0.9f;
                p.moon.anchoredPosition = new Vector2(Mathf.Cos(ma) * p.size * 0.95f, Mathf.Sin(ma) * p.size * 0.95f * 0.45f);
                if (Mathf.Sin(ma) > 0f) p.moon.SetSiblingIndex(1);
                else p.moon.SetSiblingIndex(p.rect.childCount - 2);
                p.moonImg.color = new Color(lit * 0.8f, lit * 0.8f, lit * 0.85f, 1f);
            }
        }
    }

    // ------------------------------------------------------------ procedural textures

    static float Fbm(float x, float y, int octaves)
    {
        float v = 0f, amp = 0.5f, f = 1f;
        for (int i = 0; i < octaves; i++)
        {
            v += Mathf.PerlinNoise(x * f, y * f) * amp;
            f *= 2.03f;
            amp *= 0.5f;
        }
        return v / (1f - Mathf.Pow(0.5f, octaves));
    }

    /// <summary>0 lava, 1 meadow (home), 2 ice, 4 gas giant (banded), 5 dark, 6 grey moon.</summary>
    static Texture2D PlanetTexture(int look, int seed)
    {
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Planet" + look };
        var px = new Color[N * N];
        float ox = seed * 13.7f, oy = seed * 7.3f;
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float nx = (x + 0.5f) / N * 2f - 1f, ny = (y + 0.5f) / N * 2f - 1f;
                float rr = nx * nx + ny * ny;
                if (rr >= 1f) { px[y * N + x] = Color.clear; continue; }
                float nz = Mathf.Sqrt(1f - rr);
                // Sample the noise on the sphere (squashes towards the rim, so it reads as round).
                float u = Mathf.Atan2(nx, nz) * 1.1f, v = Mathf.Asin(ny) * 1.1f;
                Color c;
                switch (look)
                {
                    case 0:
                    {
                        float n = Fbm(u * 2.2f + ox, v * 2.2f + oy, 5);
                        float crack = Mathf.Abs(Fbm(u * 3.5f + oy, v * 3.5f + ox, 4) - 0.5f);
                        c = Color.Lerp(new Color(0.22f, 0.1f, 0.08f), new Color(0.42f, 0.2f, 0.12f), n);
                        float glow = Mathf.Clamp01(1f - crack / 0.06f);
                        c = Color.Lerp(c, new Color(1f, 0.55f, 0.12f), glow * 0.95f);
                        if (n > 0.62f) c = Color.Lerp(c, new Color(1f, 0.35f, 0.08f), (n - 0.62f) * 2.5f);
                        break;
                    }
                    case 1:
                    {
                        float n = Fbm(u * 1.8f + ox, v * 1.8f + oy, 5);
                        float ice = Mathf.Abs(ny) > 0.82f ? 1f : 0f;
                        c = n > 0.53f
                            ? Color.Lerp(new Color(0.32f, 0.68f, 0.3f), new Color(0.55f, 0.6f, 0.35f), (n - 0.53f) * 3.2f)
                            : Color.Lerp(new Color(0.1f, 0.3f, 0.65f), new Color(0.2f, 0.5f, 0.8f), n / 0.53f);
                        c = Color.Lerp(c, new Color(0.92f, 0.96f, 1f), ice);
                        float cloud = Mathf.Clamp01((Fbm(u * 2.6f + oy + 40f, v * 5f + ox, 4) - 0.55f) * 3f);
                        c = Color.Lerp(c, Color.white, cloud * 0.85f);
                        break;
                    }
                    case 2:
                    {
                        float n = Fbm(u * 2.5f + ox, v * 2.5f + oy, 5);
                        float crack = Mathf.Abs(Fbm(u * 4f + oy, v * 4f + ox, 3) - 0.5f);
                        c = Color.Lerp(new Color(0.78f, 0.88f, 0.98f), new Color(0.96f, 0.98f, 1f), n);
                        c = Color.Lerp(c, new Color(0.35f, 0.6f, 0.85f), Mathf.Clamp01(1f - crack / 0.035f) * 0.8f);
                        break;
                    }
                    case 4:
                    {
                        float n = Fbm(u * 1.5f + ox, v * 6f + oy, 4);
                        float band = Mathf.Sin(v * 11f + n * 3.2f) * 0.5f + 0.5f;
                        c = Color.Lerp(new Color(0.78f, 0.52f, 0.3f), new Color(0.98f, 0.88f, 0.66f), band);
                        c = Color.Lerp(c, new Color(0.62f, 0.36f, 0.24f), Mathf.Clamp01((Mathf.Sin(v * 4.5f + 1f) - 0.7f) * 3f));
                        float spot = ((u - 0.35f) * (u - 0.35f)) / 0.05f + ((v + 0.3f) * (v + 0.3f)) / 0.012f;
                        if (spot < 1f) c = Color.Lerp(c, new Color(0.85f, 0.32f, 0.2f), (1f - spot) * 0.9f);
                        break;
                    }
                    case 5:
                    {
                        float n = Fbm(u * 2f + ox, v * 2f + oy, 5);
                        float vein = Mathf.Clamp01(1f - Mathf.Abs(Fbm(u * 3f + oy, v * 3f + ox, 4) - 0.5f) / 0.025f);
                        c = Color.Lerp(new Color(0.07f, 0.05f, 0.11f), new Color(0.16f, 0.11f, 0.22f), n);
                        c = Color.Lerp(c, new Color(0.7f, 0.4f, 1f), vein * 0.85f);
                        break;
                    }
                    default:
                    {
                        float n = Fbm(u * 3f + ox, v * 3f + oy, 4);
                        c = Color.Lerp(new Color(0.48f, 0.48f, 0.5f), new Color(0.75f, 0.75f, 0.77f), n);
                        if (Fbm(u * 6f + oy, v * 6f + ox, 2) > 0.66f) c *= 0.7f;
                        break;
                    }
                }
                float limb = 0.7f + 0.3f * nz;
                c = new Color(c.r * limb, c.g * limb, c.b * limb, Mathf.Clamp01((1f - Mathf.Sqrt(rr)) * N * 0.5f));
                px[y * N + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    /// <summary>Night side: transparent on the lit side (+x), dark on the far side, with a soft terminator.</summary>
    static Texture2D ShadeTexture
    {
        get
        {
            if (shadeTexture != null) return shadeTexture;
            const int N = 128;
            shadeTexture = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "PlanetShade" };
            var px = new Color[N * N];
            Vector3 light = new Vector3(1f, 0.15f, 0.5f).normalized;
            for (int y = 0; y < N; y++)
                for (int x = 0; x < N; x++)
                {
                    float nx = (x + 0.5f) / N * 2f - 1f, ny = (y + 0.5f) / N * 2f - 1f;
                    float rr = nx * nx + ny * ny;
                    if (rr >= 1f) { px[y * N + x] = Color.clear; continue; }
                    var n = new Vector3(nx, ny, Mathf.Sqrt(1f - rr));
                    float d = Vector3.Dot(n, light);
                    float dark = 1f - Mathf.SmoothStep(-0.25f, 0.45f, d);
                    float edge = Mathf.Clamp01((1f - Mathf.Sqrt(rr)) * N * 0.5f);
                    px[y * N + x] = new Color(0.01f, 0.01f, 0.04f, dark * 0.88f * edge);
                }
            shadeTexture.SetPixels(px);
            shadeTexture.Apply();
            return shadeTexture;
        }
    }

    static Texture2D SunTexture()
    {
        const int N = 128;
        var tex = new Texture2D(N, N, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Sun" };
        var px = new Color[N * N];
        for (int y = 0; y < N; y++)
            for (int x = 0; x < N; x++)
            {
                float nx = (x + 0.5f) / N * 2f - 1f, ny = (y + 0.5f) / N * 2f - 1f;
                float r = Mathf.Sqrt(nx * nx + ny * ny);
                if (r >= 1f) { px[y * N + x] = Color.clear; continue; }
                float g = Fbm(nx * 5f + 3f, ny * 5f + 9f, 4);
                Color c = Color.Lerp(new Color(1f, 0.97f, 0.8f), new Color(1f, 0.62f, 0.2f), r * r);
                c = Color.Lerp(c, new Color(1f, 0.75f, 0.3f), (g - 0.5f) * 0.8f);
                c.a = Mathf.Clamp01((1f - r) * N * 0.5f);
                px[y * N + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        return tex;
    }

    static readonly Dictionary<int, Texture2D> ringTextures = new Dictionary<int, Texture2D>();

    /// <summary>Golden rings seen at an angle; the part that passes behind the planet is left out.</summary>
    static Texture2D RingTexture(float planetSize)
    {
        int key = Mathf.RoundToInt(planetSize);
        if (ringTextures.TryGetValue(key, out var cached) && cached != null) return cached;
        const int W = 256, H = 96;
        var tex = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Rings" };
        var px = new Color[W * H];
        float ringW = planetSize * 2.35f, ringH = planetSize * 0.85f, pr = planetSize * 0.5f;
        for (int y = 0; y < H; y++)
            for (int x = 0; x < W; x++)
            {
                float ex = (x + 0.5f) / W * 2f - 1f, ey = (y + 0.5f) / H * 2f - 1f;
                float r = Mathf.Sqrt(ex * ex + ey * ey);
                float a = 0f;
                if (r > 0.6f && r < 0.98f)
                {
                    float band = Mathf.Sin(r * 70f) * 0.5f + 0.5f;
                    a = (0.35f + 0.45f * band) * Mathf.Clamp01((r - 0.6f) * 25f) * Mathf.Clamp01((0.98f - r) * 25f);
                    if (r > 0.78f && r < 0.81f) a *= 0.15f;   // a gap
                }
                float wx = ex * ringW / 2f, wy = ey * ringH / 2f;
                if (ey > 0f && wx * wx + wy * wy < pr * pr) a = 0f;   // behind the planet
                Color c = Color.Lerp(new Color(0.95f, 0.8f, 0.5f), new Color(0.75f, 0.58f, 0.38f), Mathf.Repeat(r * 6f, 1f));
                c.a = a;
                px[y * W + x] = c;
            }
        tex.SetPixels(px);
        tex.Apply();
        ringTextures[key] = tex;
        return tex;
    }

    static Texture2D beltTexture;

    static Texture2D BeltTexture()
    {
        if (beltTexture != null) return beltTexture;
        const int W = 256, H = 144;
        beltTexture = new Texture2D(W, H, TextureFormat.RGBA32, false) { wrapMode = TextureWrapMode.Clamp, name = "Belt" };
        var px = new Color[W * H];
        for (int i = 0; i < px.Length; i++) px[i] = Color.clear;
        var rng = new System.Random(5);
        for (int k = 0; k < 70; k++)
        {
            int cx = rng.Next(12, W - 12), cy = rng.Next(12, H - 12), r = rng.Next(2, 11);
            float tint = (float)rng.NextDouble();
            Color c = Color.Lerp(new Color(0.5f, 0.46f, 0.44f), new Color(0.85f, 0.7f, 0.5f), tint);
            for (int y = -r; y <= r; y++)
                for (int x = -r; x <= r; x++)
                {
                    float d = Mathf.Sqrt(x * x + y * y * 1.4f) / r;
                    if (d > 1f) continue;
                    float lit = 0.55f + 0.45f * Mathf.Clamp01((x - y) / (float)r * 0.7f + 0.5f);
                    px[(cy + y) * W + cx + x] = new Color(c.r * lit, c.g * lit, c.b * lit, Mathf.Clamp01((1f - d) * r));
                }
        }
        beltTexture.SetPixels(px);
        beltTexture.Apply();
        return beltTexture;
    }
}
