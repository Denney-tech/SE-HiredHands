using System;
using System.Collections.Generic;
using System.Globalization;

namespace HiredHands.Core
{
	/// <summary>
	/// Crew field jobs (user decisions 2026-11-28; .claude/docs/field-jobs-research.md). A squad works an area with
	/// <c>/hh mine [ore]</c>, <c>/hh salvage</c> and <c>/hh explore</c>, aimed as an attack is. Each role has its own
	/// job: miners mine, engineers salvage, quartermasters pick up and haul, medics keep treating, fighters guard.
	/// Everyone scouts on Explore, its role deciding what it looks for first. A posted Miner mines near its base on Duty.
	/// Field jobs work on planets and moons for now.
	/// </summary>
	public static class FieldRules
	{
		/// <summary>A squad's mining or salvage area around the aimed point.</summary>
		public const double WorkMeters = 30;

		/// <summary>A posted miner's area around its post grid, by default (Settings.MinerAreaMeters).</summary>
		public const int MinerAreaMeters = 100;

		/// <summary>Ore is found within this of the bot, as a hand drill's ore detector (MyHandDrill: 20 m).</summary>
		public const double DetectMeters = 20;

		/// <summary>Scouts stop to look this often along their ring (within the ore detector's reach).</summary>
		public const double ScoutStepMeters = 30;

		/// <summary>Grids a scout sees, out to this far (line of sight).</summary>
		public const double SightMeters = 300;

		/// <summary>An inventory this full is hauled.</summary>
		public const double HaulRatio = 0.9;

		/// <summary>A suit below this share of energy goes to recharge (about 15 minutes of drilling per charge).</summary>
		public const double LowPowerRatio = 0.2;

		/// <summary>The steepest a miner's ramp runs, so it can walk back out (degrees).</summary>
		public const double RampDegrees = 35;

		/// <summary>Events the plugin sends about field jobs (radio lines in RadioLines.xml's Everyone and Miner sets).</summary>
		public const string HauledEvent = "hauled";
		public const string NoCargoEvent = "no-cargo";
		public const string NoOreEvent = "no-ore";
		public const string LowPowerEvent = "low-power";
		public const string SalvagedEvent = "salvaged";
		public const string ScoutOreEvent = "scout-ore";
		public const string ScoutWreckEvent = "scout-wreck";
		public const string ScoutThreatEvent = "scout-threat";

		/// <summary>A farmer's hunting and gathering (Phase 13): a bush picked, an animal killed and looted, nothing left.</summary>
		public const string ForagedEvent = "foraged";
		public const string HuntedEvent = "hunted";
		public const string NothingToForageEvent = "nothing-to-forage";

		/// <summary>The vanilla ores, as their MinedOre names (VoxelMaterials.sbc).</summary>
		public static readonly string[] Ores = { "Iron", "Nickel", "Cobalt", "Magnesium", "Silicon", "Silver", "Gold", "Platinum", "Uranium", "Ice", "Stone" };

		/// <summary>
		/// The ores a miner takes only when named (mod compatibility, 2026-12-09), from the voxel materials (each its
		/// MinedOre and IsRare): any ore some non-rare material gives, as stone and ice are the ground of whole planets,
		/// and a modded planet's sand or soil likewise. Deposits are rare materials.
		/// </summary>
		public static HashSet<string> CommonOres(IEnumerable<KeyValuePair<string, bool>> materials)
		{
			var common = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var m in materials)
			{
				if (!string.IsNullOrEmpty(m.Key) && !m.Value)
					common.Add(m.Key);
			}

			return common;
		}

		/// <summary>The ores no material gives as a deposit (stone): left out of a scout's report.</summary>
		public static HashSet<string> BulkOres(IEnumerable<KeyValuePair<string, bool>> materials)
		{
			var rare = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			var bulk = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
			foreach (var m in materials)
			{
				if (string.IsNullOrEmpty(m.Key))
					continue;
				if (m.Value)
					rare.Add(m.Key);
				else
					bulk.Add(m.Key);
			}

			bulk.ExceptWith(rare);
			return bulk;
		}

		/// <summary>What a crew member of <paramref name="role"/> does on a squad's field order (None when the order
		/// isn't one).</summary>
		public static FieldJob Job(CrewRole role, SquadOrder order)
		{
			switch (order)
			{
				case SquadOrder.Mine:
					return role == CrewRole.Miner ? FieldJob.Mine : role == CrewRole.Quartermaster ? FieldJob.Collect : FieldJob.Guard;
				case SquadOrder.Salvage:
					return role == CrewRole.Engineer ? FieldJob.Salvage : role == CrewRole.Quartermaster ? FieldJob.Collect : FieldJob.Guard;
				case SquadOrder.Explore:
					return FieldJob.Scout;
				case SquadOrder.Forage:
					return role == CrewRole.Farmer ? FieldJob.Forage : role == CrewRole.Quartermaster ? FieldJob.Collect : FieldJob.Guard;
				default:
					return FieldJob.None;
			}
		}

