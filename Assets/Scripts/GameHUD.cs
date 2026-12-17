using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

// The whole in-game interface, built in code: hotbar, health and stamina bars, pickup prompt,
// pickup toasts, floating numbers, screen vignettes, death fade, the controls help, the pistol crosshair
// and (in GameHUD.Inventory.cs) the inventory screen.
public partial class GameHUD : MonoBehaviour
{
    const float SlotSize = 72f, SlotGap = 8f, Pad = 10f, Bottom = 22f;
    static float HotbarWidth => Inventory.HotbarCount * SlotSize + (Inventory.HotbarCount - 1) * SlotGap + 2 * Pad;
    static float HotbarHeight => SlotSize + 2 * Pad;

    static readonly Color Panel = new Color(0.05f, 0.06f, 0.09f, 0.6f);
    static readonly Color SlotColor = new Color(0.16f, 0.18f, 0.23f, 0.85f);
    static readonly Color SlotSelected = new Color(0.27f, 0.29f, 0.35f, 0.95f);
    static readonly Color Gold = new Color(1f, 0.82f, 0.38f);
    static readonly Color HealthColor = new Color(0.92f, 0.26f, 0.27f);
    static readonly Color StaminaColor = new Color(1f, 0.78f, 0.22f);
    static readonly Color BoostColor = new Color(0.35f, 0.93f, 1f);
    static readonly Color TiredColor = new Color(0.95f, 0.42f, 0.18f);

    PlayerStats stats;
    Inventory inventory;
    PlayerInteraction interaction;
    PlayerWeapon weapon;
    PlayerController controller;
    Transform player;
    Camera cam;
    Canvas canvas;
    RectTransform root;
    Font font;

    class SlotView
    {
        public RectTransform rect, iconRect;
        public Image bg, icon;
        public Text count;
        public float pop;
    }

    class BarView
    {
        public RectTransform group, badgeIcon;
        public CanvasGroup alpha;
        public Image fill, trail, ghost, highlight, iconImage;
        public Text value;
        public float trailValue = 1f, shake, fade = 1f;
        public Vector2 basePos;
    }

    class Toast
    {
        public RectTransform rect;
        public CanvasGroup alpha;
        public Text text;
        public ItemData item;
        public int amount;
        public float age, pop;
    }

    class Floating
    {
        public RectTransform rect;
        public Text text;
        public float age, offset;
        public Vector3? world;
    }

    SlotView[] slots;
    RectTransform selector, selectorGlow;
    float selectorX;
    BarView health, stamina;
    Text itemName, itemDesc;
    CanvasGroup itemLabel;
    float itemLabelTime = -10f;
    ItemId labelItem;
    WeaponState labelGun;

    RectTransform prompt, promptPanel;
    CanvasGroup promptAlpha;
    Text promptText;
    Image promptProgress;
    float promptFade;

    RectTransform crosshair, crosshairRing;
    Image[] crosshairTicks;
    Image crosshairDot;
    Text crosshairAmmo;
    CanvasGroup crosshairAlpha;
    Image noticePanel;

    RectTransform toastRoot;
    readonly List<Toast> toasts = new List<Toast>();
    readonly List<Floating> floating = new List<Floating>();

    Image hurtVignette, boostVignette, fade;
    Text fadeText;
    float damageFlash, lastDamage = -10f, fadeValue;

    CanvasGroup notice;
    Text noticeText;
    float noticeTime = -10f;

    CanvasGroup help;
    float helpUntil;
    float staminaFullSince;

    public static GameHUD Instance { get; private set; }

    public void Init(GameObject playerObject)
    {
        Instance = this;
        player = playerObject.transform;
        stats = playerObject.GetComponent<PlayerStats>();
        inventory = playerObject.GetComponent<Inventory>();
        interaction = playerObject.GetComponent<PlayerInteraction>();
        weapon = playerObject.GetComponent<PlayerWeapon>();
        controller = playerObject.GetComponent<PlayerController>();
        cam = Camera.main;
        font = Resources.GetBuiltinResource<Font>("Arial.ttf");

        canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 10;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        root = (RectTransform)transform;
        gameObject.AddComponent<GraphicRaycaster>();
        if (FindObjectOfType<EventSystem>() == null)
            new GameObject("EventSystem", typeof(EventSystem), typeof(StandaloneInputModule));

        BuildVignettes();
        BuildHotbar();
        health = BuildBar("Leben", new Vector2(-HotbarWidth / 2f, Bottom + HotbarHeight + 12f), UiSprites.Heart, HealthColor);
        stamina = BuildBar("Ausdauer", new Vector2(6f, Bottom + HotbarHeight + 12f), UiSprites.Bolt, StaminaColor);
        BuildItemLabel();
        BuildPrompt();
        BuildCrosshair();
        BuildEnemyUi();
        BuildWaypointMarker();
        BuildNotice();
        BuildHelp();
        toastRoot = NewRect("Toasts", root, new Vector2(0.5f, 0f), new Vector2(0f, 0f), new Vector2(HotbarWidth / 2f + 18f, Bottom), new Vector2(260, 300));
        BuildInventoryScreen();
        BuildMap();
        BuildMinimap();
        BuildShipUi();
        BuildFade();

        inventory.Added += (slot, id, amount) => { if (Inventory.IsHotbar(slot)) slots[slot].pop = 1f; };   // backpack slots have no hotbar view
        inventory.SelectionChanged += _ => ShowItemLabel();
        interaction.Collected += AddToast;
        interaction.Ate += OnAte;
        interaction.Notice += ShowNotice;
        weapon.Notice += ShowNotice;
        interaction.Discovery += ShowDiscovery;
        stats.Damaged += OnDamaged;
        ShipQuest.Announce += ShowDiscovery;
        Quests.Announce += ShowDiscovery;
        stats.StaminaDenied += () => stamina.shake = 1f;
        helpUntil = Time.time + 20f;
        selectorX = SlotX(inventory.Selected);
    }

