using UnityEngine;
using UnityEngine.UI;

// The weapon panel of the inventory: click a gun and it replaces the character preview with the gun on a
// turntable, its rarity, every number that matters (with what the mods add in green) and its four mod
// slots. Drag a mod from the backpack onto its slot to build it in, right click a slot to take it out.
// Slots the gun's rarity has not opened yet show from which rarity on they open.
public partial class GameHUD
{
    /// <summary>Mod slot k of the open gun reaches the slot handlers as index ModBase + k.</summary>
    const int ModBase = 1000;
    const float ModSlotSize = 74f;

    class StatRow
    {
        public Text label, value;
        public Image baseFill, modFill;
    }

    class ModSlotView
    {
        public RectTransform rect, iconRect;
        public Image bg, rim, icon, lockIcon;
        public Text label, lockText;
        public float pop, hover;
    }

    RectTransform weaponBox;
    WeaponPreview weaponPreview;
    WeaponState shownGun;
    Text gunName, gunRarity, gunAmmo, gunPerks;
    Image gunGlow, gunRarityBar;
    StatRow[] statRows;
    ModSlotView[] modViews;
    int hoverMod = -1, dragMod = -1;
    bool gunDirty;

    /// <summary>The gun whose panel is open (tests).</summary>
    public WeaponState ShownGun => weaponBox != null && weaponBox.gameObject.activeSelf ? shownGun : null;

    static readonly string[] StatNames = { "Schaden", "Feuerrate", "DPS", "Strahltempo", "Streuung", "Durchschlag" };

    void BuildWeaponBox()
    {
        weaponPreview = WeaponPreview.Create();
        weaponBox = NewImage("WeaponBox", invPanel, UiSprites.Rounded, new Color(0.08f, 0.085f, 0.12f, 1f), Center, Center,
                             new Vector2(BoxX, 0), new Vector2(BoxW, BoxH)).rectTransform;
        gunGlow = NewImage("Glow", weaponBox, UiSprites.Glow, new Color(1f, 1f, 1f, 0.14f), Center, Center, new Vector2(0, 140), new Vector2(620, 340), Image.Type.Simple);
        NewImage("Rim", weaponBox, UiSprites.Outline, new Color(1f, 1f, 1f, 0.12f), Center, Center, Vector2.zero, new Vector2(BoxW, BoxH));
        gunRarityBar = NewImage("RarityBar", weaponBox, UiSprites.Rounded, Color.white, new Vector2(0.5f, 1f), new Vector2(0.5f, 1f), new Vector2(0, -6), new Vector2(BoxW - 40f, 5f));

        gunName = NewText("Name", weaponBox, "", 25, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -18), new Vector2(330, 32));
        gunName.fontStyle = FontStyle.Bold;
        gunRarity = NewText("Rarity", weaponBox, "", 14, Color.white, TextAnchor.UpperLeft, new Vector2(0, 1), new Vector2(0, 1), new Vector2(22, -50), new Vector2(380, 22));
        gunRarity.fontStyle = FontStyle.Bold;

        // Close button
        var close = NewImage("Close", weaponBox, UiSprites.Rounded, new Color(1f, 1f, 1f, 0.08f), new Vector2(1, 1), new Vector2(1, 1), new Vector2(-14, -16), new Vector2(34, 34));
        close.raycastTarget = true;
        NewText("X", close.rectTransform, "✕", 18, new Color(1f, 1f, 1f, 0.75f), TextAnchor.MiddleCenter, Center, Center, Vector2.zero, new Vector2(34, 34));
        close.gameObject.AddComponent<Button>().onClick.AddListener(CloseWeaponPanel);

        var raw = new GameObject("Gun", typeof(RectTransform)).AddComponent<RawImage>();
        var rr = raw.rectTransform;
        rr.SetParent(weaponBox, false);
        rr.anchorMin = rr.anchorMax = Center;
        rr.sizeDelta = new Vector2(400, 170);
        rr.anchoredPosition = new Vector2(0, 150);
        raw.texture = weaponPreview.Texture;
        raw.raycastTarget = false;

