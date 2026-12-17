using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Round minimap in the top right corner (north up, like the game camera) and the quest tracker below it.
// Uses the same top-down render as the big map (GameHUD.Map.cs).
public partial class GameHUD
{
    const float MiniSize = 230f, MiniWorld = 16f, MiniTop = -24f, MiniRight = -24f;
    static readonly Color QuestColor = new Color(1f, 0.82f, 0.38f);

    RectTransform miniRoot, miniMarkers, miniPlayer, miniShip, miniWaypoint, miniFire;
    CanvasGroup miniGroup;
    RawImage miniImage;
    Image miniShipIcon;
    float nextMiniRender = 0.3f;
    readonly List<Image> miniCrates = new List<Image>(), miniGolems = new List<Image>(), miniSearch = new List<Image>();

    // Quest tracker
    RectTransform questPanel;
    CanvasGroup questGroup;
    Text questTitle, questHint;
    readonly List<(Image icon, Text text)> questRows = new List<(Image, Text)>();
    string questState;
    float questDoneAt = -1f;
    // Side quest (Fenn)
    RectTransform sidePanel;
    CanvasGroup sideGroup;
    Text sideTitle, sideHint;
    readonly List<(Image icon, Text text)> sideRows = new List<(Image, Text)>();
    float sideDoneAt = -1f;
    Image miniFenn;

    // ------------------------------------------------------------ building

    void BuildMinimap()
    {
        mapTexture.wrapMode = TextureWrapMode.Clamp;
        float outer = MiniSize + 16f;
        miniRoot = NewRect("Minimap", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(MiniRight, MiniTop), new Vector2(outer, outer));
        miniGroup = miniRoot.gameObject.AddComponent<CanvasGroup>();
        miniGroup.blocksRaycasts = false;
        var back = NewImage("Back", miniRoot, UiSprites.Circle, new Color(0.05f, 0.06f, 0.09f, 0.75f), Center, Center, Vector2.zero, new Vector2(outer, outer), Image.Type.Simple);
        back.gameObject.AddComponent<Shadow>().effectColor = new Color(0f, 0f, 0f, 0.4f);

        var mask = NewImage("Mask", miniRoot, UiSprites.Circle, Color.white, Center, Center, Vector2.zero, new Vector2(MiniSize, MiniSize), Image.Type.Simple);
        mask.gameObject.AddComponent<Mask>().showMaskGraphic = false;
        miniImage = new GameObject("Terrain", typeof(RectTransform)).AddComponent<RawImage>();
        var ir = miniImage.rectTransform;
        ir.SetParent(mask.rectTransform, false);
        ir.anchorMin = Vector2.zero;
        ir.anchorMax = Vector2.one;
        ir.offsetMin = ir.offsetMax = Vector2.zero;
        miniImage.texture = mapTexture;
        miniImage.color = new Color(1f, 0.98f, 0.92f);
        miniImage.raycastTarget = false;
        NewImage("Shade", mask.rectTransform, UiSprites.Vignette, new Color(0f, 0f, 0f, 0.35f), Center, Center, Vector2.zero, new Vector2(MiniSize * 1.2f, MiniSize * 1.2f), Image.Type.Simple);

        miniMarkers = NewRect("Markers", mask.rectTransform, Center, Center, Vector2.zero, Vector2.zero);
        miniFire = Dot(miniMarkers, UiSprites.Circle, FireColor, 9f).rectTransform;

        NewImage("Rim", miniRoot, UiSprites.Ring, new Color(1f, 0.82f, 0.38f, 0.45f), Center, Center, Vector2.zero, new Vector2(MiniSize + 9f, MiniSize + 9f), Image.Type.Simple);
        // Ship and waypoint sit above the mask: they cling to the rim when they are out of range.
        miniShipIcon = Dot(miniRoot, UiSprites.Diamond, new Color(0.85f, 0.9f, 1f), 14f);
        miniShip = miniShipIcon.rectTransform;
        miniWaypoint = Dot(miniRoot, UiSprites.Diamond, WaypointColor, 14f).rectTransform;
        miniPlayer = Dot(miniRoot, UiSprites.Arrow, Gold, 18f).rectTransform;

        var n = NewImage("North", miniRoot, UiSprites.Circle, new Color(0.05f, 0.06f, 0.09f, 0.95f), Center, Center, new Vector2(0, outer / 2f - 6f), new Vector2(24, 24), Image.Type.Simple);
        var nt = NewText("N", n.rectTransform, "N", 14, Gold, TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(24, 24));
        nt.fontStyle = FontStyle.Bold;
        var key = NewImage("Key", miniRoot, UiSprites.Keycap, new Color(1f, 0.97f, 0.9f, 0.9f), Center, Center, new Vector2(outer / 2f - 22f, -outer / 2f + 18f), new Vector2(26, 22));
        var kt = NewText("M", key.rectTransform, "M", 13, new Color(0.12f, 0.12f, 0.16f), TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(26, 22), false);
        kt.fontStyle = FontStyle.Bold;

        BuildQuestTracker(outer);
    }

