using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using VRage.Game;
using VRage.ObjectBuilders;

namespace Shared.Crew;

/// <summary>
/// The hand tools the game has loaded (mod compatibility, 2026-12-09). The mod already swaps a tier's tool that isn't
/// loaded for one of the same kind (<see cref="ToolChoice"/>); this covers an assignment that names none, with the
/// loaded tool of the kind at the tier's place by speed, instead of a fixed list of vanilla names.
/// </summary>
internal static class CrewTools
{
    public const string Welder = "Welder";

    public const string Grinder = "AngleGrinder";

    /// <summary>The usual number of tiers a role has (the defaults' three).</summary>
    private const int Tiers = 3;

    private static List<ToolCandidate> loaded;

    public static void Clear() => loaded = null;

    /// <summary>The tool an assignment names, else the loaded tool of <paramref name="kind"/> for its tier.</summary>
    public static MyDefinitionId Tool(string named, string kind, int tier)
    {
        string subtype = !string.IsNullOrEmpty(named) ? named : ToolChoice.Pick(string.Empty, kind, tier, Tiers, Loaded()) ?? string.Empty;
        return new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), subtype);
    }

    private static List<ToolCandidate> Loaded()
    {
        if (loaded != null)
            return loaded;
        loaded = new List<ToolCandidate>();
        foreach (var d in MyDefinitionManager.Static.GetAllDefinitions())
        {
            if (d is not MyPhysicalItemDefinition item || item.Id.TypeId != typeof(MyObjectBuilder_PhysicalGunObject) || !item.Public || !item.Enabled
                || MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(item.Id) is not MyEngineerToolBaseDefinition hand)
                continue;
            string kind = hand.Id.TypeId.ToString().Replace("MyObjectBuilder_", string.Empty).Replace("Definition", string.Empty);
            loaded.Add(new ToolCandidate { Subtype = item.Id.SubtypeName, Kind = kind, Speed = hand.SpeedMultiplier });
        }

        return loaded;
    }
}
