using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using SEOfflineServer;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>Damage and parts helpers for the engineer scenarios (survival: the run sets GameMode=Survival).</summary>
    public abstract class EngineerScenario : StationScenario
    {
        protected static readonly MyDefinitionId SteelPlate = new MyDefinitionId(typeof(MyObjectBuilder_Component), "SteelPlate");

        protected static readonly MyDefinitionId Welder = new MyDefinitionId(typeof(MyObjectBuilder_PhysicalGunObject), "WelderItem");

        /// <summary>A floor block between the bot's spawn point and its post.</summary>
        protected static readonly Vector3I DamagedCell = new Vector3I(2, 0, 1);

        protected MySlimBlock Damaged => Station.Grid.GetCubeBlock(DamagedCell);

        protected void GiveWelder()
        {
            Give(new MyObjectBuilder_PhysicalGunObject { SubtypeName = Welder.SubtypeName }, 1);
        }

        protected void GivePlates(int amount)
        {
            Give(new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName }, amount);
        }

        /// <summary>Shoots the block down to <paramref name="fraction"/> of its integrity, the way gunfire does.</summary>
        protected void Damage(float fraction)
        {
            var block = Damaged;
            block.DoDamage(block.MaxIntegrity * (1 - fraction), MyStringHash.GetOrCompute("Bullet"), true, null, 0);
        }

        protected Dictionary<string, int> Missing()
        {
            var missing = new Dictionary<string, int>();
            Damaged.GetMissingComponents(missing);
            return missing;
        }

        protected string Describe()
        {
            var b = Damaged;
            var missing = Missing();
            return "integrity " + (b.Integrity / b.MaxIntegrity).ToString("P0") + ", missing " +
                (missing.Count == 0 ? "nothing" : string.Join(", ", missing.Select(kv => kv.Key + " x" + kv.Value)));
        }
    }

    /// <summary>
    /// An engineer with a hand welder and steel plates repairs a damaged floor block on its grid: it walks within the
    /// welder's reach, welds with its own welder, uses its own plates, reports "repaired", then goes back to its post.
    /// </summary>
    public sealed class EngineerWeldsDamagedBlock : EngineerScenario
    {
        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 600), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            GivePlates(20);
            Damage(0.3f);
            yield return 1;
            Check(!Damaged.IsFullIntegrity, "the floor block is damaged: " + Describe());
            int platesBefore = Count(SteelPlate);
            bool needsPlates = Missing().ContainsKey(SteelPlate.SubtypeName);

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("repaired"), 3000))
                yield return w;
            if (!Check(Has("repaired"), "the engineer reported the block repaired (frame " + Frame + ")"))
            {
                Log("block: " + Describe() + "; reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                if (Character.IsDead || Character.MarkedForClose)
                    Log("the bot is dead");
                else
                    Log("holding " + (Character.CurrentWeapon?.DefinitionId.SubtypeName ?? "nothing") + ", " + Count(SteelPlate) + " plates");
                yield break;
            }

            Check(Damaged.IsFullIntegrity && !Damaged.HasDeformation, "the block is whole again: " + Describe());
            var welderHand = MyDefinitionManager.Static.TryGetHandItemForPhysicalItem(Welder)?.Id;
            Check(Character.CurrentWeapon != null && Character.CurrentWeapon.DefinitionId == welderHand, "it used its hand welder");
            if (needsPlates)
                Check(Count(SteelPlate) < platesBefore, "it used its own steel plates (" + platesBefore + " -> " + Count(SteelPlate) + ")");
            else
                Log("the damage destroyed no plates, so none were needed");

            foreach (var w in Walk(() => Has("at-post"), 1200))
                yield return w;
            Check(Has("at-post"), "with nothing left to repair it went back to its post");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// An engineer with a welder but no plates walks to the station's cargo, takes the plates the block needs from
    /// within reach ("fetched"), then repairs the block with them, all on foot.
    /// </summary>
    public sealed class EngineerFetchesParts : EngineerScenario
    {
        public override int MaxFrames => 5000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 1200), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            Station.Cargo.GetInventory(0).AddItems(20, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            Damage(0.3f);
            yield return 1;
            int needed;
            Missing().TryGetValue(SteelPlate.SubtypeName, out needed);
            if (!Check(needed > 0, "the damage destroyed steel plates: " + Describe()))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("repaired"), 3500))
                yield return w;
            var fetched = Find("fetched");
            Check(fetched != null && fetched.Detail.Contains("SteelPlate x" + needed), "it fetched the " + needed + " plates from the cargo (" + (fetched?.Detail ?? "no report") + ")");
            if (!Check(Has("repaired"), "then repaired the block (frame " + Frame + ")"))
            {
                Log("block: " + Describe() + "; reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                yield break;
            }

            Check(Damaged.IsFullIntegrity, "the block is whole again: " + Describe());
            Check(CargoCount(SteelPlate) == 20 - needed, "the cargo gave exactly what was needed (" + CargoCount(SteelPlate) + " left)");
            Check(LargestStep < 1.0, "it moved on foot: largest jump between samples " + LargestStep.ToString("0.00") + " m");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// An engineer with a welder, an empty cargo and a basic assembler with nothing to build from: it walks to the
    /// assembler and queues the missing plates ("queued"), reports "out-of-parts", and never queues them twice.
    /// </summary>
    public sealed class EngineerQueuesParts : EngineerScenario
    {
        public override int MaxFrames => 4000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 1400), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            Damage(0.2f);
            yield return 1;
            int needed;
            Missing().TryGetValue(SteelPlate.SubtypeName, out needed);
            if (!Check(needed > 0, "the damage destroyed steel plates: " + Describe()))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("queued"), 2400))
                yield return w;
            var queued = Find("queued");
            if (!Check(queued != null, "the engineer queued the parts (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                yield break;
            }

            Check(queued.Detail.Contains("SteelPlate x" + needed) && queued.Detail.Contains(Station.Assembler.DisplayNameText), "what was missing, at the assembler: " + queued.Detail);
            Check(QueuedPlates() == needed, "the assembler's queue holds " + QueuedPlates() + " plates");
            // The plugin queues from within a player's reach (5 m from the head); the sample comes up to 5 frames later.
            Check(HeadDistanceTo(Station.Assembler) < 5.5, "it queued them standing at the assembler (" + HeadDistanceTo(Station.Assembler).ToString("0.0") + " m)");

            foreach (var w in Walk(() => Has("out-of-parts"), 600))
                yield return w;
            Check(Has("out-of-parts"), "then it reported it is out of parts");
            Check(Events.FindIndex(e => e.EventName == "queued") < Events.FindIndex(e => e.EventName == "out-of-parts"), "only after queueing: " + string.Join(", ", Events.ConvertAll(e => e.EventName)));
            yield return 300;
            Check(QueuedPlates() == needed, "and did not queue them again (" + QueuedPlates() + ")");
            Check(!Has("teleported"), "it was never teleported");
        }

        private int QueuedPlates()
        {
            int n = 0;
            foreach (var item in Station.Assembler.Queue)
            {
                foreach (var result in item.Blueprint.Results)
                {
                    if (result.Id == SteelPlate)
                        n += (int)item.Amount * (int)result.Amount;
                }
            }

            return n;
        }

        /// <summary>The bot's head distance to a block's box, the reach the plugin uses.</summary>
        private double HeadDistanceTo(Sandbox.Game.Entities.MyCubeBlock block)
        {
            return block.PositionComp.WorldAABB.Distance(Character.GetHeadMatrix(true).Translation);
        }
    }

    /// <summary>
    /// An engineer that can't supply one block repairs another instead and waits for the parts: the floor block needs
    /// plates there are none of, so it queues them and reports "out-of-parts", then repairs the button panel from the
    /// cargo. The assembler has no ingots, so after 30 s it reports "waiting-for-materials" once. When plates show up
    /// in the cargo it fetches them at once and repairs the floor.
    /// </summary>
    public sealed class EngineerWaitsForParts : EngineerScenario
    {
        public override int MaxFrames => 8000;

        public override IEnumerable<int> Run()
        {
            // Progression is on in this survival world: a button panel needs research. The bot joins a faction whose
            // founder has unlocked everything, and the plugin shares that with it.
            var founder = MySession.Static.Players.CreateNewIdentity("HH Test Player");
            MySessionComponentResearch.Static.DebugUnlockAllResearch(founder.IdentityId);
            MyAPIGateway.Session.Factions.CreateFaction(founder.IdentityId, "HHT", "HH Test Faction", string.Empty, string.Empty, VRage.Game.MyFactionTypes.PlayerMade);
            yield return 10;
            if (!Check(MyAPIGateway.Session.Factions.TryGetFactionByTag("HHT") != null, "a test faction whose founder has all research"))
                yield break;

            foreach (var w in SetUp(new Vector3D(5000, 0, 2000), new Vector3I(0, 1, -3), factionTag: "HHT"))
                yield return w;
            if (!Ready)
                yield break;
            Check(MyAPIGateway.Session.Factions.TryGetPlayerFaction(Identity)?.Tag == "HHT", "the engineer is a member");

            GiveWelder();
            Damage(0.2f);
            var panel = Station.Panel.SlimBlock;
            panel.DoDamage(panel.MaxIntegrity * 0.5f, MyStringHash.GetOrCompute("Bullet"), true, null, 0);
            yield return 1;
            var panelMissing = new Dictionary<string, int>();
            panel.GetMissingComponents(panelMissing);
            if (!Check(panelMissing.Count > 0 && !panelMissing.ContainsKey(SteelPlate.SubtypeName), "the panel lost parts other than plates: " +
                string.Join(", ", panelMissing.Select(kv => kv.Key + " x" + kv.Value))))
                yield break;
            foreach (var kv in panelMissing)
                Station.Cargo.GetInventory(0).AddItems(kv.Value, new MyObjectBuilder_Component { SubtypeName = kv.Key });

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("repaired"), 3000))
                yield return w;
            if (!Check(Has("repaired") && panel.IsFullIntegrity, "it repaired the panel it had parts for (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                yield break;
            }

            Check(Has("queued") && Has("out-of-parts"), "after queueing the floor's plates and reporting it is out of them");
            Check(!Damaged.IsFullIntegrity, "the floor block waits: " + Describe());
            Check(!Has("not-researched"), "the faction's progression let it weld the panel");

            foreach (var w in Walk(() => Has("waiting-for-materials"), 2700))
                yield return w;
            var stalled = Find("waiting-for-materials");
            if (!Check(stalled != null, "with no ingots it reported the stalled queue (frame " + Frame + ")"))
                yield break;
            Check(stalled.Detail.Contains("Iron Ingot") && stalled.Detail.Contains(Station.Assembler.DisplayNameText), "naming the ingots: " + stalled.Detail);
            yield return 300;
            Check(Events.FindAll(e => e.EventName == "waiting-for-materials").Count == 1, "once");
            Check(Events.FindAll(e => e.EventName == "out-of-parts").Count == 1, "and out-of-parts once, through its retries");

            Station.Cargo.GetInventory(0).AddItems(20, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            int added = Frame;
            foreach (var w in Walk(() => Damaged.IsFullIntegrity, 1200))
                yield return w;
            Check(Damaged.IsFullIntegrity, "when plates showed up it fetched them and repaired the floor (" + ((Frame - added) / 60.0).ToString("0.0") + " s)");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// Progression: the engineer's faction has researched nothing, so it may not weld the damaged button panel. It
    /// reports "not-researched" once and leaves the panel alone (no parts fetched for it), though the cargo has them.
    /// </summary>
    public sealed class EngineerSkipsUnresearchedBlocks : EngineerScenario
    {
        public override int MaxFrames => 1500;

        public override IEnumerable<int> Run()
        {
            var founder = MySession.Static.Players.CreateNewIdentity("HH Novice Player");
            MyAPIGateway.Session.Factions.CreateFaction(founder.IdentityId, "HHN", "HH Novice Faction", string.Empty, string.Empty, VRage.Game.MyFactionTypes.PlayerMade);
            yield return 10;
            foreach (var w in SetUp(new Vector3D(5000, 0, 2200), new Vector3I(0, 1, -3), factionTag: "HHN"))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            var panel = Station.Panel.SlimBlock;
            panel.DoDamage(panel.MaxIntegrity * 0.5f, MyStringHash.GetOrCompute("Bullet"), true, null, 0);
            yield return 1;
            var missing = new Dictionary<string, int>();
            panel.GetMissingComponents(missing);
            foreach (var kv in missing)
                Station.Cargo.GetInventory(0).AddItems(kv.Value, new MyObjectBuilder_Component { SubtypeName = kv.Key });

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("not-researched"), 900))
                yield return w;
            var report = Find("not-researched");
            Check(report != null && report.Detail.Contains(Station.Panel.SlimBlock.BlockDefinition.DisplayNameText), "it reported the panel is not researched (" + (report?.Detail ?? "no report") + ")");
            yield return 300;
            Check(!panel.IsFullIntegrity && !Has("fetched") && !Has("repaired"), "and left it alone: nothing fetched, nothing welded");
            Check(Events.FindAll(e => e.EventName == "not-researched").Count == 1, "reported once");
        }
    }

    /// <summary>
    /// An engineer with a welder, no steel plates anywhere on the station and its only assembler switched off reports
    /// "out-of-parts" naming the missing component, without conjuring parts.
    /// </summary>
    public sealed class EngineerReportsMissingParts : EngineerScenario
    {
        public override int MaxFrames => 3000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 800), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            Station.Assembler.Enabled = false;
            Damage(0.2f);
            yield return 1;
            if (!Check(Missing().ContainsKey(SteelPlate.SubtypeName), "the damage destroyed steel plates: " + Describe()))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has("out-of-parts"), 2400))
                yield return w;
            var report = Find("out-of-parts");
            if (!Check(report != null, "the engineer reported it is out of parts (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                yield break;
            }

            Check(report.Detail.Contains("SteelPlate"), "naming what is missing: " + report.Detail);
            Check(!Has("queued"), "with the only assembler off it queued nothing");
            Check(!Damaged.IsFullIntegrity, "the block stays damaged: nothing was conjured");
            Check(Count(SteelPlate) == 0, "and the engineer holds no plates");
        }
    }
}
