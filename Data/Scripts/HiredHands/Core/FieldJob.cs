namespace HiredHands.Core
{
	/// <summary>What a crew member does on a field order (<see cref="FieldRules.Job"/>), or a posted miner on Duty.</summary>
	public enum FieldJob
	{
		None = 0,

		/// <summary>Dig the ore with the hand drill, pick it up, haul it.</summary>
		Mine = 1,

		/// <summary>Grind the wreck with the angle grinder, haul the parts.</summary>
		Salvage = 2,

		/// <summary>Pick up loose ore and parts in the area and haul them.</summary>
		Collect = 3,

		/// <summary>Walk a ring around the point and report ore, grids and threats.</summary>
		Scout = 4,

		/// <summary>Hold at the work point, fighting and treating there.</summary>
		Guard = 5,

		/// <summary>A posted miner on Duty, mining near its post grid.</summary>
		PostedMine = 6,

		/// <summary>A farmer on a forage order: hunt wildlife, loot the kills, gather wild bushes, haul it all.</summary>
		Forage = 7,
	}
}
