namespace HiredHands.Core
{
	/// <summary>What a squad member was last ordered to do. The numbers travel to the plugin, so only ever append.</summary>
	public enum SquadOrder
	{
		None = 0,
		Follow = 1,
		Hold = 2,
		Attack = 3,
		Regroup = 4,

		/// <summary>Field jobs (user, 2026-11-28; <see cref="FieldRules"/>): mine around the aimed point.</summary>
		Mine = 5,

		/// <summary>Grind the aimed wreck.</summary>
		Salvage = 6,

		/// <summary>Scout around where the order was given.</summary>
		Explore = 7,

		/// <summary>Farmers hunt wildlife and gather wild bushes around the aimed spot (user, 2026-12-05).</summary>
		Forage = 8,
	}
}
