namespace HiredHands.Core
{
	/// <summary>What a block is to crew, as the game layer classifies it (first match wins, in this order).</summary>
	public enum PostKind
	{
		/// <summary>Not a block crew can use: not a terminal block, or one that acts with its owner's rights
		/// (programmable block, timer, event controller).</summary>
		None = 0,

		/// <summary>A cryo chamber: every vanilla bed is one. Assigned as a bed, never as a post.</summary>
		Bed = 1,

		/// <summary>A medical room or survival kit (a respawn point that isn't a bed).</summary>
		Medical = 2,

		/// <summary>An assembler or ship welder (a refinery is <see cref="Refinery"/>).</summary>
		Engineering = 3,

		/// <summary>A power producer or battery (reactor, hydrogen engine, solar panel, wind turbine, battery).</summary>
		Power = 4,

		/// <summary>A cargo container or connector.</summary>
		Cargo = 5,

		/// <summary>A cockpit or remote control that can steer the grid (not a passenger seat).</summary>
		Helm = 6,

		/// <summary>Any other terminal block: doors, turrets, button panels, passenger seats, couches.</summary>
		Other = 7,

		/// <summary>An ore detector (field jobs; appended).</summary>
		OreDetector = 8,

		/// <summary>A refinery: engineers and miners (field jobs; appended).</summary>
		Refinery = 9,

		/// <summary>A Food Processor or a terminal kitchen block (inset kitchen, fridge, microwave, oven, food dispenser,
		/// vending machine): a chef's post (Phase 12; appended).</summary>
		Kitchen = 10,

		/// <summary>A farm plot (a block with farm plot logic) or an irrigation system: a farmer's post (Phase 13;
		/// appended).</summary>
		Farm = 11,

		/// <summary>A store, contract block or ATM: a broker's post (Phase 14; appended).</summary>
		Trade = 12,
	}
}