        statRows = new StatRow[StatNames.Length];
        for (int i = 0; i < StatNames.Length; i++)
        {
            float y = 42f - i * 27f;
            var row = new StatRow();
            row.label = NewText("Label", weaponBox, StatNames[i], 14, new Color(1f, 1f, 1f, 0.6f), TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(-193, y), new Vector2(110, 22));
            var track = NewImage("Track", weaponBox, UiSprites.Rounded, new Color(0f, 0f, 0f, 0.45f), Center, new Vector2(0, 0.5f), new Vector2(-88, y), new Vector2(170, 10));
            var area = NewRect("Area", track.rectTransform, Vector2.zero, Vector2.zero, Vector2.zero, Vector2.zero);
            area.anchorMin = Vector2.zero;
            area.anchorMax = Vector2.one;
            area.offsetMin = new Vector2(1, 1);
            area.offsetMax = new Vector2(-1, -1);
            row.modFill = FillImage("Mods", area, new Color(0.45f, 1f, 0.45f, 0.95f));
            row.baseFill = FillImage("Base", area, Color.white);
            row.value = NewText("Value", weaponBox, "", 15, Color.white, TextAnchor.MiddleRight, Center, new Vector2(1, 0.5f), new Vector2(195, y), new Vector2(110, 22));
            row.value.fontStyle = FontStyle.Bold;
            row.value.supportRichText = true;
            statRows[i] = row;
        }
        gunAmmo = NewText("Ammo", weaponBox, "", 14, new Color(1f, 1f, 1f, 0.7f), TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(-193, -122), new Vector2(390, 20));
        gunPerks = NewText("Perks", weaponBox, "", 13, new Color(1f, 0.85f, 0.45f, 0.95f), TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(-193, -142), new Vector2(390, 20));

