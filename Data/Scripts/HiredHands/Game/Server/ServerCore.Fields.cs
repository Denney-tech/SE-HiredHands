using System.Collections.Generic;
using System.Linq;
using HiredHands.Core;
using Sandbox.ModAPI;
using VRage.Game;
using VRage.Game.ModAPI;
using VRage.ModAPI;
using VRageMath;

namespace HiredHands.Game.Server
{
	/// <summary>
	/// Crew field jobs on the mod's side (Phase 10; user decisions 2026-11-28): the squad orders Mine, Salvage and
	/// Explore, checked here and worked by the plugin; the leader's vehicle that takes the haul; a miner's ore; and the
	/// scouts' finds turned into GPS markers for the leader.
	/// </summary>
	public partial class ServerCore
	{
		/// <summary>The grid each leader last sat in (their vehicle), by leader identity: its cargo takes a field job's haul.</summary>
		private readonly Dictionary<long, long> m_leaderVehicles = new Dictionary<long, long>();

		/// <summary>Finds already marked for their leader (<see cref="FieldRules.MarkerKey"/>).</summary>
		private readonly HashSet<string> m_marked = new HashSet<string>();

		private static bool OnPlanet(Vector3D at)
		{
			float interference;
			return MyAPIGateway.Physics.CalculateNaturalGravityAt(at, out interference).LengthSquared() > 0.01f;
		}

		/// <summary>How the grid stands to the leader's faction, for salvage (unowned grids belong to nobody; an owner
		/// without a faction counts as hostile, as the game treats them).</summary>
		private static GridStanding Standing(IMyFaction faction, IMyCubeGrid grid)
		{
			if (grid == null || grid.MarkedForClose)
				return GridStanding.None;
			var owners = grid.BigOwners;
			if (owners == null || owners.Count == 0 || owners[0] == 0)
				return GridStanding.Unowned;
			long owner = owners[0];
			if (FactionOps.IsMember(faction, owner))
				return GridStanding.Own;
			var theirs = MyAPIGateway.Session.Factions.TryGetPlayerFaction(owner);
			if (theirs == null)
				return GridStanding.AtWar;
			switch (MyAPIGateway.Session.Factions.GetRelationBetweenFactions(faction.FactionId, theirs.FactionId))
			{
				case MyRelationsBetweenFactions.Friends:
					return GridStanding.Friendly;
				case MyRelationsBetweenFactions.Enemies:
					return GridStanding.AtWar;
				default:
					return GridStanding.Neutral;
			}
		}

		/// <summary>The grid of the aimed block or grid, or null.</summary>
		private static IMyCubeGrid AimedGrid(long entityId)
		{
			var e = entityId != 0 ? MyAPIGateway.Entities.GetEntityById(entityId) : null;
			var block = e as IMyCubeBlock;
			return block != null ? block.CubeGrid : e as IMyCubeGrid;
		}

		/// <summary>Remembers the grid a leader sits in, once a reconcile pass: their vehicle for the haul.</summary>
		private void NoteLeaderVehicle(long identity, IMyCharacter leader)
		{
			var seat = leader != null ? leader.Parent as IMyCubeBlock : null;
			if (seat != null && seat.CubeGrid != null)
				m_leaderVehicles[identity] = seat.CubeGrid.EntityId;
		}

		/// <summary>The vehicle whose cargo takes a squad member's haul on a field job, or 0 (the plugin then uses the
		/// nearest faction cargo in the area).</summary>
		private long HaulGrid(CrewRecord r)
		{
			if (!r.InSquad || !FieldRules.IsField(r.Order))
				return 0;
			long grid;
			if (!m_leaderVehicles.TryGetValue(r.LeaderIdentityId, out grid))
				return 0;
			var e = MyAPIGateway.Entities.GetEntityById(grid);
			return e != null && !e.MarkedForClose ? grid : 0;
		}

