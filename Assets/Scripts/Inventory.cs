using System;
using System.Collections.Generic;
using UnityEngine;

// The player's items: 8 hotbar slots (0-7, one of them selected with 1-8 or the mouse wheel)
// followed by 24 backpack slots that are only reachable in the inventory screen, the ship's stash
// and the five clothing slots (Kopf, Oberkörper, Hände, Beine, Füße).
public class Inventory : MonoBehaviour
{
    public const int HotbarCount = 8;
    public const int BackpackCount = 24;
    public const int Size = HotbarCount + BackpackCount;
    /// <summary>The storage chest in the ship's barracks: slots Size .. Total-1, only reachable in its window.</summary>
    public const int StashCount = 24;
    public const int StashEnd = Size + StashCount;
    /// <summary>What the cowboy wears: slots EquipStart .. Total-1, one per WearSlot (Head first).</summary>
    public const int EquipCount = 5;
    public const int EquipStart = StashEnd;
    public const int Total = StashEnd + EquipCount;

    public struct Slot
    {
        public ItemId id;
        public int count;
        /// <summary>Guns: this copy's rarity and mods.</summary>
        public WeaponState gun;
        public bool Empty => id == ItemId.None || count <= 0;
        public ItemData Data => Items.Get(id);
        public Rarity Rarity => gun != null ? gun.rarity : Empty ? Rarity.None : Data.rarity;
        public string Name => gun != null ? gun.Name : Data.name;
    }

    /// <summary>The slot holding this gun, or -1.</summary>
    public int IndexOf(WeaponState gun)
    {
        if (gun == null) return -1;
        for (int i = 0; i < Total; i++)
            if (slots[i].gun == gun) return i;
        return -1;
    }

    /// <summary>The gun's mods changed (stats, panel).</summary>
    public void GunChanged() => Changed?.Invoke();

    readonly Slot[] slots = new Slot[Total];

    public int Selected { get; private set; }
    public Slot this[int index] => slots[index];
    public Slot SelectedSlot => slots[Selected];
    public bool SelectionLocked { get; set; }

    /// <summary>Any slot changed.</summary>
    public event Action Changed;
    /// <summary>New selected slot index.</summary>
    public event Action<int> SelectionChanged;
    /// <summary>Slot index, item and amount that went into that slot.</summary>
    public event Action<int, ItemId, int> Added;

    public static bool IsHotbar(int index) => index < HotbarCount;
    public static bool IsStash(int index) => index >= Size && index < StashEnd;
    public static bool IsEquip(int index) => index >= EquipStart && index < Total;
    public static int EquipIndex(WearSlot s) => EquipStart + (int)s - 1;
    public static WearSlot SlotOf(int index) => IsEquip(index) ? (WearSlot)(index - EquipStart + 1) : WearSlot.None;

    /// <summary>Can this stack lie in that slot? Clothing slots only take their kind of piece.</summary>
    public static bool Fits(int index, Slot s) => !IsEquip(index) || s.Empty || s.Data.wearSlot == SlotOf(index);

    public Slot Worn(WearSlot s) => slots[EquipIndex(s)];

    public IEnumerable<ItemData> WornItems
    {
        get
        {
            for (int i = EquipStart; i < Total; i++)
                if (!slots[i].Empty) yield return slots[i].Data;
        }
    }

    public bool Wears(ItemId id)
    {
        for (int i = EquipStart; i < Total; i++)
            if (!slots[i].Empty && slots[i].id == id) return true;
        return false;
    }

    /// <summary>Armour points of everything worn.</summary>
    public int Armor
    {
        get
        {
            int a = 0;
            foreach (var d in WornItems) a += d.armor;
            return a;
        }
    }

    /// <summary>Share of incoming damage the armour takes away (2 % a point, at most 60 %).</summary>
    public float ArmorReduction => Mathf.Min(0.6f, Armor * 0.02f);

