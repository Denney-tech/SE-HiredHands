namespace HiredHands.Core
{
	/// <summary>
	/// Why the game refused to spawn a crew member (mod compatibility, 2026-12-09). The game writes the reason only to
	/// its log, so the mod works it out from what it can see: every mod's bots count toward the world's TotalBotLimit,
	/// and a grid holds one faction's squad at a time (the game's bot anchors).
	/// </summary>
	public static class SpawnRefusal
	{
		/// <summary>The owner's message: the bot limit when the world's bots reach it (with how many are other mods'),
		/// else another crew's squad on the grid, else the game's log.</summary>
		public static string Why(string name, int bots, int limit, int othersBots, string otherCrewOnGrid)
		{
			if (limit > 0 && bots >= limit)
			{
				string others = othersBots > 0 ? " " + othersBots + " of them belong to other mods, which count too." : string.Empty;
				return "The game would not spawn " + name + ": the world's bot limit (" + limit + ") is reached." + others + " Raise TotalBotLimit or remove some bots.";
			}

			if (!string.IsNullOrEmpty(otherCrewOnGrid))
				return "The game would not spawn " + name + ": another crew's squad (" + otherCrewOnGrid + ") holds this grid, and a grid takes one faction's squad at a time.";
			return "The game would not spawn " + name + ". Details are in SpaceEngineers.log.";
		}
	}
}
