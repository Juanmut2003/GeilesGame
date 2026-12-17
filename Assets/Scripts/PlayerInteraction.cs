using System;
using System.Collections;
using System.Collections.Generic;
using UnityEngine;

// E: pick things up and search crates. F / right mouse: use the selected item (eat, bandage).
// Also shows the selected hotbar item in the cowboy's right hand.
public class PlayerInteraction : MonoBehaviour
{
    public float reach = 1.9f;

    // Where the item sits relative to the player when the Pickup clip closes the hand
    // (PICKUP_GRAB in BlenderScripts/space_cowboy.py, mirrored into Unity axes).
    static readonly Vector3 GrabOffset = new Vector3(0.16f, 0f, 0.47f);
    const float GrabAt = 0.42f;   // fraction of the Pickup clip: fingers close
    const float StowAt = 0.78f;   // hand reaches the hip pouch
    static readonly float[] BiteAt = { 0.34f, 0.5f, 0.66f };   // EAT_BITES
    const float SwallowAt = 0.74f;
    const float SearchSeconds = 1.7f;
    const float WindFrom = 0.16f, WindTo = 0.72f, BandageDoneAt = 0.8f;   // build_bandage timing

    public Interactable Target { get; private set; }
    public bool Busy { get; private set; }
    /// <summary>Eating or bandaging: one hand is full, but he can still walk.</summary>
    public bool Using { get; private set; }
    public bool Eating => Using;
    /// <summary>0..1 while a crate is being searched, otherwise -1.</summary>
    public float SearchProgress { get; private set; } = -1f;
    public LootCrate SearchCrate { get; private set; }
    public GameObject Held => held;
    public ItemId HeldId => heldId;

    public event Action<string> Notice;
    /// <summary>Good news worth a banner (found the pistol).</summary>
    public event Action<string> Discovery;
    public event Action<ItemData, int> Collected;
    /// <summary>An item was used up (eaten, bandage applied).</summary>
    public event Action<ItemData> Ate;

    PlayerController controller;
    Inventory inventory;
    PlayerStats stats;
    CowboyAnimator anim;
    GameObject held;
    ItemId heldId;
    bool heldOverride;

    void Start()
    {
        controller = GetComponent<PlayerController>();
        inventory = GetComponent<Inventory>();
        stats = GetComponent<PlayerStats>();
        anim = GetComponentInChildren<CowboyAnimator>();
    }

    void Update()
    {
        if (anim == null || !anim.Ready) return;

        if (stats.IsDead || GameHUD.ScreenOpen)
        {
            SetTarget(null);
            if (!heldOverride) ShowSelected();
            return;
        }
        if (!Busy) SetTarget(FindTarget());

        if (Input.GetKeyDown(KeyCode.E)) TryInteract();
        if (Input.GetKeyDown(KeyCode.F) || Input.GetMouseButtonDown(1)) TryUse(inventory.Selected);

        if (!heldOverride) ShowSelected();
    }

    /// <summary>Short message at the bottom of the screen (for other player components).</summary>
    public void Notify(string text) => Notice?.Invoke(text);

    float hideHeldUntil;

    /// <summary>Empty hand for a moment (a grenade just left it).</summary>
    public void HideHeld(float seconds) => hideHeldUntil = Time.time + seconds;

    void ShowSelected() => ShowHeld(Time.time < hideHeldUntil || inventory.SelectedSlot.Empty ? ItemId.None : inventory.SelectedSlot.id);

    void SetTarget(Interactable p)
    {
        if (Target == p) return;
        if (Target != null) Target.SetTargeted(false);
        Target = p;
        if (Target != null) Target.SetTargeted(true);
    }

    Interactable FindTarget()
    {
        Interactable best = null;
        float bestScore = float.MaxValue;
        Vector3 pos = transform.position;
        foreach (var p in Interactable.All)
        {
            if (!p.Available) continue;
            Vector3 d = p.transform.position - pos;
            if (Mathf.Abs(d.y) > 1.2f) continue;
            d.y = 0;
            float dist = d.magnitude;
            if (dist > reach + p.ExtraReach) continue;
            float facing = dist > 0.01f ? Vector3.Dot(transform.forward, d / dist) : 1f;
            float score = dist - p.ExtraReach - 0.6f * facing;
            if (score < bestScore)
            {
                bestScore = score;
                best = p;
            }
        }
        return best;
    }