    // The extras of the worn pieces
    public float JumpBonus { get { float b = 0f; foreach (var d in WornItems) b += d.jumpBonus; return b; } }
    public float DamageBonus { get { float b = 0f; foreach (var d in WornItems) b += d.damageBonus; return b; } }
    public float RunCostFactor { get { float f = 1f; foreach (var d in WornItems) f *= d.runCostFactor; return f; } }
    public bool NoFallDamage { get { foreach (var d in WornItems) if (d.noFallDamage) return true; return false; } }
    public bool HeadLamp { get { foreach (var d in WornItems) if (d.headLamp) return true; return false; } }

    /// <summary>Owned anywhere: carried, stashed or worn.</summary>
    public bool Owns(ItemId id)
    {
        for (int i = 0; i < Total; i++)
            if (!slots[i].Empty && slots[i].id == id) return true;
        return false;
    }

    void Awake()
    {
        // The cowboy starts in his classic outfit.
        slots[EquipIndex(WearSlot.Head)] = new Slot { id = ItemId.CowboyHat, count = 1 };
        slots[EquipIndex(WearSlot.Chest)] = new Slot { id = ItemId.Duster, count = 1 };
        slots[EquipIndex(WearSlot.Hands)] = new Slot { id = ItemId.LeatherGloves, count = 1 };
        slots[EquipIndex(WearSlot.Legs)] = new Slot { id = ItemId.Trousers, count = 1 };
        slots[EquipIndex(WearSlot.Feet)] = new Slot { id = ItemId.CowboyBoots, count = 1 };
    }
    /// <summary>The stash window is open: Shift+click sends items between the player and the chest.</summary>
    public bool StashMode { get; set; }

    public int SpaceFor(ItemId id)
    {
        int max = Items.Get(id).maxStack, space = 0;
        for (int i = 0; i < Size; i++)
        {
            var s = slots[i];
            if (s.Empty) space += max;
            else if (s.id == id) space += max - s.count;
        }
        return space;
    }

    public int Count(ItemId id)
    {
        int n = 0;
        for (int i = 0; i < Size; i++)
            if (!slots[i].Empty && slots[i].id == id) n += slots[i].count;
        return n;
    }

    public int IndexOf(ItemId id)
    {
        for (int i = 0; i < Size; i++)
            if (!slots[i].Empty && slots[i].id == id) return i;
        return -1;
    }

    /// <summary>Adds up to amount items, filling existing stacks first, then empty hotbar slots,
    /// then the backpack. Returns how many fit.</summary>
    public int Add(ItemId id, int amount) => Add(id, amount, null);

    /// <summary>Adds items; a gun keeps the given copy (or gets a fresh one of its base tier).</summary>
    public int Add(ItemId id, int amount, WeaponState gun)
    {
        if (Items.Get(id).use == ItemUse.Weapon)
        {
            int added = 0;
            for (int n = 0; n < amount; n++)
            {
                int free = -1;
                for (int i = 0; i < Size && free < 0; i++) if (slots[i].Empty) free = i;
                if (free < 0) break;
                slots[free] = new Slot { id = id, count = 1, gun = n == 0 && gun != null ? gun : WeaponState.Create(id) };
                added++;
                Added?.Invoke(free, id, 1);
            }
            if (added > 0) Changed?.Invoke();
            return added;
        }
        int max = Items.Get(id).maxStack, left = amount;
        for (int pass = 0; pass < 2 && left > 0; pass++)
        {
            for (int i = 0; i < Size && left > 0; i++)
            {
                bool match = pass == 0 ? !slots[i].Empty && slots[i].id == id : slots[i].Empty;
                if (!match) continue;
                int put = Mathf.Min(left, max - (slots[i].Empty ? 0 : slots[i].count));
                if (put <= 0) continue;
                slots[i].id = id;
                slots[i].count = (pass == 0 ? slots[i].count : 0) + put;
                left -= put;
                Added?.Invoke(i, id, put);
            }
        }
        if (left != amount) Changed?.Invoke();
        return amount - left;
    }