		/// <summary>Mine, Salvage, Explore and Forage: checked, given to the squad (not the escort, which only attacks) and
		/// answered by the member who does the job.</summary>
		private void HandleFieldOrder(ulong sender, IMyFaction faction, long identity, Request q)
		{
			if (q.Order == SquadOrder.Mine && SetPostedOre(sender, faction, identity, q))
				return;
			var squad = SquadOf(faction.FactionId, identity);
			var leader = LeaderBody(identity);
			string p = Rules.OrderProblem(squad.Count, q.Order, null);
			if (p == null && leader == null)
				p = "You need to be out and about (not dead) to give orders.";
			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			var at = leader.GetPosition();
			string ore = string.Empty;
			string target = string.Empty;
			long targetId = 0;
			IMyCubeGrid wreck = null;
			if (q.Order == SquadOrder.Mine || q.Order == SquadOrder.Forage)
			{
				if (q.Order == SquadOrder.Mine)
					ore = FieldRules.ParseOre(q.Name, OreNames.Known());
				var aimed = new Vector3D(q.X, q.Y, q.Z);
				if (q.Flag && Vector3D.Distance(aimed, at) <= SquadRules.AttackMeters)
					at = aimed;
			}
			else if (q.Order == SquadOrder.Salvage)
			{
				wreck = AimedGrid(q.BlockId);
				if (wreck != null)
				{
					target = wreck.DisplayName;
					targetId = wreck.EntityId;
				}
			}

			var job = q.Order == SquadOrder.Mine ? FieldJob.Mine : q.Order == SquadOrder.Salvage ? FieldJob.Salvage : q.Order == SquadOrder.Forage ? FieldJob.Forage : FieldJob.Scout;
			bool hasWorker = squad.Any(r => FieldRules.Job(r.Role, q.Order) == job);
			p = FieldRules.OrderProblem(q.Order, OnPlanet(at), hasWorker, ore);
			if (p == null && q.Order == SquadOrder.Salvage)
			{
				p = FieldRules.SalvageProblem(Standing(faction, wreck), target);
				if (p == null && Vector3D.Distance(wreck.WorldAABB.Center, at) > SquadRules.AttackMeters + wreck.WorldAABB.HalfExtents.Length())
					p = target + " is too far away. Get within " + (int)SquadRules.AttackMeters + " m of it.";
				if (p == null)
					at = wreck.WorldAABB.Center;
			}

			if (p != null)
			{
				Reply(sender, p);
				return;
			}

			NoteLeaderVehicle(identity, leader);
			CrewRecord speaker = null;
			foreach (var r in squad)
			{
				SquadRules.Give(r, q.Order, targetId, at.X, at.Y, at.Z);
				if (r.Role == CrewRole.Miner && q.Order == SquadOrder.Mine)
				{
					r.FieldOre = ore;
					if (ore.Length > 0)
						r.Ore = ore; // the ore named is the miner's ore from now on (decision 2026-11-28)
				}

				Publish(r);
				if (r.State == CrewState.Deployed && (speaker == null || (FieldRules.Job(r.Role, q.Order) == job && FieldRules.Job(speaker.Role, q.Order) != job)))
					speaker = r;
			}

			string detail = q.Order == SquadOrder.Mine ? (ore.Length > 0 ? ore.ToLowerInvariant() : "what you aimed at") : target;
			if (speaker != null)
				SayEvent(speaker, "order-" + q.Order.ToString().ToLowerInvariant(), detail);
			Reply(sender, "Squad (" + squad.Count + "): " + FieldRules.OrderText(q.Order, ore, target) + ".");
		}

		/// <summary>The crew screen's ore picker: what a miner digs at its post.</summary>
		private void HandleSetOre(ulong sender, IMyFaction faction, bool mayManage, CrewRecord r, Request q)
		{
			Reply(sender, SetOre(faction, mayManage, r, q.Name));
		}

		/// <summary><c>/hh mine &lt;ore&gt;</c> aimed at a grid (or a block of its mechanical group) with the faction's
		/// posted miners: their ore, as the Ore button sets it. False when the order is the squad's instead.</summary>
		private bool SetPostedOre(ulong sender, IMyFaction faction, long identity, Request q)
		{
			var grid = AimedGrid(q.BlockId);
			if (grid == null)
				return false;
			var grids = new List<IMyCubeGrid>();
			MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
			var ids = new HashSet<long>(grids.Select(g => g.EntityId));
			ids.Add(grid.EntityId);
			var miners = FieldRules.PostedMiners(m_roster.All, faction.FactionId, ids, q.Name);
			if (miners.Count == 0)
				return false;
			bool mayManage = !m_settings.ManageLeadersOnly || FactionOps.IsLeader(faction, identity);
			Reply(sender, string.Join(" ", miners.Select(r => SetOre(faction, mayManage, r, q.Name)).Distinct()));
			return true;
		}

		/// <summary>Sets a miner's ore at its post when allowed; the reply either way.</summary>
		private string SetOre(IMyFaction faction, bool mayManage, CrewRecord r, string oreText)
		{
			var known = OreNames.Known();
			string p = Rules.OreProblem(r, faction.FactionId, mayManage, oreText, known);
			if (p != null)
				return p;
			r.Ore = FieldRules.ParseOre(oreText, known);
			Publish(r);
			return r.Name + " mines " + (r.Ore.Length > 0 ? r.Ore.ToLowerInvariant() : "the nearest ore") + " now.";
		}