    public bool TryInteract()
    {
        if (Target == null || Busy || Using || !controller.Grounded) return false;
        if (Target.Use(this)) return true;
        if (Target is LootCrate crate)
        {
            StartCoroutine(SearchRoutine(crate));
            return true;
        }
        if (Target is ShipDoor door)
        {
            door.ship.UseDoor();
            return true;
        }
        if (Target is ShipRepairPoint repair)
        {
            if (repair.quest.CarriedCount == 0)
            {
                Notice?.Invoke("Dir fehlen noch Schiffsteile – die Suchgebiete stehen auf der Karte (M)");
                Sfx.Play(Sfx.Denied, 0.6f);
                return false;
            }
            StartCoroutine(RepairRoutine(repair.quest));
            return true;
        }
        if (Target is Pickupable p)
        {
            if (inventory.SpaceFor(p.item) == 0)
            {
                Notice?.Invoke("Kein Platz im Inventar");
                Sfx.Play(Sfx.Denied, 0.7f);
                return false;
            }
            StartCoroutine(PickupRoutine(p));
            return true;
        }
        return false;
    }

    /// <summary>Old name kept for tests and callers that only pick things up.</summary>
    public bool TryPickup() => TryInteract();

    void BeginAction()
    {
        Busy = true;
        controller.InputLocked = true;
        inventory.SelectionLocked = true;
        heldOverride = true;
        ShowHeld(ItemId.None);
    }

    void EndAction()
    {
        heldOverride = false;
        inventory.SelectionLocked = false;
        controller.InputLocked = false;
        Busy = false;
    }

    IEnumerator PickupRoutine(Pickupable p)
    {
        BeginAction();

        // Step up so the item ends up right under the reaching hand.
        Vector3 itemPos = p.transform.position;
        Vector3 dir = itemPos - transform.position;
        dir.y = 0;
        if (dir.sqrMagnitude < 0.0001f) dir = transform.forward;
        Quaternion face = Quaternion.LookRotation(dir.normalized);
        Vector3 stand = itemPos - face * GrabOffset;
        stand.y = transform.position.y;
        yield return controller.MoveTo(stand, face, 1.2f);

        anim.PlayPickup();
        float len = anim.PickupLength;
        yield return new WaitForSeconds(len * GrabAt);

        if (p.Available)
        {
            p.Collect();
            ShowHeld(p.item);
            Sfx.Play(Sfx.Pop, 0.6f);
            Color c = p.Data.accent;
            Fx.Burst(itemPos + Vector3.up * 0.15f, new Color(c.r, c.g, c.b, 0.3f), new Color(1f, 1f, 0.85f, 0.3f),
                     10, 1.4f, 0.035f, -0.15f, 0.7f, 0.12f);

            yield return new WaitForSeconds(len * (StowAt - GrabAt));
            ShowHeld(ItemId.None);
            int got = inventory.Add(p.item, p.amount, p.gun);
            if (got > 0)
            {
                Collected?.Invoke(p.Data, got);
                Sfx.Play(Sfx.Pop, 0.4f);
                if (p.Data.use == ItemUse.Weapon)
                {
                    int slot = p.gun != null ? inventory.IndexOf(p.gun) : inventory.IndexOf(p.item);
                    string where = Inventory.IsHotbar(slot) ? $"Taste {slot + 1} wählen" : "liegt im Rucksack (Tab)";
                    Discovery?.Invoke(p.Data.mythic
                        ? $"MYTHISCHE WAFFE: {p.Data.name}!  {where} – fächert 5 Strahlen, lädt sich selbst"
                        : $"{GunLabel(p.gun, p.Data)} gefunden!  {where}");
                    bool big = p.Data.mythic || (p.gun != null && p.gun.rarity >= Rarity.Legendary);
                    Sfx.Play(big ? Sfx.Fanfare : Sfx.Found, 0.6f);
                }
                else if (p.Data.use == ItemUse.Wear) AnnounceWear(p.Data);
                else if (p.Data.use == ItemUse.Mod) AnnounceMod(p.Data);
            }
            if (got < p.amount)
                Notice?.Invoke("Inventar voll");
        }
        yield return new WaitForSeconds(Mathf.Max(0f, len * (1f - StowAt) - 0.08f));
        EndAction();
    }