    void BuildQuestTracker(float miniOuter)
    {
        const float w = 320f, h = 196f;
        questPanel = NewRect("Quest", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(MiniRight, MiniTop - miniOuter - 12f), new Vector2(w, h));
        questGroup = questPanel.gameObject.AddComponent<CanvasGroup>();
        questGroup.alpha = 0f;
        questGroup.blocksRaycasts = false;
        NewImage("Panel", questPanel, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.62f), new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(w, h));
        NewImage("Accent", questPanel, UiSprites.Rounded, QuestColor, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -14), new Vector2(4, 40));
        var label = NewText("Label", questPanel, "AUFTRAG", 13, new Color(QuestColor.r, QuestColor.g, QuestColor.b, 0.85f), TextAnchor.UpperLeft,
                            new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -10), new Vector2(200, 18));
        label.fontStyle = FontStyle.Bold;
        questTitle = NewText("Title", questPanel, "Schiff reparieren", 19, Color.white, TextAnchor.UpperLeft,
                             new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -28), new Vector2(270, 26));
        questTitle.fontStyle = FontStyle.Bold;
        for (int i = 0; i < 4; i++)
        {
            float y = -66f - i * 25f;
            var icon = NewImage("Check", questPanel, UiSprites.Ring, new Color(1f, 1f, 1f, 0.4f), new Vector2(0, 1), Center, new Vector2(26, y - 9f), new Vector2(14, 14), Image.Type.Simple);
            var text = NewText("Row", questPanel, "", 15, Color.white, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(42, y - 9f), new Vector2(240, 22));
            text.supportRichText = true;
            questRows.Add((icon, text));
        }
        questHint = NewText("Hint", questPanel, "", 14, new Color(1f, 0.85f, 0.55f, 0.95f), TextAnchor.UpperLeft,
                            new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -166f), new Vector2(275, 22));
        questHint.fontStyle = FontStyle.Italic;

        const float sh = 132f;
        sidePanel = NewRect("SideQuest", root, new Vector2(1, 1), new Vector2(1, 1), new Vector2(MiniRight, MiniTop - miniOuter - 12f - h - 10f), new Vector2(w, sh));
        sideGroup = sidePanel.gameObject.AddComponent<CanvasGroup>();
        sideGroup.alpha = 0f;
        sideGroup.blocksRaycasts = false;
        NewImage("Panel", sidePanel, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.62f), new Vector2(1, 1), new Vector2(1, 1), Vector2.zero, new Vector2(w, sh));
        var sideColor = new Color(0.55f, 0.85f, 1f);
        NewImage("Accent", sidePanel, UiSprites.Rounded, sideColor, new Vector2(0, 1), new Vector2(0, 1), new Vector2(0, -14), new Vector2(4, 40));
        var sl = NewText("Label", sidePanel, "NEBENAUFTRAG  ·  FENN", 13, new Color(sideColor.r, sideColor.g, sideColor.b, 0.85f), TextAnchor.UpperLeft,
                         new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -10), new Vector2(260, 18));
        sl.fontStyle = FontStyle.Bold;
        sideTitle = NewText("Title", sidePanel, "Piratenplage", 19, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -28), new Vector2(270, 26));
        sideTitle.fontStyle = FontStyle.Bold;
        for (int i = 0; i < 2; i++)
        {
            float y = -66f - i * 25f;
            var icon = NewImage("Check", sidePanel, UiSprites.Ring, new Color(1f, 1f, 1f, 0.4f), new Vector2(0, 1), Center, new Vector2(26, y - 9f), new Vector2(14, 14), Image.Type.Simple);
            var text = NewText("Row", sidePanel, "", 15, Color.white, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 0.5f), new Vector2(42, y - 9f), new Vector2(260, 22));
            text.supportRichText = true;
            sideRows.Add((icon, text));
        }
        sideHint = NewText("Hint", sidePanel, "", 14, new Color(0.7f, 0.9f, 1f, 0.95f), TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -110f), new Vector2(290, 22));
        sideHint.fontStyle = FontStyle.Italic;
    }

    void SetRow((Image icon, Text text) row, string label, bool done, bool active)
    {
        row.icon.enabled = row.text.enabled = label != null;
        if (label == null) return;
        row.icon.sprite = done ? UiSprites.Circle : UiSprites.Ring;
        row.icon.color = done ? new Color(0.45f, 1f, 0.55f) : active ? QuestColor : new Color(1f, 1f, 1f, 0.4f);
        row.text.text = label;
        row.text.color = done ? new Color(1f, 1f, 1f, 0.55f) : active ? Color.white : new Color(1f, 1f, 1f, 0.6f);
    }

    // ------------------------------------------------------------ update

    Vector2 MiniPos(Vector3 world)
    {
        Vector3 d = world - player.position;
        return new Vector2(d.x, d.z) / MiniWorld * (MiniSize / 2f);
    }

    static Vector2 ClampToRim(Vector2 p, float radius, out bool clamped)
    {
        clamped = p.magnitude > radius;
        return clamped ? p.normalized * radius : p;
    }

    void UpdateMinimap(float dt)
    {
        miniGroup.alpha = Mathf.MoveTowards(miniGroup.alpha, ScreenOpen || stats.IsDead ? 0f : 1f, dt * 6f);
        float now = Time.unscaledTime;
        if (now >= nextMiniRender && !MapOpen)
        {
            RenderMapTexture();
            nextMiniRender = now + 2.5f;
        }
        UpdateQuestTracker(dt);
        if (miniGroup.alpha <= 0f) return;

        float t = Time.time;
        Vector2 uv = WorldToMapUv(player.position);
        float s = MiniWorld / MapWorldHalf;
        miniImage.uvRect = new Rect(uv.x - s / 2f, uv.y - s / 2f, s, s);
        float half = MiniSize / 2f;

        miniPlayer.localRotation = Quaternion.Euler(0, 0, -player.eulerAngles.y);
        miniFire.anchoredPosition = MiniPos(WorldBuilder.FirePosition);

        // Crates (only the ones still worth searching) and awake stone creatures.
        int c = 0;
        foreach (var it in Interactable.All)
        {
            if (!(it is LootCrate crate) || !crate.Available) continue;
            Vector2 p = MiniPos(crate.transform.position);
            if (p.magnitude > half + 6f) continue;
            if (c >= miniCrates.Count) miniCrates.Add(Dot(miniMarkers, UiSprites.Rounded, CrateColor, 10f));
            miniCrates[c].enabled = true;
            miniCrates[c++].rectTransform.anchoredPosition = p;
        }
        for (int i = c; i < miniCrates.Count; i++) miniCrates[i].enabled = false;

        int g = 0;
        foreach (var golem in StoneGolem.All)
        {
            if (!golem.Alive) continue;
            Vector2 p = MiniPos(golem.transform.position);
            if (p.magnitude > half + 6f) continue;
            if (g >= miniGolems.Count) miniGolems.Add(Dot(miniMarkers, UiSprites.Circle, GolemColor, 10f));
            var img = miniGolems[g++];
            img.enabled = true;
            img.rectTransform.anchoredPosition = p;
            img.rectTransform.localScale = Vector3.one * (golem.big ? 1.3f : 1f) * (1f + 0.15f * Mathf.Sin(t * 5f + g));
        }
        foreach (var pirate in Pirate.All)
        {
            if (!pirate.Alive) continue;
            Vector2 p = MiniPos(pirate.transform.position);
            if (p.magnitude > half + 6f) continue;
            if (g >= miniGolems.Count) miniGolems.Add(Dot(miniMarkers, UiSprites.Circle, GolemColor, 10f));
            var img = miniGolems[g++];
            img.enabled = true;
            img.rectTransform.anchoredPosition = p;
            img.rectTransform.localScale = Vector3.one * (pirate.IsBoss ? 1.6f : 1f) * (1f + 0.15f * Mathf.Sin(t * 5f + g));
        }
        for (int i = g; i < miniGolems.Count; i++) miniGolems[i].enabled = false;

        // Search areas of parts that are still missing.
        var quest = ShipQuest.Instance;
        int a = 0;
        if (quest != null)
            foreach (var part in quest.Parts)
            {
                if (quest.Found(part)) continue;
                if (a >= miniSearch.Count)
                {
                    var ring = NewImage("Search", miniMarkers, UiSprites.Ring, QuestColor, Center, Center, Vector2.zero, Vector2.one, Image.Type.Simple);
                    miniSearch.Add(ring);
                }
                var r = miniSearch[a++];
                r.enabled = true;
                float size = ShipQuest.SearchRadius * 2f / MiniWorld * half;
                r.rectTransform.sizeDelta = new Vector2(size, size);
                r.rectTransform.anchoredPosition = MiniPos(part.searchCenter);
                r.color = new Color(QuestColor.r, QuestColor.g, QuestColor.b, 0.55f + 0.25f * Mathf.Sin(t * 3f));
            }
        for (int i = a; i < miniSearch.Count; i++) miniSearch[i].enabled = false;

        // Ship (clings to the rim, pulses while parts are waiting to be built in) and waypoint.
        if (quest != null)
        {
            miniShip.anchoredPosition = ClampToRim(MiniPos(quest.Ship.position), half - 4f, out bool shipOut);
            bool calling = !quest.Repaired && quest.CarriedCount > 0;
            miniShip.localScale = Vector3.one * (calling ? 1.15f + 0.25f * Mathf.Sin(t * 6f) : shipOut ? 0.85f : 1f);
            miniShipIcon.color = calling ? QuestColor : new Color(0.85f, 0.9f, 1f);
        }
        miniWaypoint.gameObject.SetActive(Waypoint.HasValue);
        if (Waypoint.HasValue)
            miniWaypoint.anchoredPosition = ClampToRim(MiniPos(Waypoint.Value), half - 4f, out _);
        if (miniFenn == null) miniFenn = Dot(miniMarkers, UiSprites.Circle, Fenn.Accent, 11f);
        var fenn = Fenn.Instance;
        miniFenn.enabled = fenn != null && !Dungeon.PlayerInside && !ShipInterior.PlayerInside;
        if (miniFenn.enabled)
        {
            miniFenn.rectTransform.anchoredPosition = MiniPos(fenn.transform.position);
            miniFenn.rectTransform.localScale = Vector3.one * (Quests.FennHasNews ? 1.2f + 0.25f * Mathf.Sin(t * 5f) : 0.9f);
        }
        miniPlayer.SetAsLastSibling();
    }

    void UpdateQuestTracker(float dt)
    {
        var quest = ShipQuest.Instance;
        bool baseShow = !ScreenOpen && !stats.IsDead && Time.time > 3f;
        bool show = quest != null && baseShow && (questDoneAt < 0f || Time.time - questDoneAt < 10f);
        questGroup.alpha = Mathf.MoveTowards(questGroup.alpha, show ? 1f : 0f, dt * (show ? 4f : 1.2f));
        var pirates = Quests.Pirates;
        bool sideShow = baseShow && (pirates == Quests.PirateState.Active || (sideDoneAt >= 0f && Time.time - sideDoneAt < 8f));
        sideGroup.alpha = Mathf.MoveTowards(sideGroup.alpha, sideShow ? 1f : 0f, dt * (sideShow ? 4f : 1.2f));
        // The side panel moves up into the main panel's place once the main quest is done and hidden.
        float sideY = MiniTop - (MiniSize + 16f) - 12f - (questGroup.alpha > 0.01f ? 196f + 10f : 0f);
        sidePanel.anchoredPosition = new Vector2(MiniRight, Mathf.Lerp(sidePanel.anchoredPosition.y, sideY, 1f - Mathf.Exp(-8f * dt)));
        if (quest == null) return;

        // Rebuild the texts only when something changed.
        var stage = Quests.Main;
        string state = quest.Repaired + "|" + quest.Repairing + "|" + stage + "|" + pirates + "|" + Dungeon.CaptainBeaten;
        foreach (var p in quest.Parts) state += (p.installed ? "i" : quest.Carried(p) ? "c" : "-");
        if (state == questState) return;
        questState = state;

        if (stage == Quests.MainStage.RepairShip)
        {
            for (int i = 0; i < questRows.Count; i++)
            {
                if (i >= quest.Parts.Count) { SetRow(questRows[i], null, false, false); continue; }
                var p = quest.Parts[i];
                bool carried = quest.Carried(p);
                string status = p.installed ? "<color=#7dff8f>eingebaut</color>" : carried ? "<color=#ffd166>dabei</color>" : "<color=#ffffff88>fehlt</color>";
                SetRow(questRows[i], $"{p.Data.name}  ·  {status}", p.installed, carried);
            }
            questTitle.text = $"Schiff reparieren  ({quest.InstalledCount}/{quest.Total})";
            questTitle.color = Color.white;
            questHint.text = quest.CarriedCount > 0 ? "Bring die Teile zur Schiffsrampe (E)" : "Kreise auf der Karte (M) – Vorsicht, bewacht!";
        }
        else
        {
            bool done = stage == Quests.MainStage.Done;
            SetRow(questRows[0], "Schiff repariert", true, false);
            SetRow(questRows[1], "Sternenkarte im Cockpit öffnen", stage >= Quests.MainStage.Travel, stage == Quests.MainStage.OpenStarMap);
            SetRow(questRows[2], "Planet wählen & hinreisen", done, stage == Quests.MainStage.Travel);
            SetRow(questRows[3], null, false, false);
            questTitle.text = done ? "Erste Reise geschafft!" : "Zu den Sternen";
            questTitle.color = done ? new Color(0.55f, 1f, 0.6f) : Color.white;
            questHint.text = done ? "Neue Welten warten – Landung folgt bald …"
                : stage == Quests.MainStage.OpenStarMap ? "Ins Schiff, ganz nach vorn ins Cockpit (E)"
                : "Planet anklicken, dann auf REISEN";
            if (done && questDoneAt < 0f) questDoneAt = Time.time;
        }

        bool beaten = Dungeon.CaptainBeaten;
        bool sideDone = pirates == Quests.PirateState.Done;
        SetRow(sideRows[0], "Käpt'n Eisenbart besiegen", beaten || sideDone, !beaten);
        SetRow(sideRows[1], "Zu Fenn am See zurückkehren", sideDone, beaten && !sideDone);
        sideTitle.text = sideDone ? "Piratenplage – erledigt!" : "Piratenplage";
        sideTitle.color = sideDone ? new Color(0.55f, 1f, 0.6f) : Color.white;
        sideHint.text = sideDone ? "Fenn ist dir dankbar." : beaten ? "Fenns Hütte: unten links auf der Karte" : "Höhle am Ende des Nordpfads";
        if (sideDone && sideDoneAt < 0f) sideDoneAt = Time.time;
    }
}
