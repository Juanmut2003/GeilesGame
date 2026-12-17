using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// The map (M): a camera looks straight down on the meadow and renders it into a texture, with markers on
// top for the player, crates, awake stone creatures, the camp and the ship. Mouse wheel zooms, dragging pans,
// a click sets a waypoint that is then shown in the world (beam + on-screen marker with distance).
public partial class GameHUD
{
    public static bool MapOpen { get; private set; }
    /// <summary>Any full-screen window (inventory or map) is open: gameplay input is ignored.</summary>
    public static bool ScreenOpen => InventoryOpen || MapOpen || StarMapOpen || DialogOpen || Traveling;
    public static Vector3? Waypoint { get; private set; }

    const float MapView = 780f, MapPanelW = 1190f, MapPanelH = 860f;
    /// <summary>Half the width of the area the map shows: the meadow with the lake valley, or the cave.</summary>
    static float MapWorldHalf => Dungeon.PlayerInside ? 38f : 50f;
    const float MapX = -MapPanelW / 2f + 36f + MapView / 2f;
    static readonly Color WaypointColor = new Color(0.35f, 0.93f, 1f);
    static readonly Color CrateColor = new Color(1f, 0.62f, 0.2f);
    static readonly Color CrateEmpty = new Color(0.55f, 0.56f, 0.62f, 0.75f);
    static readonly Color GolemColor = new Color(1f, 0.32f, 0.22f);
    static readonly Color FireColor = new Color(1f, 0.55f, 0.2f);

    Camera mapCam;
    RenderTexture mapTexture;
    CanvasGroup mapGroup;
    RectTransform mapPanel, mapView, markerRoot, gridRoot, playerMarker, playerGlow, wpMapMarker, wpMapRing, wpLine, fireMarker, shipMarker, mapHover;
    RawImage mapImage;
    Text mapHoverText, mapInfoText;
    float mapFade, mapZoom = 1.6f, nextMapRender;
    Vector2 mapCenter = new Vector2(0.5f, 0.5f);
    bool mapPressed, mapDragging;
    Vector2 mapPressLocal, mapPressCenter;
    readonly List<(LootCrate crate, Image icon)> crateMarkers = new List<(LootCrate, Image)>();
    readonly List<Image> golemMarkers = new List<Image>(), searchMarkers = new List<Image>(), pirateMarkers = new List<Image>();
    RectTransform caveMarker, exitMarker, hutMarker, fennMarker;
    Text fennMarkText, lakeLabel;
    readonly List<RectTransform> gridLines = new List<RectTransform>();
    readonly List<(Vector2 pos, string label)> hoverTargets = new List<(Vector2, string)>();

    // In-world waypoint marker
    RectTransform wpRect, wpArrow;
    CanvasGroup wpAlpha;
    Text wpText;
    LineRenderer wpBeam;

    // ------------------------------------------------------------ building

    void BuildMap()
    {
        mapTexture = new RenderTexture(1024, 1024, 24) { antiAliasing = 4, name = "MapTexture" };
        mapCam = new GameObject("MapCamera").AddComponent<Camera>();
        mapCam.enabled = false;
        mapCam.orthographic = true;
        mapCam.orthographicSize = MapWorldHalf;
        mapCam.transform.position = new Vector3(0f, 90f, 0f);
        mapCam.transform.rotation = Quaternion.Euler(90f, 0f, 0f);   // screen-up = +Z, same as the game view
        mapCam.nearClipPlane = 1f;
        mapCam.farClipPlane = 220f;
        mapCam.clearFlags = CameraClearFlags.SolidColor;
        mapCam.backgroundColor = new Color(0.13f, 0.2f, 0.12f);
        mapCam.cullingMask = ~((1 << 2) | (1 << 5) | (1 << CharacterPreview.Layer) | (1 << ItemIcons.Layer));
        mapCam.targetTexture = mapTexture;

        var screen = NewRect("MapScreen", root, Center, Center, Vector2.zero, Vector2.zero);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.offsetMin = screen.offsetMax = Vector2.zero;
        mapGroup = screen.gameObject.AddComponent<CanvasGroup>();
        mapGroup.alpha = 0f;
        mapGroup.blocksRaycasts = false;
        mapGroup.interactable = false;

        var dim = NewImage("Dim", screen, null, new Color(0.01f, 0.015f, 0.03f, 0.66f), Center, Center, Vector2.zero, Vector2.zero);
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;
        dim.raycastTarget = true;

        var panel = NewImage("Panel", screen, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.95f), Center, Center,
                             new Vector2(0, 40), new Vector2(MapPanelW, MapPanelH));
        panel.raycastTarget = true;
        mapPanel = panel.rectTransform;
        NewImage("Rim", mapPanel, UiSprites.Outline, new Color(1f, 0.82f, 0.38f, 0.18f), Center, Center, Vector2.zero, new Vector2(MapPanelW, MapPanelH));

