namespace HiredHands.Core
{
	/// <summary>One sample of a crew member, taken by the plugin.</summary>
	public struct MoveSample
	{
		/// <summary>Seated in any seat: never stuck, never left behind.</summary>
		public bool Seated;

		/// <summary>Whether it has a walking goal now.</summary>
		public bool HasGoal;

		/// <summary>Identifies the goal (its entity, or its position rounded to a metre), so a new goal restarts the clock.</summary>
		public long GoalKey;

		public double GoalDistance;

		/// <summary>Whether it is posted to a grid that still exists.</summary>
		public bool HasHome;

		/// <summary>Distance from the bot to the bounding box of its grid and subgrids; 0 when inside it.</summary>
		public double HomeDistance;
	}
}
