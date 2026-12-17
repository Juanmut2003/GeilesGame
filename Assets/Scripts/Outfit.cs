using System.Collections.Generic;
using UnityEngine;

// Dresses a cowboy model after the inventory's clothing slots. The model carries one skinned mesh per piece
// ("Wear_Hat", "Wear_PlateVest", ...) on the same rig; "Wear_Body" (head, shirt, vest, pack and the long johns
// and socks underneath) is always shown. The player's copy also switches the star helmet's head lamp.
public class Outfit : MonoBehaviour
{
    Inventory inventory;
    readonly Dictionary<string, Renderer> pieces = new Dictionary<string, Renderer>();
    Transform head;
    Light lamp;
    bool lampAllowed;

    public static Outfit Attach(GameObject model, Inventory inventory, bool headLamp)
    {
        var o = model.AddComponent<Outfit>();
        o.inventory = inventory;
        o.lampAllowed = headLamp;
        foreach (var r in model.GetComponentsInChildren<Renderer>(true))
            if (r.name.StartsWith("Wear_") && r.name != "Wear_Body")
                o.pieces[r.name.Substring(5)] = r;
        foreach (var t in model.GetComponentsInChildren<Transform>(true))
            if (t.name == "Head") o.head = t;
        inventory.Changed += o.Refresh;
        o.Refresh();
        return o;
    }

    void OnDestroy()
    {
        if (inventory != null) inventory.Changed -= Refresh;
    }

    public void Refresh()
    {
        var worn = new HashSet<string>();
        foreach (var d in inventory.WornItems)
            if (d.wearModel != null) worn.Add(d.wearModel);
        foreach (var kv in pieces) kv.Value.enabled = worn.Contains(kv.Key);
    }

    /// <summary>Which pieces are shown right now (for tests).</summary>
    public IEnumerable<string> Shown
    {
        get
        {
            foreach (var kv in pieces)
                if (kv.Value.enabled) yield return kv.Key;
        }
    }

    void LateUpdate()
    {
        if (!lampAllowed || head == null) return;
        bool on = inventory.HeadLamp && Dungeon.PlayerInside;
        if (on && lamp == null)
        {
            lamp = new GameObject("HeadLamp").AddComponent<Light>();
            lamp.type = LightType.Spot;
            lamp.color = new Color(1f, 0.92f, 0.72f);
            lamp.range = 17f;
            lamp.spotAngle = 62f;
            lamp.intensity = 1.7f;
            lamp.shadows = LightShadows.None;
        }
        if (lamp == null) return;
        lamp.enabled = on;
        if (!on) return;
        // Follows the head (it turns with aiming and walking), shining ahead and a little down.
        Vector3 fwd = transform.forward;
        lamp.transform.position = head.position + Vector3.up * 0.12f + fwd * 0.18f;
        lamp.transform.rotation = Quaternion.LookRotation(fwd - Vector3.up * 0.32f);
    }
}
