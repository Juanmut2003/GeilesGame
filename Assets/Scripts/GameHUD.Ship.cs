using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;

// Inside the ship: the name of the room fades in at the top, the minimap and the big map label the rooms
// (the maps are redrawn on entering, so they show the cut-away deck).
public partial class GameHUD
{
    static readonly string[] ShortRoomNames = { "Eingang", "Baracken", "Kanonen", "Wohnraum", "Cockpit" };

    RectTransform roomBanner;
    CanvasGroup roomGroup;
    Text roomTitle, roomSub;
    float roomShownAt = -10f;
    readonly List<Text> miniRoomLabels = new List<Text>();
    readonly List<Text> mapRoomLabels = new List<Text>();

    void BuildShipUi()
    {
        Vector2 top = new Vector2(0.5f, 1f);
        roomBanner = NewRect("RoomBanner", root, top, top, new Vector2(0f, -70f), new Vector2(640, 76));
        roomGroup = roomBanner.gameObject.AddComponent<CanvasGroup>();
        roomGroup.alpha = 0f;
        roomGroup.blocksRaycasts = false;
        var sub = NewText("Sub", roomBanner, "AN BORD DEINES SCHIFFS", 14, Gold, TextAnchor.MiddleCenter, top, top, Vector2.zero, new Vector2(640, 22));
        sub.fontStyle = FontStyle.Bold;
        roomSub = sub;
        roomTitle = NewText("Title", roomBanner, "", 36, Color.white, TextAnchor.MiddleCenter, top, top, new Vector2(0f, -24f), new Vector2(640, 48));
        roomTitle.fontStyle = FontStyle.Bold;

        for (int i = 0; i < ShipInterior.Rooms.Length; i++)
        {
            var m = NewText("Room", miniMarkers, ShortRoomNames[i], 11, Color.white, TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(90, 16));
            m.fontStyle = FontStyle.Bold;
            m.enabled = false;
            miniRoomLabels.Add(m);
            var b = NewText("Room", markerRoot, ShortRoomNames[i], 12, Color.white, TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(200, 20));
            b.fontStyle = FontStyle.Bold;
            b.enabled = false;
            mapRoomLabels.Add(b);
        }

        ShipInterior.RoomEntered += OnRoomEntered;
        ShipInterior.InsideChanged += OnInsideChanged;
        Dungeon.RoomEntered += OnCaveRoomEntered;
        Dungeon.InsideChanged += OnInsideChanged;
    }

    void OnRoomEntered(string name)
    {
        roomSub.text = "AN BORD DEINES SCHIFFS";
        roomSub.color = Gold;
        roomTitle.text = name;
        roomShownAt = Time.time;
    }

    void OnCaveRoomEntered(string name)
    {
        roomSub.text = "PIRATENHÖHLE";
        roomSub.color = new Color(1f, 0.45f, 0.35f);
        roomTitle.text = name;
        roomShownAt = Time.time;
    }

    void OnInsideChanged(bool inside)
    {
        nextMiniRender = 0f;          // redraw the map texture right away (roof on / off)
        if (!inside) roomShownAt = -10f;
    }

    void UpdateShipUi(float dt)
    {
        float age = Time.time - roomShownAt;
        roomGroup.alpha = ScreenOpen ? 0f : Mathf.Clamp01(age / 0.25f) * Mathf.Clamp01((2.8f - age) / 0.7f);
        roomTitle.rectTransform.anchoredPosition = new Vector2(0f, -24f - 10f * (1f - Mathf.SmoothStep(0f, 1f, age / 0.35f)));

        var ship = ShipInterior.Instance;
        bool inside = ship != null && ShipInterior.PlayerInside;
        bool cave = Dungeon.PlayerInside;
        miniShip.gameObject.SetActive(!inside && !cave);
        miniFire.gameObject.SetActive(!cave);
        shipMarker.gameObject.SetActive(!inside && !cave);
        for (int i = 0; i < miniRoomLabels.Count; i++)
        {
            var mini = miniRoomLabels[i];
            var big = mapRoomLabels[i];
            bool here = inside && ship.CurrentRoom == i;
            big.enabled = inside;
            mini.enabled = here;       // the minimap is too small for all five names
            if (!inside) continue;
            Vector3 w = ship.World(ShipInterior.Rooms[i].Center);
            Color c = here ? Gold : new Color(1f, 1f, 1f, 0.85f);
            mini.color = big.color = c;
            mini.rectTransform.anchoredPosition = MiniPos(w);
            big.rectTransform.anchoredPosition = WorldToMap(w);
        }
    }

    void OnDestroyShipUi()
    {
        ShipInterior.RoomEntered -= OnRoomEntered;
        ShipInterior.InsideChanged -= OnInsideChanged;
        Dungeon.RoomEntered -= OnCaveRoomEntered;
        Dungeon.InsideChanged -= OnInsideChanged;
    }
}