    IEnumerator SearchRoutine(LootCrate crate)
    {
        BeginAction();
        SearchCrate = crate;
        SearchProgress = 0f;
        Vector3 stand = crate.StandPoint;
        stand.y = transform.position.y;
        yield return controller.MoveTo(stand, crate.StandFacing, 1.4f);

        crate.BeginSearch();
        anim.Searching = true;
        float nextRustle = 0.25f;
        for (float t = 0; t < SearchSeconds; t += Time.deltaTime)
        {
            SearchProgress = t / SearchSeconds;
            if (t >= nextRustle)
            {
                nextRustle += 0.5f;
                Sfx.Play(Sfx.Rummage, 0.45f);
                Fx.Burst(crate.transform.position + Vector3.up * 0.5f, new Color(0.85f, 0.72f, 0.42f, 1f), new Color(0.7f, 0.58f, 0.32f, 1f),
                         4, 1.2f, 0.035f, 1f, 0.7f, 0.15f);
            }
            if (stats.IsDead)
            {
                crate.CancelSearch();
                break;
            }
            yield return null;
        }
        SearchProgress = 1f;

        if (!stats.IsDead)
        {
            var taken = crate.TakeContents(inventory);
            Vector3 top = crate.transform.position + Vector3.up * 0.7f;
            if (taken.Count == 0)
            {
                Notice?.Invoke("Inventar voll – die Beute bleibt in der Kiste");
                Sfx.Play(Sfx.Denied, 0.6f);
            }
            foreach (var s in taken)
            {
                Collected?.Invoke(s.Data, s.count);
                Color c = s.Data.accent;
                Fx.Burst(top, new Color(c.r, c.g, c.b, 0.25f), new Color(1f, 1f, 0.85f, 0.3f), 18, 2.2f, 0.04f, -0.1f, 0.9f, 0.15f);
                if (s.Data.use == ItemUse.Weapon)
                {
                    int slot = s.gun != null ? inventory.IndexOf(s.gun) : inventory.IndexOf(s.id);
                    string how = s.Data.automatic ? "Linksklick gedrückt halten" : "Linksklick schießt";
                    Discovery?.Invoke(Inventory.IsHotbar(slot)
                        ? $"{GunLabel(s.gun, s.Data)} gefunden!  Taste {slot + 1} wählen, mit der Maus zielen, {how}"
                        : $"{GunLabel(s.gun, s.Data)} gefunden!  Sie liegt im Rucksack (Tab)");
                    Sfx.Play(s.gun != null && s.gun.rarity >= Rarity.Legendary ? Sfx.Fanfare : Sfx.Found, 0.6f);
                }
                else if (s.Data.use == ItemUse.Wear) AnnounceWear(s.Data);
                else if (s.Data.use == ItemUse.Mod) AnnounceMod(s.Data);
                else Sfx.Play(Sfx.Chime, 0.4f);
            }
            if (crate.Leftovers && taken.Count > 0)
                Notice?.Invoke("Inventar voll – ein Rest bleibt in der Kiste");
        }

        anim.Searching = false;
        yield return new WaitForSeconds(0.3f);
        SearchProgress = -1f;
        SearchCrate = null;
        EndAction();
    }

    /// <summary>0..1 while a part is being built into the ship, otherwise -1.</summary>
    public float RepairProgress { get; private set; } = -1f;