    /// <summary>Render the HUD through a camera instead of as an overlay (used for screenshots).</summary>
    public void AttachToCamera(Camera camera)
    {
        canvas.renderMode = RenderMode.ScreenSpaceCamera;
        canvas.worldCamera = camera;
        canvas.planeDistance = 0.5f;
    }

    // ------------------------------------------------------------ building

    void BuildHotbar()
    {
        var panel = NewImage("Hotbar", root, UiSprites.Rounded, Panel, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f),
                             new Vector2(0, Bottom), new Vector2(HotbarWidth, HotbarHeight));
        selectorGlow = NewImage("SelectorGlow", panel.rectTransform, UiSprites.Glow, new Color(1f, 0.8f, 0.35f, 0.22f),
                                Center, Center, Vector2.zero, new Vector2(150, 150), Image.Type.Simple).rectTransform;

        slots = new SlotView[Inventory.HotbarCount];
        for (int i = 0; i < slots.Length; i++)
        {
            var v = new SlotView();
            v.bg = NewImage("Slot" + (i + 1), panel.rectTransform, UiSprites.Rounded, SlotColor, Center, Center,
                            new Vector2(SlotX(i), 0), new Vector2(SlotSize, SlotSize));
            v.rect = v.bg.rectTransform;
            NewImage("Rim", v.rect, UiSprites.Outline, new Color(1f, 1f, 1f, 0.06f), Center, Center, Vector2.zero, new Vector2(SlotSize, SlotSize));
            var number = NewText("Number", v.rect, (i + 1).ToString(), 13, new Color(1f, 1f, 1f, 0.45f), TextAnchor.UpperLeft,
                                 new Vector2(0, 1), new Vector2(0, 1), new Vector2(7, -4), new Vector2(20, 18));
            number.fontStyle = FontStyle.Bold;
            v.icon = NewImage("Icon", v.rect, null, Color.white, Center, Center, Vector2.zero, new Vector2(60, 60), Image.Type.Simple);
            v.icon.preserveAspect = true;
            v.iconRect = v.icon.rectTransform;
            v.count = NewText("Count", v.rect, "", 20, Color.white, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(1, 0),
                              new Vector2(-6, 3), new Vector2(50, 26));
            v.count.fontStyle = FontStyle.Bold;
            slots[i] = v;
        }
        selector = NewImage("Selector", panel.rectTransform, UiSprites.Outline, Gold, Center, Center,
                            Vector2.zero, new Vector2(SlotSize + 10, SlotSize + 10)).rectTransform;
    }

    BarView BuildBar(string name, Vector2 pos, Sprite icon, Color color)
    {
        float width = (HotbarWidth - 12f) / 2f;
        var b = new BarView();
        b.group = NewRect(name, root, new Vector2(0.5f, 0f), new Vector2(0f, 0f), pos, new Vector2(width, 34));
        b.basePos = pos;
        b.alpha = b.group.gameObject.AddComponent<CanvasGroup>();

        var badge = NewImage("Badge", b.group, UiSprites.Circle, new Color(0.06f, 0.07f, 0.1f, 0.85f),
                             new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(34, 34), Image.Type.Simple);
        b.iconImage = NewImage("Icon", badge.rectTransform, icon, color, Center, Center, Vector2.zero, new Vector2(21, 21), Image.Type.Simple);
        b.badgeIcon = b.iconImage.rectTransform;

        var track = NewImage("Track", b.group, UiSprites.Rounded, new Color(0f, 0f, 0f, 0.5f),
                             new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(40, 0), new Vector2(width - 40, 20));
        var area = NewRect("Area", track.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(3, 3);
        area.offsetMax = new Vector2(-3, -3);

        b.ghost = FillImage("Ghost", area, new Color(0.55f, 1f, 0.55f, 0.45f));
        b.trail = FillImage("Trail", area, new Color(1f, 0.93f, 0.82f, 0.85f));
        b.fill = FillImage("Fill", area, color);
        b.highlight = NewImage("Shine", b.fill.rectTransform, UiSprites.Rounded, new Color(1f, 1f, 1f, 0.22f), Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        var hr = b.highlight.rectTransform;
        hr.anchorMin = new Vector2(0, 0.5f);
        hr.anchorMax = Vector2.one;
        hr.offsetMin = new Vector2(2, 0);
        hr.offsetMax = new Vector2(-2, -1);

        b.value = NewText("Value", track.rectTransform, "100", 14, Color.white, TextAnchor.MiddleRight,
                          new Vector2(1, 0.5f), new Vector2(1, 0.5f), new Vector2(-8, 0), new Vector2(90, 20));
        b.value.fontStyle = FontStyle.Bold;
        return b;
    }

    Image FillImage(string name, RectTransform parent, Color color)
    {
        var img = NewImage(name, parent, UiSprites.Rounded, color, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        img.pixelsPerUnitMultiplier = 2.2f;
        var r = img.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        return img;
    }

    void BuildItemLabel()
    {
        var group = NewRect("ItemLabel", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, Bottom + HotbarHeight + 56f), new Vector2(700, 60));
        itemLabel = group.gameObject.AddComponent<CanvasGroup>();
        itemLabel.alpha = 0f;
        itemName = NewText("Name", group, "", 24, Color.white, TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 24), new Vector2(700, 32));
        itemName.fontStyle = FontStyle.Bold;
        itemDesc = NewText("Desc", group, "", 16, new Color(1f, 1f, 1f, 0.85f), TextAnchor.LowerCenter, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, 2), new Vector2(700, 22));
    }

    void BuildPrompt()
    {
        prompt = NewRect("Prompt", root, Center, new Vector2(0.5f, 0f), Vector2.zero, new Vector2(300, 40));
        promptAlpha = prompt.gameObject.AddComponent<CanvasGroup>();
        promptAlpha.alpha = 0f;
        promptPanel = NewImage("Panel", prompt, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.78f), Center, Center, Vector2.zero, new Vector2(300, 40)).rectTransform;
        var key = NewImage("Key", promptPanel, UiSprites.Keycap, new Color(1f, 0.97f, 0.9f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(30, 30));
        NewImage("KeyShade", key.rectTransform, UiSprites.Keycap, new Color(0f, 0f, 0f, 0.18f), new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), Vector2.zero, new Vector2(30, 6));
        var keyText = NewText("E", key.rectTransform, "E", 19, new Color(0.12f, 0.12f, 0.16f), TextAnchor.MiddleCenter, Center, Center, new Vector2(0, 1), new Vector2(30, 30), false);
        keyText.fontStyle = FontStyle.Bold;
        promptProgress = NewImage("Progress", promptPanel, UiSprites.Rounded, new Color(1f, 0.82f, 0.38f, 0.9f), new Vector2(0, 0), new Vector2(0, 0), new Vector2(46, 5), new Vector2(0, 4));
        promptText = NewText("Label", promptPanel, "", 18, Color.white, TextAnchor.MiddleLeft, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(46, 0), new Vector2(400, 30));
    }

    void BuildNotice()
    {
        var group = NewRect("Notice", root, new Vector2(0.5f, 0f), new Vector2(0.5f, 0f), new Vector2(0, Bottom + HotbarHeight + 120f), new Vector2(600, 38));
        notice = group.gameObject.AddComponent<CanvasGroup>();
        notice.alpha = 0f;
        noticePanel = NewImage("Panel", group, UiSprites.Rounded, new Color(0.35f, 0.08f, 0.06f, 0.75f), Center, Center, Vector2.zero, new Vector2(600, 38));
        noticeText = NewText("Text", group, "", 18, new Color(1f, 0.92f, 0.88f), TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(600, 38));
    }

    void BuildHelp()
    {
        (string key, string action)[] rows =
        {
            ("W A S D", "Laufen"), ("Shift", "Rennen"), ("Leertaste", "Springen"), ("E", "Aufheben / Kiste durchsuchen"),
            ("1–8 / Mausrad", "Slot wählen"), ("F / Rechtsklick", "Benutzen (essen, verbinden)"),
            ("Maus + Linksklick", "Zielen und schießen"), ("Tab / I", "Inventar"), ("M", "Karte"), ("H", "Hilfe ein/aus"),
        };
        var group = NewRect("Help", root, new Vector2(0, 1), new Vector2(0, 1), new Vector2(24, -24), new Vector2(440, rows.Length * 34 + 52));
        help = group.gameObject.AddComponent<CanvasGroup>();
        NewImage("Panel", group, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.55f), new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, group.sizeDelta);
        var title = NewText("Title", group, "STEUERUNG", 15, Gold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, -12), new Vector2(300, 22));
        title.fontStyle = FontStyle.Bold;
        for (int i = 0; i < rows.Length; i++)
        {
            float y = -42 - i * 34;
            var keyText = NewText("Key", group, rows[i].key, 15, new Color(0.12f, 0.12f, 0.16f), TextAnchor.MiddleCenter,
                                  new Vector2(0, 1), new Vector2(0, 1), Vector2.zero, new Vector2(10, 26), false);
            keyText.fontStyle = FontStyle.Bold;
            float w = keyText.preferredWidth + 18f;
            var cap = NewImage("Cap", group, UiSprites.Keycap, new Color(1f, 0.97f, 0.9f), new Vector2(0, 1), new Vector2(0, 1), new Vector2(16, y), new Vector2(w, 26));
            keyText.rectTransform.SetParent(cap.rectTransform, false);
            keyText.rectTransform.anchorMin = keyText.rectTransform.anchorMax = Center;
            keyText.rectTransform.pivot = Center;
            keyText.rectTransform.anchoredPosition = new Vector2(0, 1);
            keyText.rectTransform.sizeDelta = new Vector2(w, 26);
            NewText("Action", group, rows[i].action, 16, Color.white, TextAnchor.MiddleLeft, new Vector2(0, 1), new Vector2(0, 1),
                    new Vector2(16 + w + 12, y), new Vector2(200, 26));
        }
    }

    void BuildVignettes()
    {
        boostVignette = FullScreen("BoostVignette", UiSprites.Vignette, new Color(BoostColor.r, BoostColor.g, BoostColor.b, 0f));
        hurtVignette = FullScreen("HurtVignette", UiSprites.Vignette, new Color(0.85f, 0.05f, 0.05f, 0f));
    }

    void BuildFade()
    {
        fade = FullScreen("Fade", null, new Color(0.02f, 0.02f, 0.04f, 0f));
        fadeText = NewText("FadeText", fade.rectTransform, "Du bist zusammengebrochen …", 34, new Color(1f, 1f, 1f, 0f), TextAnchor.MiddleCenter,
                           Center, Center, Vector2.zero, new Vector2(1200, 60));
        fadeText.fontStyle = FontStyle.Bold;
    }

    Image FullScreen(string name, Sprite sprite, Color color)
    {
        var img = NewImage(name, root, sprite, color, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero, Image.Type.Simple);
        var r = img.rectTransform;
        r.anchorMin = Vector2.zero;
        r.anchorMax = Vector2.one;
        r.offsetMin = r.offsetMax = Vector2.zero;
        img.raycastTarget = false;
        return img;
    }

    // ------------------------------------------------------------ events

    void ShowItemLabel()
    {
        var slot = inventory.SelectedSlot;
        labelItem = slot.Empty ? ItemId.None : slot.id;
        labelGun = slot.Empty ? null : slot.gun;
        if (slot.Empty)
        {
            itemLabelTime = -10f;
            return;
        }
        var data = slot.Data;
        itemName.text = slot.gun != null && slot.Rarity >= Rarity.Uncommon && slot.Rarity < Rarity.Mythic
            ? $"{slot.Name}  <size=16>{Rarities.Name(slot.Rarity).ToUpperInvariant()}</size>" : slot.Name;
        itemName.supportRichText = true;
        itemName.color = slot.Rarity >= Rarity.Uncommon ? Color.Lerp(Rarities.Color(slot.Rarity), Color.white, 0.15f) : Color.Lerp(data.accent, Color.white, 0.25f);
        itemDesc.text = data.description + (data.UseHint != "" ? "   ·   " + data.UseHint : "");
        itemLabelTime = Time.time;
    }

    void AddToast(ItemData item, int amount)
    {
        foreach (var t in toasts)
        {
            if (t.item == item && t.age < 2.5f)
            {
                t.amount += amount;
                t.text.text = $"+{t.amount}  {item.name}";
                t.age = Mathf.Min(t.age, 0.3f);
                t.pop = 1f;
                return;
            }
        }
        var toast = new Toast { item = item, amount = amount };
        toast.rect = NewRect("Toast", toastRoot, Vector2.zero, Vector2.zero, Vector2.zero, new Vector2(250, 46));
        toast.alpha = toast.rect.gameObject.AddComponent<CanvasGroup>();
        NewImage("Panel", toast.rect, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.75f), Center, Center, Vector2.zero, new Vector2(250, 46));
        NewImage("Accent", toast.rect, UiSprites.Rounded, item.accent, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(5, 0), new Vector2(5, 30));
        var icon = NewImage("Icon", toast.rect, ItemIcons.Get(item.id), Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(14, 0), new Vector2(40, 40), Image.Type.Simple);
        icon.preserveAspect = true;
        toast.text = NewText("Text", toast.rect, $"+{amount}  {item.name}", 19, Color.white, TextAnchor.MiddleLeft,
                             new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(62, 0), new Vector2(190, 30));
        toast.text.fontStyle = FontStyle.Bold;
        toasts.Insert(0, toast);
    }

    void OnAte(ItemData item)
    {
        if (item.heal > 0) AddFloating(item.use == ItemUse.Bandage ? $"Verbunden  +{item.heal:0} Leben" : $"+{item.heal:0} Leben", new Color(0.55f, 1f, 0.5f), 0f);
        if (item.stamina > 0) AddFloating($"+{item.stamina:0} Ausdauer", StaminaColor, item.heal > 0 ? 28f : 0f);
        if (item.boostSeconds > 0) AddFloating("Unermüdlich!", BoostColor, 28f);
        if (inventory.SelectedSlot.Empty) itemLabelTime = -10f;
    }

    void OnDamaged(float amount)
    {
        damageFlash = 1f;
        lastDamage = Time.time;
        AddFloating($"-{amount:0}", new Color(1f, 0.35f, 0.3f), 0f);
    }

    void ShowDiscovery(string message)
    {
        ShowNotice(message);
        noticePanel.color = new Color(0.08f, 0.3f, 0.12f, 0.85f);
        noticeText.color = new Color(0.85f, 1f, 0.85f);
        noticeTime = Time.time + 2.5f;
    }

    void ShowNotice(string message)
    {
        noticePanel.color = new Color(0.35f, 0.08f, 0.06f, 0.75f);
        noticeText.color = new Color(1f, 0.92f, 0.88f);
        noticePanel.rectTransform.sizeDelta = new Vector2(Mathf.Max(600f, noticeText.cachedTextGenerator.GetPreferredWidth(message, noticeText.GetGenerationSettings(Vector2.zero)) / noticeText.pixelsPerUnit + 60f), 38);
        noticeText.text = message;
        noticeTime = Time.time;
    }

    void AddFloating(string message, Color color, float offset, Vector3? world = null, int size = 24)
    {
        var f = new Floating { offset = offset, world = world };
        f.text = NewText("Float", root, message, size, color, TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(400, 34));
        f.text.fontStyle = FontStyle.Bold;
        var outline = f.text.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0f, 0f, 0f, 0.55f);
        f.rect = f.text.rectTransform;
        floating.Add(f);
    }

    // ------------------------------------------------------------ update

    void LateUpdate()
    {
        if (stats == null) return;
        float dt = Time.unscaledDeltaTime;

        if (Input.GetKeyDown(KeyCode.H))
            helpUntil = Time.time < helpUntil ? 0f : float.MaxValue;
        help.alpha = Mathf.MoveTowards(help.alpha, Time.time < helpUntil ? 1f : 0f, dt * 1.5f);

        UpdateHotbar(dt);
        UpdateBars(dt);
        UpdateItemLabel(dt);
        UpdatePrompt(dt);
        UpdateToasts(dt);
        UpdateFloating(dt);
        UpdateScreenEffects(dt);
        UpdateCrosshair(dt);
        UpdateEnemyUi(dt);
        UpdateWaypoint(dt);
        UpdateInventoryScreen(dt);
        UpdateMap(dt);
        UpdateMinimap(dt);
        UpdateShipUi(dt);
        UpdateStarMap(dt);
        UpdateDialog(dt);
        UpdateBossBar(dt);
        notice.alpha = Mathf.Clamp01(2.2f - (Time.time - noticeTime) * 1.2f);
    }

    void UpdateHotbar(float dt)
    {
        int sel = inventory.Selected;
        selectorX = Mathf.Lerp(selectorX, SlotX(sel), 1f - Mathf.Exp(-20f * dt));
        selector.anchoredPosition = new Vector2(selectorX, 0);
        selectorGlow.anchoredPosition = new Vector2(selectorX, 0);

        for (int i = 0; i < slots.Length; i++)
        {
            var v = slots[i];
            var slot = inventory[i];
            v.pop = Mathf.MoveTowards(v.pop, 0f, dt * 3.5f);
            bool selected = i == sel;
            v.bg.color = Color.Lerp(v.bg.color, selected ? SlotSelected : SlotColor, 1f - Mathf.Exp(-15f * dt));

            if (slot.Empty)
            {
                v.icon.enabled = false;
                v.count.text = "";
                continue;
            }
            v.icon.enabled = true;
            v.icon.sprite = ItemIcons.Get(slot.id);
            if (slot.Data.mythic)
            {
                // Mythic: the slot shimmers between sea-glass and gold.
                float k = 0.5f + 0.5f * Mathf.Sin(Time.time * 2.4f);
                Color m = Color.Lerp(slot.Data.accent, Gold, k);
                v.bg.color = Color.Lerp(v.bg.color, new Color(m.r * 0.45f, m.g * 0.45f, m.b * 0.45f, 0.95f), 0.5f);
            }
            else if (slot.Rarity >= Rarity.Uncommon)
            {
                Color rc = Rarities.Color(slot.Rarity);
                v.bg.color = Color.Lerp(v.bg.color, new Color(rc.r * 0.4f, rc.g * 0.4f, rc.b * 0.4f, 0.95f), selected ? 0.3f : 0.45f);
            }
            if (slot.Data.use == ItemUse.Weapon)
            {
                // Guns show how much ammo is left for them.
                int ammo = slot.Data.charges > 0 ? Mathf.FloorToInt(weapon.Charge) : inventory.Count(slot.Data.ammo);
                v.count.text = ammo.ToString();
                v.count.color = ammo == 0 ? new Color(1f, 0.4f, 0.35f) : Color.Lerp(slot.Data.accent, Color.white, 0.45f);
            }
            else
            {
                v.count.text = slot.count > 1 ? slot.count.ToString() : "";
                v.count.color = Color.white;
            }
            float bounce = Mathf.Sin(v.pop * Mathf.PI) * 0.35f;
            float scale = (selected ? 1.1f : 1f) + bounce;
            v.iconRect.localScale = Vector3.one * scale;
            v.iconRect.localRotation = Quaternion.Euler(0, 0, Mathf.Sin(v.pop * Mathf.PI * 2f) * 8f);
        }
    }

    void UpdateBars(float dt)
    {
        // Health
        float hv = stats.Health / stats.maxHealth;
        if (hv > health.trailValue) health.trailValue = hv;
        else if (Time.time - lastDamage > 0.45f) health.trailValue = Mathf.MoveTowards(health.trailValue, hv, dt * 0.6f);
        SetFill(health.fill, hv);
        SetFill(health.trail, health.trailValue);
        float pending = Mathf.Min(1f, (stats.Health + stats.PendingHeal) / stats.maxHealth);
        SetFill(health.ghost, pending > hv + 0.001f ? pending : 0f);
        health.ghost.color = new Color(0.55f, 1f, 0.55f, 0.3f + 0.25f * Mathf.Sin(Time.time * 8f));
        bool low = hv < 0.3f && !stats.IsDead;
        float beat = low ? Mathf.Pow(Mathf.Abs(Mathf.Sin(Time.time * 4.2f)), 8f) : 0f;
        health.fill.color = Color.Lerp(HealthColor, new Color(1f, 0.55f, 0.5f), beat);
        health.badgeIcon.localScale = Vector3.one * (1f + 0.25f * beat + (stats.PendingHeal > 0 ? 0.1f * Mathf.Sin(Time.time * 10f) : 0f));
        health.value.text = Mathf.CeilToInt(stats.Health).ToString();

        // Stamina
        float sv = stats.Stamina / stats.maxStamina;
        stamina.trailValue = sv;
        SetFill(stamina.fill, sv);
        SetFill(stamina.trail, 0f);
        SetFill(stamina.ghost, 0f);
        Color c;
        if (stats.Boosted)
        {
            c = Color.Lerp(BoostColor, Color.white, 0.25f + 0.25f * Mathf.Sin(Time.time * 6f));
            stamina.value.text = $"{Mathf.CeilToInt(stats.BoostTime)} s";
        }
        else if (stats.Exhausted)
        {
            c = Color.Lerp(TiredColor, new Color(0.55f, 0.2f, 0.1f), 0.5f + 0.5f * Mathf.Sin(Time.time * 9f));
            stamina.value.text = "erschöpft";
        }
        else
        {
            c = StaminaColor;
            stamina.value.text = Mathf.CeilToInt(stats.Stamina).ToString();
        }
        stamina.fill.color = c;
        stamina.iconImage.color = stats.Boosted ? BoostColor : stats.Exhausted ? TiredColor : StaminaColor;
        stamina.highlight.color = new Color(1f, 1f, 1f, stats.Boosted ? 0.35f : 0.22f);

        bool full = sv >= 0.999f && !stats.Boosted;
        if (!full) staminaFullSince = Time.time;
        stamina.fade = Mathf.MoveTowards(stamina.fade, Time.time - staminaFullSince > 2.5f ? 0.55f : 1f, dt * 2f);
        stamina.alpha.alpha = stamina.fade;

        stamina.shake = Mathf.MoveTowards(stamina.shake, 0f, dt * 2.5f);
        stamina.group.anchoredPosition = stamina.basePos + new Vector2(Mathf.Sin(Time.time * 70f) * 7f * stamina.shake, 0);
    }

    static void SetFill(Image img, float value)
    {
        img.enabled = value > 0.004f;
        var r = img.rectTransform;
        r.anchorMax = new Vector2(Mathf.Clamp01(value), 1f);
    }

    void UpdateItemLabel(float dt)
    {
        var slot = inventory.SelectedSlot;
        ItemId id = slot.Empty ? ItemId.None : slot.id;
        if (id != labelItem || (!slot.Empty && slot.gun != labelGun)) ShowItemLabel();
        float age = Time.time - itemLabelTime;
        itemLabel.alpha = Mathf.Clamp01(Mathf.Min(age * 6f, 3.2f - age));
    }

    void UpdatePrompt(float dt)
    {
        bool searching = interaction.SearchProgress >= 0f && interaction.SearchCrate != null;
        Interactable target = searching ? interaction.SearchCrate
            : interaction.Busy || stats.IsDead || ScreenOpen ? null : interaction.Target;
        promptFade = Mathf.MoveTowards(promptFade, target != null ? 1f : 0f, dt * 7f);
        promptAlpha.alpha = promptFade;
        if (target == null) return;

        bool blocked = false;
        string label = searching
            ? (interaction.SearchProgress >= 1f ? "Durchsucht" : "Durchsuche …")
            : target.PromptLabel(inventory, out blocked);
        if (promptText.text != label)
        {
            promptText.text = label;
            promptText.color = blocked ? new Color(1f, 0.6f, 0.55f) : Color.white;
            float w = 46f + promptText.preferredWidth + 16f;
            promptPanel.sizeDelta = new Vector2(Mathf.Max(w, searching ? 200f : 0f), 40);
            promptText.rectTransform.sizeDelta = new Vector2(promptText.preferredWidth + 4f, 30);
        }
        float progress = searching ? Mathf.Clamp01(interaction.SearchProgress) : 0f;
        promptProgress.enabled = searching;
        promptProgress.rectTransform.sizeDelta = new Vector2((promptPanel.sizeDelta.x - 58f) * progress, 4);
        Vector2 p = WorldToCanvas(target.PromptAnchor);
        prompt.anchoredPosition = p + new Vector2(0, 6f + Mathf.Sin(Time.time * 3f) * 3f + (1f - promptFade) * -10f);
    }

    void BuildCrosshair()
    {
        crosshair = NewRect("Crosshair", root, Center, Center, Vector2.zero, new Vector2(64, 64));
        crosshairAlpha = crosshair.gameObject.AddComponent<CanvasGroup>();
        crosshairAlpha.alpha = 0f;
        crosshairAlpha.blocksRaycasts = false;
        Color g = new Color(0.55f, 1f, 0.6f, 0.95f);
        crosshairRing = NewImage("Ring", crosshair, UiSprites.Outline, new Color(0.55f, 1f, 0.6f, 0.35f), Center, Center, Vector2.zero, new Vector2(34, 34)).rectTransform;
        crosshairDot = NewImage("Dot", crosshair, UiSprites.Circle, g, Center, Center, Vector2.zero, new Vector2(5, 5), Image.Type.Simple);
        // Ammo count beside the crosshair (not a child: the crosshair spins with recoil).
        crosshairAmmo = NewText("CrosshairAmmo", root, "", 17, Color.white, TextAnchor.MiddleLeft, Center, new Vector2(0f, 0.5f),
                                Vector2.zero, new Vector2(120, 24));
        crosshairAmmo.fontStyle = FontStyle.Bold;
        crosshairTicks = new Image[4];
        for (int i = 0; i < 4; i++)
        {
            var tick = NewImage("Tick", crosshair, UiSprites.Rounded, g, Center, Center, Vector2.zero, new Vector2(3, 11), Image.Type.Simple);
            tick.rectTransform.localRotation = Quaternion.Euler(0, 0, i * 90f);
            var shadow = tick.gameObject.AddComponent<Shadow>();
            shadow.effectColor = new Color(0f, 0f, 0f, 0.6f);
            crosshairTicks[i] = tick;
        }
    }

    void UpdateCrosshair(float dt)
    {
        bool show = weapon != null && weapon.Aiming && !ScreenOpen && !stats.IsDead;
        crosshairAlpha.alpha = Mathf.MoveTowards(crosshairAlpha.alpha, show ? 1f : 0f, dt * 8f);
        Cursor.visible = !show;
        crosshairAmmo.enabled = crosshairAlpha.alpha > 0f;
        if (crosshairAlpha.alpha <= 0f) return;

        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        Vector2 screen = weapon.ForcedAimPoint.HasValue ? (Vector2)cam.WorldToScreenPoint(weapon.AimPoint) : (Vector2)Input.mousePosition;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, uiCam, out Vector2 local);
        crosshair.anchoredPosition = local;
        float spread = 12f + 10f * weapon.Recoil;
        for (int i = 0; i < 4; i++)
        {
            float a = i * Mathf.PI * 0.5f;
            crosshairTicks[i].rectTransform.anchoredPosition = new Vector2(-Mathf.Sin(a), Mathf.Cos(a)) * spread;
        }
        crosshairRing.localScale = Vector3.one * (1f + 0.35f * weapon.Recoil);

        // Tint to the gun's laser colour; ammo next to it, red and shaking when empty.
        if (weapon.Gun != null)
        {
            Color bolt = Color.Lerp(weapon.Gun.boltColor, Color.white, 0.25f);
            crosshairDot.color = new Color(bolt.r, bolt.g, bolt.b, 0.95f);
            foreach (var t in crosshairTicks) t.color = crosshairDot.color;
            crosshairRing.GetComponent<Image>().color = new Color(bolt.r, bolt.g, bolt.b, 0.35f);
            int ammo = weapon.Ammo;
            float empty = Mathf.Clamp01(1f - (Time.time - weapon.EmptyClickTime) / 0.5f);
            crosshairAmmo.text = ammo > 0 ? ammo.ToString() : "LEER";
            Color ac = ammo == 0 ? new Color(1f, 0.38f, 0.32f) : ammo <= 5 ? new Color(1f, 0.75f, 0.3f) : Color.white;
            crosshairAmmo.color = new Color(ac.r, ac.g, ac.b, crosshairAlpha.alpha * 0.95f);
            crosshairAmmo.rectTransform.anchoredPosition = local + new Vector2(26f + Mathf.Sin(Time.time * 70f) * 4f * empty, -20f);
        }
        crosshair.localRotation = Quaternion.Euler(0, 0, weapon.Recoil * 25f);
    }
    void UpdateToasts(float dt)
    {
        for (int i = toasts.Count - 1; i >= 0; i--)
        {
            var t = toasts[i];
            t.age += dt;
            t.pop = Mathf.MoveTowards(t.pop, 0f, dt * 4f);
            if (t.age > 3.2f)
            {
                Destroy(t.rect.gameObject);
                toasts.RemoveAt(i);
            }
        }
        for (int i = 0; i < toasts.Count; i++)
        {
            var t = toasts[i];
            float slide = 1f - Mathf.Clamp01(t.age / 0.22f);
            Vector2 target = new Vector2(40f * slide * slide, i * 54f);
            t.rect.anchoredPosition = Vector2.Lerp(t.rect.anchoredPosition, target, t.age < 0.05f ? 1f : 1f - Mathf.Exp(-18f * dt));
            t.rect.localScale = Vector3.one * (1f + 0.12f * Mathf.Sin(t.pop * Mathf.PI));
            t.alpha.alpha = Mathf.Clamp01(Mathf.Min(t.age / 0.15f, (3.2f - t.age) / 0.5f));
        }
    }

    void UpdateFloating(float dt)
    {
        Vector2 head = WorldToCanvas(player.position + Vector3.up * 2.1f);
        for (int i = floating.Count - 1; i >= 0; i--)
        {
            var f = floating[i];
            f.age += dt;
            if (f.age > 1.6f)
            {
                Destroy(f.rect.gameObject);
                floating.RemoveAt(i);
                continue;
            }
            float rise = 1f - Mathf.Pow(1f - Mathf.Clamp01(f.age / 1.6f), 3f);
            Vector2 anchor = f.world.HasValue ? WorldToCanvas(f.world.Value) : head;
            f.rect.anchoredPosition = anchor + new Vector2(0, f.offset + rise * 70f);
            float a = Mathf.Clamp01(Mathf.Min(f.age / 0.12f, (1.6f - f.age) / 0.5f));
            f.text.color = new Color(f.text.color.r, f.text.color.g, f.text.color.b, a);
            f.rect.localScale = Vector3.one * (1f + 0.3f * Mathf.Max(0f, 1f - f.age / 0.15f));
        }
    }

    void UpdateScreenEffects(float dt)
    {
        damageFlash = Mathf.MoveTowards(damageFlash, 0f, dt * 2.2f);
        float hv = stats.Health / stats.maxHealth;
        float low = hv < 0.3f && !stats.IsDead ? (0.3f - hv) / 0.3f * (0.35f + 0.15f * Mathf.Sin(Time.time * 4.2f)) : 0f;
        hurtVignette.color = new Color(0.85f, 0.05f, 0.05f, Mathf.Max(damageFlash * 0.6f, low));
        float boost = stats.Boosted ? 0.16f + 0.06f * Mathf.Sin(Time.time * 3f) : 0f;
        boostVignette.color = new Color(BoostColor.r, BoostColor.g, BoostColor.b,
            Mathf.MoveTowards(boostVignette.color.a, boost, dt * 0.8f));

        float target = stats.IsDead ? Mathf.Clamp01((Time.time - stats.DeathTime - 0.5f) / 1.0f) : 0f;
        fadeValue = Mathf.MoveTowards(fadeValue, target, dt * (stats.IsDead ? 2f : 1.2f));
        float door = Mathf.Max(ShipInterior.Fade, Dungeon.Fade);   // walking through the ship's door or into the cave
        fade.color = new Color(0.02f, 0.02f, 0.04f, Mathf.Max(fadeValue * 0.92f, door));
        fadeText.color = new Color(1f, 1f, 1f, stats.IsDead ? fadeValue : fadeValue * 0.5f);
        fade.enabled = fadeValue > 0.001f || door > 0.001f;
    }

    // ------------------------------------------------------------ helpers

    static readonly Vector2 Center = new Vector2(0.5f, 0.5f);

    static float SlotX(int i) => -HotbarWidth / 2f + Pad + SlotSize / 2f + i * (SlotSize + SlotGap);

    Vector2 WorldToCanvas(Vector3 world)
    {
        Vector3 screen = cam.WorldToScreenPoint(world);
        if (screen.z < 0) return new Vector2(0, -10000);
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, uiCam, out Vector2 local);
        return local;
    }

    static RectTransform NewRect(string name, Transform parent, Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 size)
    {
        var go = new GameObject(name, typeof(RectTransform));
        var r = (RectTransform)go.transform;
        r.SetParent(parent, false);
        r.anchorMin = r.anchorMax = anchor;
        r.pivot = pivot;
        r.anchoredPosition = pos;
        r.sizeDelta = size;
        return r;
    }

    static Image NewImage(string name, Transform parent, Sprite sprite, Color color, Vector2 anchor, Vector2 pivot,
                          Vector2 pos, Vector2 size, Image.Type type = Image.Type.Sliced)
    {
        var r = NewRect(name, parent, anchor, pivot, pos, size);
        var img = r.gameObject.AddComponent<Image>();
        img.sprite = sprite;
        img.color = color;
        img.type = sprite != null && sprite.border != Vector4.zero ? type : Image.Type.Simple;
        img.raycastTarget = false;
        return img;
    }

    Text NewText(string name, Transform parent, string content, int size, Color color, TextAnchor align,
                 Vector2 anchor, Vector2 pivot, Vector2 pos, Vector2 rectSize, bool shadow = true)
    {
        var r = NewRect(name, parent, anchor, pivot, pos, rectSize);
        var t = r.gameObject.AddComponent<Text>();
        t.font = font;
        t.text = content;
        t.fontSize = size;
        t.color = color;
        t.alignment = align;
        t.horizontalOverflow = HorizontalWrapMode.Overflow;
        t.verticalOverflow = VerticalWrapMode.Overflow;
        t.raycastTarget = false;
        if (shadow)
        {
            var s = r.gameObject.AddComponent<Shadow>();
            s.effectColor = new Color(0f, 0f, 0f, 0.6f);
            s.effectDistance = new Vector2(1.5f, -1.5f);
        }
        return t;
    }
}