        // Map viewport: frame, clipped texture, grid, markers, vignette.
        NewImage("Frame", mapPanel, UiSprites.Rounded, new Color(0.16f, 0.14f, 0.1f, 1f), Center, Center, new Vector2(MapX, 0), new Vector2(MapView + 14, MapView + 14));
        mapView = NewRect("View", mapPanel, Center, Center, new Vector2(MapX, 0), new Vector2(MapView, MapView));
        mapView.gameObject.AddComponent<RectMask2D>();
        mapImage = new GameObject("Terrain", typeof(RectTransform)).AddComponent<RawImage>();
        var ir = mapImage.rectTransform;
        ir.SetParent(mapView, false);
        ir.anchorMin = Vector2.zero;
        ir.anchorMax = Vector2.one;
        ir.offsetMin = ir.offsetMax = Vector2.zero;
        mapImage.texture = mapTexture;
        mapImage.color = new Color(1f, 0.98f, 0.92f);
        mapImage.raycastTarget = false;

        gridRoot = NewRect("Grid", mapView, Center, Center, Vector2.zero, Vector2.zero);
        for (int i = -4; i <= 4; i++)
        {
            gridLines.Add(NewImage("V", gridRoot, null, new Color(1f, 1f, 1f, 0.07f), Center, Center, Vector2.zero, new Vector2(1.5f, MapView * 4f)).rectTransform);
            gridLines.Add(NewImage("H", gridRoot, null, new Color(1f, 1f, 1f, 0.07f), Center, Center, Vector2.zero, new Vector2(MapView * 4f, 1.5f)).rectTransform);
        }
        var vignette = NewImage("Vignette", mapView, UiSprites.Vignette, new Color(0.02f, 0.03f, 0.02f, 0.55f), Center, Center, Vector2.zero, new Vector2(MapView * 1.15f, MapView * 1.15f), Image.Type.Simple);
        vignette.raycastTarget = false;

