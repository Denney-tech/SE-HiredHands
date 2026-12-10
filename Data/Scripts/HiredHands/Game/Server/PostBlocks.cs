using System.Collections.Generic;
using HiredHands.Core;
using Sandbox.Definitions;
using Sandbox.ModAPI;
using SpaceEngineers.Game.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Crew blocks on the mod's side: what kind of post a block is (<see cref="PostKind"/>), whether it is a faction's,
	/// the medical room nearest a post, and a floor spot to stand on beside a block.
	/// </summary>
	public static class PostBlocks
	{
		/// <summary>How many cells out from a block the stand-spot search goes.</summary>
		private const int Reach = 3;

		/// <summary>Whether an assembler definition makes meals, read once per definition.</summary>
		private static readonly Dictionary<MyDefinitionId, bool> CooksMealsByDefinition = new Dictionary<MyDefinitionId, bool>();

		/// <summary>Settings.xml KitchenBlocks, ","-separated (set at load).</summary>
		public static string KitchenBlocks { get; set; }

		public static PostKind Kind(IMyTerminalBlock block)
		{
			if (block == null)
				return PostKind.None;
			if (block is IMyProgrammableBlock || block is IMyTimerBlock || block.BlockDefinition.TypeIdString == "MyObjectBuilder_EventControllerBlock")
				return PostKind.None;
			if (IsBed(block))
				return PostKind.Bed;
			IMyRespawnComponent respawn;
			if (block.Components.TryGet(out respawn) && respawn != null)
				return PostKind.Medical;
			if (block is IMyRefinery)
				return PostKind.Refinery;
			// A Food Processor (an assembler) and the terminal kitchen blocks are a chef's (Phase 12); so is any
			// assembler that makes meals, a mod's kitchen fitting say, whatever its name (mod compatibility).
			if (RoutineRules.IsKitchen(block.BlockDefinition.SubtypeId, KitchenBlocks) || (block is IMyAssembler && CooksMeals(block)))
				return PostKind.Kitchen;
			// Farm plots and irrigation systems are a farmer's (Phase 13).
			if (IsFarm(block))
				return PostKind.Farm;
			// Stores, ATMs and contract blocks are a broker's (Phase 14); vending machines and food dispensers stay kitchens.
			if (block is IMyStoreBlock || block.BlockDefinition.TypeIdString == "MyObjectBuilder_ContractBlock")
				return PostKind.Trade;
			if (block is IMyAssembler || block is IMyShipWelder)
				return PostKind.Engineering;
			if (block is IMyOreDetector)
				return PostKind.OreDetector;
			if (block is IMyPowerProducer)
				return PostKind.Power;
			if (block is IMyCargoContainer || block is IMyShipConnector)
				return PostKind.Cargo;
			var controller = block as IMyShipController;
			if (controller != null && controller.CanControlShip)
				return PostKind.Helm;
			return PostKind.Other;
		}

		/// <summary>A farm plot (any block with farm plot logic, mods' too) or an irrigation system (an O2/H2 generator
		/// type whose definition says it makes water).</summary>
		public static bool IsFarm(IMyTerminalBlock block)
		{
			IMyFarmPlotLogic plot;
			if (block.Components.TryGet(out plot) && plot != null)
				return true;
			if (!(block is IMyGasGenerator))
				return false;
			var generator = MyDefinitionManager.Static.GetCubeBlockDefinition(block.BlockDefinition) as MyOxygenGeneratorDefinition;
			if (generator == null || generator.ProducedGases == null)
				return false;
			foreach (var gas in generator.ProducedGases)
			{
				if (gas.Id.SubtypeName == "Water")
					return true;
			}

			return false;
		}

		/// <summary>A bed: a cryo chamber (every vanilla bed is one) or a seat whose character animation lies the
		/// character down (<see cref="PostRules.IsLyingPose"/>, a mod's bed built as a cockpit).</summary>
		public static bool IsBed(IMyTerminalBlock block)
		{
			if (block is IMyCryoChamber)
				return true;
			if (!(block is IMyCockpit))
				return false;
			var cockpit = MyDefinitionManager.Static.GetCubeBlockDefinition(block.BlockDefinition) as MyCockpitDefinition;
			return cockpit != null && PostRules.IsLyingPose(cockpit.CharacterAnimation);
		}

		/// <summary>Whether an assembler's blueprint classes hold a recipe that makes a meal (one result that is food
		/// that doesn't hurt, from ingredients, as <see cref="MealNames"/> and the plugin's recipes read them).</summary>
		public static bool CooksMeals(IMyTerminalBlock block)
		{
			MyDefinitionId id = block.BlockDefinition;
			bool cooks;
			if (CooksMealsByDefinition.TryGetValue(id, out cooks))
				return cooks;
			var assembler = MyDefinitionManager.Static.GetCubeBlockDefinition(id) as MyAssemblerDefinition;
			if (assembler != null && assembler.BlueprintClasses != null)
			{
				foreach (var c in assembler.BlueprintClasses)
				{
					foreach (var b in c)
					{
						// As the plugin's recipes: one result, some ingredients, a meal.
						if (b != null && b.Results != null && b.Results.Length == 1 && b.Prerequisites != null && b.Prerequisites.Length > 0
							&& Cooking.Value(CrewBody.EffectOf(b.Results[0].Id)) > 0)
						{
							cooks = true;
							break;
						}
					}

					if (cooks)
						break;
				}
			}

			CooksMealsByDefinition[id] = cooks;
			return cooks;
		}

		/// <summary>The block exists and is the faction's: owned by a member, or, with no owner (beds, couches and
		/// other blocks without a computer), on a grid a member owns.</summary>
		public static bool IsFactions(IMyCubeBlock block, IMyFaction faction)
		{
			if (block == null || faction == null || block.MarkedForClose || block.Closed || block.CubeGrid == null || block.CubeGrid.MarkedForClose)
				return false;
			if (block.OwnerId != 0)
				return faction.Members.ContainsKey(block.OwnerId);
			foreach (long owner in block.CubeGrid.BigOwners)
			{
				if (faction.Members.ContainsKey(owner))
					return true;
			}

			return false;
		}

		/// <summary>Why crew can't use the block at all, or null.</summary>
		public static string Problem(IMyTerminalBlock block, IMyFaction faction)
		{
			if (block == null || block.MarkedForClose || block.Closed)
				return "That block no longer exists.";
			if (Kind(block) == PostKind.None)
				return "Crew don't work at programmable blocks, timers or event controllers.";
			if (!block.IsFunctional)
				return "The block is damaged or unfinished.";
			if (!IsFactions(block, faction))
				return "This block does not belong to your faction.";
			return null;
		}

		/// <summary>The working medical room or survival kit of the faction nearest <paramref name="near"/>, on its
		/// grid or a grid connected to it; null when there is none.</summary>
		public static IMyTerminalBlock NearestMedical(IMyCubeGrid grid, Vector3D near, IMyFaction faction)
		{
			IMyTerminalBlock best = null;
			double bestDistance = double.MaxValue;
			var grids = new List<IMyCubeGrid>();
			MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
			var slims = new List<IMySlimBlock>();
			foreach (var g in grids)
			{
				slims.Clear();
				g.GetBlocks(slims, s => s.FatBlock is IMyTerminalBlock);
				foreach (var s in slims)
				{
					var b = (IMyTerminalBlock)s.FatBlock;
					if (Kind(b) != PostKind.Medical || !b.IsWorking || !IsFactions(b, faction))
						continue;
					double d = Vector3D.DistanceSquared(b.GetPosition(), near);
					if (d < bestDistance)
					{
						bestDistance = d;
						best = b;
					}
				}
			}

			return best;
		}

		/// <summary>
		/// A floor spot beside the block: an empty cell with a block under it and room for a character above, "under"
		/// meaning toward gravity, or the block's own down where there is none. The spot faces away from the block.
		/// </summary>
		public static bool TryFindStandSpot(IMyCubeBlock block, out MatrixD spot)
		{
			spot = MatrixD.Identity;
			if (block == null || block.CubeGrid == null || block.CubeGrid.MarkedForClose)
				return false;
			var grid = block.CubeGrid;
			var center = block.GetPosition();
			var downStep = Base6Directions.GetIntVector(Down(grid, block, center));
			int height = grid.GridSizeEnum == MyCubeSize.Large ? 1 : 4;
			bool found = false;
			double best = double.MaxValue;
			var bestCell = Vector3I.Zero;
			var min = block.Min - new Vector3I(Reach);
			var max = block.Max + new Vector3I(Reach);
			for (int x = min.X; x <= max.X; x++)
			{
				for (int y = min.Y; y <= max.Y; y++)
				{
					for (int z = min.Z; z <= max.Z; z++)
					{
						var cell = new Vector3I(x, y, z);
						if (!IsStandable(grid, cell, downStep, height))
							continue;
						double d = Vector3D.DistanceSquared(grid.GridIntegerToWorld(cell), center);
						if (d < best)
						{
							best = d;
							bestCell = cell;
							found = true;
						}
					}
				}
			}

			if (!found)
				return false;
			var downWorld = Vector3D.TransformNormal(new Vector3D(downStep.X, downStep.Y, downStep.Z), grid.WorldMatrix);
			var up = -downWorld;
			var feet = grid.GridIntegerToWorld(bestCell) + (downWorld * (grid.GridSize / 2)) + (up * 0.05);
			var away = Vector3D.Reject(feet - center, up);
			var forward = away.LengthSquared() > 0.01 ? Vector3D.Normalize(away) : Vector3D.CalculatePerpendicularVector(up);
			spot = MatrixD.CreateWorld(feet, forward, up);
			return true;
		}

		private static Base6Directions.Direction Down(IMyCubeGrid grid, IMyCubeBlock block, Vector3D at)
		{
			float interference;
			var gravity = (Vector3D)MyAPIGateway.Physics.CalculateNaturalGravityAt(at, out interference);
			gravity += (Vector3D)MyAPIGateway.Physics.CalculateArtificialGravityAt(at, interference);
			if (gravity.LengthSquared() > 0.01)
				return grid.WorldMatrix.GetClosestDirection(gravity);
			return Base6Directions.GetOppositeDirection(block.Orientation.Up);
		}

		private static bool IsStandable(IMyCubeGrid grid, Vector3I cell, Vector3I downStep, int height)
		{
			if (grid.GetCubeBlock(cell + downStep) == null)
				return false;
			for (int i = 0; i < height; i++)
			{
				if (grid.GetCubeBlock(cell - (downStep * i)) != null)
					return false;
			}

			return true;
		}
	}
}