    public bool RemoveOne(int index)
    {
        if (slots[index].Empty) return false;
        if (--slots[index].count <= 0) slots[index] = default;
        Changed?.Invoke();
        return true;
    }

    /// <summary>Drag and drop: merges matching stacks, otherwise swaps the two slots. False when the swap is not
    /// allowed (a clothing slot only takes its own kind of piece).</summary>
    public bool Move(int from, int to)
    {
        if (from == to || from < 0 || to < 0 || from >= Total || to >= Total || slots[from].Empty) return false;
        var a = slots[from];
        var b = slots[to];
        if (!Fits(to, a) || !Fits(from, b)) return false;
        if (!b.Empty && b.id == a.id)
        {
            int max = a.Data.maxStack;
            int put = Mathf.Min(a.count, max - b.count);
            if (put <= 0)
            {
                slots[from] = b;
                slots[to] = a;
            }
            else
            {
                slots[to].count += put;
                slots[from].count -= put;
                if (slots[from].count <= 0) slots[from] = default;
            }
        }
        else
        {
            slots[from] = b;
            slots[to] = a;
        }
        if (IsEquip(from) || IsEquip(to)) Sfx.Play(Sfx.Cloth, 0.5f);
        Changed?.Invoke();
        return true;
    }

    /// <summary>Puts on the piece in that slot (what was worn there takes its place).</summary>
    public bool Equip(int from)
    {
        if (from < 0 || from >= Total || slots[from].Empty || IsEquip(from)) return false;
        var slot = slots[from].Data.wearSlot;
        return slot != WearSlot.None && Move(from, EquipIndex(slot));
    }

    /// <summary>Takes a worn piece off into the backpack (or the hotbar when the backpack is full).</summary>
    public bool Unequip(int from)
    {
        if (!IsEquip(from) || slots[from].Empty) return false;
        return SendTo(from, HotbarCount, Size) || SendTo(from, 0, HotbarCount);
    }

    /// <summary>Shift-click: sends a stack from the hotbar into the backpack or the other way round;
    /// with the stash open between the chest and the player (backpack first).</summary>
    public void QuickMove(int from)
    {
        if (from < 0 || from >= Total || slots[from].Empty) return;
        if (IsEquip(from))
        {
            Unequip(from);
            return;
        }
        if (IsStash(from))
        {
            if (!SendTo(from, HotbarCount, Size)) SendTo(from, 0, HotbarCount);
            return;
        }
        if (StashMode)
        {
            SendTo(from, Size, StashEnd);
            return;
        }
        if (slots[from].Data.use == ItemUse.Wear)
        {
            Equip(from);
            return;
        }
        if (IsHotbar(from)) SendTo(from, HotbarCount, Size);
        else SendTo(from, 0, HotbarCount);
    }

    /// <summary>Tops up matching stacks in [start, end), then takes the first empty slot. True when all of it moved.</summary>
    bool SendTo(int from, int start, int end)
    {
        var s = slots[from];
        for (int i = start; i < end && slots[from].count > 0; i++)
            if (!slots[i].Empty && slots[i].id == s.id && slots[i].count < s.Data.maxStack)
                Move(from, i);
        if (slots[from].Empty) return true;
        for (int i = start; i < end; i++)
            if (slots[i].Empty)
                return Move(from, i);
        return false;
    }

    public void Select(int index)
    {
        index = (index % HotbarCount + HotbarCount) % HotbarCount;
        if (index == Selected) return;
        Selected = index;
        SelectionChanged?.Invoke(index);
        Sfx.Play(Sfx.Tick, 0.5f);
    }

    void Update()
    {
        if (SelectionLocked) return;
        for (int i = 0; i < HotbarCount; i++)
            if (Input.GetKeyDown(KeyCode.Alpha1 + i) || Input.GetKeyDown(KeyCode.Keypad1 + i))
                Select(i);
        float wheel = Input.mouseScrollDelta.y;
        if (wheel < -0.01f) Select(Selected + 1);
        else if (wheel > 0.01f) Select(Selected - 1);
    }
}
