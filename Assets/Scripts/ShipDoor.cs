using UnityEngine;

// E at the ship's stern door: enter from the ramp, leave from the entrance room.
public class ShipDoor : Interactable
{
    public ShipInterior ship;
    public bool inner;
    public Vector3 promptLocal;

    public override bool Available => ship != null && !ship.Busy && ShipInterior.PlayerInside == inner;
    public override float ExtraReach => inner ? 0.6f : 1.1f;
    public override Vector3 PromptAnchor => ship.World(promptLocal);

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        blocked = false;
        return inner ? "Schiff verlassen" : "Schiff betreten";
    }
}
