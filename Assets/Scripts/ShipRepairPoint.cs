using UnityEngine;

// The spot at the foot of the ship's ramp where spare parts are built in with E.
public class ShipRepairPoint : Interactable
{
    public ShipQuest quest;

    public override bool Available => quest != null && !quest.Repaired && quest.InstalledCount < quest.Total;
    public override float ExtraReach => 1.1f;
    public override Vector3 PromptAnchor => transform.position + Vector3.up * 1.6f;

    public override string PromptLabel(Inventory inventory, out bool blocked)
    {
        int carried = quest.CarriedCount;
        blocked = carried == 0;
        if (carried == 0)
            return $"Schiff reparieren  ({quest.InstalledCount}/{quest.Total})  – dir fehlen Teile";
        return carried == 1 ? $"{quest.NextCarried().Data.name} einbauen" : $"{carried} Teile einbauen";
    }
}
