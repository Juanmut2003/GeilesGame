using UnityEngine;
using UnityEngine.UI;

// The inventory screen (Tab / I): the cowboy on a turntable on the left, 24 backpack slots and the
// hotbar on the right. Drag to move, Shift+click to send between hotbar and backpack, right click to use,
// number keys over a slot put it into that hotbar slot. Beside the cowboy are his five clothing slots
// (Kopf, Oberkörper, Hände, Beine, Füße): drag a piece there or right click it to put it on.
public partial class GameHUD
{
    public static bool InventoryOpen { get; private set; }
    /// <summary>The inventory is open on the ship's storage chest (its grid replaces the character preview).</summary>
    public static bool StashOpen => InventoryOpen && stashMode;
    static bool stashMode;
    const float StashSlot = 76f, StashStep = 84f;
    const float EquipSlot = 66f, EquipStep = 78f;

    const float InvSlot = 84f, InvGap = 10f;
    const float InvPanelW = 1300f, InvPanelH = 660f;
    const float GridLeft = -176f, GridTop = 228f, HotbarTop = -110f;

    class InvSlotView
    {
        public RectTransform rect, iconRect;
        public Image bg, icon, rim;
        public Text count, label;
        public float pop, hover;
    }

    CanvasGroup invGroup;
    RectTransform invPanel;
    CharacterPreview preview;
    InvSlotView[] invSlots;
    Image dragIcon;
    int dragFrom = -1, hoverSlot = -1;
    RectTransform tooltip;
    Image tooltipAccent;
    Text tooltipName, tooltipDesc, tooltipHint;
    Image invHealthFill, invStaminaFill;
    Text invHealthText, invStaminaText, invCountText, invHints, stashCountText;
    RectTransform previewBox, stashBox;
    Text armorText, armorSub;
    float invFade;
    int tooltipFor = -1;

    void BuildInventoryScreen()
    {
        preview = CharacterPreview.Create(inventory);

        var screen = NewRect("InventoryScreen", root, Center, Center, Vector2.zero, Vector2.zero);
        screen.anchorMin = Vector2.zero;
        screen.anchorMax = Vector2.one;
        screen.offsetMin = screen.offsetMax = Vector2.zero;
        invGroup = screen.gameObject.AddComponent<CanvasGroup>();
        invGroup.alpha = 0f;
        invGroup.blocksRaycasts = false;
        invGroup.interactable = false;

        var dim = NewImage("Dim", screen, null, new Color(0.01f, 0.015f, 0.03f, 0.62f), Center, Center, Vector2.zero, Vector2.zero);
        dim.rectTransform.anchorMin = Vector2.zero;
        dim.rectTransform.anchorMax = Vector2.one;
        dim.rectTransform.sizeDelta = Vector2.zero;
        dim.raycastTarget = true;

        var panelImage = NewImage("Panel", screen, UiSprites.Rounded, new Color(0.05f, 0.06f, 0.09f, 0.94f), Center, Center,
                                  new Vector2(0, 40), new Vector2(InvPanelW, InvPanelH));
        panelImage.raycastTarget = true;
        invPanel = panelImage.rectTransform;
        NewImage("Rim", invPanel, UiSprites.Outline, new Color(1f, 0.82f, 0.38f, 0.18f), Center, Center, Vector2.zero, new Vector2(InvPanelW, InvPanelH));

        BuildPreviewBox();
        BuildStashBox();
        BuildWeaponBox();

        var title = NewText("Title", invPanel, "INVENTAR", 30, Gold, TextAnchor.UpperLeft, Center, new Vector2(0, 1),
                            new Vector2(GridLeft, InvPanelH / 2f - 26f), new Vector2(400, 40));
        title.fontStyle = FontStyle.Bold;
        invCountText = NewText("Count", invPanel, "", 16, new Color(1f, 1f, 1f, 0.55f), TextAnchor.UpperRight, Center, new Vector2(1, 1),
                               new Vector2(GridLeft + 8 * InvSlot + 7 * InvGap, InvPanelH / 2f - 36f), new Vector2(400, 24));
        var close = NewText("Close", invPanel, "Tab / Esc  schließen", 15, new Color(1f, 1f, 1f, 0.45f), TextAnchor.UpperRight,
                            new Vector2(1, 1), new Vector2(1, 1), new Vector2(-22, -16), new Vector2(300, 22));
        close.fontStyle = FontStyle.Italic;
        Label("RUCKSACK", GridTop + 26f);
        Label("HOTBAR", HotbarTop + 26f);

        invSlots = new InvSlotView[Inventory.Total];
        for (int i = 0; i < Inventory.Total; i++)
            invSlots[i] = BuildInvSlot(i);

        invHints = NewText("Hints", invPanel, NormalHints,
                14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.LowerLeft, Center, new Vector2(0, 0),
                new Vector2(GridLeft, -InvPanelH / 2f + 22f), new Vector2(760, 22));

        BuildTooltip(screen);

        dragIcon = NewImage("DragIcon", screen, null, Color.white, Center, Center, Vector2.zero, new Vector2(70, 70), Image.Type.Simple);
        dragIcon.preserveAspect = true;
        dragIcon.enabled = false;
    }