		public static bool IsField(SquadOrder order)
		{
			return order == SquadOrder.Mine || order == SquadOrder.Salvage || order == SquadOrder.Explore || order == SquadOrder.Forage;
		}

		/// <summary>What a scout looks for first and reports in most detail (user, 2026-11-28): fighters threats,
		/// engineers wrecks, quartermasters and miners ore; medics threats near the squad; pilots threats from their
		/// vehicle's wider ring.</summary>
		public static ScoutFocus Focus(CrewRole role)
		{
			switch (role)
			{
				case CrewRole.Engineer:
					return ScoutFocus.Wrecks;
				case CrewRole.Quartermaster:
				case CrewRole.Miner:
					return ScoutFocus.Ore;
				default:
					return ScoutFocus.Threats;
			}
		}

		/// <summary>How far out a scout of <paramref name="role"/> walks its ring around the order's point: fighters sweep
		/// wide, medics stay close to the squad, pilots drive the widest ring.</summary>
		public static double ScoutMeters(CrewRole role)
		{
			switch (role)
			{
				case CrewRole.Security:
				case CrewRole.Mercenary:
					return 150;
				case CrewRole.Engineer:
					return 100;
				case CrewRole.Medic:
					return 40;
				case CrewRole.Pilot:
					return 300;
				default:
					return 60;
			}
		}

		/// <summary>The work radius the plugin is told: a scout's ring, a field job's area, a posted miner's area, a
		/// farmer's hunting and gathering area (its tier's <paramref name="forageMeters"/>; 0: the work area).</summary>
		public static int AreaMeters(FieldJob job, CrewRole role, int minerArea, int forageMeters = 0)
		{
			switch (job)
			{
				case FieldJob.Forage:
					return forageMeters > 0 ? forageMeters : (int)WorkMeters;
				case FieldJob.Scout:
					return (int)ScoutMeters(role);
				case FieldJob.Mine:
				case FieldJob.Salvage:
				case FieldJob.Collect:
				case FieldJob.Guard:
					return (int)WorkMeters;
				case FieldJob.PostedMine:
					return minerArea;
				default:
					return 0;
			}
		}

		/// <summary>The points of a scout's ring, about <see cref="ScoutStepMeters"/> apart (at least 6).</summary>
		public static int RingPoints(double radius)
		{
			return Math.Max(6, (int)Math.Ceiling((2 * Math.PI * radius) / ScoutStepMeters));
		}

		/// <summary>The angle (radians) of ring point <paramref name="step"/> for scout <paramref name="place"/> of
		/// <paramref name="count"/>: scouts start spread around the ring and walk it the same way.</summary>
		public static double RingAngle(int place, int count, int step, int points)
		{
			double start = (2 * Math.PI * place) / Math.Max(1, count);
			return start + ((2 * Math.PI * step) / Math.Max(1, points));
		}

		/// <summary>Whether to haul now: the inventory is this full by volume or by mass.</summary>
		public static bool HaulDue(double volumeRatio, double massRatio)
		{
			return volumeRatio >= HaulRatio || massRatio >= HaulRatio;
		}

		public static bool PowerLow(double energyRatio)
		{
			return energyRatio < LowPowerRatio;
		}

		/// <summary>The ore a name means (any case, "ore" allowed: "iron", "Iron Ore"), from <paramref name="known"/>
		/// (the loaded MinedOre names, mods' ores included); null when it isn't one. Empty asks for whatever is aimed at.</summary>
		public static string ParseOre(string text, IEnumerable<string> known)
		{
			if (text == null)
				return null;
			string t = text.Trim();
			if (string.Equals(t, "ore", StringComparison.OrdinalIgnoreCase))
				return string.Empty;
			if (t.EndsWith(" ore", StringComparison.OrdinalIgnoreCase))
				t = t.Substring(0, t.Length - 4).Trim();
			if (t.Length == 0)
				return string.Empty;
			foreach (var ore in known)
			{
				if (string.Equals(ore, t, StringComparison.OrdinalIgnoreCase))
					return ore;
			}

			return null;
		}

		/// <summary>The next ore on the crew screen's picker after <paramref name="current"/>; empty (not set) after the
		/// last.</summary>
		public static string NextOre(string current, IList<string> known)
		{
			if (known == null || known.Count == 0)
				return string.Empty;
			for (int i = 0; i < known.Count; i++)
			{
				if (string.Equals(known[i], current, StringComparison.OrdinalIgnoreCase))
					return i + 1 < known.Count ? known[i + 1] : string.Empty;
			}

			return known[0];
		}

