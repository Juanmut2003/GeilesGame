using System;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Anything hostile with a health bar (stone creatures, pirates).</summary>
public interface IEnemy
{
    bool Alive { get; }
    float Health { get; }
    float MaxHealth { get; }
    float LastHitTime { get; }
    Vector3 BarAnchor { get; }
    /// <summary>Has its own big bar at the top of the screen instead of one over its head.</summary>
    bool IsBoss { get; }
}

// Shared bookkeeping of all enemies, for the HUD: bars, damage numbers, the kill counter.
public static class Enemies
{
    public static readonly List<IEnemy> All = new List<IEnemy>();
    public static int Kills { get; private set; }
    /// <summary>Enemy, damage, hit point.</summary>
    public static event Action<IEnemy, float, Vector3> Hit;
    /// <summary>Enemy and the word floating up where it fell ("Zerbröckelt!").</summary>
    public static event Action<IEnemy, string> Killed;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    static void ResetStatics()
    {
        All.Clear();
        Kills = 0;
        Hit = null;
        Killed = null;
    }

    public static void ReportHit(IEnemy e, float amount, Vector3 point) => Hit?.Invoke(e, amount, point);

    public static void ReportKill(IEnemy e, string word)
    {
        Kills++;
        Killed?.Invoke(e, word);
    }
}