        var mods = NewText("ModsTitle", weaponBox, "MODS", 14, new Color(1f, 1f, 1f, 0.5f), TextAnchor.MiddleLeft, Center, new Vector2(0, 0.5f), new Vector2(-193, -166), new Vector2(200, 20));
        mods.fontStyle = FontStyle.Bold;
        modViews = new ModSlotView[4];
        for (int k = 0; k < 4; k++) modViews[k] = BuildModSlot(k);
        NewText("Hint", weaponBox, "Mod aus dem Rucksack auf den Slot ziehen  ·  Rechtsklick: ausbauen", 12, new Color(1f, 1f, 1f, 0.42f),
                TextAnchor.MiddleCenter, Center, Center, new Vector2(0, -287), new Vector2(410, 18));
        weaponBox.gameObject.SetActive(false);
        inventory.Changed += () => gunDirty = true;
    }

    static Vector2 ModSlotPos(int k) => new Vector2(-150f + k * 100f, -212f);

    ModSlotView BuildModSlot(int k)
    {
        var v = new ModSlotView();
        v.bg = NewImage("Mod" + k, weaponBox, UiSprites.Rounded, SlotColor, Center, Center, ModSlotPos(k), new Vector2(ModSlotSize, ModSlotSize));
        v.bg.raycastTarget = true;
        v.rect = v.bg.rectTransform;
        v.rim = NewImage("Rim", v.rect, UiSprites.Outline, new Color(1f, 1f, 1f, 0.1f), Center, Center, Vector2.zero, new Vector2(ModSlotSize, ModSlotSize));
        v.icon = NewImage("Icon", v.rect, null, Color.white, Center, Center, Vector2.zero, new Vector2(62, 62), Image.Type.Simple);
        v.icon.preserveAspect = true;
        v.iconRect = v.icon.rectTransform;
        v.lockIcon = NewImage("Lock", v.rect, UiSprites.Diamond, new Color(1f, 1f, 1f, 0.18f), Center, Center, new Vector2(0, 8), new Vector2(18, 18), Image.Type.Simple);
        v.lockText = NewText("LockText", v.rect, "", 11, new Color(1f, 1f, 1f, 0.45f), TextAnchor.MiddleCenter, Center, Center, new Vector2(0, -14), new Vector2(ModSlotSize, 30));
        v.label = NewText("Label", weaponBox, Rarities.SlotName((ModSlot)(k + 1)).ToUpperInvariant(), 12, new Color(1f, 1f, 1f, 0.55f), TextAnchor.MiddleCenter,
                          Center, Center, ModSlotPos(k) + new Vector2(0, -ModSlotSize / 2f - 12f), new Vector2(100, 18));
        v.label.fontStyle = FontStyle.Bold;
        var handle = v.bg.gameObject.AddComponent<InventorySlotHandle>();
        handle.hud = this;
        handle.index = ModBase + k;
        return v;
    }

    // ------------------------------------------------------------ open / close

    bool WeaponMode => weaponBox != null && weaponBox.gameObject.activeSelf;

    public void OpenWeaponPanel(WeaponState gun)
    {
        if (gun == null || stashMode) return;
        shownGun = gun;
        gunDirty = true;
        SetLeftBox(true);
        weaponPreview.Show(gun);
        Sfx.Play(Sfx.Pop, 0.3f);
    }

    public void CloseWeaponPanel()
    {
        if (!WeaponMode) return;
        shownGun = null;
        hoverMod = -1;
        SetLeftBox(false);
        Sfx.Play(Sfx.Tick, 0.3f);
    }

    /// <summary>Swaps the character preview (with its clothing slots) for the weapon panel and back.</summary>
    void SetLeftBox(bool weapon)
    {
        weaponBox.gameObject.SetActive(weapon);
        if (!weapon) weaponPreview.Show(null);
        if (stashMode) return;
        previewBox.gameObject.SetActive(!weapon);
        preview.Show(InventoryOpen && !weapon);
        for (int i = Inventory.EquipStart; i < Inventory.Total; i++) invSlots[i].rect.gameObject.SetActive(!weapon);
    }

    // ------------------------------------------------------------ per frame

    void UpdateWeaponPanel(float dt)
    {
        if (!WeaponMode) return;
        if (inventory.IndexOf(shownGun) < 0)   // went into the stash or is gone
        {
            CloseWeaponPanel();
            return;
        }
        if (gunDirty) RefreshWeaponPanel();
        Color rc = shownGun.Color;
        float pulse = 0.12f + 0.05f * Mathf.Sin(Time.unscaledTime * 2f);
        gunGlow.color = new Color(rc.r, rc.g, rc.b, shownGun.rarity >= Rarity.Epic ? pulse + 0.06f : pulse);

        ModSlot dragging = dragFrom >= 0 && !inventory[dragFrom].Empty && inventory[dragFrom].Data.use == ItemUse.Mod
            ? inventory[dragFrom].Data.modSlot : ModSlot.None;
        for (int k = 0; k < 4; k++)
        {
            var v = modViews[k];
            var slot = (ModSlot)(k + 1);
            bool open = shownGun.IsOpen(slot);
            var mod = shownGun.Mod(slot);
            v.pop = Mathf.MoveTowards(v.pop, 0f, dt * 3.5f);
            v.hover = Mathf.MoveTowards(v.hover, k == hoverMod ? 1f : 0f, dt * 10f);
            v.bg.color = open ? Color.Lerp(SlotColor, new Color(0.34f, 0.37f, 0.45f, 0.95f), v.hover * 0.7f) : new Color(0.06f, 0.065f, 0.08f, 0.9f);
            Color rim = open ? new Color(1f, 1f, 1f, 0.1f + 0.25f * v.hover) : new Color(1f, 1f, 1f, 0.04f);
            if (open && mod != ItemId.None)
            {
                Color mc = Rarities.Color(Items.Get(mod).rarity);
                rim = new Color(mc.r, mc.g, mc.b, 0.6f + 0.3f * v.hover);
            }
            if (open && dragging == slot)
            {
                float p = 0.6f + 0.4f * Mathf.Sin(Time.unscaledTime * 8f);
                rim = new Color(Gold.r, Gold.g, Gold.b, p);
                v.bg.color = Color.Lerp(v.bg.color, new Color(0.4f, 0.33f, 0.15f, 0.95f), 0.5f * p);
            }
            v.rim.color = rim;
            v.lockIcon.enabled = !open;
            v.lockText.text = open ? (mod == ItemId.None ? "leer" : "") : "ab " + Rarities.Name(Rarities.Unlocks(slot));
            v.lockText.rectTransform.anchoredPosition = open ? Vector2.zero : new Vector2(0, -14);
            v.icon.enabled = open && mod != ItemId.None;
            if (v.icon.enabled)
            {
                v.icon.sprite = ItemIcons.Get(mod);
                v.icon.color = k == dragMod ? new Color(1f, 1f, 1f, 0.25f) : Color.white;
                v.iconRect.localScale = Vector3.one * (1f + 0.08f * v.hover + Mathf.Sin(v.pop * Mathf.PI) * 0.3f);
            }
            v.label.color = open ? new Color(1f, 1f, 1f, 0.6f) : new Color(1f, 1f, 1f, 0.25f);
        }
    }

    void RefreshWeaponPanel()
    {
        gunDirty = false;
        var g = shownGun;
        var d = g.Data;
        Color rc = g.Color;
        gunName.text = g.Name;
        gunName.color = Color.Lerp(rc, Color.white, 0.15f);
        string kind = d.twoHanded ? (d.mythic ? "Piratengewehr" : "Gewehr") : "Pistole";
        string quality = d.mythic ? "" : $"  ·  Qualität {Mathf.RoundToInt(g.quality * 100f)} %";
        gunRarity.text = $"{Rarities.Name(g.rarity).ToUpperInvariant()}  ·  {kind}{quality}";
        gunRarity.color = rc;
        gunRarityBar.color = new Color(rc.r, rc.g, rc.b, 0.85f);
        weaponPreview.Show(g);

        var b = g.Stats(false);
        var s = g.Stats(true);
        float bonus = 1f + inventory.DamageBonus;
        SetStat(0, b.damage * bonus, s.damage * bonus, 60f, s.pellets > 1 ? $"{s.damage * bonus:0} ×{s.pellets}" : $"{s.damage * bonus:0}");
        SetStat(1, b.Rate, s.Rate, 10f, $"{s.Rate:0.0}/s");
        SetStat(2, b.Dps * bonus, s.Dps * bonus, 400f, $"{s.Dps * bonus:0}");
        SetStat(3, b.boltSpeed, s.boltSpeed, 90f, $"{s.boltSpeed:0} m/s");
        // Spread: less is better, so the bar shows precision and the mods' gain is a smaller number.
        SetStat(4, 1f - b.Spread / 32f, 1f - s.Spread / 32f, 1f, s.Spread < 0.05f ? "genau" : $"{s.Spread:0.#}°", true, b.Spread, s.Spread);
        SetStat(5, b.pierce, s.pierce, 3f, s.pierce == 0 ? "–" : $"{s.pierce} Gegner");

        gunAmmo.text = d.charges > 0
            ? $"Trommel: {d.charges} Ladungen, lädt sich selbst auf"
            : $"Munition: {Items.Get(d.ammo).name}  ·  {inventory.Count(d.ammo)} dabei";
        var perks = new System.Collections.Generic.List<string>();
        if (s.crit > 0f) perks.Add($"{Mathf.RoundToInt(s.crit * 100f)} % Krit (×2)");
        if (s.ammoSave > 0f) perks.Add($"{Mathf.RoundToInt(s.ammoSave * 100f)} % Schuss gratis");
        if (s.burn > 0f) perks.Add($"Treffer brennen +{Mathf.RoundToInt(s.burn * 100f)} %");
        if (inventory.DamageBonus > 0f) perks.Add($"Handschuhe +{Mathf.RoundToInt(inventory.DamageBonus * 100f)} % Schaden");
        gunPerks.text = string.Join("   ·   ", perks);
    }

    void SetStat(int i, float baseValue, float value, float max, string text, bool lowerIsBetter = false, float rawBase = 0f, float rawValue = 0f)
    {
        var row = statRows[i];
        Color rc = shownGun.Color;
        row.baseFill.color = Color.Lerp(rc, Color.white, 0.25f);
        SetFill(row.baseFill, Mathf.Min(baseValue, value) / max);
        SetFill(row.modFill, value / max);
        float gain = lowerIsBetter ? rawBase - rawValue : value - baseValue;
        string extra = "";
        if (Mathf.Abs(gain) > 0.05f)
        {
            string sign = lowerIsBetter ? (gain > 0f ? "−" : "+") : (gain > 0f ? "+" : "−");
            string col = gain > 0f ? "#7dff7d" : "#ff7d6e";
            string num = Mathf.Abs(gain) >= 10f || i == 0 || i == 2 ? $"{Mathf.Abs(gain):0}" : $"{Mathf.Abs(gain):0.#}";
            extra = $" <color={col}>{sign}{num}</color>";
        }
        row.value.text = text + extra;
    }

    // ------------------------------------------------------------ mod slot events (from the slot handlers)

    bool ModEvent(int index) => index >= ModBase;

    float invNoticeUntil;

    /// <summary>A short message in the inventory's hint line (the normal notice sits behind the window).</summary>
    void InvNotice(string message)
    {
        if (!InventoryOpen)
        {
            ShowNotice(message);
            return;
        }
        invHints.text = message;
        invHints.color = new Color(1f, 0.72f, 0.45f, 1f);
        invNoticeUntil = Time.unscaledTime + 2.8f;
    }

    void UpdateInvNotice()
    {
        if (invNoticeUntil <= 0f || Time.unscaledTime < invNoticeUntil) return;
        invNoticeUntil = 0f;
        invHints.text = stashMode ? StashHints : NormalHints;
        invHints.color = new Color(1f, 1f, 1f, 0.5f);
    }

    void ModHover(int k, bool inside)
    {
        if (inside) hoverMod = k;
        else if (hoverMod == k) hoverMod = -1;
    }

    void ModClick(int k, bool right)
    {
        if (!right || shownGun == null) return;
        TakeModOut(k);
    }

    void TakeModOut(int k)
    {
        var slot = (ModSlot)(k + 1);
        var mod = shownGun.Mod(slot);
        if (mod == ItemId.None) return;
        if (inventory.Add(mod, 1) == 0)
        {
            InvNotice("Rucksack voll – der Mod bleibt drin");
            Sfx.Play(Sfx.Denied, 0.4f);
            return;
        }
        shownGun.Remove(slot);
        inventory.GunChanged();
        Sfx.Play(Sfx.Clink, 0.5f);
    }

    /// <summary>Builds the mod in the given inventory slot into the open gun.</summary>
    bool InstallMod(int from, int k = -1)
    {
        var s = inventory[from];
        if (shownGun == null || s.Empty || s.Data.use != ItemUse.Mod) return false;
        var slot = s.Data.modSlot;
        if (k >= 0 && (ModSlot)(k + 1) != slot)
        {
            InvNotice($"{s.Data.name} gehört in den Slot „{Rarities.SlotName(slot)}“");
            Sfx.Play(Sfx.Denied, 0.4f);
            return false;
        }
        if (!shownGun.IsOpen(slot))
        {
            InvNotice($"Slot „{Rarities.SlotName(slot)}“ öffnet erst ab {Rarities.Name(Rarities.Unlocks(slot))}");
            Sfx.Play(Sfx.Denied, 0.4f);
            return false;
        }
        var id = s.id;
        inventory.RemoveOne(from);
        var old = shownGun.Install(id);
        if (old != ItemId.None) inventory.Add(old, 1);
        modViews[(int)slot - 1].pop = 1f;
        inventory.GunChanged();
        Sfx.Play(Sfx.Clink, 0.6f);

        return true;
    }

    void ModBeginDrag(int k)
    {
        if (shownGun == null || shownGun.mods[k] == ItemId.None) return;
        dragMod = k;
        dragIcon.sprite = ItemIcons.Get(shownGun.mods[k]);
        dragIcon.enabled = true;
        dragIcon.rectTransform.SetAsLastSibling();
        Sfx.Play(Sfx.Tick, 0.4f);
    }

    void ModDrop(int k)
    {
        if (dragFrom >= 0) InstallMod(dragFrom, k);
        dragFrom = -1;
        dragMod = -1;
        dragIcon.enabled = false;
    }

    /// <summary>Tooltip text for the hovered mod slot (null: nothing to show).</summary>
    bool ModTooltip(out string name, out string desc, out string hint, out Color color, out Vector2 at)
    {
        name = desc = hint = null;
        color = Color.white;
        at = Vector2.zero;
        if (!WeaponMode || hoverMod < 0 || shownGun == null || dragFrom >= 0) return false;
        var slot = (ModSlot)(hoverMod + 1);
        at = invPanel.anchoredPosition + weaponBox.anchoredPosition + ModSlotPos(hoverMod) + new Vector2(0, ModSlotSize / 2f + 10f);
        if (!shownGun.IsOpen(slot))
        {
            name = $"{Rarities.SlotName(slot)}-Slot gesperrt";
            desc = $"Öffnet bei Waffen ab {Rarities.Name(Rarities.Unlocks(slot))}";
            hint = "Finde eine seltenere Waffe";
            color = new Color(0.6f, 0.6f, 0.65f);
            return true;
        }
        var mod = shownGun.Mod(slot);
        if (mod == ItemId.None)
        {
            name = $"{Rarities.SlotName(slot)}-Slot";
            desc = "Leer – zieh einen passenden Mod hierher";
            hint = $"Passt: {SlotMods(slot)}";
            color = new Color(0.8f, 0.82f, 0.88f);
            return true;
        }
        var md = Items.Get(mod);
        name = md.name;
        desc = WeaponMods.Effect(md);
        hint = $"{Rarities.Name(md.rarity)}  ·  Rechtsklick: ausbauen";
        color = Rarities.Color(md.rarity);
        return true;
    }

    static string SlotMods(ModSlot slot)
    {
        var names = new System.Collections.Generic.List<string>();
        foreach (var id in WeaponMods.All)
            if (Items.Get(id).modSlot == slot) names.Add(Items.Get(id).name);
        return string.Join(", ", names);
    }
}