        markerRoot = NewRect("Markers", mapView, Center, Center, Vector2.zero, Vector2.zero);
        fireMarker = NewRect("Fire", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        NewImage("Glow", fireMarker, UiSprites.Glow, new Color(FireColor.r, FireColor.g, FireColor.b, 0.55f), Center, Center, Vector2.zero, new Vector2(44, 44), Image.Type.Simple);
        Dot(fireMarker, UiSprites.Circle, FireColor, 13f);
        MapLabel(fireMarker, "Lager", new Vector2(0, -20));
        shipMarker = NewRect("Ship", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        Dot(shipMarker, UiSprites.Diamond, new Color(0.85f, 0.9f, 1f), 14f);
        MapLabel(shipMarker, "Schiff", new Vector2(0, -20));
        caveMarker = NewRect("Cave", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        NewImage("Glow", caveMarker, UiSprites.Glow, new Color(1f, 0.3f, 0.25f, 0.5f), Center, Center, Vector2.zero, new Vector2(40, 40), Image.Type.Simple);
        Dot(caveMarker, UiSprites.Diamond, new Color(1f, 0.35f, 0.28f), 16f);
        MapLabel(caveMarker, "Höhle", new Vector2(0, -20));
        exitMarker = NewRect("Exit", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        Dot(exitMarker, UiSprites.Diamond, new Color(0.55f, 1f, 0.6f), 16f);
        MapLabel(exitMarker, "Ausgang", new Vector2(0, -20));

        hutMarker = NewRect("Hut", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        Dot(hutMarker, UiSprites.Rounded, new Color(0.85f, 0.62f, 0.4f), 13f);
        MapLabel(hutMarker, "Hütte", new Vector2(0, -18));
        fennMarker = NewRect("Fenn", markerRoot, Center, Center, Vector2.zero, Vector2.zero);
        NewImage("Glow", fennMarker, UiSprites.Glow, new Color(Fenn.Accent.r, Fenn.Accent.g, Fenn.Accent.b, 0.55f), Center, Center, Vector2.zero, new Vector2(46, 46), Image.Type.Simple);
        Dot(fennMarker, UiSprites.Circle, new Color(0.08f, 0.07f, 0.05f, 0.95f), 22f);
        Dot(fennMarker, UiSprites.Ring, Fenn.Accent, 22f);
        fennMarkText = NewText("Mark", fennMarker, "!", 17, Fenn.Accent, TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(22, 22));
        fennMarkText.fontStyle = FontStyle.Bold;
        lakeLabel = NewText("Lake", markerRoot, "Spiegelsee", 13, new Color(0.75f, 0.92f, 1f, 0.85f), TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(160, 20));
        lakeLabel.fontStyle = FontStyle.Italic;

        wpLine = NewImage("WaypointLine", markerRoot, UiSprites.Rounded, new Color(WaypointColor.r, WaypointColor.g, WaypointColor.b, 0.55f), Center, new Vector2(0, 0.5f),
                          Vector2.zero, new Vector2(10, 3), Image.Type.Simple).rectTransform;
        wpMapRing = NewImage("WaypointRing", markerRoot, UiSprites.Ring, WaypointColor, Center, Center, Vector2.zero, new Vector2(36, 36), Image.Type.Simple).rectTransform;
        wpMapMarker = Dot(markerRoot, UiSprites.Diamond, WaypointColor, 22f).rectTransform;

        playerGlow = NewImage("PlayerGlow", markerRoot, UiSprites.Glow, new Color(1f, 0.85f, 0.4f, 0.5f), Center, Center, Vector2.zero, new Vector2(54, 54), Image.Type.Simple).rectTransform;
        playerMarker = Dot(markerRoot, UiSprites.Arrow, Gold, 26f).rectTransform;

        var compass = NewImage("North", mapView, UiSprites.Circle, new Color(0.05f, 0.06f, 0.09f, 0.8f), new Vector2(0.5f, 1f), Center, new Vector2(0, -28), new Vector2(34, 34), Image.Type.Simple);
        var n = NewText("N", compass.rectTransform, "N", 18, Gold, TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(34, 34));
        n.fontStyle = FontStyle.Bold;

        mapHover = NewImage("Hover", mapView, UiSprites.Rounded, new Color(0.03f, 0.035f, 0.05f, 0.92f), Center, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(120, 30)).rectTransform;
        mapHoverText = NewText("Text", mapHover, "", 15, Color.white, TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(200, 26));
        mapHoverText.fontStyle = FontStyle.Bold;

        BuildMapLegend();
    }

    Text legendSub, legendNote;
    (Image icon, Text text)[] legendRows;
    bool legendCave;

    /// <summary>The legend talks about the meadow or the pirate cave, wherever the map shows.</summary>
    void RefreshLegend()
    {
        bool cave = Dungeon.PlayerInside;
        if (legendRows == null || cave == legendCave) return;
        legendCave = cave;
        legendSub.text = cave ? "Die Piratenhöhle" : "Die Wiese der Schmuggler";
        legendRows[3].text.text = cave ? "Pirat" : "Steinwesen (wach)";
        legendRows[4].icon.sprite = cave ? UiSprites.Diamond : UiSprites.Circle;
        legendRows[4].icon.color = cave ? GolemColor : FireColor;
        legendRows[4].text.text = cave ? "Käpt'n Eisenbart" : "Lagerfeuer";
        legendRows[5].icon.color = cave ? new Color(0.55f, 1f, 0.6f) : new Color(0.85f, 0.9f, 1f);
        legendRows[5].text.text = cave ? "Ausgang" : "Dein Schiff";
        legendRows[7].icon.enabled = legendRows[7].text.enabled = !cave;
        legendRows[8].icon.enabled = legendRows[8].text.enabled = !cave;
        legendNote.text = cave ? "Hinter dem Eisentor im Norden\nwartet Käpt'n Eisenbart …" : "Erdhügel mit glühenden Rissen sind\nschlafende Steinwesen – Abstand halten!";
    }

    void BuildMapLegend()
    {
        float x = MapX + MapView / 2f + 44f, top = MapPanelH / 2f - 30f;
        var title = NewText("Title", mapPanel, "KARTE", 30, Gold, TextAnchor.UpperLeft, Center, new Vector2(0, 1), new Vector2(x, top), new Vector2(300, 40));
        title.fontStyle = FontStyle.Bold;
        legendSub = NewText("Sub", mapPanel, "Die Wiese der Schmuggler", 15, new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperLeft, Center, new Vector2(0, 1),
                new Vector2(x, top - 42f), new Vector2(300, 22));

        (Sprite sprite, Color color, float size, string text)[] rows =
        {
            (UiSprites.Arrow, Gold, 22f, "Du"),
            (UiSprites.Rounded, CrateColor, 15f, "Kiste"),
            (UiSprites.Rounded, CrateEmpty, 15f, "Kiste (durchsucht)"),
            (UiSprites.Circle, GolemColor, 14f, "Steinwesen (wach)"),
            (UiSprites.Circle, FireColor, 14f, "Lagerfeuer"),
            (UiSprites.Diamond, new Color(0.85f, 0.9f, 1f), 15f, "Dein Schiff"),
            (UiSprites.Diamond, WaypointColor, 18f, "Wegpunkt"),
            (UiSprites.Ring, QuestColor, 20f, "Suchgebiet Schiffsteil"),
            (UiSprites.Ring, Fenn.Accent, 18f, "Fenn, der Fischer"),
        };
        float y = top - 96f;
        var label = NewText("Legend", mapPanel, "LEGENDE", 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperLeft, Center, new Vector2(0, 1), new Vector2(x, y), new Vector2(300, 20));
        label.fontStyle = FontStyle.Bold;
        y -= 34f;
        legendRows = new (Image, Text)[rows.Length];
        for (int i = 0; i < rows.Length; i++)
        {
            var r = rows[i];
            var icon = NewImage("Icon", mapPanel, r.sprite, r.color, Center, Center, new Vector2(x + 12f, y), new Vector2(r.size, r.size), Image.Type.Simple);
            icon.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.6f);
            var text = NewText("Text", mapPanel, r.text, 17, Color.white, TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(x + 36f, y), new Vector2(260, 26));
            legendRows[i] = (icon, text);
            y -= 36f;
        }
        var mound = legendNote = NewText("Mounds", mapPanel, "Erdhügel mit glühenden Rissen sind\nschlafende Steinwesen – Abstand halten!", 15,
                            new Color(1f, 0.7f, 0.45f, 0.9f), TextAnchor.UpperLeft, Center, new Vector2(0, 1), new Vector2(x, y - 4f), new Vector2(320, 44));
        mound.fontStyle = FontStyle.Italic;

        mapInfoText = NewText("Info", mapPanel, "", 17, Color.white, TextAnchor.UpperLeft, Center, new Vector2(0, 1), new Vector2(x, y - 76f), new Vector2(320, 120));
        mapInfoText.lineSpacing = 1.25f;

        NewText("Hints", mapPanel, "Mausrad  Zoomen\nZiehen  Verschieben\nKlick  Wegpunkt setzen\nRechtsklick  Wegpunkt löschen\nLeertaste  Auf dich zentrieren\nM / Esc  Schließen",
                15, new Color(1f, 1f, 1f, 0.5f), TextAnchor.LowerLeft, Center, new Vector2(0, 0), new Vector2(x, -MapPanelH / 2f + 30f), new Vector2(320, 140)).lineSpacing = 1.2f;
    }

    Image Dot(RectTransform parent, Sprite sprite, Color color, float size)
    {
        var img = NewImage("Dot", parent, sprite, color, Center, Center, Vector2.zero, new Vector2(size, size), Image.Type.Simple);
        var s = img.gameObject.AddComponent<Shadow>();
        s.effectColor = new Color(0f, 0f, 0f, 0.7f);
        s.effectDistance = new Vector2(1.5f, -1.5f);
        return img;
    }

    void MapLabel(RectTransform parent, string text, Vector2 offset)
    {
        var t = NewText("Label", parent, text, 14, Color.white, TextAnchor.MiddleCenter, Center, Center, offset, new Vector2(120, 20));
        t.fontStyle = FontStyle.Bold;
        t.gameObject.AddComponent<Outline>().effectColor = new Color(0f, 0f, 0f, 0.6f);
    }

    void BuildWaypointMarker()
    {
        wpRect = NewRect("WaypointMarker", root, Center, Center, Vector2.zero, new Vector2(40, 40));
        wpAlpha = wpRect.gameObject.AddComponent<CanvasGroup>();
        wpAlpha.alpha = 0f;
        wpAlpha.blocksRaycasts = false;
        NewImage("Glow", wpRect, UiSprites.Glow, new Color(WaypointColor.r, WaypointColor.g, WaypointColor.b, 0.35f), Center, Center, Vector2.zero, new Vector2(56, 56), Image.Type.Simple);
        Dot(wpRect, UiSprites.Diamond, WaypointColor, 22f);
        wpArrow = Dot(wpRect, UiSprites.Arrow, WaypointColor, 18f).rectTransform;
        wpText = NewText("Distance", wpRect, "", 16, Color.white, TextAnchor.UpperCenter, Center, new Vector2(0.5f, 1f), new Vector2(0, -16), new Vector2(120, 22));
        wpText.fontStyle = FontStyle.Bold;
    }

    // ------------------------------------------------------------ open / close

    public void SetMapOpen(bool open)
    {
        if (open == MapOpen) return;
        if (open && (stats.IsDead || interaction.Busy || interaction.Using || DialogOpen || Traveling)) return;
        if (open) SetInventoryOpen(false);
        MapOpen = open;
        controller.UiLocked = open;
        inventory.SelectionLocked = open;
        mapGroup.blocksRaycasts = open;
        mapGroup.interactable = open;
        mapPressed = mapDragging = false;
        if (open)
        {
            RefreshLegend();
            mapZoom = 1.6f;
            mapCenter = WorldToMapUv(player.position);
            ApplyMapView();
            RenderMapTexture();
        }
        Sfx.Play(open ? Sfx.Whoosh : Sfx.Tick, open ? 0.25f : 0.35f);
    }

    void RenderMapTexture()
    {
        nextMapRender = Time.unscaledTime + 0.4f;
        bool fog = RenderSettings.fog;
        float shadowDistance = QualitySettings.shadowDistance;
        RenderSettings.fog = false;
        QualitySettings.shadowDistance = 160f;
        bool cave = Dungeon.PlayerInside;
        mapCam.transform.position = MapOrigin + Vector3.up * 90f;
        mapCam.orthographicSize = MapWorldHalf;
        mapCam.backgroundColor = cave ? new Color(0.03f, 0.025f, 0.035f) : new Color(0.13f, 0.2f, 0.12f);
        // The cave is lit by torches only: brighten it for the map so the rooms read.
        Color sky = RenderSettings.ambientSkyColor, eq = RenderSettings.ambientEquatorColor, gr = RenderSettings.ambientGroundColor;
        if (cave)
        {
            RenderSettings.ambientSkyColor = new Color(0.75f, 0.72f, 0.7f);
            RenderSettings.ambientEquatorColor = new Color(0.55f, 0.52f, 0.5f);
            RenderSettings.ambientGroundColor = new Color(0.3f, 0.28f, 0.27f);
        }
        mapCam.Render();
        RenderSettings.ambientSkyColor = sky;
        RenderSettings.ambientEquatorColor = eq;
        RenderSettings.ambientGroundColor = gr;
        RenderSettings.fog = fog;
        QualitySettings.shadowDistance = shadowDistance;
    }

    // ------------------------------------------------------------ coordinates

    /// <summary>The map shows the meadow around the world origin, or the pirate cave while the player is in it.</summary>
    static Vector3 MapOrigin => Dungeon.PlayerInside ? Dungeon.MapCenter : WorldBuilder.MapCenter;

    static Vector2 WorldToMapUv(Vector3 w)
    {
        Vector3 o = MapOrigin;
        return new Vector2((w.x - o.x) / (2f * MapWorldHalf) + 0.5f, (w.z - o.z) / (2f * MapWorldHalf) + 0.5f);
    }

    Vector2 WorldToMap(Vector3 w)
    {
        Vector2 uv = WorldToMapUv(w);
        Rect r = mapImage.uvRect;
        return new Vector2((uv.x - r.x) / r.width - 0.5f, (uv.y - r.y) / r.height - 0.5f) * MapView;
    }

    Vector3 MapToWorld(Vector2 local)
    {
        Rect r = mapImage.uvRect;
        float u = r.x + (local.x / MapView + 0.5f) * r.width, v = r.y + (local.y / MapView + 0.5f) * r.height;
        return MapOrigin + new Vector3((u - 0.5f) * 2f * MapWorldHalf, 0f, (v - 0.5f) * 2f * MapWorldHalf);
    }

    void ApplyMapView()
    {
        mapZoom = Mathf.Clamp(mapZoom, 1f, 4f);
        float s = 1f / mapZoom;
        mapCenter.x = Mathf.Clamp(mapCenter.x, s / 2f, 1f - s / 2f);
        mapCenter.y = Mathf.Clamp(mapCenter.y, s / 2f, 1f - s / 2f);
        mapImage.uvRect = new Rect(mapCenter.x - s / 2f, mapCenter.y - s / 2f, s, s);
    }

    // ------------------------------------------------------------ update

    void UpdateMap(float dt)
    {
        if (Input.GetKeyDown(KeyCode.M)) SetMapOpen(!MapOpen);
        else if (MapOpen && Input.GetKeyDown(KeyCode.Escape)) SetMapOpen(false);
        if (MapOpen && stats.IsDead) SetMapOpen(false);

        mapFade = Mathf.MoveTowards(mapFade, MapOpen ? 1f : 0f, dt * 7f);
        mapGroup.alpha = mapFade;
        mapPanel.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, Mathf.SmoothStep(0f, 1f, mapFade));
        if (mapFade <= 0f) return;
        if (MapOpen)
        {
            Cursor.visible = true;
            if (Time.unscaledTime >= nextMapRender) RenderMapTexture();
            HandleMapInput();
        }
        UpdateMapMarkers();
    }

    void HandleMapInput()
    {
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(mapView, Input.mousePosition, uiCam, out Vector2 local);
        bool inside = Mathf.Abs(local.x) <= MapView / 2f && Mathf.Abs(local.y) <= MapView / 2f;

        float wheel = Input.mouseScrollDelta.y;
        if (inside && Mathf.Abs(wheel) > 0.01f)
        {
            // Zoom around the mouse: the world point under it stays put.
            Vector3 before = MapToWorld(local);
            mapZoom *= Mathf.Pow(1.25f, wheel);
            ApplyMapView();
            Vector3 after = MapToWorld(local);
            mapCenter += new Vector2(before.x - after.x, before.z - after.z) / (2f * MapWorldHalf);
            ApplyMapView();
        }
        if (Input.GetKeyDown(KeyCode.Space))
        {
            mapCenter = WorldToMapUv(player.position);
            ApplyMapView();
        }

        if (Input.GetMouseButtonDown(0) && inside)
        {
            mapPressed = true;
            mapDragging = false;
            mapPressLocal = local;
            mapPressCenter = mapCenter;
        }
        if (mapPressed && Input.GetMouseButton(0))
        {
            Vector2 delta = local - mapPressLocal;
            if (delta.magnitude > 6f) mapDragging = true;
            if (mapDragging)
            {
                mapCenter = mapPressCenter - delta / MapView / mapZoom;
                ApplyMapView();
            }
        }
        if (mapPressed && Input.GetMouseButtonUp(0))
        {
            mapPressed = false;
            if (!mapDragging && inside)
            {
                if (Waypoint.HasValue && (WorldToMap(Waypoint.Value) - local).magnitude < 16f) SetWaypoint(null);
                else SetWaypoint(MapToWorld(local));
            }
            mapDragging = false;
        }
        if (Input.GetMouseButtonDown(1) && inside && Waypoint.HasValue) SetWaypoint(null);
    }

    void PlaceMarker(RectTransform r, Vector3 world, string label)
    {
        Vector2 p = WorldToMap(world);
        r.anchoredPosition = p;
        if (label != null) hoverTargets.Add((p, label));
    }

    void UpdateMapMarkers()
    {
        hoverTargets.Clear();
        float t = Time.unscaledTime;

        // Grid every 10 m.
        for (int i = 0; i < gridLines.Count; i += 2)
        {
            float w = (i / 2 - 4) * 10f;
            gridLines[i].anchoredPosition = new Vector2(WorldToMap(MapOrigin + new Vector3(w, 0, 0)).x, 0f);
            gridLines[i + 1].anchoredPosition = new Vector2(0f, WorldToMap(MapOrigin + new Vector3(0, 0, w)).y);
        }

        bool cave = Dungeon.PlayerInside;
        fireMarker.gameObject.SetActive(!cave);
        caveMarker.gameObject.SetActive(!cave);
        exitMarker.gameObject.SetActive(cave);
        if (!cave) PlaceMarker(fireMarker, WorldBuilder.FirePosition, "Lagerfeuer");
        if (!cave) PlaceMarker(caveMarker, Dungeon.EntrancePosition, Dungeon.CaptainBeaten ? "Piratenhöhle (Käpt'n besiegt)" : "Piratenhöhle – hier haust Käpt'n Eisenbart");
        else PlaceMarker(exitMarker, Dungeon.Origin + new Vector3(0f, 0f, -0.9f), "Ausgang");
        int pirates = 0;
        foreach (var p in Pirate.All)
        {
            if (!p.Alive) continue;
            if (pirates >= pirateMarkers.Count) pirateMarkers.Add(Dot(markerRoot, UiSprites.Circle, GolemColor, 13f));
            var icon = pirateMarkers[pirates++];
            icon.enabled = true;
            icon.sprite = p.IsBoss ? UiSprites.Diamond : UiSprites.Circle;
            icon.rectTransform.sizeDelta = Vector2.one * (p.IsBoss ? 24f : 13f);
            icon.rectTransform.localScale = Vector3.one * (1f + 0.15f * Mathf.Sin(t * 5f + pirates));
            PlaceMarker(icon.rectTransform, p.transform.position, p.IsBoss ? "Käpt'n Eisenbart" : p.kind == Pirate.Kind.Sniper ? "Pirat (Scharfschütze)" : "Pirat");
        }
        for (int i = pirates; i < pirateMarkers.Count; i++) pirateMarkers[i].enabled = false;
        var quest = ShipQuest.Instance;
        PlaceMarker(shipMarker, WorldBuilder.ShipPosition, quest != null && !quest.Repaired ? "Dein Schiff – kaputt"
            : Quests.Main == Quests.MainStage.Done ? "Dein Schiff" : "Dein Schiff – Sternenkarte im Cockpit");
        shipMarker.localScale = Vector3.one * (Quests.Main == Quests.MainStage.OpenStarMap || Quests.Main == Quests.MainStage.Travel ? 1.15f + 0.2f * Mathf.Sin(t * 5f) : 1f);

        // Fenn's cabin and the lake; Fenn himself with a "!" while he has news.
        fennMarker.gameObject.SetActive(!cave);
        lakeLabel.gameObject.SetActive(!cave);
        if (!cave)
        {
            lakeLabel.rectTransform.anchoredPosition = WorldToMap(WorldBuilder.LakeCenter + new Vector3(0f, 0f, -1f));
            PlaceMarker(hutMarker, WorldBuilder.HutPosition, "Fenns Hütte");
            var fenn = Fenn.Instance;
            if (fenn != null)
            {
                bool news = Quests.FennHasNews;
                fennMarkText.text = Quests.Pirates == Quests.PirateState.Active && Quests.FennWaiting ? "?" : "!";
                fennMarkText.enabled = news;
                fennMarker.localScale = Vector3.one * (news ? 1.1f + 0.12f * Mathf.Sin(t * 5f) : 0.85f);
                PlaceMarker(fennMarker, fenn.transform.position, news
                    ? (Quests.FennWaiting ? "Fenn, der Fischer – will sich bedanken" : "Fenn, der Fischer – hat einen Auftrag")
                    : "Fenn, der Fischer");
            }
        }
        hutMarker.gameObject.SetActive(!cave);

        // Search areas of the ship parts that are still missing.
        int areas = 0;
        if (quest != null)
            foreach (var part in quest.Parts)
            {
                if (quest.Found(part)) continue;
                if (areas >= searchMarkers.Count)
                {
                    var ring = NewImage("Search", markerRoot, UiSprites.Ring, QuestColor, Center, Center, Vector2.zero, Vector2.one, Image.Type.Simple);
                    ring.rectTransform.SetSiblingIndex(0);
                    searchMarkers.Add(ring);
                }
                var r = searchMarkers[areas++];
                r.enabled = true;
                float px = ShipQuest.SearchRadius * 2f * MapView / (2f * MapWorldHalf) * mapZoom;
                r.rectTransform.sizeDelta = new Vector2(px, px);
                r.color = new Color(QuestColor.r, QuestColor.g, QuestColor.b, 0.6f + 0.25f * Mathf.Sin(t * 3f));
                PlaceMarker(r.rectTransform, part.searchCenter, "Hier liegt irgendwo: " + part.Data.name);
            }
        for (int i = areas; i < searchMarkers.Count; i++) searchMarkers[i].enabled = false;

        // Crates (picked up lazily: the world may still be spawning when the HUD is built).
        if (crateMarkers.Count == 0)
            foreach (var it in Interactable.All)
                if (it is LootCrate crate)
                    crateMarkers.Add((crate, Dot(markerRoot, UiSprites.Rounded, CrateColor, 15f)));
        int cratesLeft = 0;
        foreach (var (crate, icon) in crateMarkers)
        {
            if (crate == null) { icon.enabled = false; continue; }
            bool full = crate.Available;
            if (full) cratesLeft++;
            icon.color = full ? CrateColor : CrateEmpty;
            icon.rectTransform.localScale = Vector3.one * (full ? 1f + 0.08f * Mathf.Sin(t * 3f) : 0.85f);
            PlaceMarker(icon.rectTransform, crate.transform.position, full ? "Kiste" : "Kiste (durchsucht)");
        }

        // Awake stone creatures.
        int awake = 0;
        foreach (var g in StoneGolem.All)
        {
            if (!g.Alive) continue;
            if (awake >= golemMarkers.Count) golemMarkers.Add(Dot(markerRoot, UiSprites.Circle, GolemColor, 14f));
            var icon = golemMarkers[awake++];
            icon.enabled = true;
            icon.rectTransform.localScale = Vector3.one * ((g.big ? 1.35f : 1f) * (1f + 0.15f * Mathf.Sin(t * 5f + awake)));
            PlaceMarker(icon.rectTransform, g.transform.position, g.big ? "Großes Steinwesen" : "Steinwesen");
        }
        for (int i = awake; i < golemMarkers.Count; i++) golemMarkers[i].enabled = false;

        // Waypoint and the line to it.
        bool hasWp = Waypoint.HasValue;
        wpMapMarker.gameObject.SetActive(hasWp);
        wpMapRing.gameObject.SetActive(hasWp);
        wpLine.gameObject.SetActive(hasWp);
        Vector2 me = WorldToMap(player.position);
        if (hasWp)
        {
            PlaceMarker(wpMapMarker, Waypoint.Value, "Wegpunkt");
            wpMapRing.anchoredPosition = wpMapMarker.anchoredPosition;
            float pulse = Mathf.Repeat(t * 0.8f, 1f);
            wpMapRing.localScale = Vector3.one * (0.6f + 1.2f * pulse);
            wpMapRing.GetComponent<Image>().color = new Color(WaypointColor.r, WaypointColor.g, WaypointColor.b, 1f - pulse);
            Vector2 d = wpMapMarker.anchoredPosition - me;
            wpLine.anchoredPosition = me;
            wpLine.sizeDelta = new Vector2(d.magnitude, 3f);
            wpLine.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(d.y, d.x) * Mathf.Rad2Deg);
        }

        // The player on top.
        playerMarker.anchoredPosition = me;
        playerGlow.anchoredPosition = me;
        playerGlow.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(t * 4f));
        playerMarker.localRotation = Quaternion.Euler(0, 0, -player.eulerAngles.y);
        playerMarker.SetAsLastSibling();
        hoverTargets.Add((me, "Du"));

        float wpDist = hasWp ? FlatDistance(player.position, Waypoint.Value) : 0f;
        if (cave)
            mapInfoText.text = (hasWp ? $"Wegpunkt:  <b>{wpDist:0} m</b>" : "Kein Wegpunkt gesetzt") +
                               $"\nPiraten übrig:  <b>{Dungeon.CrewLeft}</b>" +
                               $"\nKäpt'n Eisenbart:  <b>{(Dungeon.CaptainBeaten ? "besiegt" : "lauert in der Schatzhalle")}</b>" +
                               (Enemies.Kills > 0 ? $"\nBesiegt:  <b>{Enemies.Kills}</b>" : "");
        else
        mapInfoText.text = (hasWp ? $"Wegpunkt:  <b>{wpDist:0} m</b>" : "Kein Wegpunkt gesetzt") +
                           $"\nVolle Kisten:  <b>{cratesLeft}</b>" +
                           $"\nWache Steinwesen:  <b>{awake}</b>" +
                           (quest != null ? $"\nSchiffsteile eingebaut:  <b>{quest.InstalledCount}/{quest.Total}</b>" : "") +
                           (Enemies.Kills > 0 ? $"\nBesiegt:  <b>{Enemies.Kills}</b>" : "");
        mapInfoText.supportRichText = true;

        // Hover label for the marker under the mouse.
        string hover = null;
        Vector2 hoverPos = Vector2.zero;
        if (MapOpen && !mapDragging)
        {
            var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
            RectTransformUtility.ScreenPointToLocalPointInRectangle(mapView, Input.mousePosition, uiCam, out Vector2 mouse);
            float best = 14f;
            foreach (var (pos, label) in hoverTargets)
            {
                float dd = (pos - mouse).magnitude;
                if (dd < best) { best = dd; hover = label; hoverPos = pos; }
            }
        }
        mapHover.gameObject.SetActive(hover != null);
        if (hover != null)
        {
            mapHoverText.text = hover;
            mapHover.sizeDelta = new Vector2(mapHoverText.preferredWidth + 24f, 30f);
            mapHover.anchoredPosition = hoverPos + new Vector2(0, 16f);
            mapHover.SetAsLastSibling();
        }
    }