    void Label(string text, float y)
    {
        var t = NewText(text, invPanel, text, 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.LowerLeft, Center, new Vector2(0, 0),
                        new Vector2(GridLeft + 2f, y - 22f), new Vector2(300, 20));
        t.fontStyle = FontStyle.Bold;
    }

    const string NormalHints = "Ziehen: verschieben   ·   Shift+Klick: Hotbar ↔ Rucksack   ·   Rechtsklick: benutzen   ·   Klick auf eine Waffe: Werte & Mods";
    const string StashHints = "Ziehen: verschieben   ·   Shift+Klick: Kiste ↔ Rucksack   ·   1–8 über einem Slot: in die Hotbar   ·   E / Esc: Kiste schließen";
    const float BoxW = 430f, BoxH = 600f;
    static float BoxX => -InvPanelW / 2f + 30f + BoxW / 2f;

    void BuildStashBox()
    {
        stashBox = NewImage("StashBox", invPanel, UiSprites.Rounded, new Color(0.1f, 0.09f, 0.08f, 1f), Center, Center,
                            new Vector2(BoxX, 0), new Vector2(BoxW, BoxH)).rectTransform;
        NewImage("Glow", stashBox, UiSprites.Glow, new Color(1f, 0.75f, 0.35f, 0.1f), Center, Center, new Vector2(0, 40), new Vector2(560, 560), Image.Type.Simple);
        NewImage("Rim", stashBox, UiSprites.Outline, new Color(1f, 0.78f, 0.4f, 0.3f), Center, Center, Vector2.zero, new Vector2(BoxW, BoxH));
        var title = NewText("Title", stashBox, "LAGERKISTE", 22, Gold, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(51, -16), new Vector2(300, 30));
        title.fontStyle = FontStyle.Bold;
        NewText("Sub", stashBox, "Baracke · sicher an Bord verstaut", 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperLeft,
                new Vector2(0, 1), new Vector2(0, 1), new Vector2(51, -44), new Vector2(300, 22));
        // A little sheriff star in the corner, like the one on the chest.
        var star = NewImage("Star", stashBox, UiSprites.Diamond, Gold, new Vector2(0, 1), Center, new Vector2(30, -30), new Vector2(22, 22), Image.Type.Simple);
        star.rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
        stashCountText = NewText("Count", stashBox, "", 15, new Color(1f, 1f, 1f, 0.55f), TextAnchor.UpperRight, new Vector2(1, 1), new Vector2(1, 1),
                                 new Vector2(-51, -22), new Vector2(200, 22));
        stashBox.gameObject.SetActive(false);
    }

