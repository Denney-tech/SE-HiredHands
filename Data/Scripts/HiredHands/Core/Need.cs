namespace HiredHands.Core
{
	/// <summary>The six things a player keeps up (Phase 11, user 2026-11-28), crew alike, and the air a helmetless
	/// body breathes (Phase 16, user 2026-12-07).</summary>
	public enum Need
	{
		Health,
		Energy,
		Oxygen,
		Hydrogen,
		Food,
		Radiation,

		/// <summary>The air around a body without a helmet (the definition's NeedsOxygen: the helmet starts open and
		/// the suit's tank is never used). Its level is the air it breathes, not a stat.</summary>
		Air,

		/// <summary>iSurvival's Water (mod compatibility, 2026-12-09): crew drink.</summary>
		Thirst,

		/// <summary>iSurvival's Fatigue: crew sleep in a bed or cryopod, where it comes back.</summary>
		Rest,

		/// <summary>iSurvival's four food groups, by the lowest: crew eat for it.</summary>
		Diet,
	}

	/// <summary>How badly a need wants seeing to.</summary>
	public enum NeedLevel
	{
		Ok,
		Low,
		Critical,
	}

	/// <summary>A way to see to a need, cheapest first where supplies are spared (<see cref="SurvivalRules.Steps"/>).</summary>
	public enum CareStep
	{
		/// <summary>Nothing to do: the game restores it for free here (health in breathable air, radiation while
		/// sheltered).</summary>
		Recovering,

		/// <summary>Eat or drink something carried that helps (food; a meal that also heals or lowers radiation).</summary>
		Eat,

		/// <summary>Go to a block that restores it: a medical room, survival kit or refill station, or a seat on a
		/// powered grid for energy and gas.</summary>
		Block,

		/// <summary>Use a carried kit: a medkit, powerkit or radiation kit.</summary>
		Kit,

		/// <summary>Get out of the radiation: an airtight room or a pressurized cockpit.</summary>
		Shelter,

		/// <summary>Take supplies from faction stores (the personal kit's top-up).</summary>
		Stores,

		/// <summary>Starving with nothing to eat: lie in a bed or cryopod, where hunger stops (MyFoodStat skips anyone in
		/// a MyCryoChamber, beds included), until food comes (user, 2026-12-03).</summary>
		Rest,

		/// <summary>Short of air without a helmet: a room with air, a pressurized seat, else a powered cryo chamber
		/// that gets oxygen (user, 2026-12-07).</summary>
		Air,
	}
}