    static float FlatDistance(Vector3 a, Vector3 b)
    {
        a.y = b.y = 0f;
        return Vector3.Distance(a, b);
    }

    // ------------------------------------------------------------ waypoint

    public void SetWaypoint(Vector3? p)
    {
        if (p.HasValue)
        {
            Vector3 w = p.Value;
            if (!Dungeon.InZone(w)) w = WorldBuilder.ClampToLand(w);
            else w.y = WorldBuilder.GroundHeight(w.x, w.z);
            Waypoint = w;
            if (wpBeam == null)
            {
                var go = new GameObject("WaypointBeam") { layer = 2 };
                wpBeam = go.AddComponent<LineRenderer>();
                wpBeam.material = new Material(Shader.Find("Sprites/Default"));
                wpBeam.positionCount = 2;
                wpBeam.useWorldSpace = true;
                wpBeam.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
                wpBeam.receiveShadows = false;
                var grad = new Gradient();
                grad.SetKeys(new[] { new GradientColorKey(WaypointColor, 0f), new GradientColorKey(Color.white, 1f) },
                             new[] { new GradientAlphaKey(0.85f, 0f), new GradientAlphaKey(0f, 1f) });
                wpBeam.colorGradient = grad;
            }
            wpBeam.SetPosition(0, w);
            wpBeam.SetPosition(1, w + Vector3.up * 9f);
            wpBeam.enabled = true;
            Sfx.Play(Sfx.Pop, 0.4f);
        }
        else
        {
            if (Waypoint.HasValue) Sfx.Play(Sfx.Tick, 0.4f);
            Waypoint = null;
            if (wpBeam != null) wpBeam.enabled = false;
        }
    }