    void BuildPreviewBox()
    {
        const float w = BoxW, h = BoxH;
        float cx = BoxX;
        var box = NewImage("PreviewBox", invPanel, UiSprites.Rounded, new Color(0.09f, 0.1f, 0.15f, 1f), Center, Center,
                           new Vector2(cx, 0), new Vector2(w, h)).rectTransform;
        previewBox = box;
        NewImage("Glow", box, UiSprites.Glow, new Color(0.3f, 0.85f, 1f, 0.16f), Center, Center, new Vector2(0, -40), new Vector2(560, 560), Image.Type.Simple);
        NewImage("Floor", box, UiSprites.Glow, new Color(1f, 0.8f, 0.4f, 0.08f), Center, Center, new Vector2(0, -230), new Vector2(420, 120), Image.Type.Simple);

        var raw = new GameObject("Figure", typeof(RectTransform)).AddComponent<RawImage>();
        var rr = raw.rectTransform;
        rr.SetParent(box, false);
        rr.anchorMin = rr.anchorMax = Center;
        rr.sizeDelta = new Vector2(390, 390f * 720f / 520f);
        rr.anchoredPosition = new Vector2(34, -20);
        raw.texture = preview.Texture;
        raw.raycastTarget = true;
        raw.gameObject.AddComponent<PreviewDragHandle>().preview = preview;

        var name = NewText("Name", box, "SPACE-COWBOY", 22, Gold, TextAnchor.UpperCenter, new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -16), new Vector2(400, 30));
        name.fontStyle = FontStyle.Bold;
        NewText("Role", box, "Schmuggler  ·  ziehen zum Drehen", 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.UpperCenter,
                new Vector2(0.5f, 1), new Vector2(0.5f, 1), new Vector2(0, -44), new Vector2(400, 22));

        // Armour total under the clothing column
        float ax = -w / 2f + 58f;
        float ay = EquipY(4) - EquipSlot / 2f - 22f;
        NewImage("ArmorIcon", box, UiSprites.Diamond, new Color(0.55f, 0.75f, 1f, 0.9f), Center, Center, new Vector2(ax - 30f, ay), new Vector2(12, 12), Image.Type.Simple)
            .rectTransform.localRotation = Quaternion.Euler(0, 0, 45f);
        armorText = NewText("Armor", box, "", 17, Color.white, TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(ax - 20f, ay), new Vector2(130, 24));
        armorText.fontStyle = FontStyle.Bold;
        armorSub = NewText("ArmorSub", box, "", 12, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(ax - 36f, ay - 19f), new Vector2(140, 18));

