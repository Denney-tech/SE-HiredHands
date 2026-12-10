using System;
using System.Collections.Generic;
using System.Linq;
using Sandbox.Definitions;
using Sandbox.Game.EntityComponents;
using Shared.Plugin;
using VRage.Game;
using VRage.Game.ObjectBuilders.ComponentSystem;

namespace Shared.Crew;

/// <summary>
/// The armoured crew suits' stats follow the player's (mod compatibility, 2026-12-09). HH_Suit uses the player's
/// Default_Astronaut stat component itself, but HH_Armored and HH_Heavy use our HH_Survival150/200, copies of vanilla's
/// made by Build-BotData.py. A mod that changes the player's stats (iSurvival) would leave those two with a Food stat no
/// food raises any more. As the session loads (definitions in, no entities yet), both are rebuilt from whatever the
/// player's component is then, with only its Health stat swapped for HH_Health150/200.
/// </summary>
internal static class CrewStats
{
    private static readonly MyDefinitionId Player = new(typeof(MyObjectBuilder_CharacterStatComponent), "Default_Astronaut");

    private static readonly string[] Ours = { "HH_Survival150", "HH_Survival200" };

    public static void FollowPlayer()
    {
        try
        {
            var definitions = MyDefinitionManager.Static;
            if (definitions == null || !definitions.TryGetEntityComponentDefinition(Player, out var p) || p is not MyEntityStatComponentDefinition player)
                return;
            foreach (string subtype in Ours)
            {
                var id = new MyDefinitionId(typeof(MyObjectBuilder_CharacterStatComponent), subtype);
                if (!definitions.TryGetEntityComponentDefinition(id, out var c) || c is not MyEntityStatComponentDefinition ours)
                    continue;
                var health = ours.Stats.FirstOrDefault(s => s.SubtypeName.StartsWith("HH_Health", StringComparison.Ordinal));
                if (health.TypeId.IsNull)
                    continue;
                var stats = player.Stats.Select(s => IsHealth(definitions, s) ? health : s).ToList();
                if (stats.SequenceEqual(ours.Stats) && player.Scripts.SequenceEqual(ours.Scripts))
                    continue;
                ours.Stats = stats;
                ours.Scripts = new List<string>(player.Scripts);
                Common.Logger.Info($"{subtype} now follows the player's stats: {string.Join(", ", stats.Select(s => s.SubtypeName))}.");
            }
        }
        catch (Exception e)
        {
            Common.Logger.Warning($"Rebuilding the crew suits' stats from the player's failed: {e.Message}");
        }
    }

    private static bool IsHealth(MyDefinitionManager definitions, MyDefinitionId stat)
    {
        return definitions.TryGetDefinition(stat, out MyEntityStatDefinition d) && d.Name == "Health";
    }
}
