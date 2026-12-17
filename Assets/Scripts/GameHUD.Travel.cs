using System.Collections;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Travelling with the repaired ship: the REISEN button on the star map's planet page starts a jump. The drive
// spins up, the screen goes black, stars streak past in hyperspace, a white flash, and the ship drops out in orbit
// around the chosen world (an arrival card with the planet). The planets can't be landed on yet, so a key press
// sets course back home to Verdania. Quests.Arrived / StarTravel.Arrived mark the trip.
public partial class GameHUD
{
    public static bool Traveling { get; private set; }
    /// <summary>The ship is in orbit around the destination and the arrival card is up.</summary>
    public static bool InOrbit { get; private set; }

    static readonly string[] LandablePlanets = { "Kryos", "Tharsis-Gürtel", "Umbra" };

    // Star map button
    Image travelButton;
    Text travelLabel;
    bool travelHover;

    // Overlay
    RectTransform travelRoot, warpLayer, arrivalLayer;
    CanvasGroup travelGroup, warpGroup, arrivalGroup;
    Image travelBlack, travelFlash, warpGlow;
    Text warpTitle, warpSub, arrivalName, arrivalKind, arrivalDesc, arrivalHint, arrivalStats;
    RawImage arrivalBody, arrivalShade;
    Image arrivalGlow;
    readonly List<Image> nebulae = new List<Image>();
    class Streak { public Image img; public float a, z; }
    readonly List<Streak> streaks = new List<Streak>();
    float warpSpeed;
    bool continuePressed;

    static string NoLanding(string planet)
    {
        switch (planet)
        {
            case "Verdania": return "DU BIST HIER";
            case "Pyra": return "ZU HEISS – LANDUNG UNMÖGLICH";
            case "Goliath": return "GASRIESE – KEINE OBERFLÄCHE";
        }
        return System.Array.IndexOf(LandablePlanets, planet) >= 0 ? null : "KEIN ZIEL";
    }

    // ------------------------------------------------------------ star map button

    void BuildTravelButton(RectTransform infoBox)
    {
        Vector2 b = new Vector2(0.5f, 0f);
        travelButton = NewImage("Travel", infoBox, UiSprites.Rounded, new Color(0.2f, 0.75f, 0.9f, 0.9f), b, b, new Vector2(0f, 62f), new Vector2(384f, 54f));
        travelButton.raycastTarget = true;
        travelLabel = NewText("Label", travelButton.rectTransform, "", 19, Color.white, TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(384f, 54f));
        travelLabel.fontStyle = FontStyle.Bold;
    }

