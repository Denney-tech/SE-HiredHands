namespace HiredHands.Core
{
	/// <summary>What a pilot's vehicle does now.</summary>
	public enum VehicleGoal
	{
		/// <summary>Stays where it is: dampeners on a ship, the handbrake on a rover.</summary>
		Stop = 0,

		/// <summary>Flies or drives to the ordered point.</summary>
		GoTo = 1,

		/// <summary>Keeps near the player (a squad's Follow and Regroup).</summary>
		Follow = 2,

		/// <summary>An escort vehicle holding a position that covers its VIP, who stays put.</summary>
		Cover = 3,

		/// <summary>An escort vehicle patrolling its wide ring around the moving VIP.</summary>
		Patrol = 4,

		/// <summary>Closes in on the threat, zigzagging to spoil the enemy's aim.</summary>
		Rush = 5,

		/// <summary>A squad pilot on Explore drives a scouting ring around the order's point (field jobs).</summary>
		Scout = 6,
	}
}
