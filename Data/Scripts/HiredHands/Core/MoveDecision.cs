namespace HiredHands.Core
{
	/// <summary>Why a crew member may be moved without walking. Nothing else ever teleports one.</summary>
	public enum MoveDecision
	{
		None = 0,

		/// <summary>It has had a walking goal for <see cref="MoveWatch.StuckSeconds"/> without getting closer.</summary>
		Stuck = 1,

		/// <summary>It is off its grid and more than <see cref="MoveWatch.LeftBehindMeters"/> from it, and not seated.
		/// The grid flew or jumped without it.</summary>
		LeftBehind = 2,
	}
}