    void UpdateTravelButton()
    {
        if (travelButton == null || selectedPlanet == null) return;
        string reason = NoLanding(selectedPlanet.name);
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        travelHover = reason == null && StarMapOpen && RectTransformUtility.RectangleContainsScreenPoint(travelButton.rectTransform, Input.mousePosition, uiCam);
        float pulse = 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 3f);
        travelButton.color = reason != null ? new Color(1f, 1f, 1f, 0.08f)
            : travelHover ? new Color(0.45f, 0.95f, 1f, 1f) : new Color(0.15f + 0.08f * pulse, 0.62f + 0.1f * pulse, 0.8f, 0.95f);
        travelLabel.text = reason ?? $"▶  KURS SETZEN & NACH {selectedPlanet.name.ToUpperInvariant()} REISEN";
        travelLabel.color = reason != null ? new Color(1f, 1f, 1f, 0.4f) : travelHover ? new Color(0.02f, 0.1f, 0.15f) : Color.white;
        travelLabel.fontSize = reason != null ? 16 : 17;
        if (travelHover && Input.GetMouseButtonDown(0)) TravelTo(selectedPlanet.name);
    }

    // ------------------------------------------------------------ the jump

    /// <summary>Starts a trip to a planet from the star map (closes it). False if that world can't be visited.</summary>
    public bool TravelTo(string planet)
    {
        if (Traveling || NoLanding(planet) != null || !Quests.ShipRepaired || stats.IsDead) return false;
        if (!starBuilt) BuildStarMap();
        SetStarMapOpen(false);
        StartCoroutine(TravelRoutine(planets.Find(p => p.name == planet)));
        return true;
    }

    /// <summary>Leave orbit and fly home (the arrival card's key press; tests call it).</summary>
    public void TravelContinue() => continuePressed = true;

    IEnumerator TravelRoutine(Planet target)
    {
        if (travelRoot == null) BuildTravelOverlay();
        Traveling = true;
        InOrbit = false;
        continuePressed = false;
        controller.UiLocked = true;
        inventory.SelectionLocked = true;
        travelRoot.SetAsLastSibling();
        travelGroup.blocksRaycasts = true;
        warpTitle.text = "H Y P E R R A U M S P R U N G";
        warpSub.text = $"Kurs: {target.name}  ·  Ashara-System";
        warpGlow.color = new Color(target.color.r, target.color.g, target.color.b, 0f);

        // Drive spins up, the screen goes black.
        Sfx.Play(Sfx.Hyperdrive, 0.7f);
        CameraFollow.Shake(0.06f, 1.2f);
        travelGroup.alpha = 1f;
        warpGroup.alpha = 0f;
        arrivalGroup.alpha = 0f;
        yield return Fade(travelBlack, 0f, 1f, 0.9f);

        // Hyperspace: stars streak past, faster and faster.
        ResetStreaks();
        warpGroup.alpha = 1f;
        warpSpeed = 0.15f;
        StartCoroutine(Fade(travelBlack, 1f, 0f, 0.35f));
        for (float t = 0f; t < 2.6f; t += Time.deltaTime)
        {
            warpSpeed = Mathf.Lerp(0.15f, 2.2f, Mathf.SmoothStep(0f, 1f, t / 2.2f));
            UpdateWarp(Time.deltaTime, t);
            yield return null;
        }
        Sfx.Play(Sfx.WarpOut, 0.6f);
        yield return Fade(travelFlash, 0f, 1f, 0.18f);

        // Drop out in orbit: the arrival card.
        warpGroup.alpha = 0f;
        ShowArrival(target);
        arrivalGroup.alpha = 1f;
        InOrbit = true;
        StarTravel.Visit(target.name);
        Sfx.Play(Sfx.Chime, 0.45f);
        StartCoroutine(Fade(travelFlash, 1f, 0f, 0.6f));
        float shown = 0f;
        while (!continuePressed)
        {
            shown += Time.deltaTime;
            UpdateArrival(shown);
            if (shown > 0.8f && (Input.GetKeyDown(KeyCode.E) || Input.GetKeyDown(KeyCode.Space) || Input.GetKeyDown(KeyCode.Return) || Input.GetMouseButtonDown(0)))
                continuePressed = true;
            yield return null;
        }
        InOrbit = false;

        // Course home: a short jump back, then the cockpit again.
        Sfx.Play(Sfx.Hyperdrive, 0.5f);
        yield return Fade(travelBlack, 0f, 1f, 0.5f);
        arrivalGroup.alpha = 0f;
        warpTitle.text = "H E I M R E I S E";
        warpSub.text = "Kurs: Verdania  ·  dein Lager wartet";
        warpGlow.color = new Color(0.45f, 1f, 0.55f, 0f);
        ResetStreaks();
        warpGroup.alpha = 1f;
        StartCoroutine(Fade(travelBlack, 1f, 0f, 0.3f));
        for (float t = 0f; t < 1.6f; t += Time.deltaTime)
        {
            warpSpeed = Mathf.Lerp(2.2f, 0.4f, t / 1.6f);
            UpdateWarp(Time.deltaTime, t + 1f);
            yield return null;
        }
        yield return Fade(travelBlack, 0f, 1f, 0.35f);
        warpGroup.alpha = 0f;
        Sfx.Play(Sfx.WarpOut, 0.4f);
        CameraFollow.Shake(0.05f, 0.5f);
        yield return Fade(travelBlack, 1f, 0f, 0.8f);
        travelGroup.alpha = 0f;
        travelGroup.blocksRaycasts = false;
        controller.UiLocked = false;
        inventory.SelectionLocked = false;
        Traveling = false;
        Quests.Arrived(target.name);
    }

    IEnumerator Fade(Image img, float from, float to, float seconds)
    {
        for (float t = 0f; t < seconds; t += Time.deltaTime)
        {
            var c = img.color;
            img.color = new Color(c.r, c.g, c.b, Mathf.Lerp(from, to, t / seconds));
            yield return null;
        }
        var e = img.color;
        img.color = new Color(e.r, e.g, e.b, to);
    }

    // ------------------------------------------------------------ overlay

    void BuildTravelOverlay()
    {
        travelRoot = NewRect("Travel", root, Center, Center, Vector2.zero, Vector2.zero);
        travelRoot.anchorMin = Vector2.zero;
        travelRoot.anchorMax = Vector2.one;
        travelRoot.offsetMin = travelRoot.offsetMax = Vector2.zero;
        travelGroup = travelRoot.gameObject.AddComponent<CanvasGroup>();
        travelGroup.alpha = 0f;
        travelGroup.blocksRaycasts = false;

        warpLayer = Stretch("Warp", travelRoot);
        warpGroup = warpLayer.gameObject.AddComponent<CanvasGroup>();
        var bg = NewImage("Space", warpLayer, null, new Color(0.008f, 0.012f, 0.04f, 1f), Center, Center, Vector2.zero, Vector2.zero);
        Stretch(bg.rectTransform);
        Color[] neb = { new Color(0.45f, 0.2f, 0.8f, 0.22f), new Color(0.1f, 0.6f, 0.8f, 0.18f), new Color(0.8f, 0.3f, 0.5f, 0.12f), new Color(0.2f, 0.4f, 1f, 0.16f) };
        for (int i = 0; i < 4; i++)
            nebulae.Add(NewImage("Nebula", warpLayer, UiSprites.Glow, neb[i], Center, Center, Vector2.zero, new Vector2(1300f, 800f), Image.Type.Simple));
        warpGlow = NewImage("Glow", warpLayer, UiSprites.Glow, Color.white, Center, Center, Vector2.zero, new Vector2(500f, 500f), Image.Type.Simple);
        var rng = new System.Random(8);
        for (int i = 0; i < 220; i++)
        {
            float warm = (float)rng.NextDouble();
            var c = warm < 0.2f ? new Color(1f, 0.85f, 0.7f) : warm < 0.55f ? new Color(0.65f, 0.85f, 1f) : Color.white;
            var img = NewImage("Streak", warpLayer, UiSprites.Rounded, c, Center, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(3f, 4f), Image.Type.Simple);
            streaks.Add(new Streak { img = img, a = (float)rng.NextDouble() * Mathf.PI * 2f, z = (float)rng.NextDouble() });
        }
        warpTitle = NewText("Title", warpLayer, "", 34, new Color(0.7f, 0.95f, 1f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), Center, new Vector2(0f, 170f), new Vector2(1200f, 50f));
        warpTitle.fontStyle = FontStyle.Bold;
        warpSub = NewText("Sub", warpLayer, "", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleCenter, new Vector2(0.5f, 0f), Center, new Vector2(0f, 128f), new Vector2(1200f, 30f));

        arrivalLayer = Stretch("Arrival", travelRoot);
        arrivalGroup = arrivalLayer.gameObject.AddComponent<CanvasGroup>();
        var abg = NewImage("Space", arrivalLayer, null, new Color(0.01f, 0.015f, 0.04f, 1f), Center, Center, Vector2.zero, Vector2.zero);
        Stretch(abg.rectTransform);
        var srng = new System.Random(19);
        for (int i = 0; i < 240; i++)
        {
            float s = 1.5f + (float)srng.NextDouble() * 2.2f;
            NewImage("Star", arrivalLayer, UiSprites.Circle, new Color(1f, 1f, 1f, 0.2f + (float)srng.NextDouble() * 0.6f), Center, Center,
                     new Vector2(((float)srng.NextDouble() - 0.5f) * 1920f, ((float)srng.NextDouble() - 0.5f) * 1080f), new Vector2(s, s), Image.Type.Simple);
        }
        arrivalGlow = NewImage("Glow", arrivalLayer, UiSprites.Glow, Color.white, Center, Center, new Vector2(-380f, 0f), new Vector2(900f, 900f), Image.Type.Simple);
        var holder = NewRect("Planet", arrivalLayer, Center, Center, new Vector2(-380f, 0f), Vector2.zero);
        arrivalBody = Raw(holder, null, 520f);
        arrivalShade = Raw(holder, ShadeTexture, 522f);
        arrivalShade.rectTransform.localRotation = Quaternion.Euler(0, 0, 160f);
        Vector2 left = new Vector2(0.5f, 0.5f);
        var label = NewText("Arrived", arrivalLayer, "ANKUNFT  ·  UMLAUFBAHN ERREICHT", 17, Gold, TextAnchor.UpperLeft, left, new Vector2(0f, 1f), new Vector2(70f, 250f), new Vector2(700f, 26f));
        label.fontStyle = FontStyle.Bold;
        arrivalName = NewText("Name", arrivalLayer, "", 64, Color.white, TextAnchor.UpperLeft, left, new Vector2(0f, 1f), new Vector2(66f, 218f), new Vector2(760f, 80f));
        arrivalName.fontStyle = FontStyle.Bold;
        arrivalKind = NewText("Kind", arrivalLayer, "", 22, Color.white, TextAnchor.UpperLeft, left, new Vector2(0f, 1f), new Vector2(70f, 138f), new Vector2(700f, 30f));
        arrivalKind.fontStyle = FontStyle.Italic;
        arrivalDesc = NewText("Desc", arrivalLayer, "", 21, new Color(1f, 1f, 1f, 0.88f), TextAnchor.UpperLeft, left, new Vector2(0f, 1f), new Vector2(70f, 92f), new Vector2(640f, 150f));
        arrivalDesc.horizontalOverflow = HorizontalWrapMode.Wrap;
        arrivalDesc.lineSpacing = 1.15f;
        arrivalStats = NewText("Stats", arrivalLayer, "", 19, Color.white, TextAnchor.UpperLeft, left, new Vector2(0f, 1f), new Vector2(70f, -72f), new Vector2(640f, 90f));
        arrivalStats.supportRichText = true;
        arrivalStats.lineSpacing = 1.3f;
        var note = NewImage("Note", arrivalLayer, UiSprites.Rounded, new Color(0.35f, 0.9f, 1f, 0.12f), left, new Vector2(0f, 1f), new Vector2(66f, -176f), new Vector2(640f, 64f));
        var noteText = NewText("Text", note.rectTransform, "Landeplätze werden noch kartiert – die Erkundung dieser Welt folgt im nächsten Update.", 17,
                               new Color(0.7f, 0.95f, 1f), TextAnchor.MiddleLeft, new Vector2(0f, 0.5f), new Vector2(0f, 0.5f), new Vector2(18f, 0f), new Vector2(610f, 56f));
        noteText.horizontalOverflow = HorizontalWrapMode.Wrap;
        arrivalHint = NewText("Hint", arrivalLayer, "E / Leertaste / Klick  ▸  Kurs zurück nach Verdania", 18, new Color(1f, 1f, 1f, 0.6f), TextAnchor.UpperLeft,
                              left, new Vector2(0f, 1f), new Vector2(70f, -270f), new Vector2(700f, 26f));
        arrivalHint.fontStyle = FontStyle.Italic;

        travelFlash = NewImage("Flash", travelRoot, null, new Color(1f, 1f, 1f, 0f), Center, Center, Vector2.zero, Vector2.zero);
        Stretch(travelFlash.rectTransform);
        travelBlack = NewImage("Black", travelRoot, null, new Color(0f, 0f, 0.01f, 0f), Center, Center, Vector2.zero, Vector2.zero);
        Stretch(travelBlack.rectTransform);
        travelFlash.raycastTarget = travelBlack.raycastTarget = false;
    }

    RectTransform Stretch(string name, RectTransform parent)
    {
        var r = NewRect(name, parent, Center, Center, Vector2.zero, Vector2.zero);
        Stretch(r);
        return r;
    }

    static void Stretch(RectTransform r)
    {
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
    }

    void ResetStreaks()
    {
        var rng = new System.Random(Time.frameCount);
        foreach (var s in streaks) s.z = 0.15f + (float)rng.NextDouble() * 0.85f;
    }

    void UpdateWarp(float dt, float t)
    {
        foreach (var s in streaks)
        {
            s.z -= dt * warpSpeed * 0.55f;
            if (s.z < 0.04f) s.z += 1f;
            float r = 55f / s.z;
            float len = Mathf.Clamp(warpSpeed * 9f / (s.z * s.z), 3f, 700f);
            var rt = s.img.rectTransform;
            rt.anchoredPosition = new Vector2(Mathf.Cos(s.a), Mathf.Sin(s.a)) * r;
            rt.localRotation = Quaternion.Euler(0f, 0f, s.a * Mathf.Rad2Deg - 90f);
            rt.sizeDelta = new Vector2(Mathf.Lerp(1.5f, 4f, 1f - s.z), len);
            var c = s.img.color;
            s.img.color = new Color(c.r, c.g, c.b, Mathf.Clamp01((1f - s.z) * 1.6f));
        }
        for (int i = 0; i < nebulae.Count; i++)
        {
            nebulae[i].rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * (12f + i * 7f) * (i % 2 == 0 ? 1f : -1f) + i * 50f);
            nebulae[i].rectTransform.localScale = Vector3.one * (1f + 0.25f * warpSpeed + 0.05f * Mathf.Sin(t * 2f + i));
        }
        var g = warpGlow.color;
        warpGlow.color = new Color(g.r, g.g, g.b, Mathf.Clamp01(0.15f + warpSpeed * 0.3f));
        warpGlow.rectTransform.localScale = Vector3.one * (0.6f + warpSpeed * 0.5f + 0.05f * Mathf.Sin(t * 9f));
        warpTitle.color = new Color(0.7f, 0.95f, 1f, 0.75f + 0.25f * Mathf.Sin(t * 5f));
    }

    void ShowArrival(Planet p)
    {
        arrivalName.text = p.name.ToUpperInvariant();
        arrivalName.color = Color.Lerp(p.color, Color.white, 0.3f);
        arrivalKind.text = p.kind;
        arrivalKind.color = p.color;
        arrivalDesc.text = p.info;
        string danger = p.danger < 0 ? "???" : new string('●', p.danger) + new string('○', 5 - p.danger);
        arrivalStats.text = $"<color=#FFFFFF88>Temperatur</color>   {p.temp}\n<color=#FFFFFF88>Gefahr</color>          <color=#FF7A5A>{danger}</color>";
        bool belt = p.belt;
        arrivalBody.texture = belt ? BeltTexture() : p.texture;
        if (arrivalBody.texture != null) arrivalBody.texture.filterMode = FilterMode.Bilinear;
        arrivalBody.rectTransform.sizeDelta = belt ? new Vector2(900f, 520f) : new Vector2(520f, 520f);
        arrivalShade.enabled = !belt;
        arrivalGlow.color = new Color(p.color.r, p.color.g, p.color.b, 0.28f);
    }

    void UpdateArrival(float t)
    {
        arrivalBody.rectTransform.localRotation = Quaternion.Euler(0f, 0f, t * 1.5f);
        arrivalBody.rectTransform.parent.localScale = Vector3.one * (0.92f + 0.08f * Mathf.SmoothStep(0f, 1f, t / 4f));
        arrivalHint.color = new Color(1f, 1f, 1f, t < 0.8f ? 0f : 0.45f + 0.3f * Mathf.Sin(t * 4f));
        Cursor.visible = true;
    }
}
