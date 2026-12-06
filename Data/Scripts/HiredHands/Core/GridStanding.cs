namespace HiredHands.Core
{
	/// <summary>How a grid stands to a player's faction, for salvage (<see cref="FieldRules.SalvageProblem"/>).</summary>
	public enum GridStanding
	{
		/// <summary>No grid.</summary>
		None = 0,

		/// <summary>Owned by nobody: a wreck.</summary>
		Unowned = 1,

		/// <summary>The player's own faction.</summary>
		Own = 2,

		/// <summary>An allied faction (Friends).</summary>
		Friendly = 3,

		/// <summary>Any other owner the faction isn't at war with.</summary>
		Neutral = 4,

		/// <summary>A faction at war with the player's (Enemies).</summary>
		AtWar = 5,
	}
}