        invHealthFill = MiniBar(box, -h / 2f + 52f, HealthColor, UiSprites.Heart, out invHealthText);
        invStaminaFill = MiniBar(box, -h / 2f + 22f, StaminaColor, UiSprites.Bolt, out invStaminaText);
    }

    Image MiniBar(RectTransform box, float y, Color color, Sprite icon, out Text value)
    {
        var group = NewRect("Bar", box, Center, Center, new Vector2(0, y), new Vector2(370, 22));
        NewImage("Icon", group, icon, color, new Vector2(0, 0.5f), new Vector2(0, 0.5f), Vector2.zero, new Vector2(18, 18), Image.Type.Simple);
        var track = NewImage("Track", group, UiSprites.Rounded, new Color(0f, 0f, 0f, 0.5f), new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(28, 0), new Vector2(290, 14));
        var area = NewRect("Area", track.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
        area.anchorMin = Vector2.zero;
        area.anchorMax = Vector2.one;
        area.offsetMin = new Vector2(2, 2);
        area.offsetMax = new Vector2(-2, -2);
        var fill = FillImage("Fill", area, color);
        value = NewText("Value", group, "", 14, Color.white, TextAnchor.MiddleRight, new Vector2(1, 0.5f), new Vector2(1, 0.5f), Vector2.zero, new Vector2(60, 20));
        value.fontStyle = FontStyle.Bold;
        return fill;
    }

    static float EquipY(int k) => BoxH / 2f - 100f - k * EquipStep;

    static Vector2 InvSlotPos(int i)
    {
        if (Inventory.IsEquip(i))
            return new Vector2(BoxX - BoxW / 2f + 58f, EquipY(i - Inventory.EquipStart));
        if (Inventory.IsStash(i))
        {
            int k = i - Inventory.Size;
            float left = BoxX - (4 * StashSlot + 3 * (StashStep - StashSlot)) / 2f;
            return new Vector2(left + StashSlot / 2f + (k % 4) * StashStep, BoxH / 2f - 76f - StashSlot / 2f - (k / 4) * StashStep);
        }
        if (Inventory.IsHotbar(i))
            return new Vector2(GridLeft + InvSlot / 2f + i * (InvSlot + InvGap), HotbarTop - InvSlot / 2f);
        int j = i - Inventory.HotbarCount;
        return new Vector2(GridLeft + InvSlot / 2f + (j % 8) * (InvSlot + InvGap), GridTop - InvSlot / 2f - (j / 8) * (InvSlot + InvGap));
    }

    InvSlotView BuildInvSlot(int i)
    {
        var v = new InvSlotView();
        v.bg = NewImage("Slot" + i, invPanel, UiSprites.Rounded, SlotColor, Center, Center, InvSlotPos(i), new Vector2(InvSlot, InvSlot));
        v.bg.raycastTarget = true;
        v.rect = v.bg.rectTransform;
        v.rim = NewImage("Rim", v.rect, UiSprites.Outline, new Color(1f, 1f, 1f, 0.06f), Center, Center, Vector2.zero, new Vector2(InvSlot, InvSlot));
        if (Inventory.IsHotbar(i))
        {
            var number = NewText("Number", v.rect, (i + 1).ToString(), 13, new Color(1f, 1f, 1f, 0.45f), TextAnchor.UpperLeft,
                                 new Vector2(0, 1), new Vector2(0, 1), new Vector2(7, -4), new Vector2(20, 18));
            number.fontStyle = FontStyle.Bold;
        }
        v.icon = NewImage("Icon", v.rect, null, Color.white, Center, Center, Vector2.zero, new Vector2(70, 70), Image.Type.Simple);
        v.icon.preserveAspect = true;
        v.iconRect = v.icon.rectTransform;
        v.count = NewText("Count", v.rect, "", 20, Color.white, TextAnchor.LowerRight, new Vector2(1, 0), new Vector2(1, 0),
                          new Vector2(-6, 3), new Vector2(50, 26));
        v.count.fontStyle = FontStyle.Bold;
        var handle = v.bg.gameObject.AddComponent<InventorySlotHandle>();
        handle.hud = this;
        handle.index = i;
        if (Inventory.IsStash(i))
        {
            v.rect.localScale = Vector3.one * (StashSlot / InvSlot);
            v.rect.gameObject.SetActive(false);
        }
        if (Inventory.IsEquip(i))
        {
            v.rect.localScale = Vector3.one * (EquipSlot / InvSlot);
            v.label = NewText("Label", v.rect, Items.SlotName(Inventory.SlotOf(i)).ToUpperInvariant(), 15, new Color(1f, 1f, 1f, 0.3f),
                              TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(InvSlot, 30));
            v.label.fontStyle = FontStyle.Bold;
        }
        return v;
    }

    void BuildTooltip(RectTransform screen)
    {
        tooltip = NewImage("Tooltip", screen, UiSprites.Rounded, new Color(0.03f, 0.035f, 0.05f, 0.96f), Center, new Vector2(0, 0),
                           Vector2.zero, new Vector2(340, 104)).rectTransform;
        tooltipAccent = NewImage("Accent", tooltip, UiSprites.Rounded, Color.white, new Vector2(0, 0.5f), new Vector2(0, 0.5f), new Vector2(6, 0), new Vector2(5, 84));
        tooltipName = NewText("Name", tooltip, "", 21, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -12), new Vector2(310, 28));
        tooltipName.fontStyle = FontStyle.Bold;
        tooltipDesc = NewText("Desc", tooltip, "", 15, new Color(1f, 1f, 1f, 0.85f), TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -44), new Vector2(310, 22));
        tooltipHint = NewText("Hint", tooltip, "", 14, new Color(1f, 0.82f, 0.38f, 0.9f), TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(20, -72), new Vector2(310, 22));
        tooltip.gameObject.SetActive(false);
    }

    // ------------------------------------------------------------ open / close

    /// <summary>E at the storage chest in the barracks.</summary>
    public void OpenStash()
    {
        if (InventoryOpen) return;
        stashMode = true;
        stashOpenedFrame = Time.frameCount;
        SetInventoryOpen(true);
        if (!InventoryOpen) stashMode = false;
    }

    public void SetInventoryOpen(bool open)
    {
        if (open == InventoryOpen) return;
        if (open && (stats.IsDead || interaction.Busy || interaction.Using || DialogOpen || Traveling)) return;
        if (open)
        {
            SetMapOpen(false);
            SetStarMapOpen(false);
        }
        else stashMode = false;
        InventoryOpen = open;
        controller.UiLocked = open;
        inventory.SelectionLocked = open;
        inventory.StashMode = open && stashMode;
        weaponBox.gameObject.SetActive(false);
        weaponPreview.Show(null);
        shownGun = null;
        hoverMod = dragMod = -1;
        if (open)
        {
            previewBox.gameObject.SetActive(!stashMode);
            stashBox.gameObject.SetActive(stashMode);
            for (int i = Inventory.Size; i < Inventory.StashEnd; i++) invSlots[i].rect.gameObject.SetActive(stashMode);
            for (int i = Inventory.EquipStart; i < Inventory.Total; i++) invSlots[i].rect.gameObject.SetActive(!stashMode);
            invHints.text = stashMode ? StashHints : NormalHints;
        }
        preview.Show(open && stashMode == false);
        invGroup.blocksRaycasts = open;
        invGroup.interactable = open;
        dragFrom = -1;
        dragIcon.enabled = false;
        hoverSlot = -1;
        Sfx.Play(open ? Sfx.Pop : Sfx.Tick, 0.35f);
    }

    void UpdateInventoryScreen(float dt)
    {
        if (Input.GetKeyDown(KeyCode.Tab) || Input.GetKeyDown(KeyCode.I)) SetInventoryOpen(!InventoryOpen);
        else if (InventoryOpen && (Input.GetKeyDown(KeyCode.Escape) || (StashOpen && Input.GetKeyDown(KeyCode.E) && Time.frameCount != stashOpenedFrame))) SetInventoryOpen(false);
        if (InventoryOpen && stats.IsDead) SetInventoryOpen(false);

        invFade = Mathf.MoveTowards(invFade, InventoryOpen ? 1f : 0f, dt * 7f);
        invGroup.alpha = invFade;
        invPanel.localScale = Vector3.one * Mathf.Lerp(0.94f, 1f, Mathf.SmoothStep(0f, 1f, invFade));
        if (invFade <= 0f) return;
        if (InventoryOpen) Cursor.visible = true;

        if (InventoryOpen && hoverSlot >= 0)
            for (int k = 0; k < Inventory.HotbarCount; k++)
                if (Input.GetKeyDown(KeyCode.Alpha1 + k) || Input.GetKeyDown(KeyCode.Keypad1 + k))
                {
                    MoveItem(hoverSlot, k);
                    break;
                }

        int used = 0, stashed = 0;
        bool showStash = stashBox.gameObject.activeSelf;
        WearSlot dragWear = dragFrom >= 0 && !inventory[dragFrom].Empty ? inventory[dragFrom].Data.wearSlot : WearSlot.None;
        for (int i = 0; i < invSlots.Length; i++)
        {
            var v = invSlots[i];
            var slot = inventory[i];
            bool inStash = Inventory.IsStash(i), equip = Inventory.IsEquip(i);
            if (inStash && !showStash) continue;
            if (equip && (showStash || WeaponMode)) continue;
            if (!slot.Empty)
            {
                if (inStash) stashed++;
                else if (!equip) used++;
            }
            v.pop = Mathf.MoveTowards(v.pop, 0f, dt * 3.5f);
            v.hover = Mathf.MoveTowards(v.hover, i == hoverSlot ? 1f : 0f, dt * 10f);
            bool selected = i == inventory.Selected;
            Color bg = selected ? SlotSelected : SlotColor;
            v.bg.color = Color.Lerp(bg, new Color(0.34f, 0.37f, 0.45f, 0.95f), v.hover * 0.7f);
            v.rim.color = selected ? new Color(Gold.r, Gold.g, Gold.b, 0.9f) : new Color(1f, 1f, 1f, 0.06f + 0.25f * v.hover);
            if (!slot.Empty && slot.Data.mythic)
            {
                Color m = Color.Lerp(slot.Data.accent, Gold, 0.5f + 0.5f * Mathf.Sin(Time.unscaledTime * 2.4f));
                v.rim.color = new Color(m.r, m.g, m.b, 0.95f);
                v.bg.color = Color.Lerp(v.bg.color, new Color(m.r * 0.35f, m.g * 0.35f, m.b * 0.35f, 0.95f), 0.6f);
            }
            else if (!slot.Empty && slot.Rarity >= Rarity.Uncommon)
            {
                Color rc = Rarities.Color(slot.Rarity);
                v.rim.color = new Color(rc.r, rc.g, rc.b, 0.55f + 0.3f * v.hover);
                v.bg.color = Color.Lerp(v.bg.color, new Color(rc.r * 0.3f, rc.g * 0.3f, rc.b * 0.3f, 0.95f), 0.35f);
            }
            if (WeaponMode && slot.gun != null && slot.gun == shownGun)
                v.rim.color = new Color(Gold.r, Gold.g, Gold.b, 0.95f);   // the gun whose panel is open
            if (equip)
            {
                v.label.enabled = slot.Empty;
                if (dragWear != WearSlot.None && Inventory.SlotOf(i) == dragWear)
                {
                    float pulse = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 8f);
                    v.rim.color = new Color(Gold.r, Gold.g, Gold.b, pulse);
                    v.bg.color = Color.Lerp(v.bg.color, new Color(0.4f, 0.33f, 0.15f, 0.95f), 0.5f * pulse);
                }
            }
            if (slot.Empty)
            {
                v.icon.enabled = false;
                v.count.text = "";
                continue;
            }
            v.icon.enabled = true;
            v.icon.sprite = ItemIcons.Get(slot.id);
            v.icon.color = i == dragFrom ? new Color(1f, 1f, 1f, 0.25f) : Color.white;
            v.count.text = slot.count > 1 ? slot.count.ToString() : "";
            float bounce = Mathf.Sin(v.pop * Mathf.PI) * 0.3f;
            v.iconRect.localScale = Vector3.one * (1f + 0.08f * v.hover + bounce);
        }
        invCountText.text = $"{used} / {Inventory.Size} Plätze belegt";
        if (showStash) stashCountText.text = $"{stashed} / {Inventory.StashCount}";
        else
        {
            armorText.text = $"Rüstung {inventory.Armor}";
            armorSub.text = $"−{Mathf.RoundToInt(inventory.ArmorReduction * 100f)} % Schaden";
        }

        UpdateWeaponPanel(dt);
        UpdateInvNotice();
        if (dragFrom >= 0 || dragMod >= 0)
        {
            dragIcon.rectTransform.anchoredPosition = ScreenToCanvas(Input.mousePosition) + new Vector2(0, 0);
            dragIcon.rectTransform.localScale = Vector3.one * 1.1f;
        }

        UpdateTooltip();

        float hv = stats.Health / stats.maxHealth, sv = stats.Stamina / stats.maxStamina;
        SetFill(invHealthFill, hv);
        SetFill(invStaminaFill, sv);
        invHealthText.text = $"{Mathf.CeilToInt(stats.Health)}";
        invStaminaText.text = $"{Mathf.CeilToInt(stats.Stamina)}";
    }

    void UpdateTooltip()
    {
        if (InventoryOpen && ModTooltip(out string mName, out string mDesc, out string mHint, out Color mColor, out Vector2 mAt))
        {
            tooltip.gameObject.SetActive(true);
            tooltipFor = -2;
            tooltipName.text = mName;
            tooltipDesc.text = mDesc;
            tooltipHint.text = mHint;
            tooltipName.color = Color.Lerp(mColor, Color.white, 0.1f);
            tooltipAccent.color = mColor;
            float mw = Mathf.Max(260f, Mathf.Max(tooltipDesc.preferredWidth, tooltipHint.preferredWidth) + 44f);
            tooltip.sizeDelta = new Vector2(mw, 104);
            tooltip.anchoredPosition = mAt + new Vector2(-mw / 2f, 0f);
            return;
        }
        bool show = InventoryOpen && dragFrom < 0 && dragMod < 0 && hoverSlot >= 0 && !inventory[hoverSlot].Empty;
        tooltip.gameObject.SetActive(show);
        if (!show) return;
        var slot = inventory[hoverSlot];
        var data = slot.Data;
        if (tooltipName.text != slot.Name || tooltipDesc.text != data.description || tooltipFor != hoverSlot || gunDirty)
        {
            tooltipFor = hoverSlot;
            tooltipName.text = slot.Name;
            tooltipDesc.text = data.description;
            string use = data.use switch
            {
                ItemUse.Eat => data.drink ? "Rechtsklick: trinken" : "Rechtsklick: essen",
                ItemUse.Throw => "In der Hotbar wählen · Linksklick wirft",
                ItemUse.Bandage => "Rechtsklick: anlegen",
                ItemUse.Weapon => data.charges > 0
                    ? $"MYTHISCH   ·   Klick: Werte & Mods   ·   Trommel {Mathf.FloorToInt(weapon.Charge)}/{data.charges}, lädt sich selbst"
                    : $"{Rarities.Name(slot.Rarity).ToUpperInvariant()}   ·   Klick: Werte & Mods   ·   {ModCount(slot.gun)}   ·   Munition {inventory.Count(data.ammo)}",
                ItemUse.Mod => $"{Rarities.Name(data.rarity)} · {Rarities.SlotName(data.modSlot)}   ·   {WeaponMods.Effect(data)}",
                ItemUse.Ammo => "Wird beim Schießen verbraucht",
                ItemUse.Wear => (Inventory.IsEquip(hoverSlot) ? "Rechtsklick: ausziehen" : $"Rechtsklick: anziehen ({Items.SlotName(data.wearSlot)})")
                                + $"   ·   Rüstung +{data.armor}" + (data.perk != null ? $"   ·   {data.perk}" : ""),
                _ => data.UseHint,
            };
            tooltipHint.text = use + (data.maxStack > 1 ? $"   ·   Stapel {slot.count}/{data.maxStack}" : "");
        }
        Color nameColor = slot.Rarity >= Rarity.Uncommon ? Rarities.Color(slot.Rarity) : data.accent;
        tooltipName.color = Color.Lerp(nameColor, Color.white, slot.Rarity >= Rarity.Uncommon ? 0.05f : 0.2f);
        tooltipAccent.color = nameColor;
        float w = Mathf.Max(260f, Mathf.Max(tooltipDesc.preferredWidth, tooltipHint.preferredWidth) + 44f);
        tooltip.sizeDelta = new Vector2(w, 104);
        Vector2 pos = InvPanelPos(hoverSlot) + new Vector2(-w / 2f, InvSlot / 2f + 10f);
        tooltip.anchoredPosition = pos;
    }

    Vector2 InvPanelPos(int i) => invPanel.anchoredPosition + InvSlotPos(i);

    static string ModCount(WeaponState gun)
    {
        if (gun == null) return "";
        int used = 0;
        foreach (var m in gun.mods) if (m != ItemId.None) used++;
        return $"Mods {used}/{gun.OpenSlots}";
    }

    Vector2 ScreenToCanvas(Vector2 screen)
    {
        var uiCam = canvas.renderMode == RenderMode.ScreenSpaceOverlay ? null : canvas.worldCamera;
        RectTransformUtility.ScreenPointToLocalPointInRectangle(root, screen, uiCam, out Vector2 local);
        return local;
    }

    void MoveItem(int from, int to)
    {
        if (from == to || inventory[from].Empty) return;
        if (!inventory.Move(from, to))
        {
            if (Inventory.IsEquip(to) || Inventory.IsEquip(from)) InvNotice("Das passt nicht in diesen Ausrüstungsplatz");
            Sfx.Play(Sfx.Denied, 0.4f);
            return;
        }
        invSlots[to].pop = 1f;
        if (!inventory[from].Empty) invSlots[from].pop = 1f;
        Sfx.Play(Sfx.Tick, 0.6f);
    }

    // ------------------------------------------------------------ slot events (InventorySlotHandle)

    internal void SlotHover(int index, bool inside)
    {
        if (ModEvent(index)) { ModHover(index - ModBase, inside); return; }
        if (inside) hoverSlot = index;
        else if (hoverSlot == index) hoverSlot = -1;
    }

    internal void SlotClick(int index, bool right, bool shift)
    {
        if (!InventoryOpen || dragFrom >= 0) return;
        if (ModEvent(index)) { ModClick(index - ModBase, right); return; }
        if (right)
        {
            var slot = inventory[index];
            if (!slot.Empty && slot.Data.use == ItemUse.Mod)
            {
                if (WeaponMode) InstallMod(index);
                else InvNotice("Klick erst auf eine Waffe – dann den Mod in ihren Slot ziehen");
                return;
            }
            if (slot.Empty || (Inventory.IsStash(index) && slot.Data.use != ItemUse.Wear)) return;
            if (slot.Data.use == ItemUse.Eat || slot.Data.use == ItemUse.Bandage)
            {
                SetInventoryOpen(false);   // close so the animation can be seen
                interaction.TryUse(index);
            }
            else if ((slot.Data.use == ItemUse.Weapon || slot.Data.use == ItemUse.Throw) && Inventory.IsHotbar(index))
                inventory.Select(index);
            else if (slot.Data.use == ItemUse.Wear)
            {
                int target = Inventory.IsEquip(index) ? -1 : Inventory.EquipIndex(slot.Data.wearSlot);
                bool ok = Inventory.IsEquip(index) ? inventory.Unequip(index) : inventory.Equip(index);
                if (!ok) Sfx.Play(Sfx.Denied, 0.4f);
                else if (target >= 0) invSlots[target].pop = 1f;
            }
            return;
        }
        if (shift)
        {
            inventory.QuickMove(index);
            Sfx.Play(Sfx.Tick, 0.6f);
            return;
        }
        if (Inventory.IsHotbar(index))
        {
            inventory.SelectionLocked = false;
            inventory.Select(index);
            inventory.SelectionLocked = true;
        }
        var clicked = inventory[index];
        if (!stashMode && !clicked.Empty && clicked.gun != null)
        {
            if (WeaponMode && shownGun == clicked.gun) CloseWeaponPanel();
            else OpenWeaponPanel(clicked.gun);
        }
    }

    internal void SlotBeginDrag(int index)
    {
        if (ModEvent(index)) { if (InventoryOpen) ModBeginDrag(index - ModBase); return; }
        if (!InventoryOpen || inventory[index].Empty) return;
        dragFrom = index;
        dragIcon.sprite = ItemIcons.Get(inventory[index].id);
        dragIcon.enabled = true;
        dragIcon.rectTransform.SetAsLastSibling();
        Sfx.Play(Sfx.Tick, 0.4f);
    }

    internal void SlotDrop(int index)
    {
        if (ModEvent(index)) { ModDrop(index - ModBase); return; }
        if (dragMod >= 0)   // a mod dragged out of the gun goes back into the backpack
        {
            TakeModOut(dragMod);
            dragMod = -1;
            dragIcon.enabled = false;
            return;
        }
        if (dragFrom < 0) return;
        MoveItem(dragFrom, index);
        dragFrom = -1;
        dragIcon.enabled = false;
    }

    internal void SlotEndDrag()
    {
        dragFrom = -1;
        dragMod = -1;
        dragIcon.enabled = false;
    }
}
