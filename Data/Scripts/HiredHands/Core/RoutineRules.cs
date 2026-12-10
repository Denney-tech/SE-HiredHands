using System;
using System.Collections.Generic;

namespace HiredHands.Core
{
	/// <summary>
	/// How crew act out their routine (user, 2026-11-26): where they eat and sit, whom they greet, how often they emote.
	/// </summary>
	public static class RoutineRules
	{
		/// <summary>A seat this close to a kitchen-type block is a mess seat; any other free seat a lounge seat.</summary>
		public const double MessSeatMeters = 5;

		/// <summary>A faction player this close, in sight, is greeted.</summary>
		public const double GreetMeters = 10;

		/// <summary>Each crew member greets a player at most this often.</summary>
		public const double GreetCooldownSeconds = 600;

		/// <summary>Idle emotes come every 1 to 3 minutes (real trees; scenario trees pass shorter ones).</summary>
		public const double EmoteMinSeconds = 60;

		public const double EmoteMaxSeconds = 180;

		/// <summary>Vanilla kitchen-type blocks (the SBCs: kitchens, bar counters, food dispenser and processor, vending
		/// machine, the small kitchen fittings).</summary>
		private static readonly HashSet<string> Kitchens = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
		{
			"LargeBlockKitchen", "LargeBlockInsetKitchen", "LargeBlockBarCounter", "LargeBlockBarCounterCorner", "FoodDispenser",
			"FoodProcessor", "VendingMachine", "SmallBlockKitchenCoffeeMachine", "SmallBlockKitchenFridge", "SmallBlockKitchenMicrowave",
			"SmallBlockKitchenOven", "SmallBlockKitchenSink",
		};

		/// <summary>Whether a block subtype is kitchen-type: a vanilla one, or any whose name says Kitchen (mods).</summary>
		public static bool IsKitchen(string subtype)
		{
			return IsKitchen(subtype, null);
		}

		/// <summary>Whether a block subtype is kitchen-type: a vanilla one, any whose name says Kitchen, or one of
		/// Settings.xml's KitchenBlocks (<paramref name="extra"/>: ","-separated, for mods' odd names). An assembler that
		/// makes meals is a kitchen whatever its name; the game side checks that.</summary>
		public static bool IsKitchen(string subtype, string extra)
		{
			if (string.IsNullOrEmpty(subtype))
				return false;
			if (Kitchens.Contains(subtype) || subtype.IndexOf("Kitchen", StringComparison.OrdinalIgnoreCase) >= 0)
				return true;
			if (string.IsNullOrEmpty(extra))
				return false;
			foreach (string s in extra.Split(','))
			{
				if (string.Equals(s.Trim(), subtype, StringComparison.OrdinalIgnoreCase))
					return true;
			}

			return false;
		}

		/// <summary>When the next idle emote is due: <paramref name="random01"/> (0 to 1) picks within the interval.</summary>
		public static double NextEmoteAt(double now, double random01, double minSeconds, double maxSeconds)
		{
			if (maxSeconds < minSeconds)
				maxSeconds = minSeconds;
			return now + minSeconds + ((maxSeconds - minSeconds) * Math.Max(0, Math.Min(1, random01)));
		}
	}
}