    IEnumerator RepairRoutine(ShipQuest quest)
    {
        BeginAction();
        Vector3 stand = quest.StandPoint;
        stand.y = transform.position.y;
        yield return controller.MoveTo(stand, quest.StandFacing, 1.6f);

        quest.SetRepairing(true);
        anim.Searching = true;
        const float PerPart = 1.4f;
        ShipQuest.Part part;
        while (!stats.IsDead && (part = quest.NextCarried()) != null)
        {
            float nextClank = 0.1f;
            for (float t = 0; t < PerPart && !stats.IsDead; t += Time.deltaTime)
            {
                RepairProgress = t / PerPart;
                if (t >= nextClank)
                {
                    nextClank += 0.35f;
                    Sfx.Play(Sfx.Rummage, 0.35f);
                    Vector3 hands = transform.position + transform.forward * 0.5f + Vector3.up * 0.65f;
                    Fx.Burst(hands, new Color(1f, 0.7f, 0.25f, 0.05f), new Color(1f, 1f, 0.7f, 0.1f), 6, 2f, 0.025f, 1.2f, 0.35f, 0.05f);
                }
                yield return null;
            }
            if (stats.IsDead) break;
            quest.Install(part);
        }
        RepairProgress = -1f;
        anim.Searching = false;
        quest.SetRepairing(false);
        yield return new WaitForSeconds(0.3f);
        EndAction();
    }

    public bool TryUse(int index)
    {
        if (Busy || Using || stats.IsDead) return false;
        var slot = inventory[index];
        if (slot.Empty)
        {
            Notice?.Invoke("Wähle zuerst etwas aus der Hotbar");
            Sfx.Play(Sfx.Denied, 0.5f);
            return false;
        }
        switch (slot.Data.use)
        {
            case ItemUse.Eat:
                StartCoroutine(EatRoutine(index, slot.Data));
                return true;
            case ItemUse.Bandage:
                if (stats.Health >= stats.maxHealth - 0.5f && stats.PendingHeal <= 0f)
                {
                    Notice?.Invoke("Du bist nicht verletzt");
                    Sfx.Play(Sfx.Denied, 0.5f);
                    return false;
                }
                StartCoroutine(BandageRoutine(index, slot.Data));
                return true;
            case ItemUse.Weapon:
            case ItemUse.Throw:
                if (index != inventory.Selected)
                {
                    if (Inventory.IsHotbar(index)) inventory.Select(index);
                    else Notice?.Invoke(slot.Data.use == ItemUse.Throw ? "Zieh die Granaten in die Hotbar, um sie zu werfen" : "Zieh die Waffe in die Hotbar, um sie zu benutzen");
                }
                else if (slot.Data.use == ItemUse.Throw)
                {
                    Notice?.Invoke("Mit der Maus zielen und mit Linksklick werfen");
                }
                return false;
            case ItemUse.Ammo:
                Notice?.Invoke("Munition wird beim Schießen automatisch verbraucht");
                return false;
            default:
                Notice?.Invoke("Das kann man nicht benutzen");
                Sfx.Play(Sfx.Denied, 0.5f);
                return false;
        }
    }

    /// <summary>Old name kept for tests.</summary>
    public bool TryEat() => TryUse(inventory.Selected);

    IEnumerator EatRoutine(int index, ItemData data)
    {
        Using = true;
        controller.Slowed = true;
        inventory.SelectionLocked = true;
        heldOverride = true;
        ShowHeld(data.id);
        inventory.RemoveOne(index);
        anim.PlayEat();

        float len = anim.EatLength;
        int bites = 0;
        bool swallowed = false;
        Vector3 baseScale = held != null ? held.transform.localScale : Vector3.one;
        for (float t = 0; t < len; t += Time.deltaTime)
        {
            if (bites < BiteAt.Length && t >= BiteAt[bites] * len)
            {
                bites++;
                if (data.drink)
                {
                    Sfx.Play(Sfx.Gulp, 0.7f);
                    if (bites == BiteAt.Length && held != null) held.SetActive(false);
                    continue;
                }
                if (held != null)
                {
                    float left = 1f - bites / (float)BiteAt.Length;
                    held.transform.localScale = baseScale * left;
                    held.SetActive(left > 0.01f);
                }
                Vector3 mouth = Mouth();
                Color c = data.accent;
                Fx.Burst(mouth, new Color(c.r * 0.9f, c.g * 0.9f, c.b * 0.9f, 1f), new Color(0.95f, 0.92f, 0.82f, 1f),
                         7, 1.1f, 0.03f, 0.9f, 0.6f, 0.03f);
                Sfx.Play(Sfx.Crunch, 0.8f);
            }
            if (!swallowed && t >= SwallowAt * len)
            {
                swallowed = true;
                ApplyEffects(data);
            }
            yield return null;
        }

        ShowHeld(ItemId.None);
        heldOverride = false;
        inventory.SelectionLocked = false;
        controller.Slowed = false;
        Using = false;
    }

