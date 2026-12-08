using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.EntityComponents;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.Components;
using VRage.Game.ObjectBuilders.ComponentSystem;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The mod's own bot data, hired and posted through the mod's server (scenario hook): a Guard spawns as HH_Crew on
    /// the HHCrew tree, in one of its tier's models, with the guard's rifle, and walks to its post by itself; a Warden
    /// wears a 200-health suit (HH_CrewHeavy) and the MR-30E, and its owner can't dress it in a 100-health model; an
    /// Engineer carries its welder and a Medic its two medkits, both after their sidearm.
    /// </summary>
    public sealed class CrewWearsTheirTier : ModHookScenario
    {
        private static readonly Vector3I BatteryCell = new Vector3I(-4, 1, 4);

        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 3400), "HHB"))
                yield return w;
            if (!Hooked)
                yield break;
            int watch = DutyWatch();
            var panel = (IMyTerminalBlock)Station.Panel;

            // A Guard: one of its tier's models, the HHCrew tree, its rifle; it walks to its post on its own.
            string guard = Hire(CrewRole.Security, "Gil Guard");
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = panel.EntityId, Watch = watch });
            yield return 10;
            var gil = Body("Gil Guard") as MyCharacter;
            if (!Check(gil != null, "the guard spawned (" + LastReply() + ")"))
                yield break;
            var gilBot = MercenaryBotLives.FindBot(gil.EntityId);
            Check(gilBot != null && gilBot.BotDefinition.Id.SubtypeName == BotSubtypes.Crew && gilBot.BehaviorSubtypeName == "HHCrew",
                "it is " + (gilBot?.BotDefinition.Id.SubtypeName ?? "-") + " on " + (gilBot?.BehaviorSubtypeName ?? "-"));
            var defaults = Settings.Defaults();
            Check(defaults.Tier(CrewRole.Security, 0).Models.Contains(gil.Definition.Name) && Health(gil) == 100, "in one of the Guard's models, 100 health (" + gil.Definition.Name + ", " + Health(gil) + ")");
            Check(Has(gil, "AutomaticRifleItem"), "with the guard's MR-20 (" + Items(gil) + ")");
            long gilIdentity = IdentityOf(gil.EntityId);
            foreach (var w in Walk(() => Events.Any(e => e.EventName == "at-post" && e.IdentityId == gilIdentity), 1500))
                yield return w;
            Check(Events.Any(e => e.EventName == "at-post" && e.IdentityId == gilIdentity), "and walked from the kit to its post by itself (frame " + Frame + ")");

            // A Warden: a 200-health suit, and no lighter model. The kit lets one crew member appear every 2 s.
            yield return 130;
            string warden = Hire(CrewRole.Security, "Wanda Warden", 2);
            Mark();
            Send(new Request { Kind = RequestKind.SetAppearance, CrewId = warden, Model = "Default_Astronaut" });
            yield return 5;
            Check(Logged("Reply: Wanda Warden's tier wears models with 151 health or more; Default_Astronaut has 100."), "a Warden can't be dressed in a 100-health model (" + LastReply() + ")");
            Send(new Request { Kind = RequestKind.Assign, CrewId = warden, BlockId = Station.Assembler.EntityId, Watch = watch });
            yield return 10;
            var wanda = Body("Wanda Warden") as MyCharacter;
            if (Check(wanda != null, "the warden spawned (" + LastReply() + ")"))
            {
                Check(MercenaryBotLives.FindBot(wanda.EntityId)?.BotDefinition.Id.SubtypeName == BotSubtypes.Heavy, "as HH_CrewHeavy");
                Check(defaults.Tier(CrewRole.Security, 2).Models.Contains(wanda.Definition.Name) && Health(wanda) == 200, "in one of the Warden's suits, 200 health (" + wanda.Definition.Name + ", " + Health(wanda) + ")");
                Check(Has(wanda, "UltimateAutomaticRifleItem"), "carrying the MR-30E (" + Items(wanda) + ")");
            }

            // Support roles get their tools after their sidearm. The kit lets one crew member appear every 2 s.
            yield return 130;
            string engineer = Hire(CrewRole.Engineer, "Ed Welder");
            var battery = Station.Grid.GetCubeBlock(BatteryCell)?.FatBlock as IMyTerminalBlock;
            Send(new Request { Kind = RequestKind.Assign, CrewId = engineer, BlockId = battery.EntityId, Watch = watch });
            yield return 10;
            var ed = Body("Ed Welder") as MyCharacter;
            if (Check(ed != null, "the engineer spawned at the battery's grid (" + LastReply() + ")"))
            {
                Check(Has(ed, "WelderItem") && Has(ed, "SemiAutoPistolItem"), "with its welder and a pistol (" + Items(ed) + ")");
                Check(Index(ed, "SemiAutoPistolItem") < Index(ed, "WelderItem"), "the gun first, so the bot fights with it");
                Check(defaults.Tier(CrewRole.Engineer, 0).Models.Contains(ed.Definition.Name), "in one of the Engineer's models (" + ed.Definition.Name + ")");
            }

            yield return 130;
            string medic = Hire(CrewRole.Medic, "Meg Medic");
            Send(new Request { Kind = RequestKind.Assign, CrewId = medic, BlockId = Kit.EntityId, Watch = watch });
            yield return 10;
            var meg = Body("Meg Medic") as MyCharacter;
            if (Check(meg != null, "the medic spawned (" + LastReply() + ")"))
                Check(Count(meg, "Medkit") == 2, "with the Orderly's two medkits (" + Items(meg) + ")");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0 && GameLogLines("could not carry").Count == 0, "the mod logged no errors and every tool fitted");
        }

        internal static float Health(MyCharacter c)
        {
            return c.StatComp?.Health?.MaxValue ?? -1;
        }

        private static bool Has(MyCharacter c, string subtype)
        {
            return Index(c, subtype) >= 0;
        }

        private static int Index(MyCharacter c, string subtype)
        {
            var items = c.GetInventory().GetItems();
            for (int i = 0; i < items.Count; i++)
            {
                if (items[i].Content.SubtypeName == subtype)
                    return i;
            }

            return -1;
        }

        private static int Count(MyCharacter c, string subtype)
        {
            return (int)c.GetInventory().GetItems().Where(i => i.Content.SubtypeName == subtype).Sum(i => (double)i.Amount);
        }

        private static string Items(MyCharacter c)
        {
            return string.Join(", ", c.GetInventory().GetItems().Select(i => i.Content.SubtypeName + " x" + i.Amount));
        }
    }

    /// <summary>
    /// Crew wear their tier's vanilla skin (a Guard: Policeman) through the NPC skin component: on an NPC suit through
    /// its own, on a Male character variety face through one the mod adds, which the game rebuilds from the saved
    /// character (as at world load and on clients); a More engineer suit keeps its own look; a helmetless model is
    /// refused. Needs Run-Scenarios' Workshop mods 2028943594, 2198705862 and 2189492499.
    /// </summary>
    public sealed class CrewWearsSkins : ModHookScenario
    {
        private static readonly string[] Policeman = { "Policeman_Suit", "Policeman_Helmet", "Policeman_Gloves", "Policeman_Boots" };

        public override int MaxFrames => 3400;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpHooked(new Vector3D(5000, 0, 3800), "HHS"))
                yield return w;
            if (!Hooked)
                yield break;
            foreach (var model in new[] { "Male Astronaut 1", "Combat Engineer", "Astronaut_Nosuit" })
            {
                if (!Check(Loaded(model), "the Workshop model " + model + " is loaded (Run-Scenarios passes the mods)"))
                    yield break;
            }

            int watch = DutyWatch();

            // A Guard as hired: a rolled model and the Policeman skin.
            string guard = Hire(CrewRole.Security, "Pol Guard");
            Send(new Request { Kind = RequestKind.Assign, CrewId = guard, BlockId = ((IMyTerminalBlock)Station.Panel).EntityId, Watch = watch });
            yield return 10;
            var pol = Body("Pol Guard") as MyCharacter;
            if (Check(pol != null, "the guard spawned (" + LastReply() + ")"))
            {
                var tier = Settings.Defaults().Tier(CrewRole.Security, 0);
                Check(tier.Models.Contains(pol.Definition.Name), "in one of the Guard's models (" + pol.Definition.Name + ")");
                Check(Wears(pol, Policeman), "wearing the Policeman skin (" + Skins(pol) + ")");
            }

            // A variety face takes the skin through a component the mod adds, and it survives a rebuild.
            yield return 130;
            string face = Hire(CrewRole.Security, "Vic Variety");
            Send(new Request { Kind = RequestKind.SetAppearance, CrewId = face, Model = "Male Astronaut 1" });
            yield return 5;
            Send(new Request { Kind = RequestKind.Assign, CrewId = face, BlockId = Station.Assembler.EntityId, Watch = watch });
            yield return 10;
            var vic = Body("Vic Variety") as MyCharacter;
            if (Check(vic != null, "the variety guard spawned (" + LastReply() + ")"))
            {
                Check(vic.Definition.Name == "Male Astronaut 1", "as Male Astronaut 1 (" + vic.Definition.Name + ")");
                Check(Wears(vic, Policeman), "wearing the Policeman skin through the added component (" + Skins(vic) + ")");
                yield return 2;
                Check(Rebuilt(vic), "and the saved character rebuilds the component with its skin (world load, clients)");
            }

            // A More engineer suit keeps its own look.
            yield return 130;
            string warden = Hire(CrewRole.Security, "Cal Combat", 2);
            Mark();
            Send(new Request { Kind = RequestKind.SetAppearance, CrewId = warden, Model = "Combat Engineer" });
            yield return 5;
            var battery = Station.Grid.GetCubeBlock(new Vector3I(-4, 1, 4))?.FatBlock as IMyTerminalBlock;
            Send(new Request { Kind = RequestKind.Assign, CrewId = warden, BlockId = battery.EntityId, Watch = watch });
            yield return 10;
            var cal = Body("Cal Combat") as MyCharacter;
            if (Check(cal != null, "the Warden spawned (" + LastReply() + ")"))
            {
                Check(cal.Definition.Name == "Combat Engineer" && CrewWearsTheirTier.Health(cal) == 200, "as the Combat Engineer with 200 health (" + cal.Definition.Name + ", " + CrewWearsTheirTier.Health(cal) + ")");
                Check(!cal.Components.Has<MyNpcAssetModifierComponent>() && !Logged("could not wear"), "keeping its own look, silently (" + Skins(cal) + ")");
            }

            // A helmetless model is allowed (Phase 16), with a note. It appears only where there is air to breathe, so on
            // this station in vacuum it takes its post and stays on standby.
            yield return 130;
            string bare = Hire(CrewRole.Security, "Nia Nosuit");
            Mark();
            Send(new Request { Kind = RequestKind.SetAppearance, CrewId = bare, Model = "Astronaut_Nosuit" });
            yield return 5;
            Check(Logged("has no helmet: Nia Nosuit needs breathable air"), "a helmetless model is allowed, with a note (" + LastReply() + ")");
            Mark();
            Send(new Request { Kind = RequestKind.Assign, CrewId = bare, BlockId = Station.Cargo.EntityId, Watch = watch });
            yield return 10;
            Check(Logged("takes the post") && Logged("stay on standby until it's breathable"), "posted in vacuum, it takes the post and stays on standby (" + LastReply() + ")");
            Check(Body("Nia Nosuit") == null, "no body appeared in the vacuum");
            Check(GameLogLines("[Hired Hands] ERROR").Count == 0 && GameLogLines("could not wear").Count == 0, "the mod logged no errors and every skin went on");
        }

        private static bool Loaded(string model)
        {
            foreach (var c in MyDefinitionManager.Static.Characters)
            {
                if (c != null && c.Name == model)
                    return true;
            }

            return false;
        }

        private static List<string> Ids(MyCharacter c)
        {
            MyNpcAssetModifierComponent skins;
            var list = new List<string>();
            if (c.Components.TryGet(out skins) && skins.AssetModifiers != null)
            {
                foreach (var id in skins.AssetModifiers)
                    list.Add(id.SubtypeName);
            }

            return list;
        }

        private static bool Wears(MyCharacter c, string[] parts)
        {
            var ids = Ids(c);
            return parts.All(ids.Contains);
        }

        private static string Skins(MyCharacter c)
        {
            var ids = Ids(c);
            if (ids.Count > 0)
                return string.Join(", ", ids);
            return c.Components.Has<MyNpcAssetModifierComponent>() ? "component, no skin" : "no skin component";
        }

        /// <summary>
        /// Whether the game would rebuild the body's skin component from its saved state, as a save loads or a client
        /// receives the character (MyComponentContainerExtension.InitComponents): a saved component its container
        /// definition doesn't list is created only when the component factory knows its type and a component
        /// definition exists under its saved subtype (empty reads as "Default"); the new component then deserializes
        /// the saved skin list. Running InitComponents itself needs a replicated entity (the component hooks into
        /// replication when added), so this checks each condition it tests.
        /// </summary>
        private bool Rebuilt(MyCharacter c)
        {
            var saved = c.GetObjectBuilder(true) as MyObjectBuilder_Character;
            if (saved == null || saved.ComponentContainer == null)
                return false;
            Log("saved components: " + string.Join(", ", saved.ComponentContainer.Components.Select(d => d.Component.TypeId.ToString().Replace("MyObjectBuilder_", string.Empty) + "/" + d.Component.SubtypeName)));
            var data = saved.ComponentContainer.Components.Select(d => d.Component).OfType<MyObjectBuilder_NpcAssetModifierComponent>().FirstOrDefault();
            if (!Check(data != null, "the saved character carries the skin component"))
                return false;
            Check(data.AssetModifiers != null && Policeman.All(p => data.AssetModifiers.Any(i => i.SubtypeName == p)),
                "with its skin list (" + (data.AssetModifiers == null ? "none" : string.Join(", ", data.AssetModifiers.Select(i => i.SubtypeName))) + ")");
            var subtype = VRage.Utils.MyStringHash.GetOrCompute(string.IsNullOrEmpty(data.SubtypeName) ? "Default" : data.SubtypeName);
            Check(MyComponentFactory.Static.TryGetCreatedInstanceType(data.TypeId) == typeof(MyNpcAssetModifierComponent), "the component factory creates it from its saved type");
            MyComponentDefinitionBase definition;
            return Check(MyDefinitionManager.Static.TryGetEntityComponentDefinition(new MyDefinitionId(data.TypeId, subtype), out definition),
                "and the mod's component definition resolves under the saved subtype (" + subtype + ")");
        }
    }
}
