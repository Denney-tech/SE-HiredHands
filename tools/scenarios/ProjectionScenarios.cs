using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.Common.ObjectBuilders;
using Sandbox.Definitions;
using Sandbox.Game.Entities;
using Sandbox.Game.Entities.Cube;
using Sandbox.Game.SessionComponents;
using Sandbox.Game.Weapons;
using Sandbox.Game.World;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Scenarios
{
    /// <summary>
    /// The test station with a projector projecting the station's own blueprint (restoring, not just repairing), owned
    /// by a test player whose faction the engineer joins with all research. The scenario plays the mod: it sends the
    /// weld order the projector checkbox would.
    /// </summary>
    public abstract class ProjectionScenario : EngineerScenario
    {
        protected static readonly Vector3I ProjectorCell = new Vector3I(-4, 1, -2);

        protected static readonly Vector3I SecondPanelCell = new Vector3I(2, 1, 3);

        protected static readonly Vector3I FloorHole = new Vector3I(-2, 0, 2);

        protected IMyProjector Projector => Station.Grid.GetCubeBlock(ProjectorCell)?.FatBlock as IMyProjector;

        protected virtual bool WithShipWelder => false;

        protected override void AddBlocks(List<MyObjectBuilder_CubeBlock> blocks)
        {
            blocks.Add(TestStation.Place(new MyObjectBuilder_Projector(), "LargeProjector", ProjectorCell));
            blocks.Add(TestStation.Place(new MyObjectBuilder_ButtonPanel { Toolbar = new MyObjectBuilder_Toolbar() }, "ButtonPanelLarge", SecondPanelCell));
            if (WithShipWelder) // switched off: it would weld the projection itself
                blocks.Add(TestStation.Place(new MyObjectBuilder_ShipWelder { Enabled = false }, "LargeShipWelder", FloorHole + new Vector3I(0, 1, 1)));
        }

        /// <summary>A player's faction with all research, the station owned by its founder, the engineer a member.</summary>
        protected IEnumerable<int> SetUpOwned(Vector3D at, string tag)
        {
            foreach (var w in SetUpOwnedStation(at, tag, true))
                yield return w;
            if (Ready)
                Check(Projector != null && Projector.OwnerId == Founder.IdentityId, "the station and its projector belong to the test player");
        }

        /// <summary>Projects the station's own blueprint, then removes <paramref name="missing"/> from the station.</summary>
        protected IEnumerable<int> ProjectOwnBlueprint(params Vector3I[] missing)
        {
            var blueprint = (MyObjectBuilder_CubeGrid)Station.Grid.GetObjectBuilder(true);
            // The projection puts its first block on the projector, so the projector first lines the blueprint up.
            var projectorBlock = blueprint.CubeBlocks.First(b => (Vector3I)b.Min == ProjectorCell);
            blueprint.CubeBlocks.Remove(projectorBlock);
            blueprint.CubeBlocks.Insert(0, projectorBlock);
            blueprint.DisplayName = "HH Station Blueprint";
            MyAPIGateway.Entities.RemapObjectBuilder(blueprint);
            foreach (var cell in missing)
                ((IMyCubeGrid)Station.Grid).RazeBlock(cell);
            yield return 5;
            Projector.SetProjectedGrid(blueprint);
            for (int i = 0; i < 600 && (!Projector.IsProjecting || Projector.BuildableBlocksCount < missing.Length); i += 10)
                yield return 10;
            Check(Projector.IsProjecting && Projector.BuildableBlocksCount >= missing.Length,
                "the projector projects the station, " + Projector.BuildableBlocksCount + " block(s) buildable");
        }

        protected void Order(bool on)
        {
            MyAPIGateway.Utilities.SendModMessage(PluginProtocol.ToPluginChannel, PluginProtocol.WeldOrder(Projector.EntityId, on));
        }

        protected void Stock(string blockType, string subtype, int copies)
        {
            var id = MyDefinitionId.Parse("MyObjectBuilder_" + blockType + "/" + subtype);
            var definition = MyDefinitionManager.Static.GetCubeBlockDefinition(id);
            foreach (var c in definition.Components)
                Station.Cargo.GetInventory(0).AddItems(c.Count * copies, new MyObjectBuilder_Component { SubtypeName = c.Definition.Id.SubtypeName });
        }

        protected MySlimBlock At(Vector3I cell) => Station.Grid.GetCubeBlock(cell);

        protected int Unfinished(IEnumerable<Vector3I> cells) => cells.Count(c => At(c) != null && !At(c).IsFullIntegrity);
    }

    /// <summary>
    /// Restoring from a projection: a floor block and a button panel are gone, the projector projects the station.
    /// Unordered, the engineer mentions the projection once and builds nothing. Ordered, it places each block with its
    /// hand welder and finishes it before placing the next. The welder makes the bot owner and author of what it places;
    /// the ownership pass then gives both to the station's owner, shared with the faction.
    /// </summary>
    public sealed class EngineerBuildsProjection : ProjectionScenario
    {
        public override int MaxFrames => 12000;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwned(new Vector3D(5000, 0, 2800), "HHP"))
                yield return w;
            if (!Ready)
                yield break;
            GiveWelder();
            Station.Cargo.GetInventory(0).AddItems(60, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            Stock("ButtonPanel", "ButtonPanelLarge", 1);
            var cells = new[] { FloorHole, SecondPanelCell };
            foreach (var w in ProjectOwnBlueprint(cells))
                yield return w;
            if (!Check(cells.All(c => At(c) == null), "the floor block and the second panel are gone"))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has(PluginProtocol.ProjectionAvailableEvent), 900))
                yield return w;
            var prompt = Find(PluginProtocol.ProjectionAvailableEvent);
            long id;
            string blueprint, name;
            Check(prompt != null && WeldOrders.TryParsePromptDetail(prompt.Detail, out id, out blueprint, out name) && id == Projector.EntityId,
                "unordered, the engineer mentions the projection (" + (prompt?.Detail.Replace('\t', ' ') ?? "nothing") + ")");
            yield return 300;
            Check(Events.Count(e => e.EventName == PluginProtocol.ProjectionAvailableEvent) == 1, "once");
            Check(cells.All(c => At(c) == null) && !Has("placed"), "and builds nothing without an order");

            Order(true);
            int maxUnfinished = 0;
            foreach (var w in Walk(() => { maxUnfinished = System.Math.Max(maxUnfinished, Unfinished(cells)); return cells.All(c => At(c) != null && At(c).IsFullIntegrity); }, 9000))
                yield return w;
            Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('\t', ' '))));
            if (!Check(cells.All(c => At(c) != null && At(c).IsFullIntegrity), "ordered, it rebuilt both blocks (frame " + Frame + ")"))
                yield break;
            Check(Events.Count(e => e.EventName == "placed") == 2, "placing each with its welder");
            Check(maxUnfinished <= 1, "one at a time: never more than one unfinished (" + maxUnfinished + ")");

            var panel = At(SecondPanelCell);
            var floor = At(FloorHole);
            Log("before the pass: panel owner " + panel.FatBlock.OwnerId + ", built by " + panel.BuiltBy + "; floor built by " + floor.BuiltBy + "; engineer " + Identity);
            Check(panel.FatBlock.OwnerId == Identity && panel.BuiltBy == Identity && floor.BuiltBy == Identity, "the welder made the engineer owner and author, as for anyone");
            var moved = PluginSettings.Call("Shared.Crew.OwnershipPass", "RunNow");
            yield return 10;
            Check(panel.FatBlock.OwnerId == Founder.IdentityId && panel.FatBlock.IDModule.ShareMode == MyOwnershipShareModeEnum.Faction,
                "the ownership pass gave the panel to the station's owner, shared with the faction (" + moved + " handed over)");
            Check(panel.BuiltBy == Founder.IdentityId && floor.BuiltBy == Founder.IdentityId, "and made them its author (PCU and limits)");
            Check(!Has("teleported"), "it was never teleported");
        }
    }

    /// <summary>
    /// A projection that a ship welder reaches is a printer or shipyard: the engineer never mentions it. Ordered anyway,
    /// it builds it: the player chose.
    /// </summary>
    public sealed class EngineerLeavesPrintersAlone : ProjectionScenario
    {
        public override int MaxFrames => 6000;

        protected override bool WithShipWelder => true;

        public override IEnumerable<int> Run()
        {
            foreach (var w in SetUpOwned(new Vector3D(5000, 0, 3000), "HHQ"))
                yield return w;
            if (!Ready)
                yield break;
            GiveWelder();
            Station.Cargo.GetInventory(0).AddItems(40, new MyObjectBuilder_Component { SubtypeName = SteelPlate.SubtypeName });
            foreach (var w in ProjectOwnBlueprint(FloorHole))
                yield return w;

            var welder = At(FloorHole + new Vector3I(0, 1, 1))?.FatBlock as MyShipToolBase;
            var hole = new BoundingBoxD(((Vector3D)FloorHole - 0.5) * Station.Grid.GridSize, ((Vector3D)FloorHole + 0.5) * Station.Grid.GridSize);
            var sphere = welder == null ? new BoundingSphereD() : new BoundingSphereD(welder.DetectorSphere.Center, welder.DetectorSphere.Radius);
            if (!Check(welder != null && hole.Intersects(sphere), "a ship welder reaches the missing floor block (sphere " +
                sphere.Center.ToString("0.0") + " r " + sphere.Radius.ToString("0.0") + ", grid space)"))
                yield break;

            Assign("Duty", CrewRole.Engineer);
            foreach (var w in Walk(() => Has(PluginProtocol.ProjectionAvailableEvent), 900))
                yield return w;
            Check(!Has(PluginProtocol.ProjectionAvailableEvent), "the engineer never mentions a projection a ship welder builds");
            Check(At(FloorHole) == null, "and builds nothing");

            Order(true);
            foreach (var w in Walk(() => At(FloorHole) != null && At(FloorHole).IsFullIntegrity, 3000))
                yield return w;
            if (!Check(At(FloorHole) != null && At(FloorHole).IsFullIntegrity, "ordered anyway, it builds it (frame " + Frame + ")"))
                Log("reports: " + string.Join(", ", Events.ConvertAll(e => e.EventName + " " + e.Detail.Replace('	', ' '))) + "; engineer at " +
                    Station.Grid.WorldToGridScaledLocal(Character.PositionComp.GetPosition()).ToString("0.00") + ", hole " + (At(FloorHole) == null ? "empty" : "placed"));
        }
    }
}