		/// <summary>
		/// <c>/hh mine &lt;ore&gt;</c> aimed at a grid (Phase 10 plan, "aimed at its grid"): the faction's Miners posted on
		/// that grid group (<paramref name="gridIds"/>), on duty or on standby, not out with a squad or an escort. They
		/// take the named ore as the crew screen's Ore button gives it. Empty when the order is the squad's: no ore named
		/// (the order key never sets a post's ore), or nobody posted there.
		/// </summary>
		public static List<CrewRecord> PostedMiners(IEnumerable<CrewRecord> roster, long factionId, ICollection<long> gridIds, string oreText)
		{
			var list = new List<CrewRecord>();
			if (roster == null || gridIds == null || gridIds.Count == 0 || string.IsNullOrWhiteSpace(oreText))
				return list;
			foreach (var r in roster)
			{
				if (r.FactionId == factionId && r.Role == CrewRole.Miner && r.State != CrewState.Reserve && !r.InGroup && r.GridId != 0 && gridIds.Contains(r.GridId))
					list.Add(r);
			}

			return list;
		}

		/// <summary>
		/// Why crew may not grind a grid that stands so to the leader's faction, or null (user, 2026-11-28): unowned
		/// grids and grids of factions at war with the leader's, the reputation charged to the leader. Their own,
		/// friendly and neutral grids are refused.
		/// </summary>
		public static string SalvageProblem(GridStanding standing, string name)
		{
			switch (standing)
			{
				case GridStanding.Unowned:
				case GridStanding.AtWar:
					return null;
				case GridStanding.None:
					return "Aim at a wreck to salvage, then give the order.";
				case GridStanding.Own:
					return name + " is your faction's. Crew salvage only wrecks nobody owns and grids of factions at war with yours.";
				case GridStanding.Friendly:
					return name + " belongs to a friend. Crew salvage only wrecks nobody owns and grids of factions at war with yours.";
				default:
					return name + " belongs to a faction you're not at war with. Crew salvage only wrecks nobody owns and grids of factions at war with yours.";
			}
		}

		/// <summary>Why the squad can't take on a field order here, or null: field jobs work on planets and moons
		/// for now (user, 2026-11-28); mining and salvage need someone who does them.</summary>
		public static string OrderProblem(SquadOrder order, bool onPlanet, bool hasWorker, string ore)
		{
			if (!IsField(order))
				return null;
			if (!onPlanet)
				return "Field jobs work on planets and moons for now; asteroids and wrecks in space come later.";
			if (order == SquadOrder.Mine && ore == null)
				return "That isn't an ore. Say /hh mine and an ore (" + string.Join(", ", Ores) + "), or nothing for what you aim at.";
			return hasWorker ? null : NoWorker(order);
		}

		/// <summary>Whether a scout's event marks a place: the mod gives the leader a GPS marker there.</summary>
		public static bool IsMarked(string eventName)
		{
			return eventName == ScoutOreEvent || eventName == ScoutWreckEvent;
		}

		/// <summary>A scout's event detail: what it found and where ("Iron|x|y|z"); the name may hold '|'.</summary>
		public static string Report(string name, double x, double y, double z)
		{
			var c = CultureInfo.InvariantCulture;
			return (name ?? string.Empty) + "|" + x.ToString("R", c) + "|" + y.ToString("R", c) + "|" + z.ToString("R", c);
		}

		public static bool TryReadReport(string detail, out string name, out double x, out double y, out double z)
		{
			name = detail ?? string.Empty;
			x = y = z = 0;
			var parts = name.Split('|');
			if (parts.Length < 4)
				return false;
			int n = parts.Length;
			var c = CultureInfo.InvariantCulture;
			const NumberStyles f = NumberStyles.Float;
			if (!double.TryParse(parts[n - 3], f, c, out x) || !double.TryParse(parts[n - 2], f, c, out y) || !double.TryParse(parts[n - 1], f, c, out z))
				return false;
			name = string.Join("|", parts, 0, n - 3);
			return true;
		}

		/// <summary>The marker's key, so each find is marked once per leader: the name and the place to the nearest
		/// <see cref="DetectMeters"/>.</summary>
		public static string MarkerKey(long leader, string name, double x, double y, double z)
		{
			return leader + ":" + name + ":" + Math.Round(x / DetectMeters) + ":" + Math.Round(y / DetectMeters) + ":" + Math.Round(z / DetectMeters);
		}

		/// <summary>The words for the reply and <c>/hh squad</c>.</summary>
		public static string OrderText(SquadOrder order, string ore, string target)
		{
			switch (order)
			{
				case SquadOrder.Mine:
					return string.IsNullOrEmpty(ore) ? "mining where you aim" : "mining " + ore.ToLowerInvariant() + " here";
				case SquadOrder.Salvage:
					return "salvaging " + target;
				case SquadOrder.Explore:
					return "scouting around you";
				case SquadOrder.Forage:
					return "hunting and gathering around where you aim";
				default:
					return string.Empty;
			}
		}

		private static string NoWorker(SquadOrder order)
		{
			switch (order)
			{
				case SquadOrder.Mine:
					return "Nobody in your squad mines: take a Miner into it.";
				case SquadOrder.Salvage:
					return "Nobody in your squad salvages: take an Engineer into it.";
				case SquadOrder.Forage:
					return "Nobody in your squad hunts or gathers: take a Farmer into it.";
				default:
					return null;
			}
		}
	}
}