    void UpdateWaypoint(float dt)
    {
        bool has = Waypoint.HasValue;
        if (has && !stats.IsDead && FlatDistance(player.position, Waypoint.Value) < 2.5f)
        {
            SetWaypoint(null);
            ShowNotice("Wegpunkt erreicht");
            has = false;
        }
        bool show = has && !ScreenOpen && !stats.IsDead;
        wpAlpha.alpha = Mathf.MoveTowards(wpAlpha.alpha, show ? 1f : 0f, dt * 6f);
        if (wpBeam != null && wpBeam.enabled)
        {
            float pulse = 0.5f + 0.5f * Mathf.Sin(Time.time * 3f);
            wpBeam.startWidth = 0.14f + 0.06f * pulse;
            wpBeam.endWidth = 0.03f;
        }
        if (!has || wpAlpha.alpha <= 0f) return;

        Vector3 target = Waypoint.Value + Vector3.up * 1.6f;
        Vector3 sp = cam.WorldToScreenPoint(target);
        bool behind = sp.z < 0f;
        if (behind) sp = new Vector3(Screen.width - sp.x, Screen.height - sp.y, 0f);
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, sp, uiCam, out Vector2 local);
        Vector2 half = root.rect.size / 2f - new Vector2(60f, 70f);
        bool off = behind || Mathf.Abs(local.x) > half.x || Mathf.Abs(local.y) > half.y;
        if (off && local.sqrMagnitude > 0.01f)
        {
            float k = Mathf.Min(half.x / Mathf.Max(0.01f, Mathf.Abs(local.x)), half.y / Mathf.Max(0.01f, Mathf.Abs(local.y)));
            local *= k;
        }
        wpRect.anchoredPosition = local + (off ? Vector2.zero : new Vector2(0, Mathf.Sin(Time.time * 3f) * 4f));
        wpArrow.gameObject.SetActive(off);
        if (off)
        {
            Vector2 dir = local.normalized;
            wpArrow.anchoredPosition = dir * 26f;
            wpArrow.localRotation = Quaternion.Euler(0, 0, Mathf.Atan2(dir.y, dir.x) * Mathf.Rad2Deg - 90f);
        }
        wpText.text = $"{FlatDistance(player.position, Waypoint.Value):0} m";
    }
}
