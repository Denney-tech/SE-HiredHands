using System;
using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Character;
using Sandbox.Game.Entities.Cube;
using VRage.Game;
using VRage.Utils;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>Blocks to weld in batches, and who welded which (a welding engineer near a block whose integrity rose).</summary>
    public abstract class BatchScenario : EngineerScenario
    {
        protected readonly Dictionary<long, HashSet<Vector3I>> WeldedBy = new Dictionary<long, HashSet<Vector3I>>();

        private readonly Dictionary<Vector3I, float> m_integrity = new Dictionary<Vector3I, float>();

        protected void Wreck(IEnumerable<Vector3I> cells, float fraction)
        {
            foreach (var cell in cells)
            {
                var block = Station.Grid.GetCubeBlock(cell);
                block.DoDamage(block.MaxIntegrity * (1 - fraction), MyStringHash.GetOrCompute("Bullet"), true, null, 0);
                m_integrity[cell] = block.Integrity;
            }
        }

        protected bool AllWhole(IEnumerable<Vector3I> cells)
        {
            return cells.All(c => Station.Grid.GetCubeBlock(c).IsFullIntegrity);
        }

        protected int PlatesMissing(IEnumerable<Vector3I> cells)
        {
            int n = 0;
            foreach (var cell in cells)
            {
                var missing = new Dictionary<string, int>();
                Station.Grid.GetCubeBlock(cell).GetMissingComponents(missing);
                int plates;
                missing.TryGetValue(SteelPlate.SubtypeName, out plates);
                n += plates;
            }

            return n;
        }

        /// <summary>Credits each block whose integrity rose since the last sample to the engineers welding within reach of it.</summary>
        protected void Sample(IEnumerable<Vector3I> cells, IEnumerable<long> characterIds)
        {
            var welders = characterIds.Select(id => MyEntities.GetEntityById(id) as MyCharacter)
                .Where(c => c != null && !c.IsDead && c.CurrentWeapon != null && c.CurrentWeapon.IsShooting).ToList();
            foreach (var cell in cells)
            {
                var block = Station.Grid.GetCubeBlock(cell);
                float before;
                m_integrity.TryGetValue(cell, out before);
                m_integrity[cell] = block.Integrity;
                if (block.Integrity <= before)
                    continue;
                foreach (var c in welders)
                {
                    if (block.WorldAABB.Distance(c.GetHeadMatrix(true).Translation) > 3)
                        continue;
                    HashSet<Vector3I> set;
                    if (!WeldedBy.TryGetValue(c.EntityId, out set))
                        WeldedBy[c.EntityId] = set = new HashSet<Vector3I>();
                    set.Add(cell);
                }
            }
        }

        protected HashSet<Vector3I> Welded(long characterId)
        {
            HashSet<Vector3I> set;
            return WeldedBy.TryGetValue(characterId, out set) ? set : new HashSet<Vector3I>();
        }

        protected static string Cells(IEnumerable<Vector3I> cells)
        {
            return string.Join(" ", cells.Select(c => "(" + c.X + "," + c.Z + ")"));
        }
    }

    /// <summary>
    /// A build between trips (user, 2026-11-26): six floor blocks shot down to a tenth of their integrity, plates only
    /// in the cargo. The engineer plans as many blocks as its inventory holds the plates for, fetches them in one trip
    /// per batch, and welds them all, so it makes fewer trips than blocks and no more than its inventory requires.
    /// </summary>
    public sealed class EngineerWorksInBatches : BatchScenario
    {
        private static readonly Vector3I[] Wrecked =
        {
            new Vector3I(-2, 0, -1), new Vector3I(-1, 0, -1), new Vector3I(0, 0, -1),
            new Vector3I(1, 0, -1), new Vector3I(2, 0, -1), new Vector3I(3, 0, -1),
        };

        public override int MaxFrames => 12000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 2400), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;

            GiveWelder();
            Station.Cargo.GetInventory(0).AddItems(400, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            Wreck(Wrecked, 0.1f);
            yield return 1;
            int plates = PlatesMissing(Wrecked);
            // Stone fills all but room for about two blocks' plates, so the batches are limited by inventory.
            var inventory = Character.GetInventory();
            var stone = MyDefinitionManager.Static.GetPhysicalItemDefinition(new MyDefinitionId(typeof(MyObjectBuilder_Ore), "Stone"));
            var plate = MyDefinitionManager.Static.GetPhysicalItemDefinition(SteelPlate);
            double room = plates / (double)Wrecked.Length * 2.5; // plates
            double byVolume = ((double)(inventory.MaxVolume - inventory.CurrentVolume) - room * plate.Volume) / stone.Volume;
            double byMass = ((double)inventory.MaxMass - (double)inventory.CurrentMass - room * plate.Mass) / stone.Mass;
            double fill = Math.Min(byVolume, byMass);
            if (fill > 0)
                inventory.AddItems((VRage.MyFixedPoint)fill, new MyObjectBuilder_Ore { SubtypeName = "Stone" });
            int fits = (int)inventory.ComputeAmountThatFits(SteelPlate);
            Log("inventory at the start: " + string.Join(", ", inventory.GetItems().Select(i => i.Content.SubtypeName + " x" + i.Amount)) +
                "; mass " + inventory.CurrentMass + "/" + inventory.MaxMass + " kg, volume " + inventory.CurrentVolume + "/" + inventory.MaxVolume + " m3");
            int trips = (int)Math.Ceiling(plates / (double)Math.Max(1, fits));
            Log(Wrecked.Length + " blocks need " + plates + " plates; the engineer has room for " + fits + ", so at least " + trips + " trip(s)");
            if (!Check(plates > 0, "the blocks lost plates"))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            // "repaired" comes once a block is whole and straightened (deformation is welded last).
            foreach (var w in Walk(() => Events.FindAll(e => e.EventName == "repaired").Count >= Wrecked.Length, 11000))
                yield return w;
            var fetches = Events.FindAll(e => e.EventName == "fetched");
            Log("fetched: " + string.Join("; ", fetches.Select(e => e.Detail)));
            if (!Check(AllWhole(Wrecked), "it welded all six blocks (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
                Log("inventory: " + string.Join(", ", inventory.GetItems().Select(i => i.Content.SubtypeName + " x" + i.Amount)) +
                    "; mass " + inventory.CurrentMass + "/" + inventory.MaxMass + " kg, volume " + inventory.CurrentVolume + "/" + inventory.MaxVolume + " m3");
                yield break;
            }

            Check(Events.FindAll(e => e.EventName == "repaired").Count == Wrecked.Length, "reporting each repaired once");
            Check(fetches.Count < Wrecked.Length, "in fewer trips than blocks: " + fetches.Count);
            Check(fetches.Count <= trips + 1, "and about as few as its inventory allows (" + fetches.Count + ", at least " + trips + ")");
            Check(CargoCount(SteelPlate) + Count(SteelPlate) == 400 - plates, "the plates it used came from the cargo (" + CargoCount(SteelPlate) + " left, " + Count(SteelPlate) + " carried)");
            if (!Check(!Has("inventory-full") && !Has("out-of-parts"), "never short of room or parts"))
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail)));
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// Two engineers and two damaged floor blocks: they weld different blocks. Then a single damaged block: with nothing
    /// else left, the second engineer helps the first.
    /// </summary>
    public sealed class EngineersSplitWork : BatchScenario
    {
        private static readonly Vector3I[] Pair = { new Vector3I(-2, 0, -1), new Vector3I(2, 0, -1) };

        private static readonly Vector3I[] Single = { new Vector3I(0, 0, 1) };

        public override int MaxFrames => 9000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUp(new Vector3D(5000, 0, 2600), new Vector3I(0, 1, -3)))
                yield return w;
            if (!Ready)
                yield break;
            long second = SpawnCrew(new Vector3I(1, 1, -3), "Scenario Crew 2");
            yield return 1;
            long secondIdentity = IdentityOf(second);
            var secondCharacter = MyEntities.GetEntityById(second) as MyCharacter;
            if (!Check(secondIdentity != 0 && secondCharacter != null, "a second engineer spawned"))
                yield break;

            GiveWelder();
            secondCharacter.GetInventory().AddItems(1, new MyObjectBuilder_PhysicalGunObject { SubtypeName = Welder.SubtypeName });
            Station.Cargo.GetInventory(0).AddItems(200, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            Wreck(Pair, 0.3f);
            yield return 1;

            var both = new[] { Character.EntityId, second };
            Assign("Duty", CrewRole.Engineer);
            AssignCrew(secondIdentity, "Duty", CrewRole.Engineer, Station.Assembler.EntityId);
            foreach (var w in Walk(() => { Sample(Pair, both); return AllWhole(Pair); }, 5000))
                yield return w;
            var first = Welded(Character.EntityId);
            var other = Welded(second);
            Log("first welded " + Cells(first) + "; second welded " + Cells(other));
            if (!Check(AllWhole(Pair), "the two blocks are whole (frame " + Frame + ")"))
            {
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.IdentityId + " " + e.EventName + " " + e.Detail)));
                yield break;
            }

            // Each takes its own block; one that finishes first may then help the other (nothing else is left).
            Check(first.Count >= 1 && other.Count >= 1 && first.Union(other).Count() == 2 && (first.Except(other).Any() || other.Except(first).Any()),
                "the engineers took different blocks");

            WeldedBy.Clear();
            Wreck(Single, 0.1f);
            yield return 1;
            if (!Check(!AllWhole(Single), "then one block is damaged"))
                yield break;
            foreach (var w in Walk(() => { Sample(Single, both); return AllWhole(Single); }, 3500))
                yield return w;
            Log("on the single block: first welded " + Cells(Welded(Character.EntityId)) + ", second " + Cells(Welded(second)));
            Check(AllWhole(Single), "the single block is whole (frame " + Frame + ")");
            Check(Welded(Character.EntityId).Count == 1 && Welded(second).Count == 1, "with nothing else left, both welded it");
            Check(!Has("teleported"), "the first was never teleported");
        }
    }
}
