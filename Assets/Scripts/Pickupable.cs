using System.Collections;
using UnityEngine;

// Something in the world the player can pick up with E. Hides when collected and grows back later.
public class Pickupable : Interactable
{
    public ItemId item;
    public int amount = 3;
    /// <summary>A dropped gun: its rarity and mods.</summary>
    public WeaponState gun;
    public float regrowSeconds = 120f;
    /// <summary>Quest items: gone for good once taken.</summary>
    public bool permanent;

    bool available = true;
    public override bool Available => available;
    public ItemData Data => Items.Get(item);

    Vector3 baseScale;
    float highlight;
    Renderer[] renderers;

    void Awake()
    {
        baseScale = transform.localScale;
        renderers = GetComponentsInChildren<Renderer>();
    }

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = inventory.SpaceFor(item) == 0;
        return blocked ? "Kein Platz im Inventar" : $"{Data.name} aufheben" + (amount > 1 ? $"  ×{amount}" : "");
    }

    public void Collect()
    {
        if (!available) return;
        available = false;
        targeted = false;
        StartCoroutine(CollectAndRegrow());
    }

    IEnumerator CollectAndRegrow()
    {
        for (float t = 0; t < 0.12f; t += Time.deltaTime)
        {
            transform.localScale = baseScale * (1f - t / 0.12f);
            yield return null;
        }
        SetVisible(false);
        if (permanent)
        {
            Destroy(gameObject);
            yield break;
        }

        yield return new WaitForSeconds(regrowSeconds);
        // Don't pop up right next to the player.
        var player = FindObjectOfType<PlayerController>();
        while (player != null && (player.transform.position - transform.position).sqrMagnitude < 16f)
            yield return new WaitForSeconds(2f);

        SetVisible(true);
        for (float t = 0; t < 0.8f; t += Time.deltaTime)
        {
            float u = t / 0.8f;
            float overshoot = 1f + Mathf.Sin(u * Mathf.PI) * 0.25f * (1f - u);
            transform.localScale = baseScale * Mathf.SmoothStep(0, 1, u) * overshoot;
            yield return null;
        }
        transform.localScale = baseScale;
        available = true;
    }

    void SetVisible(bool visible)
    {
        foreach (var r in renderers) r.enabled = visible;
    }

    void Update()
    {
        if (!available) return;
        highlight = Mathf.MoveTowards(highlight, targeted ? 1f : 0f, Time.deltaTime * 5f);
        if (highlight > 0f)
            transform.localScale = baseScale * (1f + highlight * (0.08f + 0.05f * Mathf.Sin(Time.time * 7f)));
        else
            transform.localScale = baseScale;
    }
}
