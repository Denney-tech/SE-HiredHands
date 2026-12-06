using System.Collections.Generic;
using HiredHands.Core;

namespace Shared.Crew;

/// <summary>
/// The assignments the mod has published, keyed by the bot's identity, and the reports each bot has sent since its
/// assignment last changed. Written by <see cref="ModLink"/> from mod messages and read by the bot actions; both run
/// on the game thread.
/// </summary>
public static class CrewRegistry
{
    private static readonly Dictionary<long, Assignment> Assignments = new();

    private static readonly Dictionary<long, HashSet<string>> Reported = new();

    public static int Count => Assignments.Count;

    /// <summary>Which technician works on which block.</summary>
    public static BlockReservations Reservations { get; } = new();

    /// <summary>Projectors whose projections engineers are ordered to weld (the mod's <see cref="WeldOrders"/>).</summary>
    public static HashSet<long> WeldOrders { get; } = new();

    /// <summary>Every identity used for crew: the mod's <see cref="HiredHands.Core.CrewIdentities"/> and each assigned
    /// identity. The ownership pass touches only these.</summary>
    public static HashSet<long> CrewIdentities { get; } = new();

    /// <summary>Blocks crew placed from a projection that may still be unfinished: grid id and cell, with when they
    /// were placed. No engineer places another while one is unfinished and nobody works on it.</summary>
    public static Dictionary<(long GridId, VRageMath.Vector3I Cell), double> Placed { get; } = new();

    /// <summary>Which blocks have been low since when, for every quartermaster.</summary>
    public static SupplyWatch SupplyWatch { get; } = new();

    /// <summary>Players who asked for supplies (the mod's <c>/hh supply</c>).</summary>
    public static SupplyRequests SupplyRequests { get; } = new();

    /// <summary>Patients a medic just gave a medkit, until it has worked.</summary>
    public static Treatments Treatments { get; } = new();

    public static Assignment Get(long identityId)
    {
        return Assignments.TryGetValue(identityId, out var a) ? a : null;
    }

    public static void Set(Assignment assignment)
    {
        Assignments[assignment.IdentityId] = assignment;
        Reported.Remove(assignment.IdentityId);
        CrewIdentities.Add(assignment.IdentityId);
    }

    public static void Remove(long identityId)
    {
        Assignments.Remove(identityId);
        Reported.Remove(identityId);
        Reservations.Release(identityId);
    }

    public static void Clear()
    {
        Assignments.Clear();
        Reported.Clear();
        Reservations.Clear();
        WeldOrders.Clear();
        CrewIdentities.Clear();
        Placed.Clear();
        SupplyWatch.Clear();
        SupplyRequests.Clear();
        Treatments.Clear();
    }

    /// <summary>All current assignments.</summary>
    public static IEnumerable<Assignment> All => Assignments.Values;

    /// <summary>Lets the bot report everything again, as after an assignment change; used after a teleport.</summary>
    public static void ClearReports(long identityId)
    {
        Reported.Remove(identityId);
    }

    /// <summary>True the first time this bot reports <paramref name="name"/> since its assignment last changed or it was
    /// teleported.</summary>
    public static bool MarkReported(long identityId, string name)
    {
        if (!Reported.TryGetValue(identityId, out var names))
            Reported[identityId] = names = new HashSet<string>();
        return names.Add(name);
    }

    /// <summary>Lets reports starting with <paramref name="prefix"/> go out again (the trouble was fixed).</summary>
    public static void ForgetReports(long identityId, string prefix)
    {
        if (Reported.TryGetValue(identityId, out var names))
            names.RemoveWhere(n => n.StartsWith(prefix, System.StringComparison.Ordinal));
    }
}
