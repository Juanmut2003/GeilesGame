using System;
using System.Collections.Generic;
using UnityEngine;

// Quest progress beyond the ship repair: the trip to the stars (main quest, second stage) and Fenn's side quest
// against the pirates. The HUD tracker, the map markers and Fenn's dialog all read from here.
public static class Quests
{
    public enum MainStage { RepairShip, OpenStarMap, Travel, Done }
    public enum PirateState { None, Active, Done }

    public static PirateState Pirates { get; private set; }
    public static bool MetFenn { get; private set; }
    public static bool StarMapOpened { get; private set; }
    public static bool Traveled { get; private set; }
    public static string LastTrip { get; private set; }
    public static event Action Changed;
    /// <summary>Good news for a banner.</summary>
    public static event Action<string> Announce;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Pirates = PirateState.None;
        MetFenn = StarMapOpened = Traveled = false;
        LastTrip = null;
        Changed = null;
        Announce = null;
    }

    public static bool ShipRepaired => ShipQuest.Instance != null && ShipQuest.Instance.Repaired;

    public static MainStage Main =>
        !ShipRepaired ? MainStage.RepairShip : Traveled ? MainStage.Done : StarMapOpened ? MainStage.Travel : MainStage.OpenStarMap;

    /// <summary>Eisenbart is beaten and Fenn is waiting to say thanks (asked or not).</summary>
    public static bool FennWaiting => Pirates != PirateState.Done && Dungeon.CaptainBeaten;
    /// <summary>Fenn has something new to say: a quest to give or a reward to hand over.</summary>
    public static bool FennHasNews => Pirates == PirateState.None || FennWaiting;

    public static void MeetFenn()
    {
        if (MetFenn) return;
        MetFenn = true;
        Changed?.Invoke();
    }

    public static void AcceptPirates()
    {
        if (Pirates != PirateState.None) return;
        Pirates = PirateState.Active;
        Announce?.Invoke("Neuer Nebenauftrag: Piratenplage  –  besiege Käpt'n Eisenbart");
        Sfx.Play(Sfx.Chime, 0.45f);
        Changed?.Invoke();
    }

    public static void FinishPirates()
    {
        if (Pirates == PirateState.Done) return;
        Pirates = PirateState.Done;
        Changed?.Invoke();
    }

    public static void OpenedStarMap()
    {
        if (StarMapOpened || !ShipRepaired) return;
        StarMapOpened = true;
        Changed?.Invoke();
    }

    public static void Arrived(string planet)
    {
        LastTrip = planet;
        StarTravel.Visit(planet);
        if (!Traveled)
        {
            Traveled = true;
            Announce?.Invoke($"Auftrag erfüllt: Erste Reise zu den Sternen  –  {planet} entdeckt!");
            Sfx.Play(Sfx.Fanfare, 0.5f);
        }
        Changed?.Invoke();
    }

    public static void CaptainDefeated()
    {
        if (Pirates == PirateState.Active)
            Announce?.Invoke("Eisenbart ist erledigt!  Kehre zu Fenn am See zurück");
        Changed?.Invoke();
    }
}

/// <summary>Trips with the ship. The planets themselves are not built yet: a trip ends in orbit and the ship
/// flies home. Future planet scenes can hook into Arrived.</summary>
public static class StarTravel
{
    public static readonly HashSet<string> Visited = new HashSet<string>();
    public static event Action<string> Arrived;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        Visited.Clear();
        Arrived = null;
    }

    public static void Visit(string planet)
    {
        Visited.Add(planet);
        Arrived?.Invoke(planet);
    }
}