    IEnumerator BandageRoutine(int index, ItemData data)
    {
        Using = true;
        controller.Slowed = true;
        inventory.SelectionLocked = true;
        heldOverride = true;
        ShowHeld(data.id);
        inventory.RemoveOne(index);
        anim.PlayBandage();
        Sfx.Play(Sfx.Unwrap, 0.6f);

        float len = anim.BandageLength;
        bool done = false, unwrap2 = false;
        Vector3 baseScale = held != null ? held.transform.localScale : Vector3.one;
        for (float t = 0; t < len; t += Time.deltaTime)
        {
            float u = t / len;
            // The roll gets smaller while it is wound around the forearm.
            if (held != null)
                held.transform.localScale = baseScale * Mathf.Lerp(1f, 0.55f, Mathf.InverseLerp(WindFrom, WindTo, u));
            if (!unwrap2 && u > 0.45f)
            {
                unwrap2 = true;
                Sfx.Play(Sfx.Unwrap, 0.5f);
            }
            if (!done && u >= BandageDoneAt)
            {
                done = true;
                ShowHeld(ItemId.None);
                ApplyEffects(data);
            }
            yield return null;
        }

        heldOverride = false;
        inventory.SelectionLocked = false;
        controller.Slowed = false;
        Using = false;
    }

    void ApplyEffects(ItemData data)
    {
        if (data.heal > 0) stats.HealOverTime(data.heal, data.healSeconds);
        if (data.stamina > 0) stats.RestoreStamina(data.stamina);
        if (data.boostSeconds > 0) stats.AddBoost(data.boostSeconds);
        Ate?.Invoke(data);
        Sfx.Play(Sfx.Chime, 0.45f);
        Color c = data.use == ItemUse.Bandage ? new Color(0.55f, 1f, 0.55f) : data.accent;
        Fx.Burst(transform.position + Vector3.up * 1.2f, new Color(c.r, c.g, c.b, 0.25f), new Color(1f, 1f, 1f, 0.3f),
                 14, 1.6f, 0.04f, -0.25f, 1f, 0.3f);
    }

    Vector3 Mouth()
    {
        Vector3 head = anim.Head != null ? anim.Head.position : transform.position + Vector3.up * 1.6f;
        return head + transform.forward * 0.16f + Vector3.up * 0.04f;
    }

    void ShowHeld(ItemId id)
    {
        if (id == heldId && (held != null || id == ItemId.None)) return;
        if (held != null) Destroy(held);
        held = null;
        heldId = id;
        if (id == ItemId.None) return;
        held = Items.AttachToHand(id, anim.HandSocket);
    }

    /// <summary>"EPISCH: Lasergewehr" (just the name for an ordinary gun).</summary>
    static string GunLabel(WeaponState gun, ItemData data)
    {
        if (gun == null || gun.rarity <= Rarity.Common) return gun != null ? gun.Name : data.name;
        return $"{Rarities.Name(gun.rarity).ToUpperInvariant()}: {gun.Name}";
    }

    void AnnounceMod(ItemData data)
    {
        Discovery?.Invoke($"Mod: {data.name} ({Rarities.SlotName(data.modSlot)}) – {WeaponMods.Effect(data)}.  Waffe im Inventar anklicken");
        Sfx.Play(Sfx.Found, 0.5f);
    }

    void AnnounceWear(ItemData data)
    {
        string extra = data.perk != null ? $" · {data.perk}" : "";
        Discovery?.Invoke($"{(data.rare ? "STERNFAHRER-RÜSTUNG" : "Kleidung")}: {data.name}!  Rüstung {data.armor}{extra} – im Inventar (Tab) anziehen");
        Sfx.Play(Sfx.Found, 0.6f);
    }
}
