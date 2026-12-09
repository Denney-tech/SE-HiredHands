namespace HiredHands.Core
{
	/// <summary>
	/// Who may do what. Each check returns null when the action is allowed, or the reason it is not, worded for
	/// the player. The server enforces these; the crew screen shows the same reasons on disabled buttons.
	/// </summary>
	public static class Rules
	{
		public static string HireProblem(bool inPlayerFaction, bool isLeader, bool leadersOnly, int factionCount, int factionCap)
		{
			if (!inPlayerFaction)
				return "Join or found a player faction to hire crew.";
			if (leadersOnly && !isLeader)
				return "Only faction leaders may hire crew.";
			if (factionCount >= factionCap)
				return "Your faction already employs " + factionCount + " crew members (limit " + factionCap + ").";
			return null;
		}

		/// <summary>Whether this role may be hired now: switched on, its plugin there if it needs one, and under its
		/// per-faction limit. Checked after <see cref="HireProblem"/>.</summary>
		public static string RoleHireProblem(CrewRole role, bool enabled, bool pluginReady, int roleCount, int roleCap)
		{
			string name = CrewRoles.DisplayName(role);
			if (!enabled)
				return "This server doesn't hire " + name + "s.";
			if (CrewRoles.NeedsPlugin(role) && !pluginReady)
				return name + "s need the Hired Hands server plugin, which this server doesn't run.";
			if (roleCount >= roleCap)
				return "Your faction already employs " + roleCount + " " + name + "s (limit " + roleCap + ").";
			return null;
		}

		public static string ManageProblem(CrewRecord r, long requesterFactionId, bool mayManage)
		{
			if (r == null)
				return "That crew member is no longer on your roster.";
			if (r.FactionId != requesterFactionId)
				return "That crew member works for another faction.";
			if (!mayManage)
				return "Only faction leaders may manage crew.";
			return null;
		}

		/// <param name="blockProblem">Why the spawn block cannot take crew, or null/empty when it can.</param>
		/// <param name="assignedToGrid">Crew already assigned to the block's grid.</param>
		/// <param name="roleOnGrid">Crew of this member's role already assigned to the grid.</param>
		/// <param name="roleGridCap">The role's per-grid limit; 0 means the role isn't posted to grids.</param>
		public static string AssignProblem(
			CrewRecord r,
			long requesterFactionId,
			bool mayManage,
			string blockProblem,
			long gridId,
			int assignedToGrid,
			int gridCap,
			int roleOnGrid,
			int roleGridCap)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (!string.IsNullOrEmpty(blockProblem))
				return blockProblem;
			if (r.State == CrewState.Deployed)
				return r.GridId == gridId ? r.Name + " is already deployed here." : "Recall " + r.Name + " from " + r.GridName + " first.";
			if (r.State == CrewState.Standby && r.GridId == gridId)
				return r.Name + " is already assigned here.";
			if (roleGridCap <= 0)
				return r.Name + " is " + Article(CrewRoles.DisplayName(r.Role)) + ": they join a squad, not a grid.";
			if (assignedToGrid >= gridCap)
				return "This grid already has " + assignedToGrid + " crew members (limit " + gridCap + ").";
			if (roleOnGrid >= roleGridCap)
				return "This grid already has " + roleOnGrid + " " + CrewRoles.DisplayName(r.Role) + "s (limit " + roleGridCap + ").";
			return null;
		}

		/// <summary>Why <paramref name="r"/> can't be posted at a block of this kind, or null.</summary>
		/// <param name="heldBy">The crew member whose post or bed the block already is, or empty.</param>
		public static string PostProblem(CrewRecord r, PostKind kind, string heldBy)
		{
			if (r == null)
				return null;
			if (kind == PostKind.Bed)
				return "This is a bed: give it to someone as their bed.";
			if (!PostRules.MayPost(r.Role, kind))
				return r.Name + " is " + Article(CrewRoles.DisplayName(r.Role)) + ": they can be posted at " + PostRules.Places(r.Role) + ".";
			if (!string.IsNullOrEmpty(heldBy) && heldBy != r.Name)
				return "This block is already " + heldBy + "'s post.";
			return null;
		}

		/// <summary>Why the bed can't be <paramref name="r"/>'s, or null.</summary>
		/// <param name="blockProblem">Why the block can't be used at all, or null/empty.</param>
		/// <param name="sameGrid">The bed is on the grid (or a grid connected to it) where the crew member is posted.</param>
		/// <param name="heldBy">The crew member whose bed it already is, or empty.</param>
		public static string BedProblem(CrewRecord r, long requesterFactionId, bool mayManage, string blockProblem, bool sameGrid, string heldBy)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (!string.IsNullOrEmpty(blockProblem))
				return blockProblem;
			if (!r.IsAssigned || r.InGroup)
				return "Post " + r.Name + " on this grid first; then give them a bed here.";
			if (!sameGrid)
				return r.Name + " is posted on " + r.GridName + "; give them a bed there.";
			if (!string.IsNullOrEmpty(heldBy))
				return heldBy == r.Name ? "This is already " + r.Name + "'s bed." : "This bed is already " + heldBy + "'s.";
			return null;
		}

		/// <summary>Why the crew member's bed can't be taken away, or null.</summary>
		public static string ClearBedProblem(CrewRecord r, long requesterFactionId, bool mayManage)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return r.BedId == 0 ? r.Name + " has no bed." : null;
		}

		/// <summary>Why a miner can't be set to dig <paramref name="ore"/> (empty: the nearest ore), or null.</summary>
		public static string OreProblem(CrewRecord r, long requesterFactionId, bool mayManage, string ore, System.Collections.Generic.IEnumerable<string> known)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (r.Role != CrewRole.Miner)
				return "Only miners dig for ore.";
			return FieldRules.ParseOre(ore, known) == null ? "That isn't an ore: " + string.Join(", ", known) + "." : null;
		}

		/// <summary>Why a chef can't be set to cook <paramref name="meal"/> (empty: the menu), or null.</summary>
		public static string MealProblem(CrewRecord r, long requesterFactionId, bool mayManage, string meal, System.Collections.Generic.IEnumerable<string> known)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (r.Role != CrewRole.Chef)
				return "Only chefs cook.";
			return Cooking.ParseMeal(meal, known) == null ? "That isn't a meal: " + string.Join(", ", known) + "." : null;
		}

		/// <summary>Why a farmer can't be set to plant <paramref name="crop"/> (empty: balanced), or null.</summary>
		public static string CropProblem(CrewRecord r, long requesterFactionId, bool mayManage, string crop, System.Collections.Generic.IEnumerable<string> known)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (r.Role != CrewRole.Farmer)
				return "Only farmers plant crops.";
			return Farming.ParseCrop(crop, known) == null ? "That isn't a crop: " + string.Join(", ", known) + "." : null;
		}

		/// <summary>Why <paramref name="r"/>'s authority or lists can't be changed by the requester, or null.</summary>
		public static string BrokerProblem(CrewRecord r, long requesterFactionId, bool mayManage)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return r.Role != CrewRole.Broker ? "Only brokers trade and take contracts." : null;
		}

		/// <summary>Why the crew member's ordering for its base can't be set, or null: brokers, chefs, quartermasters
		/// and the farmer tier that plans order (<paramref name="orders"/>, <see cref="Procurement.Orders(CrewRole, bool)"/>).</summary>
		public static string OrderProblem(CrewRecord r, long requesterFactionId, bool mayManage, bool orders)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return orders ? null : "Only brokers, chefs, quartermasters and the top farmers order supplies.";
		}

		/// <summary>Why the crew member can't go on that watch, or null.</summary>
		public static string WatchProblem(CrewRecord r, long requesterFactionId, bool mayManage, int watch)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return watch < 0 || watch >= Routine.Watches ? "There are only " + Routine.Watches + " watches." : null;
		}

		public static string RecallProblem(CrewRecord r, long requesterFactionId, bool mayManage)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return r.State == CrewState.Reserve ? r.Name + " is not assigned to a grid." : null;
		}

		/// <summary>Whether a player may order crew to weld this projector's projection.</summary>
		/// <param name="hasAccess">The player owns the projector or it is shared with their faction.</param>
		/// <param name="allowsWelding">The projector's kind can have its projection welded (not a console table).</param>
		public static string WeldOrderProblem(bool inPlayerFaction, bool isProjector, bool hasAccess, bool allowsWelding, bool projecting)
		{
			if (!inPlayerFaction)
				return "Join or found a player faction to give crew orders.";
			if (!isProjector)
				return "That block is not a projector.";
			if (!hasAccess)
				return "This projector does not belong to you or your faction.";
			if (!allowsWelding)
				return "This projector's projections can't be welded.";
			if (!projecting)
				return "The projector isn't projecting a blueprint.";
			return null;
		}

		/// <summary>Whether a player may ask their faction's quartermasters for supplies.</summary>
		/// <param name="pluginReady">The server runs the Hired Hands plugin, which quartermasters need.</param>
		public static string SupplyRequestProblem(bool inPlayerFaction, bool pluginReady)
		{
			if (!inPlayerFaction)
				return "Join or found a player faction to ask crew for supplies.";
			if (!pluginReady)
				return "Quartermasters need the Hired Hands server plugin, which this server doesn't run.";
			return null;
		}

		public static string DismissProblem(CrewRecord r, long requesterFactionId, bool mayManage)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return r.State == CrewState.Deployed ? "Recall " + r.Name + " before dismissing them." : null;
		}

		/// <summary>Why <paramref name="r"/> can't wear <paramref name="model"/> (its maximum health
		/// <paramref name="health"/>), or null. The empty model, the bot definition's own, always fits.</summary>
		public static string ModelProblem(CrewRecord r, string model, int health, HealthBand band)
		{
			if (r == null || string.IsNullOrEmpty(model) || band.Fits(health))
				return null;
			return r.Name + "'s tier wears models with " + band.Describe() + "; " + model + " has " + health + ".";
		}

		/// <summary>
		/// Whether the requester may take a crew member into their squad: they may manage crew, it isn't someone else's
		/// already, and their squad has room. <paramref name="squadSize"/> counts the requester's members.
		/// </summary>
		public static string JoinSquadProblem(CrewRecord r, long requesterFactionId, bool mayManage, long requesterIdentity, string otherLeaderName, int squadSize, int maxSquad)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (r.LeaderIdentityId == requesterIdentity)
				return r.Name + " is already in your squad.";
			if (r.InSquad)
				return r.Name + " is in " + (string.IsNullOrEmpty(otherLeaderName) ? "another player" : otherLeaderName) + "'s squad.";
			if (r.InEscort)
				return r.Name + " is escorting " + (string.IsNullOrEmpty(otherLeaderName) ? "another player" : otherLeaderName) + ".";
			if (maxSquad <= 0)
				return "This server doesn't allow squads.";
			if (squadSize >= maxSquad)
				return "Your squad is full (" + squadSize + " of " + maxSquad + ").";
			return null;
		}

		/// <summary>
		/// Whether the requester may have this crew member lead an escort for them (Phase 7b): they may manage crew, it is
		/// a Security or Mercenary of a higher tier, it isn't with anyone yet, and the requester has no escort.
		/// </summary>
		/// <param name="title">Its tier and role as the settings name them ("Guard Security").</param>
		/// <param name="otherName">The player whose squad or escort it is in, when it is in one.</param>
		/// <param name="currentLeader">The name of the requester's escort leader, or null when they have no escort.</param>
		public static string EscortProblem(CrewRecord r, long requesterFactionId, bool mayManage, long requesterIdentity, string title, string otherName, string currentLeader, int maxSquad)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (maxSquad <= 0)
				return "This server doesn't allow squads.";
			if (!EscortRules.CanLead(r.Role, r.Tier))
				return "Only Security and Mercenaries above their first tier lead an escort; " + r.Name + " is " + Article(title) + ".";
			if (r.VipIdentityId == requesterIdentity)
				return r.EscortRank == EscortRank.Leader ? r.Name + " already leads your escort." : r.Name + " is already in your escort.";
			if (r.InGroup)
			{
				string whose = string.IsNullOrEmpty(otherName) ? "another player" : otherName;
				return r.InSquad ? r.Name + " is in " + whose + "'s squad." : r.Name + " is escorting " + whose + ".";
			}

			if (!string.IsNullOrEmpty(currentLeader))
				return "You already have an escort, led by " + currentLeader + ".";
			return null;
		}

		/// <summary>
		/// Whether the requester may send pilot <paramref name="r"/> somewhere (Phase 8): a squad pilot takes its leader's
		/// orders, a posted pilot its faction's managers'; an escort's vehicle goes where the escort's leader decides. The
		/// vehicle must be able to move: not a station, and something to drive it with (<see cref="HelmRules.Driver"/>).
		/// </summary>
		/// <param name="otherName">Who else the pilot is out with, when that is someone else.</param>
		public static string FlyProblem(CrewRecord r, long requesterFactionId, bool mayManage, long requesterIdentity, string otherName, string vehicle, bool isStatic, HelmDriver driver)
		{
			string p = PilotOrderProblem(r, requesterFactionId, mayManage, requesterIdentity, otherName);
			if (p != null)
				return p;
			if (isStatic)
				return vehicle + " is a station; it can't fly.";
			if (driver == HelmDriver.None)
				return vehicle + " has nothing " + r.Name + " can fly it with: no AI Flight and Task blocks, no Remote Control, and no wheels on the ground.";
			return null;
		}

		/// <summary>Whether the requester may call off pilot <paramref name="r"/>'s flight (as <see cref="FlyProblem"/>).</summary>
		public static string StopFlightProblem(CrewRecord r, long requesterFactionId, bool mayManage, long requesterIdentity, string otherName)
		{
			return PilotOrderProblem(r, requesterFactionId, mayManage, requesterIdentity, otherName);
		}

		/// <summary>
		/// Whether posted pilot <paramref name="r"/> may crew its vehicle in the requester's escort (Phase 8): the requester
		/// has an escort with a leader, it has room (<see cref="EscortRules.MaxVehicles"/>), and the pilot's helm can move.
		/// </summary>
		public static string EscortVehicleProblem(
			CrewRecord r,
			long requesterFactionId,
			bool mayManage,
			long requesterIdentity,
			string otherName,
			bool atHelmPost,
			bool hasLeader,
			int vehicles,
			string vehicle,
			bool isStatic,
			HelmDriver driver)
		{
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			if (r.Role != CrewRole.Pilot)
				return "Only pilots crew escort vehicles; " + r.Name + " isn't one.";
			if (r.VipIdentityId == requesterIdentity)
				return r.Name + " is already in your escort.";
			if (r.InGroup)
				return OutWith(r, otherName);
			if (r.State == CrewState.Reserve || !atHelmPost)
				return r.Name + " needs a post at a vehicle's helm first.";
			if (!hasLeader)
				return "You have no escort yet: have a Security or Mercenary leader escort you first.";
			if (vehicles >= EscortRules.MaxVehicles)
				return "Your escort already has " + EscortRules.MaxVehicles + " vehicles.";
			if (isStatic)
				return vehicle + " is a station; it can't escort you.";
			if (driver == HelmDriver.None)
				return vehicle + " has nothing " + r.Name + " can fly it with: no AI Flight and Task blocks, no Remote Control, and no wheels on the ground.";
			return null;
		}

		/// <summary>Whether the requester may stand a crew member down: it is in their own squad.</summary>
		public static string StandDownProblem(CrewRecord r, long requesterFactionId, long requesterIdentity)
		{
			if (r == null)
				return "That crew member is no longer on your roster.";
			if (r.FactionId != requesterFactionId)
				return "That crew member works for another faction.";
			if (r.LeaderIdentityId != requesterIdentity && r.VipIdentityId != requesterIdentity)
				return r.Name + " isn't in your squad or escort.";
			return null;
		}

		/// <summary>
		/// Whether the leader may give an order: they have a squad, and an Attack has a target that isn't their own
		/// faction's or an ally's and is within <see cref="SquadRules.AttackMeters"/> of them.
		/// </summary>
		/// <param name="targetProblem">Why the attack target can't be taken on, or null when it can (Attack only).</param>
		public static string OrderProblem(int squadSize, SquadOrder order, string targetProblem)
		{
			if (squadSize == 0)
				return "You have no squad. Take crew into it from the crew screen.";
			if (order == SquadOrder.None)
				return "Orders are follow, hold, attack, regroup, mine, salvage and explore.";
			if (order == SquadOrder.Attack && targetProblem != null)
				return targetProblem;
			return null;
		}

		/// <summary>Why the entity the leader aims at can't be attacked, or null.</summary>
		public static string TargetProblem(bool found, bool friendly, double distance)
		{
			if (!found)
				return "Aim at a character, a block or a ship to attack, then give the order.";
			if (friendly)
				return "That's a friend.";
			if (distance > SquadRules.AttackMeters)
				return "That's too far away (" + (int)distance + " m; your squad attacks within " + (int)SquadRules.AttackMeters + " m).";
			return null;
		}

		/// <summary>
		/// What a player is told on dressing a crew member in a model without a helmet (Phase 16, user 2026-12-07: such
		/// models are allowed, with life support handled): null for a sealed suit, the tier's own, or a world without
		/// oxygen.
		/// </summary>
		public static string AirNote(CrewRecord r, string model, bool needsOxygen, bool oxygenOn)
		{
			if (r == null || string.IsNullOrEmpty(model) || !needsOxygen || !oxygenOn)
				return null;
			return model + " has no helmet: " + r.Name + " needs breathable air, appears only where there is some, stays aboard on airless ground, and skips work in vacuum.";
		}

		/// <summary>"an Engineer", "a Medic".</summary>
		private static string Article(string word)
		{
			if (string.IsNullOrEmpty(word))
				return word;
			return ("AEIOUaeiou".IndexOf(word[0]) >= 0 ? "an " : "a ") + word;
		}

		private static string PilotOrderProblem(CrewRecord r, long requesterFactionId, bool mayManage, long requesterIdentity, string otherName)
		{
			if (r == null)
				return "That crew member is no longer on your roster.";
			if (r.FactionId != requesterFactionId)
				return "That crew member works for another faction.";
			if (r.Role != CrewRole.Pilot)
				return r.Name + " isn't a pilot.";
			if (r.IsEscortVehicle)
			{
				return r.VipIdentityId == requesterIdentity
					? r.Name + " crews your escort's vehicle; the escort's leader decides where it goes."
					: OutWith(r, otherName);
			}

			if (r.InGroup)
				return r.GroupLeaderIdentityId == requesterIdentity ? null : OutWith(r, otherName);
			string p = ManageProblem(r, requesterFactionId, mayManage);
			if (p != null)
				return p;
			return r.State == CrewState.Reserve ? r.Name + " has no helm: post them at a cockpit or remote control first." : null;
		}

		private static string OutWith(CrewRecord r, string otherName)
		{
			string whose = string.IsNullOrEmpty(otherName) ? "another player" : otherName;
			return r.InSquad ? r.Name + " is in " + whose + "'s squad." : r.Name + " is escorting " + whose + ".";
		}
	}
}
