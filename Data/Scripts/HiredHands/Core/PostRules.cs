namespace HiredHands.Core
{
	/// <summary>
	/// Which blocks each role may be posted at (user, 2026-11-27: per role, and engineers also at power): Security at
	/// any crew block, medics at medical rooms and survival kits, engineers at engineering and power blocks,
	/// quartermasters at cargo, pilots at the helm, miners at a refinery, ore detector, cargo container or connector
	/// (user, 2026-11-28), chefs at a food processor or terminal kitchen block (user, 2026-12-03), farmers at a farm plot
	/// or irrigation system (user, 2026-12-03), brokers at a store, contract block or ATM (Phase 14). Mercenaries join squads and have no post. Beds are never posts.
	/// </summary>
	public static class PostRules
	{
		/// <summary>The words of a seat's character animation that make it a bed (mod compatibility, 2026-12-09): the
		/// vanilla beds' Bed_Laying_Pose and Normal_Bed_Laying_Pose, and mods' lying poses.</summary>
		private static readonly string[] LyingWords = { "Bed", "Laying", "Lying" };

		/// <summary>Whether a seat's character animation lies the character down: such a seat is a bed, not a seat (every
		/// vanilla bed is a cryo chamber; this catches a mod's bed built as a plain cockpit).</summary>
		public static bool IsLyingPose(string animation)
		{
			if (string.IsNullOrEmpty(animation))
				return false;
			foreach (string w in LyingWords)
			{
				if (animation.IndexOf(w, System.StringComparison.OrdinalIgnoreCase) >= 0)
					return true;
			}

			return false;
		}

		public static bool MayPost(CrewRole role, PostKind kind)
		{
			if (kind == PostKind.None || kind == PostKind.Bed)
				return false;
			switch (role)
			{
				case CrewRole.Security:
					return true;
				case CrewRole.Engineer:
					return kind == PostKind.Engineering || kind == PostKind.Refinery || kind == PostKind.Power;
				case CrewRole.Medic:
					return kind == PostKind.Medical;
				case CrewRole.Quartermaster:
					return kind == PostKind.Cargo;
				case CrewRole.Pilot:
					return kind == PostKind.Helm;
				case CrewRole.Miner:
					return kind == PostKind.Refinery || kind == PostKind.OreDetector || kind == PostKind.Cargo;
				case CrewRole.Chef:
					return kind == PostKind.Kitchen;
				case CrewRole.Farmer:
					return kind == PostKind.Farm;
				case CrewRole.Broker:
					return kind == PostKind.Trade;
				default:
					return false;
			}
		}

		/// <summary>Where a role may be posted, for refusals and the crew screen.</summary>
		public static string Places(CrewRole role)
		{
			switch (role)
			{
				case CrewRole.Security:
					return "any terminal block but a bed, programmable block, timer or event controller";
				case CrewRole.Engineer:
					return "an assembler, refinery, ship welder, reactor, battery, engine, solar panel or wind turbine";
				case CrewRole.Medic:
					return "a medical room or survival kit";
				case CrewRole.Quartermaster:
					return "a cargo container or connector";
				case CrewRole.Pilot:
					return "a cockpit or remote control";
				case CrewRole.Miner:
					return "a refinery, ore detector, cargo container or connector";
				case CrewRole.Chef:
					return "a food processor, inset kitchen, fridge, microwave, oven, food dispenser or vending machine";
				case CrewRole.Farmer:
					return "a farm plot or irrigation system";
				case CrewRole.Broker:
					return "a store, contract block or ATM";
				default:
					return "no block: they join a player's squad";
			}
		}

		/// <summary>What the block is called in the crew screen.</summary>
		public static string KindName(PostKind kind)
		{
			switch (kind)
			{
				case PostKind.Bed:
					return "bed";
				case PostKind.Medical:
					return "medical block";
				case PostKind.Engineering:
					return "engineering block";
				case PostKind.Power:
					return "power block";
				case PostKind.Cargo:
					return "cargo block";
				case PostKind.Helm:
					return "helm";
				case PostKind.OreDetector:
					return "ore detector";
				case PostKind.Refinery:
					return "refinery";
				case PostKind.Kitchen:
					return "kitchen";
				case PostKind.Farm:
					return "farm block";
				case PostKind.Trade:
					return "trade block";
				case PostKind.Other:
					return "post";
				default:
					return "block";
			}
		}
	}
}
