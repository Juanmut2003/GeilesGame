using System.Collections.Generic;
using UnityEngine;

// Anything the player can use with E: things to pick up, crates to search.
public abstract class Interactable : MonoBehaviour
{
    public static readonly List<Interactable> All = new List<Interactable>();

    public abstract bool Available { get; }

    /// <summary>Extra distance on top of the player's reach (big objects are used from further away).</summary>
    public virtual float ExtraReach => 0f;

    /// <summary>World point above which the E prompt floats.</summary>
    public virtual Vector3 PromptAnchor => transform.position + Vector3.up * 0.55f;

    /// <summary>Text for the E prompt; blocked = shown in red because it can't be done right now.</summary>
    public abstract string PromptLabel(Inventory inventory, out bool blocked);

    /// <summary>E on this thing; return true if it did something (the built-in kinds are handled by PlayerInteraction).</summary>
    public virtual bool Use(PlayerInteraction who) => false;

    protected bool targeted;
    public virtual void SetTargeted(bool value) => targeted = value;

    protected virtual void OnEnable() => All.Add(this);
    protected virtual void OnDisable() => All.Remove(this);
}