		/// <summary><c>/hh cook [meal]</c> aimed at a grid (or a block of its mechanical group): the meal of the faction's
		/// chefs posted there, as the crew screen's Meal button sets it (Phase 12).</summary>
		private void SetPostedMeal(ulong sender, IMyFaction faction, bool mayManage, Request q)
		{
			var grid = AimedGrid(q.BlockId);
			if (grid == null)
			{
				Reply(sender, "Aim at the grid your chefs are posted on.");
				return;
			}

			var grids = new List<IMyCubeGrid>();
			MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
			var ids = new HashSet<long>(grids.Select(g => g.EntityId));
			ids.Add(grid.EntityId);
			var chefs = Cooking.PostedChefs(m_roster.All, faction.FactionId, ids);
			if (chefs.Count == 0)
			{
				Reply(sender, "No chef of yours is posted on " + grid.DisplayName + ".");
				return;
			}

			Reply(sender, string.Join(" ", chefs.Select(r => SetMeal(faction, mayManage, r, q.Name)).Distinct()));
		}

		/// <summary>Sets a chef's meal when allowed; the reply either way.</summary>
		private string SetMeal(IMyFaction faction, bool mayManage, CrewRecord r, string mealText)
		{
			var known = MealNames.Known();
			string p = Rules.MealProblem(r, faction.FactionId, mayManage, mealText, known);
			if (p != null)
				return p;
			r.Meal = Cooking.ParseMeal(mealText, known);
			Publish(r);
			return r.Name + " cooks " + (r.Meal.Length > 0 ? r.Meal : "from the menu") + " now.";
		}

		/// <summary><c>/hh plant [crop]</c> aimed at a grid (or a block of its mechanical group): the crop of the faction's
		/// farmers posted there, as the crew screen's Crop button sets it (Phase 13).</summary>
		private void SetPostedCrop(ulong sender, IMyFaction faction, bool mayManage, Request q)
		{
			var grid = AimedGrid(q.BlockId);
			if (grid == null)
			{
				Reply(sender, "Aim at the grid your farmers are posted on.");
				return;
			}

			var grids = new List<IMyCubeGrid>();
			MyAPIGateway.GridGroups.GetGroup(grid, GridLinkTypeEnum.Mechanical, grids);
			var ids = new HashSet<long>(grids.Select(g => g.EntityId));
			ids.Add(grid.EntityId);
			var farmers = Farming.PostedFarmers(m_roster.All, faction.FactionId, ids);
			if (farmers.Count == 0)
			{
				Reply(sender, "No farmer of yours is posted on " + grid.DisplayName + ".");
				return;
			}

			Reply(sender, string.Join(" ", farmers.Select(r => SetCrop(faction, mayManage, r, q.Name)).Distinct()));
		}

		/// <summary>Sets a farmer's crop when allowed; the reply either way.</summary>
		private string SetCrop(IMyFaction faction, bool mayManage, CrewRecord r, string cropText)
		{
			var known = CropNames.Known();
			string p = Rules.CropProblem(r, faction.FactionId, mayManage, cropText, known);
			if (p != null)
				return p;
			r.Crop = Farming.ParseCrop(cropText, known);
			Publish(r);
			return r.Name + " plants " + (r.Crop.Length > 0 ? r.Crop.ToLowerInvariant() : "a balanced mix") + " now.";
		}

		/// <summary>A scout found ore or a wreck: a GPS marker for its leader (once per find), then the radio call with
		/// the find's name.</summary>
		private void OnFieldReport(PluginMessage e)
		{
			string name;
			double x, y, z;
			var r = m_roster.FindByIdentity(e.IdentityId);
			if (r == null || !FieldRules.TryReadReport(e.Detail, out name, out x, out y, out z))
			{
				SayReport(e);
				return;
			}

			long leader = r.InGroup ? r.GroupLeaderIdentityId : 0;
			if (leader != 0 && m_marked.Add(FieldRules.MarkerKey(leader, name, x, y, z)))
			{
				string title = e.EventName == FieldRules.ScoutOreEvent ? name + " ore" : name;
				var gps = MyAPIGateway.Session.GPS.Create("HH: " + title, "Found by " + r.Name + " (" + CrewRoles.DisplayName(r.Role) + ").", new Vector3D(x, y, z), true, false);
				MyAPIGateway.Session.GPS.AddGps(leader, gps);
			}

			SayReport(new PluginMessage { Kind = e.Kind, IdentityId = e.IdentityId, EventName = e.EventName, Detail = name, Listener = e.Listener });
		}
	}
}
